using System.Collections.Generic;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using CastleStoryPlus.Diagnostics;
using HarmonyLib;
using Motus.Behavior;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// A bricktron whose behaviour stopped for good (#274: a builder put on a build task with nothing to build with froze;
// it took no move order, no task, and "Reset bricktrons" did nothing; it stood idle with the hourglass over its name).
// All a bricktron does runs in one behaviour tree (Labor.Initialize: its current task, switching to the next one,
// looking for work, its stance's expiry), ticked by the host's game clock. The game gives up on that tree for good in
// two ways, without a word in any log the player has:
// - an error (an exception) anywhere in it: the game's clock switches the bricktron's behaviour off (StopOnError) and
//   writes the error to its own brix.log only;
// - a failure that no part of the tree catches (a task's search that fails at its very end, a node that fails outside
//   a task): the failure ends the root of the tree, and the game never runs an ended tree again.
// Such a bricktron still has its stance and its task group, so every order only queued up behind the dead tree: a
// player's move set "waiting for the order" (the hourglass) and the order was never picked up, a task's crew counted it,
// and the reset let go of its task and set it free, but nothing ran its next step. The task watchdogs (StuckReset,
// BuildWatchdog, BricktronRecovery) only cancelled tasks, which a dead tree never ends.
// Now, for the players' bricktrons on the host: the error that switches a bricktron off is written to the BepInEx log
// with its stack trace and the task it happened in; a bricktron whose tree has stopped is started again with a fresh
// tree: the old tree is ended as the game ends one (the task it hung in lets go of its goal), its current and next task,
// queued orders and reservations are let go, and it looks for work afresh (what it carries stays in its hands). That
// is done at once when the player gives it an order, puts it on a task or resets the bricktrons, and on its own after
// RecoveryRules.StoppedSeconds (BricktronRecovery's check). Each start is written to the log with the bricktron's state
// (FrozenUnitLog.Dump) and why the tree had stopped.
// Also: a bricktron that waits for a player's order it no longer has (the order was dropped before it started: the
// game's abort of a task also drops the next one) waited for good, since only the end of that order ends the wait; it
// stops waiting after RecoveryRules.LostOrderSeconds and when its behaviour is started again. Only a bricktron the
// player gave an order since it last stopped waiting counts: one put in the wait by other means (a script, a test's
// bricktron told to stand by) has no order to lose and is left waiting, as before.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
internal static class StoppedBehaviour
{
	// The error that switched each bricktron's behaviour off (for the line of its start).
	private static readonly Dictionary<Labor, string> Errors = new Dictionary<Labor, string>();

	// When the check first saw each bricktron stopped or waiting for a lost order.
	private static readonly Dictionary<Labor, float> Seen = new Dictionary<Labor, float>();

	// When an error line was last written for each bricktron (an error that comes back every tick is written once in a
	// while).
	private static readonly Dictionary<Labor, float> ErrorLines = new Dictionary<Labor, float>();

	// Each bricktron's recent starts: how many in a row and when the last was (a tree that stops again at once is
	// started again less and less often, RecoveryRules.ReviveWait).
	private sealed class Starts
	{
		public int Count;

		public float Last;

		public float LastDump = float.MinValue;
	}

	private static readonly Dictionary<Labor, Starts> Recent = new Dictionary<Labor, Starts>();

	private static readonly List<Labor> Gone = new List<Labor>();

	// The bricktrons the player gave an order to that may still wait for it (until the check sees them no longer wait).
	private static readonly HashSet<Labor> Ordered = new HashSet<Labor>();

	private static readonly List<Labor> Loaded = new List<Labor>();

	// How many bricktrons were started again, and how many lost waits were ended (DevTools tests).
	internal static int Revived;

	internal static int LostWaitsEnded;

	private static void Enable()
	{
		GameSession.OnLeave(() =>
		{
			Errors.Clear();
			Seen.Clear();
			ErrorLines.Clear();
			Recent.Clear();
			Ordered.Clear();
		});
		GameSession.OnLevelReady(LevelReady);
	}

	// Host: a loaded save keeps a bricktron's wait for a player's order but not the order itself, so a bricktron that
	// waits with no task, no next task and nothing queued when the game is loaded counts as waiting for a lost order.
	private static void LevelReady()
	{
		if (!NetworkServer.active)
		{
			return;
		}
		Live<Labor>.Active(Loaded);
		foreach (Labor labor in Loaded)
		{
			if (Watched(labor) && WaitsWithoutOrder(labor))
			{
				Ordered.Add(labor);
			}
		}
		Loaded.Clear();
	}

	// Host: the end of the order the bricktron waited for (the game's Labor.OnTaskEnded, which ends the wait when no next
	// task follows): a later wait needs a new order.
	internal static void TaskEnded(Labor labor)
	{
		if (Ordered.Count != 0 && labor != null && labor.PendingTask == null)
		{
			Ordered.Remove(labor);
		}
	}

	// Why the bricktron's behaviour no longer runs; null while it runs (or the bricktron is not watched: off the host,
	// dead, pooled, phased out into a building, or switched off by the game on purpose).
	internal static string Why(Labor labor)
	{
		if (!NetworkServer.active || labor == null || labor.IsNullOrReleased() || labor.IsPhasedOut || !labor.Started || !labor.gameObject.activeInHierarchy)
		{
			return null;
		}
		Locomotion4 legs = LocomotionRecovery.LegsOf(labor);
		if (legs != null && legs.IsDead)
		{
			return null;
		}
		if (!labor.enabled)
		{
			// The game switches a bricktron's behaviour off on purpose too (phased out, possessed), and its error mark
			// stays after it is switched on again: only an error this watch saw since then counts, and never a possessed
			// bricktron.
			return (labor.ErrorHappened && Errors.ContainsKey(labor) && !Possessed(labor)) ? "switched off by an error" : null;
		}
		NodeRun run = labor.TreeRun;
		if (run == null)
		{
			return null;
		}
		if (run.State == NodeState.Fail)
		{
			return "ended on a failure nothing caught (" + Describe(run.Exception) + ")";
		}
		if (run.State == NodeState.Done)
		{
			return "ended";
		}
		return null;
	}

	// A bricktron the player steers by hand (the game's manual override switches its behaviour off).
	internal static bool Possessed(Labor labor)
	{
		CharacterControllerOverride manual = labor.GetComponent<CharacterControllerOverride>();
		return manual != null && manual.isPossessed;
	}

	// Whether the bricktron waits for a player's order (the hourglass) it no longer has: the player gave it an order, and
	// it has no task, no next task, nothing queued. Only the end of that order ends the wait (Labor.OnTaskEnded), and the
	// order is gone.
	internal static bool WaitsForLostOrder(Labor labor)
	{
		return labor != null && Ordered.Contains(labor) && WaitsWithoutOrder(labor);
	}

	// A player's order was given to the bricktron (host): the wait for it starts.
	internal static void OrderGiven(Labor labor)
	{
		if (labor != null && NetworkServer.active)
		{
			Ordered.Add(labor);
		}
	}

	// Whether the bricktron waits for a player's order (the hourglass) with no task, no next task and nothing queued.
	private static bool Waits(Labor labor)
	{
		AutonomyStatus autonomy = (labor != null) ? labor.Autonomy : null;
		return autonomy != null && (autonomy.Id == AutonomyStatus.Ids.waitForOrder || autonomy.Id == AutonomyStatus.Ids.waitForOrderDefensive);
	}

	private static bool WaitsWithoutOrder(Labor labor)
	{
		if (!NetworkServer.active || labor == null || labor.IsNullOrReleased() || labor.IsPhasedOut || !labor.gameObject.activeInHierarchy)
		{
			return false;
		}
		if (!Waits(labor))
		{
			return false;
		}
		return labor.CurrentTask == null && labor.PendingTask == null && labor.InstructionQueue.Count == 0;
	}

	private static bool Watched(Labor labor)
	{
		return NetworkServer.active && labor != null && labor.faction != null && !labor.faction.isAI && Plugin.IsEnabled(Features.StuckReset);
	}

	// Host: starts the behaviour of a player's bricktron again when it has stopped. True when it had.
	internal static bool Revive(Labor labor, string reason)
	{
		if (!Watched(labor) || Possessed(labor))
		{
			return false;
		}
		string why = Why(labor);
		if (why == null)
		{
			return false;
		}
		Task task = labor.CurrentTask;
		Errors.TryGetValue(labor, out string error);
		float now = Time.time;
		if (!Recent.TryGetValue(labor, out Starts starts) || RecoveryRules.StartsForgotten(starts.Last, now))
		{
			starts = new Starts();
			Recent[labor] = starts;
		}
		starts.Count++;
		starts.Last = now;
		// The full state once in a while; a bricktron that stops again and again gets a short line in between.
		bool dump = FrozenUnitRules.Repeat(starts.LastDump, Time.unscaledTime);
		if (dump)
		{
			starts.LastDump = Time.unscaledTime;
		}
		Plugin.Log.LogWarning("StoppedBehaviour: " + labor.name + "'s behaviour had stopped (" + why + ") in '" + ((task != null) ? task.Description : "no task") + "'"
			+ ((error != null) ? (", error: " + error) : string.Empty) + ": started again (" + reason + (starts.Count > 1 ? (", start " + starts.Count + " in a row") : string.Empty) + ")"
			+ (dump ? (" | " + FrozenUnitLog.Dump(labor)) : string.Empty));
		try
		{
			Restart(labor, null, false);
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("StoppedBehaviour: " + labor.name + " could not be started again: " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
			return false;
		}
		Revived++;
		return true;
	}

	// A fresh behaviour tree in place of the old one, as the game makes it when the bricktron starts. The one restart of a
	// bricktron's behaviour: Revive (a stopped tree) and BricktronRecovery.ForceFree (a task that ignores its cancel) both
	// come here. The old tree is halted first, while the task still has its worker, so the task ends as the game ends one
	// (Task.OnFinally: its goal's EndWork, its TaskEnded listeners, the mod's endings); what the halt did not let go of is
	// let go of after it. keepOrder: a player's order queued as the next task that stays the next task (null: the next
	// task is let go of too). keepQueued: the orders queued behind it and a fighter's stance stay (ForceFree); Revive lets
	// go of everything.
	internal static void Restart(Labor labor, Task keepOrder, bool keepQueued)
	{
		bool spawned = false;
		try
		{
			LetGoAndRestart(labor, keepOrder, keepQueued, ref spawned);
		}
		finally
		{
			if (!spawned && labor.Tree != null)
			{
				// Something in the restart threw: the old tree may be halted already, so the bricktron gets its fresh
				// tree all the same rather than none that runs.
				labor.TreeRun = labor.Tree.Spawn();
				labor.ErrorHappened = false;
				labor.enabled = true;
			}
		}
	}

	private static void LetGoAndRestart(Labor labor, Task keepOrder, bool keepQueued, ref bool spawned)
	{
		Task current = labor.CurrentTask;
		bool orderHadWorker = keepOrder != null && keepOrder.Worker != null;
		bool halted = true;
		NodeRun old = labor.TreeRun;
		if (current != null && current.result == TaskResult.Succes && current.Status == TaskProgression.Running)
		{
			// A task's result is Succes until something sets it: one halted mid-way ends cancelled, as the game's abort
			// ends it (no reward or sound of a task done, no next task predicted from it).
			current.result = TaskResult.ProjectCancelledTask;
		}
		if (old != null)
		{
			// A tree that ended on a failure has had its endings run already (Halt does nothing then).
			try
			{
				old.Halt();
			}
			catch (System.Exception ex)
			{
				halted = false;
				Plugin.Log.LogWarning("StoppedBehaviour: " + labor.name + ": the end of its old behaviour failed: " + ex.GetType().Name + ": " + ex.Message);
			}
		}
		bool letGo = LetGo(labor, current);
		if (labor.CurrentTask != current)
		{
			letGo |= LetGo(labor, labor.CurrentTask);
		}
		if (!halted && !letGo && current != null && current.Worker != null)
		{
			// The task's own ending did not run (a task whose goal's EndWork ran has no worker left): what was held
			// until the end of its work (the game's reservations) is let go of as its ending would have.
			labor.signal.WorkEnded.Invoke();
		}
		// The halt's endings may have queued a next task (a prediction): any next task but the kept order is let go of.
		Task pending = labor.PendingTask;
		if (pending != null && pending != keepOrder)
		{
			LetGo(labor, pending);
		}
		// An order whose giver let go of it during the halt is gone.
		Task order = (keepOrder != null && (!orderHadWorker || keepOrder.Worker != null)) ? keepOrder : null;
		labor.CurrentTask = null;
		labor.PendingTask = order;
		if (!keepQueued)
		{
			labor.InstructionQueue.Clear();
			labor.IconQueue.Clear();
		}
		// Also tells the overhead display that the dropped task's icon (and the queued orders' icons) are gone.
		labor.CurrentIconKey = null;
		BricktronRecovery.ReleaseHolds(labor);
		labor.DelayBeforeAvailable = 0f;
		if (!keepQueued || labor.Activity != Activity.Fighting)
		{
			labor.Activity = Activity.Idle;
		}
		labor.TreeRun = labor.Tree.Spawn();
		labor.ErrorHappened = false;
		labor.enabled = true;
		spawned = true;
		Errors.Remove(labor);
		Seen.Remove(labor);
		if (order == null)
		{
			// Its queued orders and tasks were let go of just now: a wait for an order is a wait for one it no longer
			// has. A kept order is still waited for.
			EndWait(labor, WaitsWithoutOrder(labor));
		}
		LocomotionRecovery.ResetLegs(labor, "behaviour started again");
	}

	// A task the bricktron no longer works on: its goal no longer counts the bricktron as its worker. A task its goal has
	// already let go of (Goal.UnassignWorker, also through the goal's EndWork when the task ended) has no worker left.
	// True when the goal let go of it here.
	private static bool LetGo(Labor labor, Task task)
	{
		if (task == null || task.Worker == null || task.Worker != labor || task.Giver == null)
		{
			return false;
		}
		try
		{
			Goal goal = task.Giver.GetComponent<Goal>();
			if (goal != null)
			{
				goal.UnassignWorker(task);
				return true;
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("StoppedBehaviour: letting go of '" + task.Description + "' failed: " + ex.Message);
		}
		return false;
	}

	// Whether the bricktron's behaviour has stopped and this watch starts it again (with its wait between starts): other
	// restarts leave it to the watch.
	internal static bool WillRevive(Labor labor)
	{
		return Watched(labor) && Why(labor) != null;
	}

	// Host: a bricktron that waits for a player's order it no longer has stops waiting, as the end of the order would
	// have ended the wait. True when it waited so.
	internal static bool EndLostWait(Labor labor)
	{
		return EndWait(labor, WaitsForLostOrder(labor));
	}

	private static bool EndWait(Labor labor, bool lost)
	{
		Ordered.Remove(labor);
		if (!lost)
		{
			return false;
		}
		AutonomyStatus before = labor.Autonomy;
		labor.Autonomy = before.OnTaskEnded;
		LostWaitsEnded++;
		return true;
	}

	// Host, BricktronRecovery's check (once a second): a player's bricktron that has been stopped, or has waited for a
	// lost order, for a while is put right.
	internal static void Check(Labor labor, float now)
	{
		if (!Watched(labor))
		{
			return;
		}
		string why = Why(labor);
		bool lost = why == null && WaitsForLostOrder(labor);
		if (why == null && !lost)
		{
			Seen.Remove(labor);
			if (Ordered.Count != 0 && !Waits(labor))
			{
				// No longer waits: the order ended (or was never waited for); a later wait needs a new order.
				Ordered.Remove(labor);
			}
			if (labor.enabled && Errors.Count != 0)
			{
				// Switched on again by the game (it does not clear its error mark): that error is over.
				Errors.Remove(labor);
			}
			return;
		}
		if (!Seen.TryGetValue(labor, out float since))
		{
			Seen[labor] = now;
			return;
		}
		int starts = (why != null && Recent.TryGetValue(labor, out Starts recent) && !RecoveryRules.StartsForgotten(recent.Last, now)) ? recent.Count : 0;
		if (!RecoveryRules.PutRightNow(why != null, since, now, starts))
		{
			return;
		}
		Seen.Remove(labor);
		string waited = Mathf.RoundToInt(now - since) + " s";
		if (why != null)
		{
			Revive(labor, "it stood so for " + waited);
			return;
		}
		AutonomyStatus before = labor.Autonomy;
		if (EndLostWait(labor))
		{
			Plugin.Log.LogInfo("StoppedBehaviour: " + labor.name + " waited " + waited + " for a player's order it no longer has (" + before.Id + ", no task, no next task): no longer waits (now " + labor.Autonomy.Id + ")");
		}
	}

	// Host: the game's clock switched the bricktron's behaviour off for an error. Written to the BepInEx log (the game
	// writes it to its own brix.log only), with the stack trace and the task.
	internal static void ErrorStopped(Labor labor, System.Exception error)
	{
		if (!NetworkServer.active || labor == null || labor.faction == null || labor.faction.isAI || error == null)
		{
			return;
		}
		Task task = labor.CurrentTask;
		string text = error.GetType().Name + ": " + error.Message;
		Errors[labor] = text;
		float now = Time.unscaledTime;
		if (ErrorLines.TryGetValue(labor, out float last) && !FrozenUnitRules.Repeat(last, now))
		{
			return;
		}
		ErrorLines[labor] = now;
		Plugin.Log.LogWarning("StoppedBehaviour: " + labor.name + "'s behaviour was switched off by an error in '" + ((task != null) ? task.Description : "no task") + "' (" + labor.Activity + ", " + ((labor.Autonomy != null) ? labor.Autonomy.Id.ToString() : "-") + "): " + text + "\n" + error.StackTrace);
	}

	private static string Describe(System.Exception error)
	{
		if (error == null)
		{
			return "no reason given";
		}
		if (error is Exceptions.WorkFailedException failed && failed.Problem != null && failed.Problem.thought != null)
		{
			return error.GetType().Name + ", " + failed.Problem.thought.GetLabel();
		}
		return string.IsNullOrEmpty(error.Message) ? error.GetType().Name : (error.GetType().Name + ": " + error.Message);
	}

	// Entries of bricktrons that are gone (the pool reuses the objects).
	internal static void Prune()
	{
		if (Errors.Count + Seen.Count + ErrorLines.Count + Recent.Count + Ordered.Count == 0)
		{
			return;
		}
		Ordered.RemoveWhere((Labor labor) => labor == null || labor.IsNullOrReleased());
		Drop(Errors);
		Drop(Seen);
		Drop(ErrorLines);
		Drop(Recent);
	}

	private static void Drop<T>(Dictionary<Labor, T> map)
	{
		Gone.Clear();
		foreach (Labor labor in map.Keys)
		{
			if (labor == null || labor.IsNullOrReleased())
			{
				Gone.Add(labor);
			}
		}
		foreach (Labor labor in Gone)
		{
			map.Remove(labor);
		}
		Gone.Clear();
	}
}

// The game's clock switched a bricktron's behaviour off for an error: written to the log, kept for its start.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
[HarmonyPatch(typeof(Brix.Game.Components.Behavior), "OnFixedUpdateError")]
internal static class StoppedBehaviourErrorPatch
{
	private static void Postfix(Brix.Game.Components.Behavior __instance, System.Exception e)
	{
		if (!(__instance is Labor labor))
		{
			return;
		}
		try
		{
			StoppedBehaviour.ErrorStopped(labor, e);
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("StoppedBehaviour: " + ex.Message);
		}
	}
}

// A player's order to a bricktron whose behaviour has stopped starts it again first, so the order is carried out.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.SendOrder))]
internal static class StoppedBehaviourOrderPatch
{
	[HarmonyPriority(Priority.First)]
	private static void Prefix(Labor __instance, Labor.DecisionSource source)
	{
		if (source != Labor.DecisionSource.User)
		{
			return;
		}
		try
		{
			// Started again first: the start lets go of what it waited for, not of this order.
			StoppedBehaviour.Revive(__instance, "the player gave it an order");
			StoppedBehaviour.OrderGiven(__instance);
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("StoppedBehaviour: " + ex.Message);
		}
	}
}

// The end of a player's order ends the bricktron's wait for it: it no longer counts as ordered.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
[HarmonyPatch(typeof(Labor), "OnTaskEnded")]
internal static class StoppedBehaviourTaskEndedPatch
{
	private static void Postfix(Labor __instance)
	{
		StoppedBehaviour.TaskEnded(__instance);
	}
}
