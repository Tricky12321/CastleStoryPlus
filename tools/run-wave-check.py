#!/usr/bin/env python3
"""Checks that Invasion waves are made (#283): in a test player of its own (a copy of a game root, never the real saves,
as tools/run-game-tests.py), a new Invasion world on a map for each horde strength, the intro closed, then the first
wave made at once through the DevTools API (POST /api/wave/next: the invasion script's own NextWave, including the
second front of a strength above 1). A strength passes when the wave raised no error, its raid has enemies, the wave
number moved on, the next wave's timer runs, and WaveGuard and LuaUpdateGuard logged no failure.

    tools/run-wave-check.py [--map Helix] [--strengths 1,1.5] [--preset NAME] [--player DIR] [--root-src DIR] [--keep]

The horde strength is set through POST /api/wave/strength (the player's [Horde] StrengthMultiplier) and set back to
what it was afterwards. The player saves and quits at the end of each world (save=true, as every test player). Exit
code 0 when every strength passed.
"""
import argparse
import importlib.util
import os
import sys
import time
import urllib.parse

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("run_game_tests", os.path.join(HERE, "run-game-tests.py"))
runner = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(runner)


class WavePlayer(runner.Player):
    def start_invasion(self, strength):
        args = self.args
        if self.answers():
            raise RuntimeError("another game answers on port %d" % self.port)
        runner.shutil.copytree(args.root_src, self.root, symlinks=True)
        runner.shutil.rmtree(os.path.join(self.root, "Info", "Saves"), ignore_errors=True)
        os.makedirs(os.path.join(self.root, "Info", "Saves"), exist_ok=True)
        env = dict(os.environ, CSP_GAME_ROOT=self.root, CSP_API_PORT=str(self.port))
        command = ["./run_bepinex.sh", "-force-glcore", "-logFile", self.log_file]
        if args.headless:
            command += ["-batchmode", "-nographics"]
        self.process = runner.subprocess.Popen(command, cwd=args.player, env=env, stdout=runner.subprocess.DEVNULL, stderr=runner.subprocess.DEVNULL, start_new_session=True)
        self.say("player", self.process.pid, "port", self.port, "root", self.root)
        self.wait_for("the DevTools API", self.answers, 300)
        self.before = self.call("POST", "/api/wave/strength?value=%s" % strength)["before"]
        query = {"map": args.map, "gamemode": "invasion", "waves": 10}
        if args.preset:
            query["preset"] = args.preset
        answer = self.call("POST", "/api/world/new?" + urllib.parse.urlencode(query))
        self.say("world:", answer.get("map"), answer.get("preset"))

        def loaded():
            status = self.call("GET", "/api/status", 5)
            return status.get("inGame") and not status.get("loading") and status.get("worldStart") is None

        self.wait_for("the world to load", loaded, 600)
        for _ in range(10):
            dialog = self.call("GET", "/api/dialog")
            if not dialog.get("open") or not dialog.get("buttons"):
                break
            self.call("POST", "/api/dialog/press?button=0")
            time.sleep(0.5)
        self.wait_for("the invasion script", lambda: self.call("GET", "/api/wave").get("invasion"), 60)

    def check_wave(self):
        problems = []
        before = self.call("GET", "/api/wave")
        answer = self.call("POST", "/api/wave/next", 60)
        if not answer.get("ok"):
            problems.append("NextWave threw: %s" % answer.get("error"))
        time.sleep(3)
        raids = self.call("GET", "/api/raids")
        wave = before.get("waveNumber", 1)
        enemies = sum(r.get("crew", 0) for r in raids.get("raids", []) if r.get("waveNumber") == wave and not r.get("guards"))
        if enemies <= 0:
            problems.append("no enemy in a raid of wave %s (raids: %s)" % (wave, raids.get("raids")))
        after = self.call("GET", "/api/wave")
        if after.get("waveNumber", -1) != wave + 1:
            problems.append("wave number %s -> %s" % (wave, after.get("waveNumber")))
        timer = after.get("timer") or {}
        if not timer.get("running") or timer.get("secondsLeft", 0) <= 0:
            problems.append("the next wave's timer does not run: %s" % timer)
        # A few slow updates: the wave check must run.
        time.sleep(4)
        after = self.call("GET", "/api/wave")
        if after.get("checks", 0) <= before.get("checks", 0):
            problems.append("the invasion's wave check did not run (checks %s -> %s)" % (before.get("checks"), after.get("checks")))
        if after.get("failures"):
            problems.append("WaveGuard: %s failures, last %s" % (after.get("failures"), after.get("lastFailure")))
        if after.get("updateHandlerErrors"):
            problems.append("%s Lua update handler errors (see the log)" % after.get("updateHandlerErrors"))
        self.say("wave %s: %d enemies%s" % (wave, enemies, "" if not problems else "; " + "; ".join(problems)))
        return problems

    def finish(self):
        try:
            if getattr(self, "before", None) is not None:
                self.call("POST", "/api/wave/strength?value=%s" % self.before)
        except Exception as e:
            self.say("could not set the strength back:", repr(e))
        self.quit()


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--map", default="Helix", help="Invasion map (default Helix; GET /api/worlds lists them)")
    parser.add_argument("--preset", default="", help="preset (default: the map's default, Normal)")
    parser.add_argument("--strengths", default="1,1.5", help="horde strengths to check, comma separated (above 1: the wave's second front)")
    parser.add_argument("--port", type=int, default=27895, help="API port of the test player (never 27860; default 27895, clear of run-multiplayer-tests.py)")
    parser.add_argument("--player", default=os.path.join(runner.REPO, "CastleStoryPlus.Player", "Build", "Linux"))
    parser.add_argument("--root-src", default=os.path.expanduser("~/.cache/csp-bench/root-src"))
    parser.add_argument("--work", default=os.path.expanduser("~/.cache/csp-tests"))
    parser.add_argument("--headless", action="store_true")
    parser.add_argument("--keep", action="store_true", help="keep the game root copy afterwards")
    args = parser.parse_args()
    if args.port == runner.USER_PORT:
        sys.exit("port %d is the player's own game" % runner.USER_PORT)
    os.makedirs(args.work, exist_ok=True)
    failed = 0
    stamp = time.strftime("%Y-%m-%d-%H%M%S")
    for index, strength in enumerate(s.strip() for s in args.strengths.split(",") if s.strip()):
        player = WavePlayer(args, index, stamp)
        player.name = "x%s" % strength
        try:
            player.start_invasion(strength)
            problems = player.check_wave()
        except Exception as e:
            problems = [repr(e)]
        finally:
            player.finish()
        runner.log("%-6s strength %s on %s: %s" % ("PASS" if not problems else "FAIL", strength, args.map, "ok" if not problems else "; ".join(problems)))
        failed += 1 if problems else 0
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
