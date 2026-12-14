using System.Collections.Generic;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Combat;

// A player's order always wins over what a bricktron decides itself. A bricktron holds one next task (the pending
// one), and every order simply replaced it: in a fight the instinct ("an enemy is near, attack it") sends a new attack
// every few ticks, which threw out the player's order before it began, or cut it off once it ran; and an order given
// during a stroke that may not be broken off waited behind the fight. Now, while the player's order waits or runs:
// - the instinct does not send the bricktron to fight;
// - orders of its own or of its task (anything but another player order) do not replace it;
// - a task of its own that may not be interrupted (a stroke, a shot) is broken off, so the order starts at once.
// The enemy waves keep the game's behaviour.
[Feature(Features.PlayerOrdersFirst, Features.PlayerOrdersFirstInfo)]
internal static class PlayerOrdersFirst
{
	// Whether the bricktron has a player's order waiting or running.
	internal static bool HasPlayerOrder(Labor labor)
	{
		return IsPlayerTask(labor.CurrentTask) || IsPlayerTask(labor.PendingTask);
	}

	internal static bool IsPlayerTask(Task task)
	{
		return task != null && task.InitialPackage != null && task.InitialPackage.DecisionSource == Labor.DecisionSource.User
			&& (task.Status == TaskProgression.NotStarted || task.Status == TaskProgression.Running);
	}

	internal static bool IsPlayers(Labor labor)
	{
		return labor != null && labor.faction != null && !labor.faction.isAI;
	}

	// ---- the player's order kept through the break-off (#274)

	// The break-off is the game's abort, a network signal carried out a frame later (0.2 s over the network). When it
	// lands, the game's own handler also drops the next task, and that is the player's order just given: dropped, the
	// order never ran, and the bricktron waited for its end (the hourglass) with nothing to do. The newest player order
	// is kept per bricktron while break-offs are on their way and put back as each lands: only the newest (an older
	// order given just before is not brought back), only on the break-off's own abort (any other abort, a reset or a
	// watchdog, lets go of the order as of everything else), and for KeepSeconds at most. An order that had already
	// started when the break-off landed is ended by it, so it is given again.
	private sealed class Kept
	{
		public Task Order;

		public float Until;

		// Break-offs sent and not landed yet.
		public int InFlight;

		// A one-shot handler waits for the next abort to land.
		public bool Hooked;
	}

	private const float KeepSeconds = 2f;

	private static readonly Dictionary<Labor, Kept> KeptOrders = new Dictionary<Labor, Kept>();

	private static void Enable()
	{
		GameSession.OnLeave(KeptOrders.Clear);
	}

	// A player's order was given: while break-offs are on their way, it is the order to keep.
	internal static void OrderGiven(Labor labor)
	{
		if (KeptOrders.Count == 0 || !KeptOrders.TryGetValue(labor, out Kept kept))
		{
			return;
		}
		if (Time.time > kept.Until)
		{
			KeptOrders.Remove(labor);
			return;
		}
		kept.Order = labor.PendingTask;
		kept.Until = Time.time + KeepSeconds;
	}

	// The bricktron lets go of everything (a reset, its behaviour started again): no order is put back.
	internal static void Forget(Labor labor)
	{
		if (labor != null && KeptOrders.Count != 0)
		{
			KeptOrders.Remove(labor);
		}
	}

	// Breaks the current task off with the game's abort, keeping the order just given (the next task).
	internal static void BreakOff(Labor labor)
	{
		Task order = labor.PendingTask;
		if (order != null)
		{
			// A stale entry (its abort never landed, or the bricktron was pooled and its handlers cleared) starts afresh.
			if (!KeptOrders.TryGetValue(labor, out Kept kept) || Time.time > kept.Until)
			{
				kept = new Kept();
				KeptOrders[labor] = kept;
			}
			kept.Order = order;
			kept.Until = Time.time + KeepSeconds;
			kept.InFlight++;
			Hook(labor, kept);
		}
		labor.AbortWorkSignal.Invoke(TaskResult.ReceivedNewInstruction);
	}

	// Connected after the game's own handler, so it runs once that has dropped the next task.
	private static void Hook(Labor labor, Kept kept)
	{
		if (kept.Hooked)
		{
			return;
		}
		kept.Hooked = true;
		labor.AbortWorkSignal.ConnectOnce((TaskResult result) => Landed(labor, kept, result));
	}

	private static void Landed(Labor labor, Kept kept, TaskResult result)
	{
		kept.Hooked = false;
		if (!KeptOrders.TryGetValue(labor, out Kept now) || now != kept)
		{
			return;
		}
		if (result != TaskResult.ReceivedNewInstruction || Time.time > kept.Until || labor.IsNullOrReleased())
		{
			KeptOrders.Remove(labor);
			return;
		}
		kept.InFlight--;
		Task order = kept.Order;
		if (order != null && order.Status == TaskProgression.NotStarted && labor.CurrentTask != order && labor.PendingTask == null)
		{
			labor.PendingTask = order;
		}
		else if (order != null && labor.CurrentTask == order && order.Status == TaskProgression.Running && order.InitialPackage != null)
		{
			// It started before the break-off landed, which ends it: given again (this keeps the new one).
			kept.Order = null;
			try
			{
				order.InitialPackage.Send(labor);
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("PlayerOrdersFirst: " + labor.name + "'s order could not be given again: " + ex.Message);
			}
		}
		if (kept.InFlight > 0)
		{
			Hook(labor, kept);
		}
		else
		{
			KeptOrders.Remove(labor);
		}
	}
}

// The instinct does not send a bricktron to fight while it carries out a player's order.
[Feature(Features.PlayerOrdersFirst, Features.PlayerOrdersFirstInfo)]
[HarmonyPatch(typeof(Labor), "HasToFight")]
internal static class PlayerOrdersFirstFightPatch
{
	private static bool Prefix(Labor __instance, ref bool __result)
	{
		if (PlayerOrdersFirst.IsPlayers(__instance) && PlayerOrdersFirst.HasPlayerOrder(__instance))
		{
			__result = false;
			return false;
		}
		return true;
	}
}

// Orders of the bricktron itself or of its task do not replace a player's order; a player's order breaks off a task
// of the bricktron's own that would otherwise not let it start.
[Feature(Features.PlayerOrdersFirst, Features.PlayerOrdersFirstInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.SendOrder))]
internal static class PlayerOrdersFirstSendPatch
{
	private static bool Prefix(Labor __instance, Task task, Labor.DecisionSource source)
	{
		if (!PlayerOrdersFirst.IsPlayers(__instance))
		{
			return true;
		}
		if ((source == Labor.DecisionSource.Character || source == Labor.DecisionSource.Project) && PlayerOrdersFirst.HasPlayerOrder(__instance))
		{
			Plugin.Log.LogDebug("PlayerOrdersFirst: " + __instance.name + " keeps the player's order over '" + (task?.Description ?? "?") + "' (" + source + ")");
			return false;
		}
		return true;
	}

	private static void Postfix(Labor __instance, Labor.DecisionSource source)
	{
		if (source != Labor.DecisionSource.User || !PlayerOrdersFirst.IsPlayers(__instance))
		{
			return;
		}
		PlayerOrdersFirst.OrderGiven(__instance);
		Task current = __instance.CurrentTask;
		if (current != null && current != __instance.PendingTask && !current.CanInterrupt && current.Status == TaskProgression.Running && !PlayerOrdersFirst.IsPlayerTask(current))
		{
			PlayerOrdersFirst.BreakOff(__instance);
		}
	}
}
