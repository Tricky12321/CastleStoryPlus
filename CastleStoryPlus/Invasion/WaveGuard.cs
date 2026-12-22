using System.Collections.Generic;
using CastleStoryPlus.Core;
using MoonSharp.Interpreter;

namespace CastleStoryPlus.Invasion;

// Invasion (#283): a wave that cannot be made no longer stops every wave after it. The invasion script's NextWave makes
// the wave first and only then starts the next wave's timer; when making the wave threw, the expired timer stayed, so
// NextWave ran (and threw) again on every slow update: the countdown stood at 0:00 in red, no enemy came and no wave was
// ever counted. Now the host calls NextWave through pcall, and when it fails (or stops with an error pcall cannot catch,
// noticed on the next slow update) the next wave's timer is started all the same, the wave number moves on and the
// players get the new time. The error goes to the log once per kind, with the wave and the preset's wave settings, so
// the cause can be found. A wave that is made as usual is not touched.
[Feature]
internal static class WaveGuard
{
	private const string File = "Gamemodes/invasion/invasion.lua";

	// The game's waves come every 10 minutes when the preset's own time cannot be read.
	internal const int FallbackSeconds = 600;

	private const int MaxLogged = 5;

	private static readonly HashSet<string> Logged = new HashSet<string>();

	private static void Enable()
	{
		// CastleStoryPlus.WaveFailed(wave, reason, duration): a wave could not be made.
		LuaInjection.AddFunction("WaveFailed", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			string wave = (args.Count > 0) ? args[0].ToPrintString() : "?";
			string reason = (args.Count > 1) ? args[1].ToPrintString() : "unknown";
			string duration = (args.Count > 2) ? args[2].ToPrintString() : "?";
			Report(wave, reason, duration);
			return DynValue.Void;
		});
		LuaInjection.AddPatch(null, File, "function _InvasionTrack()\n", LuaInjection.Mode.InsertBefore,
			"---Castle Story Plus (WaveGuard, #283): a wave that could not be made does not stop the waves after it\n"
			+ "cspWaveStarting = nil\n"
			+ "\n"
			+ "function cspWaveFailed(failedTimer, reason)\n"
			+ "    if Registry.waveTimer ~= failedTimer then\n"
			+ "        return\n"
			+ "    end\n"
			+ "    if CastleStoryPlus ~= nil and CastleStoryPlus.WaveFailed ~= nil then\n"
			+ "        CastleStoryPlus.WaveFailed(Registry.waveNumber, tostring(reason), sv_Settings.waveDuration)\n"
			+ "    end\n"
			+ "    local seconds = tonumber(sv_Settings.waveDuration)\n"
			+ "    if seconds == nil or seconds <= 0 then\n"
			+ "        seconds = " + FallbackSeconds + "\n"
			+ "    end\n"
			+ "    Registry.waveTimer = Timer.New(seconds)\n"
			+ "    Registry.waveTimer:Start()\n"
			+ "    Registry.waveNumber = (tonumber(Registry.waveNumber) or 1) + 1\n"
			+ "    if IsServer() then\n"
			+ "        _SendWaveTime(true)\n"
			+ "    end\n"
			+ "end\n"
			+ "\n");
		// The last NextWave stopped with an error pcall does not catch (one of the game's own objects threw): its expired
		// timer is still the one in force, the next wave is timed now.
		LuaInjection.AddPatch(null, File, "function _InvasionTrack()\n", LuaInjection.Mode.InsertAfter,
			"    ---Castle Story Plus (WaveGuard): the last wave stopped with an error, the next one is timed\n"
			+ "    if cspWaveStarting ~= nil then\n"
			+ "        local cspFailed = cspWaveStarting\n"
			+ "        cspWaveStarting = nil\n"
			+ "        cspWaveFailed(cspFailed, \"the wave stopped with an error of the game (see the log above)\")\n"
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

	private static void Report(string wave, string reason, string duration)
	{
		string key = reason ?? string.Empty;
		if (Logged.Count >= MaxLogged || !Logged.Add(key))
		{
			return;
		}
		Plugin.Log.LogError("WaveGuard: wave " + wave + " could not be made (" + reason + "); the next wave is timed anyway (preset wave time " + duration + " s)");
	}
}
