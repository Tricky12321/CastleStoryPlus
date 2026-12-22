using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Brix.Assets;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using MoonSharp.Interpreter;

namespace CastleStoryPlus.DevTools.Tests;

// Invasion's waves (#283): the game's own Invasion scripts with every mod patch, run in a script of their own with the
// game's objects stubbed, so no Invasion world is needed. A wave that cannot be made (its spawning throws) must not stop
// the waves after it: the next wave's timer starts, the wave number moves on and the players get the new time.
internal static class InvasionWaveTests
{
	private static readonly string[] Scripts = new string[] { "invasion.lua", "message.lua", "clientside.lua", "serverside.lua" };

	[GameTest("Invasion", "The game's Invasion scripts take every mod patch of the features that are on, and still compile (#283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator ScriptsTakeEveryPatch(TestContext t)
	{
		string folder = InvasionFolder(t);
		foreach (string name in Scripts)
		{
			string path = folder + name;
			t.True(File.Exists(path), "The game's " + name + " is not at " + path);
			string code = File.ReadAllText(path);
			List<string> missing = LuaInjection.MissingAnchors(path, code);
			t.True(missing.Count == 0, name + ": patches not applied (anchor not found): " + string.Join(", ", missing.ToArray()));
			string patched = LuaInjection.ApplyPatches(path, code);
			try
			{
				new Script().LoadString(patched, null, name);
			}
			catch (SyntaxErrorException ex)
			{
				t.Fail(name + " with the mod's patches does not compile: " + ex.DecoratedMessage);
			}
		}
		yield break;
	}

	[GameTest("Invasion", "A wave whose spawning throws is tried again at the next wave's time: new timer started, same wave number, time sent (#283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator FailedWaveTimesTheNext(TestContext t)
	{
		Script script = Load(t);
		script.DoString("DoWaveSpawns = function() error('test: the wave could not be made') end");
		Track(script);
		Check(t, script, "a wave that threw a Lua error", 1);
		yield break;
	}

	[GameTest("Invasion", "A wave stopped by an error of the game's objects (past pcall) still times the next wave on the next update (#283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator ClrErrorTimesTheNext(TestContext t)
	{
		Script script = Load(t);
		script.Globals["DoWaveSpawns"] = DynValue.NewCallback((ScriptExecutionContext context, CallbackArguments args) => throw new InvalidOperationException("test: an object of the game threw"));
		// The error may pass pcall (it is not a script error): the update it happens in stops, the next one recovers.
		try
		{
			Track(script);
		}
		catch (Exception ex)
		{
			t.Log("The first update stopped with " + ex.GetType().Name + " (expected when pcall does not catch it)");
		}
		Track(script);
		Check(t, script, "a wave stopped by a CLR error", 1);
		yield break;
	}

	[GameTest("Invasion", "A wave that throws after its raid was made is not made again: the next wave is timed and the number moves on (#283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator PartlyMadeWaveNotRepeated(TestContext t)
	{
		Script script = Load(t);
		script.DoString("DoWaveSpawns = function() table.insert(cspTestRaids, { waveNumber = Registry.waveNumber }) error('test: failed after the raid') end");
		Track(script);
		Check(t, script, "a wave that failed after its raid", 2);
		yield break;
	}

	[GameTest("Invasion", "A wave made as usual starts the next wave's timer once, as the game does (#283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator NormalWaveUnchanged(TestContext t)
	{
		Script script = Load(t);
		script.DoString("cspTestSpawned = 0 DoWaveSpawns = function() cspTestSpawned = cspTestSpawned + 1 end");
		Track(script);
		Track(script);
		t.Equal(1, (int)script.Globals.Get("cspTestSpawned").Number, "Waves spawned in two updates");
		Check(t, script, "a wave made as usual", 2);
		yield break;
	}

	[GameTest("Invasion", "A Lua update handler that throws does not stop the handlers after it (LuaUpdateGuard, #283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator ThrowingHandlerDoesNotStopOthers(TestContext t)
	{
		Brix.External.Signals.Signal signal = new Brix.External.Signals.Signal();
		int before = 0;
		int after = 0;
		signal.Connect(() => before++);
		signal.Connect(() => throw new InvalidOperationException("test: a broken update handler"));
		signal.Connect(() => after++);
		yield return t.Frames(1);
		LuaUpdateGuard.Invoke(signal);
		LuaUpdateGuard.Invoke(signal);
		t.Equal(2, before, "Calls of the handler before the broken one");
		t.Equal(2, after, "Calls of the handler after the broken one");
	}

	// One slow update of the invasion (the host's wave check).
	private static void Track(Script script)
	{
		script.Call(script.Globals.Get("_InvasionTrack"));
	}

	private static void Check(TestContext t, Script script, string what, int wave)
	{
		Table registry = script.Globals.Get("Registry").Table;
		DynValue timer = registry.Get("waveTimer");
		t.True(timer.Type == DataType.Table, what + ": no wave timer");
		t.False(timer.Table.Get("old").CastToBool(), what + ": the expired timer is still the one in force (no next wave would ever come)");
		t.True(timer.Table.Get("started").CastToBool(), what + ": the next wave's timer was not started");
		t.True(timer.Table.Get("delay").Number > 0, what + ": the next wave's timer has no time");
		// A failed wave is the same wave again (not survived, no step towards the victory wave); a made one moves on.
		t.Equal(wave, (int)registry.Get("waveNumber").Number, what + ": wave number after the first wave's time");
		t.True(script.Globals.Get("cspTestSent").CastToBool(), what + ": the new wave time was not sent to the players");
	}

	// The Invasion script with the mod's patches, its game objects stubbed, the first wave's timer expired.
	private static Script Load(TestContext t)
	{
		string path = InvasionFolder(t) + "invasion.lua";
		string code = LuaInjection.ApplyPatches(path, File.ReadAllText(path));
		Script script = new Script();
		LuaInjection.Register(script);
		script.Globals["dofile"] = DynValue.NewCallback((ScriptExecutionContext context, CallbackArguments args) => DynValue.Nil);
		script.DoString(@"
Timer = {}
function Timer.New(delay)
	local timer = { delay = delay, running = false, started = false, expired = false }
	function timer:Start() self.running = true self.started = true end
	function timer:Stop() self.running = false end
	function timer:Check() return self.expired end
	function timer:RemainingSeconds() return self.expired and 0 or self.delay end
	return timer
end
Math = { FloorToInt = math.floor }
function IsServer() return true end
function IsNilOrReleased(o) return o == nil end
fy_Crystal = { GetAll = function(self) return {} end }
cspTestRaids = {}
CorruptedFaction = 2
fy_RaidProject = { CountOfFaction = function(self, faction) return 0 end, GetAllOfFaction = function(self, faction) return cspTestRaids end }
fy_User = { localUser = { alliedFaction = 1 } }
Faction = { spectator = 0 }
");
		script.DoString(code, null, "invasion.lua");
		script.DoString(@"
cspTestSent = false
function _SendWaveTime(starts) cspTestSent = true end
function NetworkPlaySound(name) end
function DisplayWinDialog() end
sv_Settings = { waveDuration = 600, victoryWaveNumber = 61, displayTimeBeforeWave = true }
Registry = { waveNumber = 1, waveBudget = 10 }
Registry.waveTimer = Timer.New(0)
Registry.waveTimer:Start()
Registry.waveTimer.expired = true
Registry.waveTimer.old = true
");
		return script;
	}

	private static string InvasionFolder(TestContext t)
	{
		foreach (Asset_Gamemode mode in AssetDispensary.gamemodes.SendQuery())
		{
			if (mode != null && (mode.codename == "invasion" || mode.shortCodename == "invasion") && !string.IsNullOrEmpty(mode.path))
			{
				string folder = mode.path.Replace('\\', '/');
				return folder.EndsWith("/") ? folder : folder + "/";
			}
		}
		t.Fail("The game's Invasion game mode was not found");
		return null;
	}
}
