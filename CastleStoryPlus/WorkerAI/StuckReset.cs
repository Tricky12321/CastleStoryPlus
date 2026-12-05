using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Failsafe for a worker that hangs in a task: one that has not moved for [StuckReset] Seconds (10) in a task that is
// a walk (going to, picking up from, running or walking towards something), or for LongSeconds (60) in any other
// task, has the task cancelled and puts down what it carries where it stands, then looks for work (or follows a
// waiting order) afresh. Workshop workers (who stand at their station) and fighters are left alone. Each reset is
// written to the log. Host only.
// The watch is kept per task goal (the blueprint, dig voxel, tree... the task was made from), not per task object (#143): a
// worker that cannot get to its task fails and takes a new task for the same goal again and again, standing where it
// is, and each new task started the watch afresh, so it never fired. Only a task that failed carries the watch over
// to the next one; a task done starts it afresh (a builder storing kind after kind into one blueprint). Short gaps
// between those tasks (no task for up to RecoveryRules.TaskGapSeconds) keep the watch; a reset that ends such a run
// marks the goal unreachable (UnreachableTasks), so the worker takes other work. A player's order to the worker starts
// the watch afresh.
// A task that ignores the cancel (a step of it that does not listen for it, so the worker stood next to a weapon stand
// for 15 minutes, every cancel, order and reset passing it by) is dropped by force: the worker's behaviour is restarted
// (BricktronRecovery.ForceFree) once the worker has stood still [StuckReset] HardSeconds (30) on a task that was
// cancelled and stayed, and when a player's order has waited RecoveryRules.OrderBlockedSeconds behind a task that can be
// interrupted but did not take the cancel the order goes on at once (the order replaces the stuck task).
[Feature(Features.StuckReset, Features.StuckResetInfo)]
internal sealed class StuckReset : MonoBehaviour
{
	private const float CheckSeconds = 1f;

	// Moving less than this (blocks) counts as standing still.
	private const float MoveTolerance = 0.5f;

	private sealed class Watch
	{
		public Vector3 Anchor;

		public float Since;

		// The task's goal (or target, or the task itself when it has neither).
		public object Key;

		public Task Task;

		// More than one task on the same goal stood still in, each one before the current having failed.
		public bool SeveralTasks;

		// One of those failed tasks failed on its walk (a way that cannot be found or followed).
		public bool WalkFailed;

		// When the worker last had a task (gaps between tasks of a retry loop keep the watch).
		public float LastSeen;
	}

	private static ConfigEntry<float> _seconds;

	private static ConfigEntry<float> _longSeconds;

	private static ConfigEntry<float> _hardSeconds;

	private static ConfigEntry<float> _idleSeconds;

	// Idle watch: since when a free worker has had no task, and the minute's count for the log.
	private static readonly Dictionary<Labor, float> IdleSince = new Dictionary<Labor, float>();

	private static int _idleResets;

	private static float _idleLongest;

	private static float _idleReportAt;

	// DevTools tests: the limit for a task that ignores the cancel, in place of the setting (negative: the setting).
	internal static float HardSecondsOverride = -1f;

	// A task this failsafe cancelled, with where its worker stood and since when.
	private sealed class Cancelled
	{
		public Task Task;

		public Vector3 Anchor;

		public float Since;
	}

	// A player's order that waits as the worker's next task behind its current task.
	private sealed class OrderWait
	{
		public Task Task;

		public Vector3 Anchor;

		public float Since;
	}

	private static readonly Dictionary<Labor, Cancelled> Stubborn = new Dictionary<Labor, Cancelled>();

	private static readonly Dictionary<Labor, OrderWait> Orders = new Dictionary<Labor, OrderWait>();

	private static readonly Dictionary<Labor, Watch> Watches = new Dictionary<Labor, Watch>();

	private readonly List<Labor> _labors = new List<Labor>();

	private float _next;

	private static void Enable()
	{
		_seconds = Plugin.Cfg.Bind("StuckReset", "Seconds", 10f, new ConfigDescription("A worker that has not moved this long in a walking task has the task cancelled and puts down what it carries (0: off).", new AcceptableValueRange<float>(0f, 120f)));
		_longSeconds = Plugin.Cfg.Bind("StuckReset", "LongSeconds", 60f, new ConfigDescription("The same for any other task (building, digging...), which may stand still longer (0: off).", new AcceptableValueRange<float>(0f, 600f)));
		_idleSeconds = Plugin.Cfg.Bind("StuckReset", "IdleSeconds", 30f, new ConfigDescription("A free worker (not fighting, not at a workshop, not held by an order) that has had no task this long has its search for work restarted; once a minute the log says how many and the longest wait (0: off).", new AcceptableValueRange<float>(0f, 600f)));
		_hardSeconds = Plugin.Cfg.Bind("StuckReset", "HardSeconds", RecoveryRules.DefaultHardSeconds, new ConfigDescription("A worker that has not moved this long on a task this failsafe cancelled, that stays its task all the same (a step that does not listen for the cancel), has the task dropped by force and its behaviour restarted (0: off).", new AcceptableValueRange<float>(0f, 600f)));
		GameSession.OnLeave(() =>
		{
			Watches.Clear();
			Stubborn.Clear();
			Orders.Clear();
			IdleSince.Clear();
		});
		Plugin.Root.AddComponent<StuckReset>();
	}

	private void Update()
	{
		if (!NetworkServer.active || Time.time < _next)
		{
			return;
		}
		_next = Time.time + CheckSeconds;
		Live<Labor>.Active(_labors);
		foreach (Labor labor in _labors)
		{
			try
			{
				Check(labor);
				CheckIdle(labor);
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("StuckReset: " + ex.Message);
				Watches.Remove(labor);
			}
		}
	}

	// A free worker standing without a task for IdleSeconds: its behaviour starts afresh (as when the game makes it),
	// so it looks for work at full pace again. Many tasks and a worker idle a minute or two was seen in play.
	private static void CheckIdle(Labor labor)
	{
		if (Time.time >= _idleReportAt)
		{
			if (_idleResets > 0)
			{
				Plugin.Log.LogInfo("StuckReset: " + _idleResets + " idle worker(s) restarted in the last minute, longest wait " + Mathf.RoundToInt(_idleLongest) + " s");
			}
			_idleResets = 0;
			_idleLongest = 0f;
			_idleReportAt = Time.time + 60f;
		}
		float limit = _idleSeconds.Value;
		AutonomyStatus autonomy = labor.Autonomy;
		bool free = limit > 0f && labor != null && !labor.IsPhasedOut && labor.Operable == null && labor.CurrentTask == null && labor.PendingTask == null && labor.Activity != Activity.Fighting && Watched(labor) && !HoldAfterOrder.IsHeld(labor) && (autonomy == null || autonomy.Id == AutonomyStatus.Ids.freeAgent);
		if (!free)
		{
			IdleSince.Remove(labor);
			return;
		}
		if (!IdleSince.TryGetValue(labor, out float since))
		{
			IdleSince[labor] = Time.time;
			return;
		}
		float waited = Time.time - since;
		if (waited < limit)
		{
			return;
		}
		IdleSince[labor] = Time.time;
		IdleSearchBackoff.Forget(labor);
		if (BricktronRecovery.Restart(labor))
		{
			_idleResets++;
			_idleLongest = Mathf.Max(_idleLongest, waited);
		}
	}

	// A player's order: the watch starts afresh.
	internal static void Forget(Labor labor)
	{
		Watches.Remove(labor);
		Stubborn.Remove(labor);
		Orders.Remove(labor);
	}

	private static float HardSeconds => (HardSecondsOverride >= 0f) ? HardSecondsOverride : _hardSeconds.Value;

	// A task that ignores the cancel for HardSeconds, and a player's order held up by one: true when the worker's task was
	// dropped (nothing else is checked then).
	private static bool DropIgnoredTask(Labor labor, Task task, Vector3 at)
	{
		if (Stubborn.TryGetValue(labor, out Cancelled stuck))
		{
			if (stuck.Task != task || Moved(stuck.Anchor, at))
			{
				Stubborn.Remove(labor);
			}
			else if (RecoveryRules.CancelIgnored(Time.time - stuck.Since, HardSeconds))
			{
				Stubborn.Remove(labor);
				Watches.Remove(labor);
				Orders.Remove(labor);
				return BricktronRecovery.ForceFree(labor, "stood still " + Mathf.RoundToInt(Time.time - stuck.Since) + " s on a cancelled task", false);
			}
		}
		if (labor.PendingTask == null || !task.CanInterrupt)
		{
			Orders.Remove(labor);
			return false;
		}
		if (!Orders.TryGetValue(labor, out OrderWait order) || order.Task != task || Moved(order.Anchor, at))
		{
			Orders[labor] = new OrderWait { Task = task, Anchor = at, Since = Time.time };
			return false;
		}
		if (!RecoveryRules.OrderBlocked(task.CanInterrupt, Time.time - order.Since))
		{
			return false;
		}
		Orders.Remove(labor);
		Watches.Remove(labor);
		return BricktronRecovery.ForceFree(labor, "the order '" + labor.PendingTask.Description + "' waited " + Mathf.RoundToInt(Time.time - order.Since) + " s behind it", true);
	}

	private static void Check(Labor labor)
	{
		// A worker digging out of a pit or in LoadRelief's store sequence is left alone: both have limits of their own.
		if (labor == null || labor.IsPhasedOut || labor.Operable != null || labor.Activity == Activity.Fighting || !Watched(labor) || StuckEscape.IsEscaping(labor) || (Plugin.IsEnabled(Features.LoadRelief) && LoadRelief.IsStoring(labor.CurrentTask)))
		{
			Watches.Remove(labor);
			Stubborn.Remove(labor);
			Orders.Remove(labor);
			return;
		}
		Task task = labor.CurrentTask;
		Vector3 at = labor.transform.position;
		Watches.TryGetValue(labor, out Watch watch);
		if (task == null)
		{
			// Between two tasks: a short gap keeps the watch (a retry loop), a longer one (the worker idles) ends it.
			if (watch != null && (RecoveryRules.GapEndsWatch(watch.LastSeen, Time.time) || Moved(watch, at)))
			{
				Watches.Remove(labor);
			}
			return;
		}
		if (DropIgnoredTask(labor, task, at))
		{
			return;
		}
		object key = KeyOf(task);
		if (watch == null || watch.Key != key || Moved(watch, at))
		{
			Watches[labor] = new Watch { Anchor = at, Since = Time.time, Key = key, Task = task, LastSeen = Time.time };
			return;
		}
		watch.LastSeen = Time.time;
		if (watch.Task != task)
		{
			if (Succeeded(watch.Task))
			{
				// The task before was done: work goes on (a builder storing kind after kind into one blueprint), so
				// the watch starts afresh with the new task.
				Watches[labor] = new Watch { Anchor = at, Since = Time.time, Key = key, Task = task, LastSeen = Time.time };
				return;
			}
			watch.WalkFailed |= WalkFailed(watch.Task);
			watch.Task = task;
			watch.SeveralTasks = true;
		}
		float limit = RecoveryRules.StuckLimit(IsWalk(task), watch.SeveralTasks, _seconds.Value, _longSeconds.Value);
		if (limit <= 0f || Time.time - watch.Since < limit)
		{
			return;
		}
		Plugin.Log.LogInfo("StuckReset: " + labor.name + " stood still " + Mathf.RoundToInt(Time.time - watch.Since) + " s at " + Mathf.FloorToInt(at.x) + "," + Mathf.FloorToInt(at.y) + "," + Mathf.FloorToInt(at.z) + " in '" + task.Description + "'" + (watch.SeveralTasks ? " (tried again and again)" : string.Empty) + (labor.recepteur.IsEmpty() ? string.Empty : (" carrying " + labor.recepteur.ContentString())) + ": task cancelled, load put down");
		Watches.Remove(labor);
		if (watch.SeveralTasks && Plugin.IsEnabled(Features.UnreachableTasks))
		{
			// The worker kept going back to a task it never got to: it is passed by for a while. A blueprint whose
			// tasks failed for another reason (no material to be found) is not drawn unreachable.
			Goal goal = (key is GameObject giver && !giver.IsNullOrReleased()) ? giver.GetComponent<Goal>() : null;
			if (goal != null && RecoveryRules.MarksStoodStillGoal(watch.WalkFailed || WalkFailed(task), goal is BuildGoal))
			{
				UnreachableTasks.MarkWalkFailed(goal, "stood still " + Mathf.RoundToInt(Time.time - watch.Since) + " s trying it again and again (" + labor.name + ")", labor);
			}
		}
		if (!Stubborn.TryGetValue(labor, out Cancelled again) || again.Task != task)
		{
			Stubborn[labor] = new Cancelled { Task = task, Anchor = at, Since = watch.Since };
		}
		labor.AbortWorkSignal.Invoke(TaskResult.ProjectCancelledTask);
		// Never on a stair, a climb or a quarry's floor: the worker keeps it there.
		if (!labor.recepteur.IsEmpty() && LoadRelief.CanDropHere(labor))
		{
			labor.recepteur.DropAll();
		}
	}

	// A task that ended done (not failed, cancelled or still running).
	private static bool Succeeded(Task task)
	{
		return task != null && task.Status == TaskProgression.Finished && task.result == TaskResult.Succes;
	}

	private static bool WalkFailed(Task task)
	{
		return task != null && (task.result == TaskResult.PathFailed || task.result == TaskResult.CouldNotReach);
	}

	private static bool Moved(Watch watch, Vector3 at)
	{
		return Moved(watch.Anchor, at);
	}

	private static bool Moved(Vector3 anchor, Vector3 at)
	{
		return (at - anchor).sqrMagnitude > MoveTolerance * MoveTolerance;
	}

	// What a task is for: the goal it was made from (a blueprint, a dig voxel, a tree...), else the task itself. Tasks
	// given by a project or the idle round (no goal: wander, store, wait) are watched one by one, as before.
	private static object KeyOf(Task task)
	{
		GameObject giver = task.Giver;
		if (!giver.IsNullOrReleased() && giver.GetComponent<Goal>() != null)
		{
			return giver;
		}
		return task;
	}

	// The player's workers only.
	private static bool Watched(Labor labor)
	{
		Faction faction = Faction.GetFaction(labor.gameObject);
		return faction != null && !faction.isAI;
	}

	private static bool IsWalk(Task task)
	{
		string name = task.Description ?? string.Empty;
		return name.StartsWith("Go") || name.StartsWith("Run") || name.StartsWith("Walk");
	}
}
