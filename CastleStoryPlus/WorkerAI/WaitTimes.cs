using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using HarmonyLib;
using Motus.Behavior;

namespace CastleStoryPlus.WorkerAI;

// Fixed waits in the game's work routines that left the player's workers standing still (#256). A tick is one of the
// AI's fixed updates, 50 a game second (20 ms) at full frame rate, fewer below 25 fps (AiTickCap):
// - A worker that turned to face its work (Navigation.TurnTo: at a tree, a block or a blueprint it arrived at facing
//   away, before putting something down) then stood a fixed 20 ticks: now [WorkerAI] TurnWaitTicks (4). The work that
//   follows still waits until the worker stands still (the game's own check), so no hit starts mid-turn. An archer
//   turning to aim (a fight) and the enemies keep the game's wait.
// - A worker whose way another bricktron blocked halted 200 or 300 ticks (4 or 6 s; the longer one for the worker whose
//   name sorts after the other's, so the two do not move off together) before it searched another way: now
//   [WorkerAI] BlockedWaitTicks (50, 1 s), the longer one half as much again (75). One route search a second for a
//   blocked worker instead of one in 4-6 s.
// - A tree that is falling (or a stump already cleared) was still offered as a tree to fell: the worker took it,
//   walked and turned to it and found nothing left to do, again and again until the tree was gone. A goal whose work
//   is done is no longer a match.
// Only the waits change; the order of what the workers do stays the game's. Host only (the AI runs on the host).
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
internal static class WaitTimes
{
	private static ConfigEntry<int> _turnTicks;

	private static ConfigEntry<int> _blockedTicks;

	private static void Enable()
	{
		_turnTicks = Plugin.Cfg.Bind("WorkerAI", "TurnWaitTicks", WaitRules.TurnTicks, new ConfigDescription("AI ticks (50 a second) a worker stands after it turned to face its work before it starts (the game: 20).", new AcceptableValueRange<int>(0, WaitRules.GameTurnTicks)));
		_blockedTicks = Plugin.Cfg.Bind("WorkerAI", "BlockedWaitTicks", WaitRules.BlockedTicks, new ConfigDescription("AI ticks (50 a second) a worker whose way another bricktron blocks waits before it looks for another way; one of the two waits half as much again (the game: 200 and 300).", new AcceptableValueRange<int>(0, WaitRules.GameBlockedTicks)));
	}

	private static bool IsPlayers(Labor labor)
	{
		return labor != null && labor.faction != null && !labor.faction.isAI;
	}

	// Called from Navigation.TurnTo in place of its fixed 20.
	internal static int TurnTicks(Navigation navigation, int gameTicks)
	{
		Labor labor = (navigation != null) ? navigation.Labor : null;
		int setting = (_turnTicks != null) ? _turnTicks.Value : WaitRules.TurnTicks;
		return WaitRules.TurnWait(gameTicks, setting, IsPlayers(labor), labor != null && labor.Activity == Activity.Fighting);
	}

	internal static int BlockedTicks(Navigation navigation, int gameTicks)
	{
		Labor labor = (navigation != null) ? navigation.Labor : null;
		int setting = (_blockedTicks != null) ? _blockedTicks.Value : WaitRules.BlockedTicks;
		return WaitRules.BlockedWait(gameTicks, setting, IsPlayers(labor));
	}
}

// Navigation.TurnTo's "ActivityProgress.Wait(20)" becomes "ActivityProgress.Wait(WaitTimes.TurnTicks(this, 20))".
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch]
internal static class WaitTimesTurnPatch
{
	private static MethodBase TargetMethod()
	{
		return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Navigation), nameof(Navigation.TurnTo)));
	}

	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
	{
		MethodInfo wait = AccessTools.Method(typeof(ActivityProgress), nameof(ActivityProgress.Wait), new[] { typeof(int) });
		MethodInfo ticks = AccessTools.Method(typeof(WaitTimes), nameof(WaitTimes.TurnTicks));
		// The iterator's reference to the navigation it runs for (Mono's "$this", Roslyn's "<>4__this").
		FieldInfo self = AccessTools.Field(original.DeclaringType, "$this") ?? AccessTools.Field(original.DeclaringType, "<>4__this");
		List<CodeInstruction> code = new List<CodeInstruction>(instructions);
		if (self == null)
		{
			Plugin.Log.LogWarning("WaitTimes: Navigation.TurnTo's iterator has no reference to its navigation; the wait after a turn stays the game's");
			return code;
		}
		for (int i = 0; i < code.Count - 1; i++)
		{
			if (code[i].LoadsConstant(WaitRules.GameTurnTicks) && code[i + 1].Calls(wait))
			{
				code.InsertRange(i, new[]
				{
					new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[i]),
					new CodeInstruction(OpCodes.Ldfld, self),
				});
				code.Insert(i + 3, new CodeInstruction(OpCodes.Call, ticks));
				return code;
			}
		}
		Plugin.Log.LogWarning("WaitTimes: no 20-tick wait found in Navigation.TurnTo; the wait after a turn stays the game's");
		return code;
	}
}

// The wait of a worker another bricktron blocked.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(Navigation), nameof(Navigation.GetTransferDelay))]
internal static class WaitTimesBlockedPatch
{
	private static void Postfix(Navigation __instance, ref int __result)
	{
		__result = WaitTimes.BlockedTicks(__instance, __result);
	}
}

// A tree goal whose work is done (the tree is falling, the stump is cleared) is no match: the worker would only walk
// to it and turn away again.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(TreeGoal), nameof(TreeGoal.IsMatchFor))]
internal static class WaitTimesFelledTreePatch
{
	private static void Postfix(TreeGoal __instance, ref bool __result)
	{
		if (__result && !__instance.IsNullOrReleased() && TreeGoal.WorkDone(__instance, null))
		{
			__result = false;
		}
	}
}
