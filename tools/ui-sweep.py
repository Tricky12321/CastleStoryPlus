#!/usr/bin/env python3
"""UI sweep ("click through everything"): presses every button of the in-game menu of a running test player and reports
what each press broke. See docs/DevTools.md ("UI sweep") and stage A3 of the roadmap.

    python tools/ui-sweep.py --dry-run                  # the buttons it would press, read from the player; nothing pressed
    python tools/ui-sweep.py --port 27870               # sweep a test player with a game going
    python tools/ui-sweep.py --screenshots              # also a screenshot after every press
    python tools/ui-sweep.py --skip build --skip army   # leave out buttons whose name or label holds these

What a run does: reads the menu's buttons (GET /api/menu: the Lua menu's handles or the C# menu's items), notes the
problems the game already has (GET /api/problems), then for every shown button: presses it (POST /api/menu/press), waits,
optionally takes a screenshot (POST /api/screenshot), reads the problems again and the dialog in front (GET /api/dialog),
and presses the button once more to close what it opened. Buttons that would leave, quit, save, load or end the game are
never pressed (SKIP_ALWAYS). A dialog a press opened is reported and left alone: closing it could do what it asks; the
buttons after it are then skipped, since a press under the dialog would land in it.

Exit code: 0 no press failed and no new error, 1 a press failed or an error or exception appeared, 2 the run itself broke
(nothing answers, no game going). The report is reports/ui-sweep-<date>/report.md and report.json.

It never starts or stops a player and refuses the player's own game port, 27860.
"""
import argparse
import datetime
import json
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# The player's own game answers on 27860: the sweep stays off it.
USER_PORT = 27860
API_PORT = 27870
# Seconds between a press and reading what it did.
SETTLE = 1.0
# Never pressed, whatever the arguments: they leave or end the game, or touch the saves.
SKIP_ALWAYS = [r"quit", r"exit", r"leave", r"main ?menu", r"surrender", r"restart", r"\bsave", r"\bload", r"delete", r"abandon", r"disconnect"]
# A new problem of these severities fails the sweep; warnings are reported only.
FAILING = ("Error", "Exception", "Assert")


class ApiError(Exception):
    def __init__(self, status, body):
        super().__init__("HTTP %s: %s" % (status, body))
        self.status = status
        self.body = body


def log(*parts):
    print(time.strftime("%H:%M:%S"), *parts, flush=True)


def menu_entries(answer):
    """The buttons of GET /api/menu, either menu: [{'id', 'label', 'visible'}]. The Lua menu answers 'handles' (name),
    the C# menu 'items' (id)."""
    entries = []
    for item in (answer or {}).get("handles") or []:
        entries.append({"id": item.get("name"), "label": item.get("label") or "", "visible": item.get("visible", True)})
    for item in (answer or {}).get("items") or []:
        entries.append({"id": item.get("id"), "label": item.get("label") or "", "visible": item.get("visible", True)})
    return [e for e in entries if e["id"]]


def skip_reason(entry, extra_patterns=()):
    """Why a button is not pressed, or None: hidden, never-press list, or one of --skip."""
    if entry.get("visible") is False:
        return "hidden"
    text = "%s %s" % (entry.get("id") or "", entry.get("label") or "")
    for pattern in SKIP_ALWAYS:
        if re.search(pattern, text, re.IGNORECASE):
            return "never pressed (%s)" % pattern
    for pattern in extra_patterns:
        if pattern.lower() in text.lower():
            return "--skip %s" % pattern
    return None


def problem_key(problem):
    return (problem.get("severity"), problem.get("source"), problem.get("message"))


def problem_counts(answer):
    """{(severity, source, message): count} of GET /api/problems."""
    counts = {}
    for problem in (answer or {}).get("problems") or []:
        key = problem_key(problem)
        counts[key] = counts.get(key, 0) + int(problem.get("count") or 1)
    return counts


def new_problems(before, after):
    """The problems that are new or happened more often since 'before': [{'severity', 'source', 'message', 'times'}]."""
    found = []
    for key, count in after.items():
        grown = count - before.get(key, 0)
        if grown > 0:
            found.append({"severity": key[0], "source": key[1], "message": key[2], "times": grown})
    found.sort(key=lambda p: (p["severity"] not in FAILING, p["source"] or "", p["message"] or ""))
    return found


def press_status(problems, error):
    """'fail' when the press itself failed or brought an error; 'warn' for new warnings only; else 'pass'."""
    if error or any(p["severity"] in FAILING for p in problems):
        return "fail"
    if problems:
        return "warn"
    return "pass"


class Player:
    def __init__(self, port, host="127.0.0.1"):
        self.api = "http://%s:%d" % (host, port)

    def call(self, method, path, timeout=30, **query):
        if query:
            path += ("&" if "?" in path else "?") + urllib.parse.urlencode({k: v for k, v in query.items() if v is not None})
        request = urllib.request.Request(self.api + path, method=method, data=b"" if method == "POST" else None)
        try:
            with urllib.request.urlopen(request, timeout=timeout) as response:
                return json.load(response)
        except urllib.error.HTTPError as e:
            with e:
                raise ApiError(e.code, e.read().decode(errors="replace")[:400])

    def get(self, path, **query):
        return self.call("GET", path, **query)

    def post(self, path, **query):
        return self.call("POST", path, **query)

    def try_get(self, path, **query):
        try:
            return self.get(path, **query)
        except (ApiError, urllib.error.URLError, OSError, ValueError):
            return None


def sweep(player, args):
    """Presses every button; answers {'rows': [...], 'skipped': [...], 'menu': ...}."""
    status = player.get("/api/status")
    if not status.get("inGame") or status.get("loading"):
        raise RuntimeError("no game is going on the player (GET /api/status: inGame %s, loading %s)" % (status.get("inGame"), status.get("loading")))
    entries = menu_entries(player.get("/api/menu"))
    if not entries:
        raise RuntimeError("GET /api/menu lists no buttons")
    rows = []
    skipped = []
    for entry in entries:
        reason = skip_reason(entry, args.skip)
        if reason:
            skipped.append(dict(entry, reason=reason))
            continue
        if args.dry_run:
            rows.append(dict(entry, status="planned", problems=[], dialog=None, screenshot=None, error=None))
            continue
        # A press under an open dialog would click into it or be swallowed by it: the rest are left out.
        waiting = player.try_get("/api/dialog") or {}
        if waiting.get("open"):
            skipped.append(dict(entry, reason="a dialog is open (%s)" % (waiting.get("title") or "untitled")))
            continue
        before = problem_counts(player.try_get("/api/problems", count=500))
        error = None
        try:
            player.post("/api/menu/press", handle=entry["id"])
        except (ApiError, urllib.error.URLError, OSError) as e:
            error = str(e)
        time.sleep(args.settle)
        shot = None
        if args.screenshots and not error:
            name = "ui-sweep_%02d_%s" % (len(rows), re.sub(r"[^A-Za-z0-9_-]", "_", entry["id"]))
            shot = _screenshot(player, name)
        dialog = player.try_get("/api/dialog") or {}
        problems = new_problems(before, problem_counts(player.try_get("/api/problems", count=500)))
        if not error and not dialog.get("open"):
            # Press again to close what it opened (a toggle); a dialog is left alone.
            try:
                player.post("/api/menu/press", handle=entry["id"])
                time.sleep(args.settle / 2)
            except (ApiError, urllib.error.URLError, OSError):
                pass
        row = dict(entry, status=press_status(problems, error), problems=problems, error=error, screenshot=shot,
                   dialog=(dialog.get("title") or "untitled") if dialog.get("open") else None)
        rows.append(row)
        log("%-5s %s (%s)%s" % (row["status"].upper(), entry["id"], entry["label"], (": " + error) if error else ""))
    return {"rows": rows, "skipped": skipped}


def _screenshot(player, name):
    try:
        return player.post("/api/screenshot", name=name).get("path")
    except (ApiError, urllib.error.URLError, OSError, ValueError):
        return None


def report_lines(outcome, started):
    rows = outcome["rows"]
    failed = [r for r in rows if r["status"] == "fail"]
    lines = ["# UI sweep %s" % started.strftime("%Y-%m-%d %H:%M"), "",
             "Pressed %d buttons: %d failed, %d with warnings; %d skipped." % (
                 len(rows), len(failed), len([r for r in rows if r["status"] == "warn"]), len(outcome["skipped"])), "",
             "| Button | Label | Result | New problems | Dialog | Screenshot |", "|---|---|---|---|---|---|"]
    for r in rows:
        problems = "; ".join("%s %s: %s (x%d)" % (p["severity"], p["source"], p["message"], p["times"]) for p in r["problems"])
        if r.get("error"):
            problems = ("press failed: %s; " % r["error"]) + problems
        lines.append("| `%s` | %s | %s | %s | %s | %s |" % (r["id"], r["label"], r["status"], problems.replace("|", "/"), r.get("dialog") or "", r.get("screenshot") or ""))
    if outcome["skipped"]:
        lines += ["", "Skipped: " + ", ".join("`%s` (%s)" % (s["id"], s["reason"]) for s in outcome["skipped"])]
    return lines


def exit_code(outcome):
    return 1 if any(r["status"] == "fail" for r in outcome["rows"]) else 0


def parse_args(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("--port", type=int, default=API_PORT, help="API port of the test player (never 27860)")
    p.add_argument("--host", default="127.0.0.1")
    p.add_argument("--skip", action="append", default=[], help="leave out buttons whose name or label holds this (repeatable)")
    p.add_argument("--screenshots", action="store_true", help="a screenshot after every press")
    p.add_argument("--settle", type=float, default=SETTLE, help="seconds between a press and reading what it did")
    p.add_argument("--report-dir", default=None, help="default: reports/ui-sweep-<date>")
    p.add_argument("--dry-run", action="store_true", help="list the buttons it would press, press nothing")
    return p.parse_args(argv)


def main(argv=None):
    args = parse_args(argv)
    if args.port == USER_PORT:
        sys.exit("port %d is the player's own game: the sweep runs on a test player only" % USER_PORT)
    started = datetime.datetime.now()
    player = Player(args.port, args.host)
    try:
        outcome = sweep(player, args)
    except (RuntimeError, ApiError, urllib.error.URLError, OSError) as e:
        log("the sweep could not run: %s" % e)
        return 2
    if args.dry_run:
        for r in outcome["rows"]:
            print("press  %s (%s)" % (r["id"], r["label"]))
        for s in outcome["skipped"]:
            print("skip   %s (%s): %s" % (s["id"], s["label"], s["reason"]))
        return 0
    folder = args.report_dir or os.path.join(REPO, "reports", "ui-sweep-" + started.strftime("%Y-%m-%d_%H-%M"))
    os.makedirs(folder, exist_ok=True)
    with open(os.path.join(folder, "report.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(report_lines(outcome, started)) + "\n")
    with open(os.path.join(folder, "report.json"), "w", encoding="utf-8") as f:
        json.dump(outcome, f, indent=1)
    code = exit_code(outcome)
    log("report", os.path.join(folder, "report.md"), "exit", code)
    return code


if __name__ == "__main__":
    sys.exit(main())
