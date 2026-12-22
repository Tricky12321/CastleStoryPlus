using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Brix.External.Signals;
using Brix.Lua;
using Brix.Utils.Closures;
using HarmonyLib;
using MoonSharp.Interpreter;

namespace CastleStoryPlus.Core;

// The game calls every Lua update handler (hk_Update every frame, hk_SlowUpdate once a second) from one signal each, in
// one try for both (LuaRegistry.Update): a handler that threw stopped the handlers after it, and a handler of hk_Update
// that threw every frame kept every hk_SlowUpdate handler from ever running. The invasion's wave check is one of those
// (#283): any other script's broken handler meant no wave ever came. Now each handler runs in a catch of its own; the
// error goes to the game's log as before the first time (per kind of error, at most a few kinds), then is counted.
// Nothing is allocated on a frame without an error.
[Feature]
[HarmonyPatch(typeof(LuaRegistry), "Update")]
internal static class LuaUpdateGuard
{
	private const int MaxReported = 20;

	private static readonly HashSet<string> Reported = new HashSet<string>();

	internal static int Errors { get; private set; }

	// Errors not logged (repeats, and new kinds past MaxReported) since the last summary, and the last of them.
	private static int _unlisted;

	private static string _lastUnlisted;

	private static float _nextSummary;

	private const float SummarySeconds = 60f;

	private static void Enable()
	{
		GameSession.OnLevelReady(Reset);
	}

	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		MethodInfo invoke = AccessTools.Method(typeof(Signal), nameof(Signal.Invoke), Type.EmptyTypes);
		MethodInfo guarded = AccessTools.Method(typeof(LuaUpdateGuard), nameof(Invoke));
		int replaced = 0;
		foreach (CodeInstruction instruction in instructions)
		{
			if ((instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call) && Equals(instruction.operand, invoke))
			{
				replaced++;
				yield return new CodeInstruction(OpCodes.Call, guarded).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
			}
			else
			{
				yield return instruction;
			}
		}
		if (replaced != 2)
		{
			Plugin.Log.LogWarning("LuaUpdateGuard: " + replaced + " update signals found in LuaRegistry.Update, 2 expected");
		}
	}

	// The signal's handlers in order, as Signal.Invoke calls them, each in a catch of its own.
	internal static void Invoke(Signal signal)
	{
		SignalBase<IClosure<IAction>>.SignalInvokeListEnumerator handlers = new SignalBase<IClosure<IAction>>.SignalInvokeListEnumerator(signal);
		try
		{
			while (handlers.MoveNext())
			{
				try
				{
					handlers.Current.Delegate.Invoke();
				}
				catch (Exception ex)
				{
					Report(ex);
				}
			}
		}
		finally
		{
			handlers.Dispose();
		}
	}

	private static void Report(Exception ex)
	{
		Errors++;
		string reason = (ex is InterpreterException lua && !string.IsNullOrEmpty(lua.DecoratedMessage)) ? lua.DecoratedMessage : ex.GetType().Name + ": " + ex.Message;
		if (Reported.Count >= MaxReported || !Reported.Add(reason))
		{
			_unlisted++;
			_lastUnlisted = reason;
			// Errors that keep coming are summed up once a minute (only on a frame with an error).
			float now = UnityEngine.Time.unscaledTime;
			if (now >= _nextSummary)
			{
				_nextSummary = now + SummarySeconds;
				Plugin.Log.LogWarning("LuaUpdateGuard: " + _unlisted + " more Lua update handler errors since the last report (repeats of the errors above, or new kinds past " + MaxReported + "); the last: " + _lastUnlisted);
				_unlisted = 0;
			}
			return;
		}
		// Its repeats are summed up a minute from now at the earliest.
		_nextSummary = Math.Max(_nextSummary, UnityEngine.Time.unscaledTime + SummarySeconds);
		Plugin.Log.LogError("LuaUpdateGuard: a Lua update handler failed (the other handlers still run; this error is logged once): " + reason);
		try
		{
			LuaLibs.LuaExceptionCatcher(ex);
		}
		catch (Exception)
		{
			// The game's own report of it is a nicety.
		}
	}

	// A new game: its errors are reported again.
	internal static void Reset()
	{
		Reported.Clear();
		Errors = 0;
		_unlisted = 0;
		_lastUnlisted = null;
		_nextSummary = 0f;
	}
}
