#!/usr/bin/env python3
"""Co-op smoke test: two (or three) headless players on this machine host and join a game, and the script checks what the
game made of it. No person starts anything. See docs/DevTools.md ("Co-op smoke test") and docs/specs/coop-smoke.md.

    python tools/coop-smoke.py --dry-run                              # the plan only, nothing is started
    python tools/coop-smoke.py --make-test-install                    # once: the test install (copy of the player + this build)
    python tools/coop-smoke.py --update-build                         # after a rebuild: this build into the test install
    python tools/coop-smoke.py --gamemode invasion --setting SeparateColours=true
    python tools/coop-smoke.py --matrix                               # invasion coop, conquest COOP, sandbox x settings

What a run does: copies the test install for every player (files hard-linked, BepInEx/config copied, a copy of the game's
Info folder without saves), starts the players with -batchmode -nographics on API ports 27870, 27871, ... (never 27860, the
port of a person's own game), the first hosts a LAN game on the loopback address (POST /api/lobby/host), sets the mod's
settings, the others join, every player takes the colour of its number, the others say ready, the host starts, and once the
level is ready on all, the checks below run. Then the players are closed and their copies removed.

Checks (each a line of the report): colours, alliance, crystals, settings, population, log, desync (wave: not automated, SKIP).
Some cells are known to fail on the current game: an Invasion co-op preset with SeparateColours off allows one colour only, so
`colours` is EXPECTED to fail there (and the cell is as expected); a check that passes where a fail is expected is reported as
an unexpected pass. --raw ignores the expectations (every FAIL counts).

Exit code: 0 every check as expected, 1 a check failed (or passed unexpectedly), 2 the run itself broke (a player did not
start, the lobby did not open, ...). The report is reports/coop-smoke-<date>/report.md, with both players' logs.

--attach: do not start or stop players, use the ones already answering on --port, --port+1, ... (for developing the script, or
for players a person started on purpose). --dry-run prints what would run and touches nothing.
"""
import argparse
import datetime
import json
import math
import os
import re
import shutil
import signal
import socket
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.parse
import urllib.request

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WINDOWS = os.name == "nt"
# The player's own game answers on 27860: the test players stay off it.
USER_PORT = 27860
API_PORT = 27870
GAME_PORT = 27880
# CrystalRingRules.Radius and .MaxExtraRadius: the farthest a crystal of the ring is from the first one is 4 + 3 voxels, so two
# of them are at most twice that apart; one voxel of rounding.
RING_REACH = 2 * (4 + 3) + 1
DEFAULT_PRESETS = {"invasion": "invasion_coopnormal", "conquest": "COOPNormal", "sandbox": None}
CHECKS = ["colours", "alliance", "crystals", "settings", "population", "intro", "log", "desync", "wave"]
# Lines of a log that fail the "log" check.
LOG_BAD = [re.compile(r"Exception"), re.compile(r"Lua patch '.*' not applied")]
START_TIMEOUT = 300
LOBBY_TIMEOUT = 180
JOIN_TIMEOUT = 120
LOAD_TIMEOUT = 900
READY_TIMEOUT = 180
# How long a player's intro dialog may take to show after its level is in (in multiplayer it comes later than the
# level), and how long all of them may take to close.
INTRO_GRACE = 60
INTRO_TIMEOUT = 150
# Seconds before a dialog still open after a press is pressed again.
REPRESS = 3
TITLE_WAIT = 8

_print_lock = threading.Lock()


def log(*parts):
    with _print_lock:
        print(time.strftime("%H:%M:%S"), *parts, flush=True)


# ---------------------------------------------------------------------------------------------------------------------
# Pure helpers: settings, expectations and the checks. Unit tests: tools/test_coop_smoke.py.
# ---------------------------------------------------------------------------------------------------------------------

def parse_setting(text):
    """'Name=Value' -> (Name, Value); ValueError for anything else."""
    name, sep, value = text.partition("=")
    if not sep or not name.strip():
        raise ValueError("%r is not Name=Value" % text)
    return name.strip(), value.strip()


def normal(value):
    """A setting's value as something comparable: bools, numbers and text, however the API or a person wrote it."""
    if isinstance(value, bool):
        return value
    if isinstance(value, (int, float)):
        return float(value)
    text = str(value).strip().lower()
    if text in ("true", "on", "yes"):
        return True
    if text in ("false", "off", "no"):
        return False
    try:
        return float(text)
    except ValueError:
        return text


def same_value(a, b):
    a, b = normal(a), normal(b)
    if isinstance(a, float) and isinstance(b, float):
        return abs(a - b) < 0.001
    return a == b


def is_off(value):
    return normal(value) is False


def settings_by_name(listed):
    """The 'settings' of GET /api/lobby -> {name: {"value": ..., "current": ...}}."""
    return {s["name"]: s for s in listed or []}


def effective_settings(host_settings, wanted):
    """What the game runs with: the host's own values, with the ones asked for over them."""
    values = {name: s.get("value") for name, s in host_settings.items()}
    for name, value in wanted.items():
        values[name] = value
    return values


def is_coop_preset(preset):
    return preset is not None and "coop" in preset.lower()


def expected_results(gamemode, preset, settings):
    """{check: 'pass' | 'fail' | 'any'}; the checks not named are expected to pass.

    The co-op Invasion presets allow one colour (MP_MaxFactions 1): with SeparateColours off the lobby refuses the second
    player's colour, so `colours` fails on today's game; what else the game makes of one shared colour is not pinned."""
    expected = {}
    if gamemode == "invasion" and is_coop_preset(preset) and is_off(settings.get("SeparateColours", False)):
        expected["colours"] = "fail"
        expected["crystals"] = "any"
        expected["alliance"] = "any"
        expected["population"] = "any"
    return expected


def result(name, status, detail):
    return {"check": name, "status": status, "detail": detail}


def check_colours(n, picks, lobby_colours, factions):
    """Every player has a colour of its own: in the lobby (what the host shows) and in the game (each player's faction)."""
    refused = [p for p in picks if not p["ok"]]
    problems = []
    for p in refused:
        problems.append("player %d could not take colour %d: %s" % (p["player"], p["colour"], p["message"]))
    if len(lobby_colours) != n:
        problems.append("the host's lobby lists %d players, not %d" % (len(lobby_colours), n))
    elif len(set(lobby_colours)) != n:
        problems.append("lobby colours %s are not all different" % lobby_colours)
    known = [f for f in factions if f]
    if len(known) != n:
        problems.append("only %d of %d players report a faction" % (len(known), n))
    elif len(set(known)) != n:
        problems.append("factions %s are not all different" % known)
    if problems:
        return result("colours", "fail", "; ".join(problems))
    return result("colours", "pass", "lobby colours %s, factions %s" % (lobby_colours, known))


def check_alliance(n, views, factions):
    """Each player's GET /api/net/alliances: the factions with a player, every one allied to every other.
    `views` is one answer per player (or None); `factions` the players' faction names."""
    expected_factions = len(set(f for f in factions if f))
    problems = []
    for i, view in enumerate(views):
        if view is None or "factions" not in view:
            problems.append("player %d gave no alliances" % i)
            continue
        listed = view["factions"]
        if len(listed) != expected_factions:
            problems.append("player %d sees %d factions with a player, expected %d" % (i, len(listed), expected_factions))
        for entry in listed:
            for relation in entry.get("relations", []):
                if not relation.get("allied") or relation.get("enemy"):
                    problems.append("player %d: %s is not allied to %s" % (i, entry.get("faction"), relation.get("faction")))
    if problems:
        return result("alliance", "fail", "; ".join(problems))
    if expected_factions == 1 and n > 1:
        return result("alliance", "pass", "one shared faction: everyone is in one team")
    return result("alliance", "pass", "%d factions, allied both ways on every player" % expected_factions)


def distance(a, b):
    return math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b)))


def check_crystals(n, positions, together):
    """One crystal per player (each player's own home crystal, from its own API), and together when the settings make them."""
    found = [p for p in positions if p]
    if len(found) != n:
        return result("crystals", "fail", "%d of %d players report a home crystal" % (len(found), n))
    pairs = [(i, j, distance(found[i], found[j])) for i in range(n) for j in range(i + 1, n)]
    same = [(i, j) for i, j, d in pairs if d < 1.0]
    if same:
        return result("crystals", "fail", "players %s have their home crystal at the same place: %s" % (same, found))
    far = [(i, j, round(d, 1)) for i, j, d in pairs if d > RING_REACH]
    if together and far:
        return result("crystals", "fail", "crystals should stand together (at most %d voxels apart): %s" % (RING_REACH, far))
    return result("crystals", "pass", "%d crystals, farthest pair %.1f voxels apart%s" % (n, max(d for _, _, d in pairs), "" if together else " (not asked to stand together)"))


def check_settings(host_settings, guest_settings, wanted):
    """The values the game uses (`current`): the host's are the ones asked for, and every other player has the host's."""
    problems = []
    for name, value in wanted.items():
        have = host_settings.get(name)
        if have is None:
            problems.append("host has no setting %s" % name)
        else:
            running = have.get("value") if have.get("current") is None else have.get("current")
            if not same_value(running, value):
                problems.append("host runs %s=%s, asked %s" % (name, running, value))
    for i, guest in enumerate(guest_settings, start=1):
        if guest is None:
            problems.append("player %d gave no settings" % i)
            continue
        for name, have in host_settings.items():
            other = guest.get(name)
            if other is None:
                problems.append("player %d has no setting %s" % (i, name))
            elif not same_value(other.get("current"), have.get("current")):
                problems.append("player %d runs %s=%s, host %s" % (i, name, other.get("current"), have.get("current")))
    if problems:
        return result("settings", "fail", "; ".join(problems))
    return result("settings", "pass", "%d settings the same on %d players" % (len(host_settings), len(guest_settings) + 1))


def check_population(caps):
    """The bricktron limit (GET /api/net/rules): the same on every player."""
    if any(c is None for c in caps):
        return result("population", "fail", "limits %s: a player gave none" % caps)
    if len(set(caps)) != 1:
        return result("population", "fail", "the players' limits differ: %s" % caps)
    return result("population", "pass", "limit %d on every player" % caps[0])


def intro_action(dialog, pressed, waited, grace):
    """What to do with one player's intro: 'press' its open dialog, 'wait' for it to show (or to close after a press),
    or 'done'. dialog: GET /api/dialog (None: no answer). A dialog that never showed within grace is taken as none."""
    if dialog and dialog.get("open") and dialog.get("buttons"):
        return "press"
    if pressed or waited >= grace:
        return "done"
    return "wait"


def check_intro(names, dialogs):
    """Every player's dialog is closed once the level runs (the intro's "I'M READY" waits for a click, also in
    multiplayer). dialogs: GET /api/dialog per player, None where the build has no such endpoint."""
    known = [(n, d) for n, d in zip(names, dialogs) if d is not None]
    if not known:
        return result("intro", "skip", "no player answers GET /api/dialog")
    still = ["%s: %s" % (n, d.get("title") or "untitled") for n, d in known if d.get("open")]
    if still:
        return result("intro", "fail", "a dialog is still open: " + "; ".join(still))
    return result("intro", "pass", "no dialog open on %d players" % len(known))


def check_log(logs, allow=()):
    """`logs`: {player: [lines]}; no Exception and no Lua patch that was not applied."""
    problems = []
    for player, lines in logs.items():
        if lines is None:
            return result("log", "skip", "no log to read (players not started by this script)")
        for line in lines:
            if any(rx.search(line) for rx in LOG_BAD) and not any(re.search(a, line) for a in allow):
                problems.append("%s: %s" % (player, line.strip()[:200]))
    if problems:
        shown = problems[:8]
        more = " (and %d more)" % (len(problems) - 8) if len(problems) > 8 else ""
        return result("log", "fail", "%d bad line(s): %s%s" % (len(problems), " | ".join(shown), more))
    return result("log", "pass", "no Exception, no unapplied Lua patch in %d log(s)" % len(logs))


def player_units(answer):
    """The players' bricktrons in a /api/bricktrons?all=true answer (builds without the "ai" field: all of them)."""
    if not answer or "bricktrons" not in answer:
        return None
    return sum(1 for b in answer["bricktrons"] if not b.get("ai", False))


def check_desync(views, counts):
    """After the soak: no chunk out of sync on any player, and the same number of units everywhere."""
    if all(v is None for v in views):
        return result("desync", "skip", "this build has no /api/desync")
    problems = []
    for i, view in enumerate(views):
        if view is None:
            problems.append("player %d gave no desync state" % i)
        elif view.get("outOfSync", 0) != 0:
            problems.append("player %d has %s chunk(s) out of sync" % (i, view.get("outOfSync")))
    known = [c for c in counts if c is not None]
    if len(known) == len(counts) and len(set(known)) != 1:
        problems.append("units differ between the players: %s" % counts)
    if problems:
        return result("desync", "fail", "; ".join(problems))
    return result("desync", "pass", "none out of sync, %s units on every player" % (known[0] if known else "?"))


def judge(results, expected, raw=False):
    """Each result with its verdict: ok, UNEXPECTED FAIL or UNEXPECTED PASS (a known failure that now passes); and whether
    the cell is as expected."""
    rows = []
    good = True
    for r in results:
        want = "pass" if raw else expected.get(r["check"], "pass")
        if r["status"] == "skip" or want == "any":
            verdict = "ok"
        elif r["status"] == "fail" and want == "pass":
            verdict = "UNEXPECTED FAIL"
        elif r["status"] == "pass" and want == "fail":
            verdict = "UNEXPECTED PASS"
        elif r["status"] == "fail":
            verdict = "ok (expected fail)"
        else:
            verdict = "ok"
        if verdict.startswith("UNEXPECTED"):
            good = False
        rows.append(dict(r, expected=want, verdict=verdict))
    return rows, good


def matrix_cells(extra_settings):
    """Invasion coop, conquest COOP and sandbox x SeparateColours on/off x SharedStorage on/off; SeparateColours is only
    something in Invasion (SettingScopeRules), so the other modes are not repeated for it."""
    cells = []
    for mode in ("invasion", "conquest", "sandbox"):
        for separate in ("true", "false") if mode == "invasion" else (None,):
            for storage in ("true", "false"):
                settings = dict(extra_settings)
                if separate is not None:
                    settings["SeparateColours"] = separate
                settings["SharedStorage"] = storage
                cells.append({"gamemode": mode, "preset": DEFAULT_PRESETS[mode], "settings": settings})
    return cells


def cell_label(cell):
    parts = [cell["gamemode"], cell["preset"] or "default"] + ["%s=%s" % kv for kv in sorted(cell["settings"].items())]
    return " ".join(parts)


def cell_dir_name(index, cell):
    return "cell%02d-%s" % (index + 1, re.sub(r"[^A-Za-z0-9=]+", "-", cell_label(cell)).strip("-"))


def plan_lines(args, cells):
    """What a run will do, as text (also --dry-run)."""
    ports = [args.port + i for i in range(args.players)]
    lines = [
        "Co-op smoke test plan",
        "  players        : %d headless (API ports %s, game port %d, address 127.0.0.1)" % (args.players, ", ".join(map(str, ports)), args.game_port),
        "  test install   : %s%s" % (args.game_dir, "" if args.attach else " (copied for every player into %s)" % args.work),
        "  report         : %s" % args.report_dir,
        "  cells          : %d" % len(cells),
    ]
    for i, cell in enumerate(cells, start=1):
        exp = expected_results(cell["gamemode"], cell["preset"], effective_settings({}, cell["settings"]))
        lines.append("    %d. %s" % (i, cell_label(cell)))
        for name, want in sorted(exp.items()):
            lines.append("         expected: %s %s" % (name, want))
    lines += [
        "  steps per cell :",
        "    1. start %d players (-batchmode -nographics), wait for the title screen" % args.players,
        "    2. player 0: POST /api/lobby/host (mode, preset, cheats), wait hostPhase 'ready'",
        "    3. player 0: POST /api/lobby/settings for every --setting",
        "    4. players 1..: POST /api/lobby/join 127.0.0.1:%d, wait until they are in the lobby" % args.game_port,
        "    5. every player: POST /api/lobby/colour value=<its number>; the others: POST /api/net/ready",
        "    6. player 0: POST /api/lobby/start; wait for the level on every player, close the intro on all of them (it shows late in multiplayer)",
        "    7. soak %d s, then the checks: %s" % (args.soak, ", ".join(CHECKS)),
        "    8. close the players, remove their copies (--keep leaves them)",
    ]
    return lines


# ---------------------------------------------------------------------------------------------------------------------
# The players
# ---------------------------------------------------------------------------------------------------------------------

class ApiError(Exception):
    def __init__(self, status, body):
        super().__init__("HTTP %s: %s" % (status, body))
        self.status = status
        self.body = body


class Player:
    def __init__(self, number, port, args, run_dir):
        self.number = number
        self.port = port
        self.api = "http://127.0.0.1:%d" % port
        self.name = "Host" if number == 0 else "Guest%d" % number
        self.args = args
        self.dir = os.path.join(run_dir, "p%d" % number)
        self.root = os.path.join(run_dir, "root%d" % number)
        self.log_file = os.path.join(run_dir, "player%d.log" % number)
        self.process = None

    def call(self, method, path, timeout=30, **query):
        if query:
            path += ("&" if "?" in path else "?") + urllib.parse.urlencode({k: v for k, v in query.items() if v is not None})
        request = urllib.request.Request(self.api + path, method=method, data=b"" if method == "POST" else None)
        try:
            with urllib.request.urlopen(request, timeout=timeout) as response:
                return json.load(response)
        except urllib.error.HTTPError as e:
            raise ApiError(e.code, e.read().decode(errors="replace")[:400])

    def get(self, path, **query):
        return self.call("GET", path, **query)

    def post(self, path, **query):
        return self.call("POST", path, **query)

    def answers(self):
        try:
            self.call("GET", "/api/status", 2)
            return True
        except Exception:
            return False

    def wait_for(self, what, check, timeout, interval=1.0):
        end = time.time() + timeout
        last = None
        while time.time() < end:
            if self.process is not None and self.process.poll() is not None:
                raise RuntimeError("%s exited while waiting for %s" % (self.name, what))
            try:
                if check():
                    return
            except (urllib.error.URLError, OSError, ValueError, ApiError) as e:
                last = e
            time.sleep(interval)
        raise RuntimeError("%s waited %d s for %s%s" % (self.name, timeout, what, (" (%s)" % last) if last else ""))

    def try_get(self, path, **query):
        """The answer, or None when this build has no such endpoint or it fails (the check says so)."""
        try:
            return self.get(path, **query)
        except (ApiError, urllib.error.URLError, OSError, ValueError):
            return None

    def start(self):
        args = self.args
        if self.answers():
            raise RuntimeError("something already answers on API port %d" % self.port)
        clone_tree(os.path.join(args.game_dir, "player"), self.dir, copy_if=copy_in_player)
        clone_tree(os.path.join(args.game_dir, "Info"), os.path.join(self.root, "Info"), copy_if=copy_in_info, skip_if=lambda rel: rel == "Saves" or rel.startswith("Saves" + os.sep))
        os.makedirs(os.path.join(self.root, "Info", "Saves"), exist_ok=True)
        env = dict(os.environ, CSP_GAME_ROOT=self.root, CSP_API_PORT=str(self.port))
        if WINDOWS:
            command = [os.path.join(self.dir, "CastleStoryPlus.exe")]
        else:
            command = ["./run_bepinex.sh", "-force-glcore"]
        if args.windowed:
            # Drawn in a window (for screenshots); needs a desktop session (start the script from one).
            command += ["-popupwindow", "-screen-fullscreen", "0", "-screen-width", "1600", "-screen-height", "900", "-logFile", self.log_file]
        else:
            command += ["-batchmode", "-nographics", "-logFile", self.log_file]
        kwargs = {"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP} if WINDOWS else {"start_new_session": True}
        self.process = subprocess.Popen(command, cwd=self.dir, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, **kwargs)
        log("[%s]" % self.name, "pid", self.process.pid, "api", self.port, "log", self.log_file)
        self.wait_for("the DevTools API", self.answers, START_TIMEOUT, 1.0)
        self.wait_for("the title screen", lambda: self.get("/api/status").get("scene") == "SceneMenu", START_TIMEOUT, 1.0)

    def engine_log(self):
        """The BepInEx log's lines, or None when this script did not start the player."""
        path = os.path.join(self.dir, "BepInEx", "LogOutput.log")
        if self.process is None or not os.path.isfile(path):
            return None
        with open(path, encoding="utf-8", errors="replace") as f:
            return f.read().splitlines()

    def stop(self):
        if self.process is None:
            return
        try:
            self.call("POST", "/api/quit?save=false", 60)
        except Exception as e:
            log("[%s]" % self.name, "quit:", repr(e))
        for _ in range(120):
            if self.process.poll() is not None:
                return
            time.sleep(0.5)
        log("[%s]" % self.name, "did not close, killing it")
        kill_tree(self.process)


def kill_tree(process):
    if process.poll() is not None:
        return
    if WINDOWS:
        subprocess.run(["taskkill", "/T", "/F", "/PID", str(process.pid)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    else:
        try:
            os.killpg(process.pid, signal.SIGKILL)
        except OSError:
            process.kill()


def copy_in_player(rel):
    """Files of the player's BepInEx that the game writes in place (config, caches, logs) are copied, so the players do not
    share them; everything else (the engine, the content, plugins, core) is hard-linked."""
    parts = rel.replace("\\", "/").split("/")
    return parts[0] == "BepInEx" and len(parts) > 1 and parts[1] not in ("plugins", "core", "patchers")


def copy_in_info(rel):
    return rel.replace("\\", "/").split("/")[0] in ("UserSettings", "UGC")


def clone_tree(src, dst, copy_if=lambda rel: False, skip_if=lambda rel: False):
    """A copy of a folder that costs little: files are hard-linked (a copy where linking is not possible), except the ones
    copy_if names, which are copied; skip_if leaves some out. dst must not exist."""
    if os.path.exists(dst):
        raise RuntimeError("%s exists already" % dst)
    for folder, dirs, files in os.walk(src):
        rel_folder = os.path.relpath(folder, src)
        rel_folder = "" if rel_folder == "." else rel_folder
        dirs[:] = [d for d in dirs if not skip_if(os.path.join(rel_folder, d))]
        os.makedirs(os.path.join(dst, rel_folder), exist_ok=True)
        for name in files:
            rel = os.path.join(rel_folder, name)
            if skip_if(rel):
                continue
            source, target = os.path.join(folder, name), os.path.join(dst, rel)
            if copy_if(rel):
                shutil.copy2(source, target)
                continue
            try:
                os.link(source, target)
            except OSError:
                shutil.copy2(source, target)


def remove_tree(path, inside):
    """Removes a folder this run made; never one outside the run's own folder."""
    full, base = os.path.realpath(path), os.path.realpath(inside)
    if not full.startswith(base + os.sep):
        raise RuntimeError("refusing to remove %s: not inside %s" % (full, base))
    shutil.rmtree(full, ignore_errors=True)


# ---------------------------------------------------------------------------------------------------------------------
# One cell
# ---------------------------------------------------------------------------------------------------------------------

def lobby_of(player):
    return player.get("/api/lobby")


def _screenshots(players, cell_dir, step):
    """--windowed: each player's screen (the world and the menus) into the cell's folder."""
    os.makedirs(cell_dir, exist_ok=True)
    for i, p in enumerate(players):
        try:
            answer = p.post("/api/screenshot")
            time.sleep(2)
            path = (answer or {}).get("path") or (answer or {}).get("file")
            if path and os.path.exists(path):
                target = os.path.join(cell_dir, "screen-player%d.png" % i)
                shutil.copyfile(path, target)
                step("screenshot of player %d: %s" % (i, target))
            else:
                step("screenshot of player %d: no file (%s)" % (i, answer))
        except Exception as e:  # a screenshot never fails the run
            step("screenshot of player %d failed: %s" % (i, e))


def run_cell(args, cell, cell_dir, run_dir):
    """Plays one cell; answers {'results': [...], 'notes': [...], 'timeline': [...]}. Raises on a broken run."""
    timeline = []

    def step(text):
        timeline.append("%s %s" % (time.strftime("%H:%M:%S"), text))
        log(text)

    players = [Player(i, args.port + i, args, run_dir) for i in range(args.players)]
    host, guests = players[0], players[1:]
    try:
        if args.attach:
            for p in players:
                if not p.answers():
                    raise RuntimeError("--attach: nothing answers on API port %d" % p.port)
            step("attached to %d players" % len(players))
        else:
            step("starting %d players" % len(players))
            errors = []
            threads = [threading.Thread(target=lambda p=p: _guard(p, p.start, errors)) for p in players]
            for t in threads:
                t.start()
            for t in threads:
                t.join()
            if errors:
                raise RuntimeError("; ".join(errors))
        time.sleep(TITLE_WAIT)
        modVersion = host.get("/api/status").get("modVersion")

        step("host: %s %s" % (cell["gamemode"], cell["preset"] or "(default preset)"))
        host.post("/api/lobby/host", gamemode=cell["gamemode"], preset=cell["preset"], map=args.map, port=args.game_port, name=host.name, cheats="true")
        host.wait_for("the lobby to be ready", lambda: _phase(host), LOBBY_TIMEOUT)
        if cell["settings"]:
            asked = ",".join("%s=%s" % kv for kv in sorted(cell["settings"].items()))
            step("host settings: %s" % asked)
            host.post("/api/lobby/settings", settings=asked)
        host_lobby = lobby_of(host)
        host_settings = settings_by_name(host_lobby.get("settings"))
        settings = effective_settings(host_settings, cell["settings"])
        notes = ["map %s, mode %s, preset %s" % (host_lobby.get("map"), host_lobby.get("gamemode"), host_lobby.get("preset")), "limits %s" % json.dumps(host_lobby.get("limits"))]

        for g in guests:
            step("%s joins" % g.name)
            g.post("/api/lobby/join", address="127.0.0.1", port=args.game_port, name=g.name)
            g.wait_for("the lobby", lambda g=g: lobby_of(g).get("inLobby"), JOIN_TIMEOUT)
        host.wait_for("%d players in the lobby" % len(players), lambda: len(lobby_of(host)["players"]) >= len(players), JOIN_TIMEOUT)
        # The limits and settings reach a joined player a moment later.
        for g in guests:
            g.wait_for("the host's limits", lambda g=g: (lobby_of(g).get("limits") or {}).get("MaxFactions") == (host_lobby.get("limits") or {}).get("MaxFactions"), 30)

        picks = []
        for p in players:
            try:
                answer = p.post("/api/lobby/colour", value=p.number)
                picks.append({"player": p.number, "colour": p.number, "ok": True, "message": json.dumps(answer)})
            except ApiError as e:
                picks.append({"player": p.number, "colour": p.number, "ok": False, "message": e.body})
        step("colours: %s" % "; ".join("%d->%d %s" % (k["player"], k["colour"], "ok" if k["ok"] else "REFUSED") for k in picks))
        time.sleep(args.settle)
        lobby_colours = [pl["colour"] for pl in sorted(lobby_of(host)["players"], key=lambda pl: (not pl["host"], pl["name"]))]
        notes.append("lobby after the colour picks: %s" % json.dumps(lobby_of(host)["players"]))

        for g in guests:
            g.post("/api/net/ready", value="true")
        time.sleep(2)
        step("start")
        try:
            host.post("/api/lobby/start")
        except ApiError as e:
            raise RuntimeError("the host could not start: %s" % e.body)
        for p in players:
            p.wait_for("the level", lambda p=p: _in_game(p), LOAD_TIMEOUT, 2)
        left = _close_intros(players)
        step("intro closed on every player" if not left else "intro still open on " + ", ".join(left))
        for p in players:
            p.wait_for("a home crystal", lambda p=p: (p.get("/api/base").get("homeCrystal") is not None), READY_TIMEOUT, 2)
        step("level ready on every player; soak %d s" % args.soak)
        time.sleep(args.soak)
        if args.windowed:
            _screenshots(players, cell_dir, step)
        for p in players:
            _try_post(p, "/api/desync/check")
        time.sleep(5)

        statuses = [p.get("/api/status") for p in players]
        factions = [s.get("faction") for s in statuses]
        bases = [p.try_get("/api/base") for p in players]
        positions = [((b or {}).get("homeCrystal") or {}).get("position") for b in bases]
        together = normal(settings.get("CrystalsTogether", False)) is True or (cell["gamemode"] == "invasion" and normal(settings.get("SeparateColours", False)) is True)
        views = [p.try_get("/api/net/alliances") for p in players]
        caps = [(p.try_get("/api/net/rules") or {}).get("bricktronCap") for p in players]
        desyncs = [p.try_get("/api/desync") for p in players]
        # The players' own units only: a client is sent enemies in its sight only (the host has them all).
        counts = [player_units(p.try_get("/api/bricktrons", all="true")) for p in players]
        host_now = settings_by_name((host.try_get("/api/lobby") or {}).get("settings"))
        guests_now = [(lambda answer: settings_by_name(answer.get("settings")) if answer else None)(g.try_get("/api/lobby")) for g in guests]
        logs = {p.name: p.engine_log() for p in players}
        dialogs = [p.try_get("/api/dialog") for p in players]

        results = [
            check_colours(len(players), picks, lobby_colours, factions),
            check_alliance(len(players), views, factions),
            check_crystals(len(players), positions, together),
            check_settings(host_now, guests_now, cell["settings"]),
            check_population(caps),
            check_intro([p.name for p in players], dialogs),
            check_log(logs, args.allow),
            check_desync(desyncs, counts),
            result("wave", "skip", "not automated: a wave's target is not readable through the API yet"),
        ]
        notes.append("modVersion %s; factions %s; crystals %s; caps %s" % (modVersion, factions, positions, caps))
        return {"results": results, "notes": notes, "timeline": timeline, "settings": settings, "logs": [p.log_file for p in players]}
    finally:
        if not args.attach:
            threads = [threading.Thread(target=p.stop) for p in players]
            for t in threads:
                t.start()
            for t in threads:
                t.join()
        # The logs are copied out before the players' copies are removed.
        os.makedirs(cell_dir, exist_ok=True)
        for p in players:
            lines = p.engine_log()
            if lines is not None:
                with open(os.path.join(cell_dir, "%s-BepInEx.log" % p.name.lower()), "w", encoding="utf-8") as f:
                    f.write("\n".join(lines) + "\n")
            if os.path.isfile(p.log_file):
                shutil.copy2(p.log_file, os.path.join(cell_dir, "%s-player.log" % p.name.lower()))
        if not args.attach and not args.keep:
            for p in players:
                for path in (p.dir, p.root):
                    if os.path.exists(path):
                        remove_tree(path, run_dir)


def _guard(player, action, errors):
    try:
        action()
    except Exception as e:
        errors.append("%s: %s" % (player.name, e))
        log("[%s]" % player.name, "error", e)


def _phase(host):
    phase = lobby_of(host).get("hostPhase")
    if phase and str(phase).startswith("failed"):
        raise RuntimeError("the host's lobby: %s" % phase)
    return phase == "ready"


def _in_game(player):
    s = player.get("/api/status")
    return bool(s.get("inGame")) and not s.get("loading")


def _close_intros(players, grace=None, timeout=None, interval=0.5):
    """Presses the intro dialog's default button on every player until none has one open. In multiplayer the dialog
    shows some seconds after the level and may stay open until every player has pressed, so all players are watched
    together. Answers the names of the players whose dialog is still open at the end."""
    grace = INTRO_GRACE if grace is None else grace
    timeout = INTRO_TIMEOUT if timeout is None else timeout
    started = time.time()
    pressed = {p.name: 0 for p in players}
    last = {p.name: -REPRESS for p in players}
    done = set()
    while time.time() - started < timeout:
        for p in players:
            if p.name in done:
                continue
            action = intro_action(p.try_get("/api/dialog"), pressed[p.name] > 0, time.time() - started, grace)
            now = time.time() - started
            # A pressed intro may wait for the other players: not pressed again at once, it might take it back.
            if action == "press" and pressed[p.name] < 10 and now - last[p.name] >= REPRESS:
                _try_post(p, "/api/dialog/press")
                pressed[p.name] += 1
                last[p.name] = now
            elif action == "done":
                done.add(p.name)
        if len(done) == len(players):
            return []
        time.sleep(interval)
    return [p.name for p in players if p.name not in done]


def _try_post(player, path):
    try:
        return player.post(path)
    except (ApiError, urllib.error.URLError, OSError):
        return None



# ---------------------------------------------------------------------------------------------------------------------
# Report
# ---------------------------------------------------------------------------------------------------------------------

def cell_report(args, index, cell, outcome, rows, good, error):
    lines = ["### %d. %s" % (index + 1, cell_label(cell)), ""]
    if error:
        lines += ["**The run broke:** %s" % error, ""]
    if rows:
        lines += ["| Check | Expected | Result | Verdict | Detail |", "|---|---|---|---|---|"]
        for r in rows:
            lines.append("| %s | %s | %s | %s | %s |" % (r["check"], r["expected"], r["status"].upper(), r["verdict"], r["detail"].replace("|", "/")))
        lines.append("")
    if outcome:
        lines += ["Timeline:", ""] + ["- %s" % t for t in outcome["timeline"]] + [""]
        lines += ["Notes:", ""] + ["- %s" % n for n in outcome["notes"]] + [""]
    return "\n".join(lines)


def write_report(args, cells, cell_outcomes, started):
    os.makedirs(args.report_dir, exist_ok=True)
    verdict = "PASS" if all(o["code"] == 0 for o in cell_outcomes) else ("FAIL" if all(o["code"] != 2 for o in cell_outcomes) else "BROKEN")
    lines = [
        "# Co-op smoke test %s" % datetime.datetime.fromtimestamp(started).strftime("%Y-%m-%d %H:%M"),
        "",
        "Result: **%s** (%d cell(s); exit code %d)" % (verdict, len(cells), exit_code(cell_outcomes)),
        "",
        "Players: %d, test install %s, options: %s" % (args.players, args.game_dir, " ".join(sys.argv[1:])),
        "",
    ]
    if len(cells) > 1:
        lines += ["| # | Cell | Result |", "|---|---|---|"]
        for i, (cell, o) in enumerate(zip(cells, cell_outcomes)):
            lines.append("| %d | %s | %s |" % (i + 1, cell_label(cell), {0: "as expected", 1: "FAILED", 2: "BROKEN"}[o["code"]]))
        lines.append("")
    for i, (cell, o) in enumerate(zip(cells, cell_outcomes)):
        lines.append(cell_report(args, i, cell, o["outcome"], o["rows"], o["code"] == 0, o["error"]))
    lines += ["Logs: one folder per cell next to this file (the BepInEx log and Unity's player log of every player).", ""]
    with open(os.path.join(args.report_dir, "report.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines))
    with open(os.path.join(args.report_dir, "report.json"), "w", encoding="utf-8") as f:
        json.dump([{"cell": c, "code": o["code"], "error": o["error"], "rows": o["rows"]} for c, o in zip(cells, cell_outcomes)], f, indent=1)


def exit_code(cell_outcomes):
    codes = [o["code"] for o in cell_outcomes]
    return 2 if 2 in codes else (1 if 1 in codes else 0)


# ---------------------------------------------------------------------------------------------------------------------
# The test install
# ---------------------------------------------------------------------------------------------------------------------

def default_work():
    base = os.environ.get("LOCALAPPDATA") if WINDOWS else None
    return os.path.join(base or os.path.expanduser("~/.cache"), "csp-coop-smoke")


def source_player(args):
    candidates = [args.from_player, os.environ.get("CSP_PLAYER")]
    if WINDOWS:
        for root in (r"D:\SteamLibrary", r"C:\Program Files (x86)\Steam"):
            candidates.append(os.path.join(root, "steamapps", "common", "Castle Story", "CastleStoryPlus-Unity6"))
    else:
        candidates.append(os.path.join(REPO, "CastleStoryPlus.Player", "Build", "Linux"))
    for c in candidates:
        if c and os.path.isdir(c):
            return c
    sys.exit("no player folder found: give --from-player")


def source_info(args, player):
    if args.from_info:
        return args.from_info
    marker = os.path.join(player, "game-folder.txt")
    if os.path.isfile(marker):
        with open(marker, encoding="utf-8-sig") as f:
            return os.path.join(f.read().strip(), "Info")
    return os.path.expanduser("~/.cache/csp-bench/root-src/Info")


def build_dirs():
    release = os.path.join("bin", "player", "Release", "net48")
    return os.path.join(REPO, "CastleStoryPlus", release), os.path.join(REPO, "CastleStoryPlus.DevTools", release)


def overlay_build(player_dir):
    """This worktree's build (dotnet build -c Release -p:UnityTarget=player -p:SkipInstall=true of the mod projects) over the test install's mod, so the run tests what was built."""
    mod, devtools = build_dirs()
    if not os.path.isfile(os.path.join(mod, "CastleStoryPlus.dll")) or not os.path.isfile(os.path.join(devtools, "CastleStoryPlus.DevTools.dll")):
        sys.exit("no build in %s and %s: build the mod projects first (dotnet build -c Release -p:UnityTarget=player -p:SkipInstall=true)" % (mod, devtools))
    plugins = os.path.join(player_dir, "BepInEx", "plugins")
    # Every assembly of the mod the build holds (the UI one too), not only the main one.
    release = os.path.dirname(os.path.relpath(mod, os.path.join(REPO, "CastleStoryPlus")) + os.sep)
    for project in os.listdir(REPO):
        name = project + ".dll"
        built = os.path.join(REPO, project, release, name)
        if project.startswith("CastleStoryPlus") and os.path.isfile(built) and os.path.isfile(os.path.join(plugins, "CastleStoryPlus", name)):
            shutil.copy2(built, os.path.join(plugins, "CastleStoryPlus", name))
    for folder in ("Lua", "Assets"):
        target = os.path.join(plugins, "CastleStoryPlus", folder)
        if os.path.isdir(os.path.join(mod, folder)):
            shutil.rmtree(target, ignore_errors=True)
            shutil.copytree(os.path.join(mod, folder), target)
    os.makedirs(os.path.join(plugins, "CastleStoryPlus.DevTools"), exist_ok=True)
    shutil.copy2(os.path.join(devtools, "CastleStoryPlus.DevTools.dll"), os.path.join(plugins, "CastleStoryPlus.DevTools", "CastleStoryPlus.DevTools.dll"))
    log("build copied into", plugins)


def guard_install(path):
    """The test install is never the player's own: not a Steam library's game folder."""
    full = os.path.realpath(path).lower().replace("\\", "/")
    if "/steamapps/" in full:
        sys.exit("%s is inside a Steam library: the test install must be a copy of its own (--game-dir)" % path)


def make_test_install(args):
    guard_install(args.game_dir)
    if os.path.exists(args.game_dir) and os.listdir(args.game_dir):
        sys.exit("%s exists and is not empty: remove it first, or --update-build to only change the mod" % args.game_dir)
    player = source_player(args)
    info = source_info(args, player)
    if not os.path.isdir(os.path.join(info, "Maps")):
        sys.exit("no Info/Maps in %s: give --from-info" % info)
    log("copying the player %s (about 2 GB) ..." % player)
    skip_logs = shutil.ignore_patterns("*.log", "loadwatch.txt", "restarted.pid", "output_log.txt")
    shutil.copytree(player, os.path.join(args.game_dir, "player"), ignore=skip_logs)
    log("copying the game's Info %s without saves ..." % info)
    shutil.copytree(info, os.path.join(args.game_dir, "Info"), ignore=shutil.ignore_patterns("Saves"))
    overlay_build(os.path.join(args.game_dir, "player"))
    log("test install ready:", args.game_dir)


# ---------------------------------------------------------------------------------------------------------------------

def free_game_port(port):
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        try:
            s.bind(("127.0.0.1", port))
            return True
        except OSError:
            return False


def parse_args(argv=None):
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--gamemode", default="invasion", help="invasion, conquest or sandbox (default invasion)")
    p.add_argument("--preset", default=None, help="the preset's codename (default: invasion_coopnormal, conquest COOPNormal, sandbox its default)")
    p.add_argument("--map", default=None, help="map codename or name (default: the first official map with the mode)")
    p.add_argument("--setting", action="append", default=[], metavar="NAME=VALUE", help="a mod setting for the host (repeatable), e.g. SeparateColours=false")
    p.add_argument("--players", type=int, choices=(2, 3), default=2)
    p.add_argument("--matrix", action="store_true", help="every cell of invasion coop, conquest COOP, sandbox x SeparateColours x SharedStorage (each starts its own players)")
    p.add_argument("--dry-run", action="store_true", help="print the plan and exit; nothing is started or changed")
    p.add_argument("--raw", action="store_true", help="count every failed check as a failure (ignore the known failures)")
    p.add_argument("--game-dir", default=None, help="the test install (player/ and Info/), never the one a person plays (default <work>/install)")
    p.add_argument("--work", default=default_work(), help="folder for the test install and the players' copies of it")
    p.add_argument("--report-dir", default=None, help="default reports/coop-smoke-<date> in the repository")
    p.add_argument("--port", type=int, default=API_PORT, help="API port of the first player; the others count up (never 27860)")
    p.add_argument("--game-port", type=int, default=GAME_PORT, help="the hosted game's port on 127.0.0.1")
    p.add_argument("--soak", type=int, default=60, help="seconds the game runs (at normal speed: multiplayer allows no more) before the desync check")
    p.add_argument("--settle", type=int, default=5, help="seconds to let the colour choices reach the host")
    p.add_argument("--allow", action="append", default=[], metavar="REGEX", help="a log line matching this is not an error (repeatable)")
    p.add_argument("--keep", action="store_true", help="keep the players' copies afterwards")
    p.add_argument("--windowed", action="store_true", help="draw the players in windows (not -batchmode) and save a screenshot of each after the soak; start the script from a desktop session")
    p.add_argument("--attach", action="store_true", help="use players already answering on --port, --port+1, ...; start and stop nothing")
    p.add_argument("--make-test-install", action="store_true", help="make the test install in --game-dir from a copy of the player folder and this worktree's build, then exit")
    p.add_argument("--update-build", action="store_true", help="copy this worktree's build into the test install, then exit")
    p.add_argument("--from-player", default=None, help="the player folder to copy (default: the Steam library's CastleStoryPlus-Unity6)")
    p.add_argument("--from-info", default=None, help="the game's Info folder to copy (default: the game folder named in the player's game-folder.txt)")
    args = p.parse_args(argv)
    stamp = time.strftime("%Y-%m-%d-%H%M%S")
    args.stamp = stamp
    args.game_dir = args.game_dir or os.path.join(args.work, "install")
    args.report_dir = args.report_dir or os.path.join(REPO, "reports", "coop-smoke-" + stamp)
    return args


def cells_of(args):
    wanted = {}
    for text in args.setting:
        try:
            name, value = parse_setting(text)
        except ValueError as e:
            sys.exit("--setting: %s" % e)
        wanted[name] = value
    if args.matrix:
        return matrix_cells(wanted)
    preset = args.preset if args.preset is not None else DEFAULT_PRESETS.get(args.gamemode)
    return [{"gamemode": args.gamemode, "preset": preset, "settings": wanted}]


def main(argv=None):
    args = parse_args(argv)
    if args.port <= USER_PORT < args.port + args.players:
        sys.exit("port %d is the player's own game: choose --port away from it" % USER_PORT)
    if args.make_test_install:
        make_test_install(args)
        return 0
    if args.update_build:
        guard_install(args.game_dir)
        overlay_build(os.path.join(args.game_dir, "player"))
        return 0
    cells = cells_of(args)
    if args.dry_run:
        print("\n".join(plan_lines(args, cells)))
        for label, path in (("player", os.path.join(args.game_dir, "player")), ("Info", os.path.join(args.game_dir, "Info"))):
            print("  %-15s: %s %s" % (label + " folder", path, "(found)" if os.path.isdir(path) else "(missing: --make-test-install)"))
        return 0
    guard_install(args.game_dir)
    if not args.attach:
        for sub in ("player", "Info"):
            if not os.path.isdir(os.path.join(args.game_dir, sub)):
                sys.exit("no test install at %s: run --make-test-install first" % args.game_dir)
        if not free_game_port(args.game_port):
            sys.exit("game port %d is in use" % args.game_port)
    started = time.time()
    run_dir = os.path.join(args.work, "runs", args.stamp)
    os.makedirs(run_dir, exist_ok=True)
    outcomes = []
    for i, cell in enumerate(cells):
        log("cell %d of %d: %s" % (i + 1, len(cells), cell_label(cell)))
        cell_dir = os.path.join(args.report_dir, cell_dir_name(i, cell) if len(cells) > 1 else "logs")
        outcome, rows, error, code = None, [], None, 2
        try:
            outcome = run_cell(args, cell, cell_dir, os.path.join(run_dir, "c%d" % i))
            expected = expected_results(cell["gamemode"], cell["preset"], outcome["settings"])
            rows, good = judge(outcome["results"], expected, args.raw)
            code = 0 if good else 1
        except Exception as e:
            error = "%s: %s" % (type(e).__name__, e)
            log("the run broke:", error)
        outcomes.append({"outcome": outcome, "rows": rows, "error": error, "code": code})
        for r in rows:
            log("%-10s %-5s %-18s %s" % (r["check"], r["status"].upper(), r["verdict"], r["detail"]))
    write_report(args, cells, outcomes, started)
    code = exit_code(outcomes)
    log("report", os.path.join(args.report_dir, "report.md"), "exit", code)
    return code


if __name__ == "__main__":
    sys.exit(main())
