"""Tests of tools/ui-sweep.py without a game:  python -m unittest tools/test_ui_sweep.py

The pure parts on made-up answers; the sweep against a small fake of the game's API (http.server) whose menu has a
button that logs an error, one that opens a dialog, one that warns, and one that quits."""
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
spec = importlib.util.spec_from_file_location("ui_sweep", os.path.join(HERE, "ui-sweep.py"))
us = importlib.util.module_from_spec(spec)
sys.modules["ui_sweep"] = us
spec.loader.exec_module(us)


class Pure(unittest.TestCase):
    def test_both_menus_are_read(self):
        lua = {"handles": [{"name": "buildStructures", "label": "Structures", "visible": True}, {"name": "x", "label": None}]}
        cs = {"items": [{"id": "settings", "label": "Settings", "visible": False}, {"label": "no id"}]}
        self.assertEqual([e["id"] for e in us.menu_entries(lua)], ["buildStructures", "x"])
        self.assertEqual(us.menu_entries(cs), [{"id": "settings", "label": "Settings", "visible": False}])
        self.assertEqual(us.menu_entries(None), [])

    def test_what_is_never_pressed(self):
        self.assertEqual(us.skip_reason({"id": "a", "label": "A", "visible": False}), "hidden")
        for label in ("Quit game", "Exit", "Main menu", "Save game", "Load", "Leave", "Surrender", "Restart"):
            self.assertTrue(us.skip_reason({"id": "h", "label": label}), label)
        self.assertIsNone(us.skip_reason({"id": "resourceList", "label": "Resources"}))
        self.assertEqual(us.skip_reason({"id": "army", "label": "Army"}, ["arm"]), "--skip arm")

    def test_new_problems_are_the_ones_that_grew(self):
        before = us.problem_counts({"problems": [{"severity": "Warning", "source": "A", "message": "m", "count": 2}]})
        after = us.problem_counts({"problems": [
            {"severity": "Warning", "source": "A", "message": "m", "count": 3},
            {"severity": "Error", "source": "B", "message": "boom", "count": 1}]})
        found = us.new_problems(before, after)
        self.assertEqual([(p["severity"], p["times"]) for p in found], [("Error", 1), ("Warning", 1)])
        self.assertEqual(us.new_problems(after, after), [])

    def test_press_status(self):
        self.assertEqual(us.press_status([], None), "pass")
        self.assertEqual(us.press_status([{"severity": "Warning"}], None), "warn")
        self.assertEqual(us.press_status([{"severity": "Exception"}], None), "fail")
        self.assertEqual(us.press_status([], "HTTP 409"), "fail")

    def test_the_players_own_port_is_refused(self):
        with self.assertRaises(SystemExit):
            us.main(["--port", "27860", "--dry-run"])


class FakeGame:
    def __init__(self):
        self.in_game = True
        self.problems = []
        self.dialog = None
        self.presses = []
        self.lock = threading.Lock()


def make_handler(game):
    menu = {"handles": [
        {"name": "resourceList", "label": "Resources", "visible": True},
        {"name": "brokenPanel", "label": "Broken", "visible": True},
        {"name": "askFirst", "label": "Ask", "visible": True},
        {"name": "noisy", "label": "Noisy", "visible": True},
        {"name": "missing", "label": "Gone", "visible": True},
        {"name": "quitGame", "label": "Quit", "visible": True},
        {"name": "hiddenOne", "label": "Hidden", "visible": False},
    ]}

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
            with game.lock:
                if url.path == "/api/status":
                    return self.reply(200, {"inGame": game.in_game, "loading": False})
                if url.path == "/api/menu":
                    return self.reply(200, menu)
                if url.path == "/api/problems":
                    return self.reply(200, {"count": len(game.problems), "problems": game.problems})
                if url.path == "/api/dialog":
                    return self.reply(200, {"open": True, "title": game.dialog, "buttons": [{}]} if game.dialog else {"open": False})
                if url.path == "/api/screenshot":
                    return self.reply(200, {"path": "/shots/%s.png" % q["name"]})
                if url.path == "/api/menu/press":
                    handle = q["handle"]
                    game.presses.append(handle)
                    if handle == "brokenPanel":
                        game.problems.append({"severity": "Exception", "source": "CsMenus", "message": "NullReferenceException", "count": 1})
                    if handle == "askFirst":
                        game.dialog = "Are you sure?"
                    if handle == "noisy":
                        game.problems.append({"severity": "Warning", "source": "UI", "message": "slow", "count": 1})
                    if handle == "missing":
                        return self.reply(409, {"error": "no such handle"})
                    if handle == "quitGame":
                        game.in_game = False
                    return self.reply(200, {"id": handle})
            self.reply(404, {"error": "No endpoint " + url.path})

        do_GET = handle_any
        do_POST = handle_any

    return Handler


class Sweep(unittest.TestCase):
    def run_sweep(self, *extra, game=None):
        game = game or FakeGame()
        server = ThreadingHTTPServer(("127.0.0.1", 28290), make_handler(game))
        threading.Thread(target=server.serve_forever, daemon=True).start()
        tmp = tempfile.mkdtemp()
        try:
            code = us.main(["--port", "28290", "--settle", "0", "--report-dir", tmp] + list(extra))
            outcome = None
            if os.path.exists(os.path.join(tmp, "report.json")):
                with open(os.path.join(tmp, "report.json"), encoding="utf-8") as f:
                    outcome = json.load(f)
                with open(os.path.join(tmp, "report.md"), encoding="utf-8") as f:
                    outcome["md"] = f.read()
            return code, outcome, game
        finally:
            server.shutdown()
            server.server_close()
            shutil.rmtree(tmp, ignore_errors=True)

    def test_each_button_gets_its_result(self):
        code, outcome, game = self.run_sweep("--screenshots")
        self.assertEqual(code, 1)
        status = {r["id"]: r["status"] for r in outcome["rows"]}
        self.assertEqual(status, {"resourceList": "pass", "brokenPanel": "fail", "askFirst": "pass"})
        self.assertEqual({s["id"]: s["reason"] for s in outcome["skipped"]}["noisy"], "a dialog is open (Are you sure?)")
        ask = next(r for r in outcome["rows"] if r["id"] == "askFirst")
        self.assertEqual(ask["dialog"], "Are you sure?")
        self.assertEqual(next(r for r in outcome["rows"] if r["id"] == "resourceList")["screenshot"], "/shots/ui-sweep_00_resourceList.png")
        self.assertIn("NullReferenceException", outcome["md"])

    def test_quit_and_hidden_are_never_pressed(self):
        _, outcome, game = self.run_sweep("--skip", "Ask")
        self.assertNotIn("quitGame", game.presses)
        self.assertNotIn("hiddenOne", game.presses)
        self.assertEqual({s["id"] for s in outcome["skipped"]}, {"askFirst", "quitGame", "hiddenOne"})

    def test_a_press_is_undone_by_a_second_unless_a_dialog_opened(self):
        _, _, game = self.run_sweep("--skip", "Broken", "--skip", "Noisy", "--skip", "Gone")
        self.assertEqual(game.presses.count("resourceList"), 2)
        self.assertEqual(game.presses.count("askFirst"), 1)

    def test_a_clean_menu_exits_0(self):
        code, _, _ = self.run_sweep("--skip", "Broken", "--skip", "Gone", "--skip", "Ask")
        self.assertEqual(code, 0)

    def test_a_warning_and_a_refused_press(self):
        code, outcome, _ = self.run_sweep("--skip", "Broken", "--skip", "Ask")
        status = {r["id"]: r["status"] for r in outcome["rows"]}
        self.assertEqual(status, {"resourceList": "pass", "noisy": "warn", "missing": "fail"})
        self.assertEqual(code, 1)

    def test_dry_run_presses_nothing(self):
        code, outcome, game = self.run_sweep("--dry-run")
        self.assertEqual(code, 0)
        self.assertEqual(game.presses, [])
        self.assertIsNone(outcome)

    def test_no_game_going_is_a_broken_run(self):
        game = FakeGame()
        game.in_game = False
        code, _, _ = self.run_sweep(game=game)
        self.assertEqual(code, 2)


if __name__ == "__main__":
    unittest.main()
