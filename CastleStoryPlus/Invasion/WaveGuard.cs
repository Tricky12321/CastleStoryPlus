using System.Collections.Generic;
using Brix.Engine;
using Brix.Lua;
using Brix.Network;
using CastleStoryPlus.Core;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Invasion;

// Invasion (#283): a wave that cannot be made no longer stops every wave after it. The invasion script's NextWave makes
// the wave first and only then starts the next wave's timer; when making the wave threw, the expired timer stayed, so
// NextWave ran (and threw) again on every slow update: the countdown stood at 0:00 in red, no enemy came and no wave was
// ever counted. Now the host calls NextWave through pcall. When it fails (or stops with an error pcall cannot catch,
// noticed on the next slow update) before the next wave's timer was made and before any of it was made (no raid of its
// number), the same wave is tried again after the preset's wave time (Scouting's extra time included): its number, size
// and enemy level stay, so a failed wave neither counts as survived nor moves the game towards its victory wave. When
// part of it was made, that part is the wave (it is not made a second time) and the next one is timed as NextWave does. The players get the new time in any case. Every failed
// wave is a warning in the log; the first of each reason in a game is an error in the log and a line in the host's chat.
// A wave that is made as usual is not touched.
// Watchdog (host): the wave timer ran out more than WatchdogSeconds ago and the invasion's wave check has not run since
// (an earlier update handler threw, or the invasion's set-up failed before it connected its update): that is logged
// once a game with what to look for, as no wave can come then whatever this guard does.
[Feature]
internal static class WaveGuard
{
	private const string File = "Gamemodes/invasion/invasion.lua";

	// The game's waves come every 10 minutes when the preset's own time cannot be read.
	internal const int FallbackSeconds = 600;

	internal const float WatchdogSeconds = 5f;

	private const int MaxReasons = 10;

	private static readonly HashSet<string> Reported = new HashSet<string>();

	// The host's invasion script (it says so as it loads), for the watchdog and the developer tools.
	internal static Script InvasionScript { get; private set; }

	// When the invasion's wave check last ran (game time, as the slow updates and the wave timer count), and how often in
	// this game.
	internal static float LastCheck { get; private set; } = -1f;

	internal static int Checks { get; private set; }

	internal static int Failures { get; private set; }

	internal static string LastFailure { get; private set; }

	private static bool _watchdogReported;

	private static void Enable()
	{
		Plugin.Root.AddComponent<WaveGuardDriver>();
		GameSession.OnLevelReady(NewGame);
		GameSession.OnLeave(() =>
		{
			InvasionScript = null;
			NewGame();
		});
		// CastleStoryPlus.WaveScript(): the invasion script is loaded (only a script of the game's, with its update hooks).
		LuaInjection.AddFunction("WaveScript", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			Script script = context.OwnerScript;
			if (script != null && !script.Globals.Get("hk_SlowUpdate").IsNil())
			{
				InvasionScript = script;
			}
			return DynValue.Void;
		});
		// CastleStoryPlus.WaveTick(): the invasion's wave check runs (once a slow update, host).
		LuaInjection.AddFunction("WaveTick", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			LastCheck = Time.time;
			Checks++;
			return DynValue.Void;
		});
		// CastleStoryPlus.WaveFailed(wave, reason, timed): a wave could not be made; timed: part of it (a raid) or the next
		// wave's timer had been made before it failed, so it counts as made.
		LuaInjection.AddFunction("WaveFailed", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			string wave = (args.Count > 0) ? args[0].ToPrintString() : "?";
			string reason = (args.Count > 1) ? args[1].ToPrintString() : "unknown";
			bool timed = args.Count > 2 && args[2].CastToBool();
			Report(wave, reason, timed);
			return DynValue.Void;
		});
		LuaInjection.AddPatch(null, File, "function _InvasionTrack()\n", LuaInjection.Mode.InsertBefore,
			"---Castle Story Plus (WaveGuard, #283): a wave that could not be made does not stop the waves after it\n"
			+ "cspWaveStarting = nil\n"
			+ "if CastleStoryPlus ~= nil and CastleStoryPlus.WaveScript ~= nil then\n"
			+ "    CastleStoryPlus.WaveScript()\n"
			+ "end\n"
			+ "\n"
			+ "---The time to the next wave, as NextWave gives it (the preset's wave time, Scouting's extra time)\n"
			+ "function cspWaveSeconds()\n"
			+ "    local seconds = tonumber(sv_Settings.waveDuration)\n"
			+ "    if seconds == nil or seconds <= 0 then\n"
			+ "        seconds = " + FallbackSeconds + "\n"
			+ "    end\n"
			+ "    if CastleStoryPlus ~= nil and CastleStoryPlus.WaveTimeFactor ~= nil then\n"
			+ "        local factor = tonumber(CastleStoryPlus.WaveTimeFactor())\n"
			+ "        if factor ~= nil and factor > 0 then\n"
			+ "            seconds = seconds * factor\n"
			+ "        end\n"
			+ "    end\n"
			+ "    return seconds\n"
			+ "end\n"
			+ "\n"
			+ "---Whether the wave already has a raid (it failed after part of it was made)\n"
			+ "function cspWavePartlyMade(wave)\n"
			+ "    if fy_RaidProject == nil or fy_RaidProject.GetAllOfFaction == nil or CorruptedFaction == nil then\n"
			+ "        return false\n"
			+ "    end\n"
			+ "    local ok, raids = pcall(function() return fy_RaidProject:GetAllOfFaction(CorruptedFaction) end)\n"
			+ "    if not ok or raids == nil then\n"
			+ "        return false\n"
			+ "    end\n"
			+ "    for _, raid in pairs(raids) do\n"
			+ "        if not IsNilOrReleased(raid) and raid.waveNumber == wave then\n"
			+ "            return true\n"
			+ "        end\n"
			+ "    end\n"
			+ "    return false\n"
			+ "end\n"
			+ "\n"
			+ "---The wave failed before the next wave's timer was made: with nothing of it made, the same wave comes again after the\n"
			+ "---wave time (its number, size and level stay); with part of it made (it has a raid), that part is the wave and the\n"
			+ "---next one is timed as NextWave would have. The players get the time either way\n"
			+ "function cspWaveFailed(failedTimer, reason)\n"
			+ "    local timed = Registry.waveTimer ~= failedTimer\n"
			+ "    local partly = (not timed) and cspWavePartlyMade(Registry.waveNumber)\n"
			+ "    if CastleStoryPlus ~= nil and CastleStoryPlus.WaveFailed ~= nil then\n"
			+ "        CastleStoryPlus.WaveFailed(Registry.waveNumber, tostring(reason), timed or partly)\n"
			+ "    end\n"
			+ "    if not timed then\n"
			+ "        Registry.waveTimer = Timer.New(cspWaveSeconds())\n"
			+ "        Registry.waveTimer:Start()\n"
			+ "        if partly then\n"
			+ "            Registry.waveNumber = (tonumber(Registry.waveNumber) or 1) + 1\n"
			+ "            if Registry.waveNumber == sv_Settings.victoryWaveNumber then\n"
			+ "                pcall(DisplayWinDialog)\n"
			+ "            end\n"
			+ "        end\n"
			+ "    end\n"
			+ "    if IsServer() then\n"
			+ "        pcall(_SendWaveTime, true)\n"
			+ "    end\n"
			+ "end\n"
			+ "\n");
		// The last NextWave stopped with an error pcall does not catch (one of the game's own objects threw): it is
		// handled now, on the next slow update.
		LuaInjection.AddPatch(null, File, "function _InvasionTrack()\n", LuaInjection.Mode.InsertAfter,
			"    ---Castle Story Plus (WaveGuard): the wave check runs; the last wave stopped with an error, the next one is timed\n"
			+ "    if CastleStoryPlus ~= nil and CastleStoryPlus.WaveTick ~= nil then\n"
			+ "        CastleStoryPlus.WaveTick()\n"
			+ "    end\n"
			+ "    if cspWaveStarting ~= nil then\n"
			+ "        local cspFailed = cspWaveStarting\n"
			+ "        cspWaveStarting = nil\n"
			+ "        cspWaveFailed(cspFailed, \"the wave stopped with an error of the game (see the error before this one in the log)\")\n"
			+ "    end\n");
		LuaInjection.AddPatch(null, File, "            NextWave()\n", LuaInjection.Mode.Replace,
			"            ---Castle Story Plus (WaveGuard): the next wave is timed even when this one cannot be made\n"
			+ "            local cspTimer = Registry.waveTimer\n"
			+ "            cspWaveStarting = cspTimer\n"
			+ "            local cspOk, cspError = pcall(NextWave)\n"
			+ "            cspWaveStarting = nil\n"
			+ "            if not cspOk then\n"
			+ "                cspWaveFailed(cspTimer, cspError)\n"
			+ "            end\n");
	}

	private static void NewGame()
	{
		Reported.Clear();
		LastCheck = -1f;
		Checks = 0;
		Failures = 0;
		LastFailure = null;
		_watchdogReported = false;
	}

	private static void Report(string wave, string reason, bool timed)
	{
		Failures++;
		LastFailure = "wave " + wave + ": " + reason;
		string next = timed ? "what was made of it is the wave, the next wave is timed as usual" : "nothing of it was made, the same wave is tried again at the next wave's time";
		Plugin.Log.LogWarning("WaveGuard: wave " + wave + " could not be made (" + reason + "); " + next);
		if (Reported.Count >= MaxReasons || !Reported.Add(reason ?? string.Empty))
		{
			return;
		}
		Plugin.Log.LogError("WaveGuard: wave " + wave + " could not be made: " + reason + " (logged once a game; please report it with this log, #283)");
		Notice("wave " + wave + " could not be made (" + Shorten(reason) + "); " + next + ". Please report it with the game's log.");
	}

	// A line in this player's chat (the host's).
	internal static void Notice(string text)
	{
		try
		{
			GameSignals.Invoke(UNetManager.LobbyNewChatMessage, "Castle Story Plus: " + text);
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("WaveGuard: could not show the notice in the chat: " + ex.Message);
		}
	}

	private static string Shorten(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return "unknown";
		}
		return (text.Length > 120) ? text.Substring(0, 120) + "..." : text;
	}

	// Host, once a second: the timer ran out and the wave check has not run since (now: game time).
	internal static void Watch(float now, ref float overdueSince)
	{
		Script script = InvasionScript;
		if (script == null || !NetworkServer.active || _watchdogReported || Time.timeScale <= 0f)
		{
			overdueSince = -1f;
			return;
		}
		LuaTimer timer = WaveTimer(script);
		bool overdue = timer != null && timer._running && timer._initialized && LuaTimer.clr_RemainingSeconds(timer) <= 0f;
		if (!overdue)
		{
			overdueSince = -1f;
			return;
		}
		if (overdueSince < 0f)
		{
			overdueSince = now;
			return;
		}
		if (now - overdueSince < WatchdogSeconds || (LastCheck >= 0f && now - LastCheck < WatchdogSeconds))
		{
			return;
		}
		_watchdogReported = true;
		string last = (LastCheck < 0f) ? "it has not run once in this game" : "it last ran " + Mathf.RoundToInt(now - LastCheck) + " s ago";
		Plugin.Log.LogError("WaveGuard: the next wave is due since " + Mathf.RoundToInt(now - overdueSince) + " s, but the invasion's wave check does not run (" + last + "; " + LuaUpdateGuard.Errors + " update handler errors in this game). The invasion's set-up or another update handler failed: see the first Lua error in the log (#283).");
		Notice("the next wave is due but the invasion's wave check does not run, so no wave can come. Please report it with the game's log.");
	}

	// The invasion's wave timer (Registry.waveTimer), or null.
	internal static LuaTimer WaveTimer(Script script)
	{
		DynValue registry = script.Globals.Get("Registry");
		if (registry.Type != DataType.Table)
		{
			return null;
		}
		DynValue timer = registry.Table.Get("waveTimer");
		if (timer.Type != DataType.UserData)
		{
			return null;
		}
		try
		{
			return timer.ToObject<LuaTimer>();
		}
		catch (System.Exception)
		{
			return null;
		}
	}
}

internal sealed class WaveGuardDriver : MonoBehaviour
{
	private float _next;

	private float _overdueSince = -1f;

	private void Update()
	{
		// Looked at once a real second; judged in game time, as the game runs its slow updates (and the wave timer) on
		// it: at a very low game speed or frame rate a slow update is far apart in real time and still on time.
		float now = Time.unscaledTime;
		if (now < _next)
		{
			return;
		}
		_next = now + 1f;
		try
		{
			WaveGuard.Watch(Time.time, ref _overdueSince);
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("WaveGuard: " + ex.Message);
		}
	}
}
