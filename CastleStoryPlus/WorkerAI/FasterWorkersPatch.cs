using System.Collections.Generic;
using Brix.Game.AI;
using CastleStoryPlus.Core;
using HarmonyLib;

namespace CastleStoryPlus.WorkerAI;

// Workers pick up their next task faster.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
internal static class FasterWorkers
{
	private static void Enable()
	{
		// Staggers idle workers up to 17 ticks apart per project they check. 1 halves that.
		Labor._tickOffset = 1;
		// After a direct order a worker became InstinctOnly, which only turned into FreeAgent after a
		// 3 second wait. Soldiers still fall back to InstinctOnly through FreeAgent's validFor/onInvalid.
		AutonomyStatus.waitForOrder.onTaskEnded = (AutonomyStatus self) => AutonomyStatus.FreeAgent;
	}
}

// LookForWork ran every 10 ticks; now every 2.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.Initialize))]
internal static class LookForWorkIntervalPatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> code = new List<CodeInstruction>(instructions);
		for (int i = 0; i < code.Count - 1; i++)
		{
			if (code[i].Calls(AccessTools.Method(typeof(Labor), nameof(Labor.LookForWorkSequence))) && code[i + 1].LoadsConstant(10))
			{
				code[i + 1] = new CodeInstruction(System.Reflection.Emit.OpCodes.Ldc_I4_2).MoveLabelsFrom(code[i + 1]);
				break;
			}
		}
		return code;
	}
}

// The waits inside LookForWork were 10 ticks; now 2 after an order for work. The wait after the instinct's order to
// fight (the first one) keeps the game's pace (WorkPaceRules.FightWait): at 2 ticks the instinct sent its next order
// before the last one had started, each threw the one before out, and a soldier with an enemy in range stood without
// a stroke or a shot for as long as that went on (up to half a minute for an archer).
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.LookForWorkSequence))]
internal static class LookForWorkWaitsPatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		int index = 0;
		foreach (CodeInstruction instruction in instructions)
		{
			if (instruction.LoadsConstant(WorkPaceRules.GameWait))
			{
				yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldc_I4, WorkPaceRules.Wait(index++, WorkPaceRules.Interval)).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
			}
			else
			{
				yield return instruction;
			}
		}
		if (index != 2)
		{
			Plugin.Log.LogWarning("FasterWorkers: " + index + " waits found in the search for work, 2 expected");
		}
	}
}
