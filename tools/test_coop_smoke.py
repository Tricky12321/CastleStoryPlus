"""Tests of tools/coop-smoke.py without a game:  python -m unittest tools/test_coop_smoke.py

The pure checks are tested on made-up answers; run_cell is tested against a small fake of the game's API (http.server) that
behaves as the lobby does: a preset with one colour refuses the second player's colour, with SeparateColours on it does not.
"""
import importlib.util
import json
import os
import shutil
import sys
import tempfile
import threading
import unittest
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("coop_smoke", os.path.join(HERE, "coop-smoke.py"))
cs = importlib.util.module_from_spec(spec)
sys.modules["coop_smoke"] = cs
spec.loader.exec_module(cs)


class Settings(unittest.TestCase):
    def test_parse(self):
        self.assertEqual(cs.parse_setting(" SeparateColours = false "), ("SeparateColours", "false"))
        with self.assertRaises(ValueError):
            cs.parse_setting("SeparateColours")
        with self.assertRaises(ValueError):
            cs.parse_setting("=3")

    def test_values_compare_however_written(self):
        self.assertTrue(cs.same_value(True, "true"))
        self.assertTrue(cs.same_value("20", 20))
        self.assertTrue(cs.same_value(1.0, "1.0004"))
        self.assertFalse(cs.same_value(False, "true"))
        self.assertFalse(cs.same_value(20, 25))

    def test_effective_settings_ask_over_host(self):
        host = {"A": {"value": 1}, "B": {"value": True}}
        self.assertEqual(cs.effective_settings(host, {"A": "5", "C": "x"}), {"A": "5", "B": True, "C": "x"})

    def test_matrix_has_no_pointless_cells(self):
        cells = cs.matrix_cells({})
        self.assertEqual(len(cells), 8)
        self.assertEqual(sum(1 for c in cells if c["gamemode"] == "invasion"), 4)
        self.assertTrue(all("SeparateColours" not in c["settings"] for c in cells if c["gamemode"] != "invasion"))
        self.assertEqual(len(set(cs.cell_label(c) for c in cells)), 8)


class Expectations(unittest.TestCase):
    def test_invasion_coop_without_separate_colours_must_fail_colours(self):
        exp = cs.expected_results("invasion", "invasion_coopnormal", {"SeparateColours": "false"})
        self.assertEqual(exp["colours"], "fail")
        # Separate colours are off by default.
        self.assertEqual(cs.expected_results("invasion", "invasion_coopnormal", {})["colours"], "fail")

    def test_separate_colours_on_and_conquest_expect_everything_to_pass(self):
        self.assertEqual(cs.expected_results("invasion", "invasion_coopnormal", {"SeparateColours": True}), {})
        self.assertEqual(cs.expected_results("conquest", "COOPNormal", {"SeparateColours": "false"}), {})

    def test_judge(self):
        results = [cs.result("colours", "fail", "x"), cs.result("log", "pass", "y"), cs.result("wave", "skip", "z")]
        rows, good = cs.judge(results, {"colours": "fail"})
        self.assertTrue(good)
        self.assertEqual(rows[0]["verdict"], "ok (expected fail)")
        rows, good = cs.judge(results, {})
        self.assertFalse(good)
        self.assertEqual(rows[0]["verdict"], "UNEXPECTED FAIL")
        rows, good = cs.judge([cs.result("colours", "pass", "")], {"colours": "fail"})
        self.assertFalse(good)
        self.assertEqual(rows[0]["verdict"], "UNEXPECTED PASS")
        rows, good = cs.judge(results, {"colours": "fail"}, raw=True)
        self.assertFalse(good)


class Checks(unittest.TestCase):
    def test_colours(self):
        ok = [{"player": 0, "colour": 0, "ok": True, "message": ""}, {"player": 1, "colour": 1, "ok": True, "message": ""}]
        self.assertEqual(cs.check_colours(2, ok, [0, 1], ["A", "B"])["status"], "pass")
        refused = [ok[0], {"player": 1, "colour": 1, "ok": False, "message": "preset allows 1"}]
        r = cs.check_colours(2, refused, [0, 0], ["A", "A"])
        self.assertEqual(r["status"], "fail")
        self.assertIn("preset allows 1", r["detail"])
        self.assertEqual(cs.check_colours(2, ok, [0, 1], ["A", None])["status"], "fail")

    def test_alliance(self):
        view = lambda *rels: {"factions": [{"faction": "A", "relations": [{"faction": "B", "allied": a, "enemy": e}]} for a, e in rels] + ([{"faction": "B", "relations": [{"faction": "A", "allied": True, "enemy": False}]}] if rels else [])}
        good = view((True, False))
        self.assertEqual(cs.check_alliance(2, [good, good], ["A", "B"])["status"], "pass")
        bad = view((False, True))
        self.assertEqual(cs.check_alliance(2, [good, bad], ["A", "B"])["status"], "fail")
        self.assertEqual(cs.check_alliance(2, [good, None], ["A", "B"])["status"], "fail")
        one = {"factions": [{"faction": "A", "relations": []}]}
        self.assertEqual(cs.check_alliance(2, [one, one], ["A", "A"])["status"], "pass")

    def test_crystals(self):
        self.assertEqual(cs.check_crystals(2, [[0, 0, 0], [4, 0, 0]], True)["status"], "pass")
        self.assertEqual(cs.check_crystals(2, [[0, 0, 0], [0.2, 0, 0]], True)["status"], "fail")
        self.assertEqual(cs.check_crystals(2, [[0, 0, 0], [100, 0, 0]], True)["status"], "fail")
        self.assertEqual(cs.check_crystals(2, [[0, 0, 0], [100, 0, 0]], False)["status"], "pass")
        self.assertEqual(cs.check_crystals(2, [[0, 0, 0], None], False)["status"], "fail")

    def test_settings(self):
        host = {"StrengthMultiplier": {"value": 2, "current": 2}, "SharedStorage": {"value": False, "current": False}}
        same = {"StrengthMultiplier": {"current": 2}, "SharedStorage": {"current": False}}
        self.assertEqual(cs.check_settings(host, [same], {"StrengthMultiplier": "2"})["status"], "pass")
        other = {"StrengthMultiplier": {"current": 1}, "SharedStorage": {"current": False}}
        self.assertEqual(cs.check_settings(host, [other], {})["status"], "fail")
        self.assertEqual(cs.check_settings(host, [same], {"StrengthMultiplier": "3"})["status"], "fail")
        self.assertEqual(cs.check_settings(host, [None], {})["status"], "fail")
        no_current = {"X": {"value": 5, "current": None}}
        self.assertEqual(cs.check_settings(no_current, [{"X": {"current": None}}], {"X": "5"})["status"], "pass")

    def test_population(self):
        self.assertEqual(cs.check_population([20, 20])["status"], "pass")
        self.assertEqual(cs.check_population([20, 15])["status"], "fail")
        self.assertEqual(cs.check_population([15, None])["status"], "fail")

    def test_log(self):
        self.assertEqual(cs.check_log({"A": ["[Info] fine"], "B": []})["status"], "pass")
        r = cs.check_log({"A": ["[Error] NullReferenceException at X"], "B": ["Lua patch 'Foo' not applied"]})
        self.assertEqual(r["status"], "fail")
        self.assertIn("2 bad", r["detail"])
        self.assertEqual(cs.check_log({"A": ["Exception: known"]}, allow=["known"])["status"], "pass")
        self.assertEqual(cs.check_log({"A": None})["status"], "skip")

    def test_desync(self):
        self.assertEqual(cs.check_desync([{"outOfSync": 0}, {"outOfSync": 0}], [12, 12])["status"], "pass")
        self.assertEqual(cs.check_desync([{"outOfSync": 0}, {"outOfSync": 3}], [12, 12])["status"], "fail")
        self.assertEqual(cs.check_desync([{"outOfSync": 0}, {"outOfSync": 0}], [12, 13])["status"], "fail")
        self.assertEqual(cs.check_desync([None, None], [1, 1])["status"], "skip")


class Clone(unittest.TestCase):
    def test_clone_links_and_copies(self):
        tmp = tempfile.mkdtemp()
        try:
            src = os.path.join(tmp, "src")
            for rel, text in [("Engine.dll", "e"), ("BepInEx/config/a.cfg", "c"), ("BepInEx/plugins/m.dll", "m"), ("BepInEx/LogOutput.log", "l")]:
                path = os.path.join(src, *rel.split("/"))
                os.makedirs(os.path.dirname(path), exist_ok=True)
                with open(path, "w") as f:
                    f.write(text)
            dst = os.path.join(tmp, "dst")
            cs.clone_tree(src, dst, copy_if=cs.copy_in_player)
            self.assertTrue(os.path.samefile(os.path.join(src, "Engine.dll"), os.path.join(dst, "Engine.dll")))
            self.assertTrue(os.path.samefile(os.path.join(src, "BepInEx", "plugins", "m.dll"), os.path.join(dst, "BepInEx", "plugins", "m.dll")))
            self.assertFalse(os.path.samefile(os.path.join(src, "BepInEx", "config", "a.cfg"), os.path.join(dst, "BepInEx", "config", "a.cfg")))
            self.assertFalse(os.path.samefile(os.path.join(src, "BepInEx", "LogOutput.log"), os.path.join(dst, "BepInEx", "LogOutput.log")))
            with self.assertRaises(RuntimeError):
                cs.clone_tree(src, dst)
            with self.assertRaises(RuntimeError):
                cs.remove_tree(src, dst)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_info_clone_leaves_saves_out(self):
        tmp = tempfile.mkdtemp()
        try:
            for rel in ("Maps/m.map", "Saves/s.sav", "UserSettings/u.json"):
                path = os.path.join(tmp, "Info", *rel.split("/"))
                os.makedirs(os.path.dirname(path), exist_ok=True)
                open(path, "w").write("x")
            dst = os.path.join(tmp, "out")
            cs.clone_tree(os.path.join(tmp, "Info"), dst, copy_if=cs.copy_in_info, skip_if=lambda rel: rel == "Saves" or rel.startswith("Saves" + os.sep))
            self.assertTrue(os.path.exists(os.path.join(dst, "Maps", "m.map")))
            self.assertFalse(os.path.exists(os.path.join(dst, "Saves", "s.sav")))
            self.assertFalse(os.path.samefile(os.path.join(tmp, "Info", "UserSettings", "u.json"), os.path.join(dst, "UserSettings", "u.json")))
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


class FakeGame:
    """Two players' API answers, sharing one lobby. max_factions: what the preset (and SeparateColours) allow."""

    def __init__(self, separate):
        self.separate = separate
        self.settings = {"SharedStorage": False, "SeparateColours": False, "CrystalsTogether": False}
        self.players = []  # [{name, host, colour, ready}]
        self.phase = None
        self.started = False
        self.lock = threading.Lock()
        # The intro of a multiplayer game: shows after intro_after reads of /api/dialog per player, and closes for
        # everyone once every player has pressed (never, with intro_sticks).
        self.intro_after = None
        self.intro_sticks = False
        self.intro_reads = {}
        self.intro_pressed = set()

    def max_factions(self):
        return -1 if self.settings["SeparateColours"] else 1


def make_handler(game, who):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def reply(self, code, body):
            data = json.dumps(body).encode()
            self.send_response(code)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def handle_any(self):
            url = urllib.parse.urlparse(self.path)
            q = {k: v[0] for k, v in urllib.parse.parse_qs(url.query).items()}
            path = url.path
            with game.lock:
                me = next((p for p in game.players if p["who"] == who), None)
                if path == "/api/status":
                    return self.reply(200, {"scene": "SceneMenu" if not game.started else "ScenePrincipale", "inGame": game.started, "loading": False, "modVersion": "fake", "faction": ("F%d" % (me["colour"] if game.settings["SeparateColours"] else 0)) if (me and game.started) else None})
                if path == "/api/lobby/host":
                    game.players.append({"who": who, "name": q["name"], "host": True, "colour": 0, "ready": False})
                    game.phase = "ready"
                    return self.reply(200, {"hosting": True})
                if path == "/api/lobby/join":
                    game.players.append({"who": who, "name": q["name"], "host": False, "colour": 0, "ready": False})
                    return self.reply(200, {"joining": True})
                if path == "/api/lobby/settings":
                    for pair in q["settings"].split(","):
                        k, v = pair.split("=")
                        game.settings[k] = {"true": True, "false": False}.get(v, int(v) if v.isdigit() else v)
                    return self.reply(200, {})
                if path == "/api/lobby/colour":
                    colour = int(q["value"])
                    taken = set(p["colour"] for p in game.players)
                    limit = 4 if game.max_factions() == -1 else 1
                    if colour not in taken and len(taken) >= limit:
                        return self.reply(409, {"error": "The lobby does not let this player take colour %d" % colour})
                    me["colour"] = colour
                    return self.reply(200, {"requested": colour})
                if path == "/api/net/ready":
                    me["ready"] = True
                    return self.reply(200, {})
                if path == "/api/lobby/start":
                    game.started = True
                    return self.reply(200, {"starting": True})
                if path == "/api/lobby":
                    settings = [{"name": k, "type": "x", "value": v, "current": v} for k, v in game.settings.items()]
                    players = [{"name": p["name"], "host": p["host"], "local": p["who"] == who, "ready": p["ready"], "colour": p["colour"], "team": 0, "ping": 0} for p in game.players]
                    limits = {"MaxFactions": game.max_factions(), "MaxTeams": 1}
                    return self.reply(200, {"inLobby": me is not None, "host": who == 0, "hostPhase": game.phase, "map": "m", "gamemode": "invasion", "preset": "p", "players": players, "limits": limits, "settings": settings})
                if path == "/api/dialog/press":
                    game.intro_pressed.add(who)
                    return self.reply(200, {"pressed": "I'M READY!"})
                if path == "/api/dialog":
                    if game.intro_after is None or not game.started:
                        return self.reply(200, {"open": False})
                    game.intro_reads[who] = game.intro_reads.get(who, 0) + 1
                    shown = game.intro_reads[who] > game.intro_after
                    closed = not game.intro_sticks and len(game.intro_pressed) >= len(game.players)
                    if shown and not closed:
                        return self.reply(200, {"open": True, "title": "Invasion", "buttons": [{"index": 0, "title": "I'M READY!", "default": True}]})
                    return self.reply(200, {"open": False})
                if path == "/api/base":
                    colour = me["colour"] if game.settings["SeparateColours"] else 0
                    return self.reply(200, {"homeCrystal": {"position": [10 + colour * 3, 5, 10]}})
                if path == "/api/net/alliances":
                    n = len(set(p["colour"] for p in game.players)) if game.settings["SeparateColours"] else 1
                    names = ["F%d" % i for i in range(n)]
                    return self.reply(200, {"factions": [{"faction": a, "owners": [], "relations": [{"faction": b, "allied": True, "enemy": False} for b in names if b != a]} for a in names]})
                if path == "/api/net/rules":
                    return self.reply(200, {"bricktronCap": 15})
                if path == "/api/desync/check":
                    return self.reply(200, {"checking": True})
                if path == "/api/desync":
                    return self.reply(200, {"outOfSync": 0})
                if path == "/api/bricktrons":
                    return self.reply(200, {"bricktrons": [{}] * 10})
                if path == "/api/quit":
                    return self.reply(200, {"quitting": True})
            self.reply(404, {"error": "No endpoint " + path})

        do_GET = handle_any
        do_POST = handle_any

    return Handler


class RunCell(unittest.TestCase):
    def play(self, settings, players=2, intro_after=None, intro_sticks=False):
        game = FakeGame(True)
        game.intro_after = intro_after
        game.intro_sticks = intro_sticks
        servers = []
        port = 28170
        for i in range(players):
            server = ThreadingHTTPServer(("127.0.0.1", port + i), make_handler(game, i))
            threading.Thread(target=server.serve_forever, daemon=True).start()
            servers.append(server)
        tmp = tempfile.mkdtemp()
        old = (cs.TITLE_WAIT, cs.INTRO_GRACE, cs.INTRO_TIMEOUT, cs.REPRESS)
        cs.TITLE_WAIT, cs.INTRO_GRACE, cs.INTRO_TIMEOUT, cs.REPRESS = 0, 2, 4, 0.2
        try:
            args = cs.parse_args(["--attach", "--port", str(port), "--soak", "0", "--settle", "0", "--players", str(players), "--work", tmp, "--report-dir", os.path.join(tmp, "report")])
            cell = {"gamemode": "invasion", "preset": "invasion_coopnormal", "settings": settings}
            outcome = cs.run_cell(args, cell, os.path.join(tmp, "logs"), os.path.join(tmp, "run"))
            expected = cs.expected_results(cell["gamemode"], cell["preset"], outcome["settings"])
            return outcome, cs.judge(outcome["results"], expected), cs.judge(outcome["results"], expected, raw=True)
        finally:
            cs.TITLE_WAIT, cs.INTRO_GRACE, cs.INTRO_TIMEOUT, cs.REPRESS = old
            for server in servers:
                server.shutdown()
                server.server_close()
            shutil.rmtree(tmp, ignore_errors=True)

    def statuses(self, outcome):
        return {r["check"]: r["status"] for r in outcome["results"]}

    def test_separate_colours_on_passes_every_check(self):
        outcome, (rows, good), _ = self.play({"SeparateColours": "true", "SharedStorage": "true"})
        status = self.statuses(outcome)
        self.assertEqual(status["colours"], "pass", outcome["results"])
        self.assertEqual(status["alliance"], "pass")
        self.assertEqual(status["crystals"], "pass")
        self.assertEqual(status["settings"], "pass")
        self.assertEqual(status["population"], "pass")
        self.assertEqual(status["desync"], "pass")
        self.assertEqual(status["log"], "skip")
        self.assertTrue(good, rows)

    def test_separate_colours_off_fails_colours_as_expected(self):
        outcome, (rows, good), (_, raw_good) = self.play({"SeparateColours": "false"})
        self.assertEqual(self.statuses(outcome)["colours"], "fail")
        self.assertTrue(good, rows)
        self.assertFalse(raw_good)

    def test_three_players(self):
        outcome, (rows, good), _ = self.play({"SeparateColours": "true"}, players=3)
        self.assertEqual(self.statuses(outcome)["colours"], "pass", outcome["results"])
        self.assertTrue(good, rows)


    def test_a_late_intro_is_closed_on_every_player(self):
        outcome, (rows, good), _ = self.play({"SeparateColours": "true"}, players=3, intro_after=2)
        self.assertEqual(self.statuses(outcome)["intro"], "pass", outcome["results"])
        self.assertIn("intro closed on every player", "\n".join(outcome["timeline"]))
        self.assertTrue(good, rows)

    def test_an_intro_that_stays_open_fails(self):
        outcome, (rows, good), _ = self.play({"SeparateColours": "true"}, intro_after=0, intro_sticks=True)
        self.assertEqual(self.statuses(outcome)["intro"], "fail")
        self.assertFalse(good)


class Intro(unittest.TestCase):
    OPEN = {"open": True, "title": "Invasion", "buttons": [{"index": 0}]}

    def test_an_open_dialog_is_pressed(self):
        self.assertEqual(cs.intro_action(self.OPEN, False, 0, 20), "press")
        self.assertEqual(cs.intro_action(self.OPEN, True, 50, 20), "press")

    def test_no_dialog_yet_is_waited_for_until_the_grace_ends(self):
        self.assertEqual(cs.intro_action({"open": False}, False, 5, 20), "wait")
        self.assertEqual(cs.intro_action(None, False, 5, 20), "wait")
        self.assertEqual(cs.intro_action({"open": False}, False, 20, 20), "done")

    def test_a_dialog_closed_after_a_press_is_done(self):
        self.assertEqual(cs.intro_action({"open": False}, True, 1, 20), "done")

    def test_a_dialog_without_buttons_is_not_pressed(self):
        self.assertEqual(cs.intro_action({"open": True, "buttons": []}, False, 1, 20), "wait")

    def test_check_intro(self):
        self.assertEqual(cs.check_intro(["Host", "Guest1"], [{"open": False}, {"open": False}])["status"], "pass")
        failed = cs.check_intro(["Host", "Guest1"], [{"open": False}, {"open": True, "title": "Invasion"}])
        self.assertEqual(failed["status"], "fail")
        self.assertIn("Guest1: Invasion", failed["detail"])
        self.assertEqual(cs.check_intro(["Host"], [None])["status"], "skip")
        self.assertEqual(cs.check_intro(["Host", "Guest1"], [None, {"open": False}])["status"], "pass")


class Plan(unittest.TestCase):
    def test_dry_run_prints_a_plan_and_starts_nothing(self):
        args = cs.parse_args(["--dry-run", "--matrix", "--setting", "SharedStorage=true", "--game-dir", "X:/nowhere"])
        text = "\n".join(cs.plan_lines(args, cs.cells_of(args)))
        self.assertIn("27870, 27871", text)
        self.assertIn("expected: colours fail", text)
        self.assertNotIn("27860", text)

    def test_the_players_own_port_is_refused(self):
        with self.assertRaises(SystemExit):
            cs.main(["--dry-run", "--port", "27859"])

    def test_the_players_own_install_is_refused(self):
        with self.assertRaises(SystemExit):
            cs.guard_install("D:/SteamLibrary/steamapps/common/Castle Story/CastleStoryPlus-Unity6")


if __name__ == "__main__":
    unittest.main()
