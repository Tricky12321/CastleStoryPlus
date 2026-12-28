using System.Collections.Generic;
using Brix.Components;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.External.Factories;
using Brix.Lifecycle.Pooling;
using Brix.Network;
using Brix.UI.Icons;
using CastleStoryPlus.Army;
using CastleStoryPlus.Combat;
using CastleStoryPlus.Core;
using CastleStoryPlus.Upgrades;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Gets a bricktron out of work it cannot do (issue #121). Three ways in:
// - "Reset bricktrons" (the in-game settings sidebar, #142, and the Castle Story Plus settings page): every bricktron
//   of the player's team lets go of its
//   task, its queued task, its reservations and its wait for an order, and looks for work afresh. What it carries stays
//   in its hands, a bricktron put on a task stays on it, unless that task has no work for it (then it is free to help
//   elsewhere, as a worker that has none always was). The host does it; a client's button sends a command (message
//   214) and the host resets the sender's own team only. Asked for while the game is paused (the Escape menu pauses a
//   single player game), the reset waits until the game runs again: the workers' behaviour does not run while paused,
//   so a task let go of then was only half let go of (#142). A worker marked as fighting is reset too, and legs that
//   cannot move are put back on their feet (LocomotionRecovery, #156). Soldiers are reset too (#255): an order or
//   fight they hang in is let go of and their legs put back on their feet, their stance stays. The host's handler of
//   the command is kept registered whichever of the level and the network server starts first, and the command is
//   written to the log on both sides. A bricktron whose behaviour has stopped for good (switched off by an error, or
//   ended on a failure nothing caught) is started again first (StoppedBehaviour, #274: the reset let go of the task of
//   such a builder and set it free, but nothing ran its next step, so it stood frozen through every reset), and one that
//   waits for a player's order it no longer has stops waiting.
// - A player's "shoot at" order (an archer told to aim at a place or a thing) that has not ended after
//   RecoveryRules.ShootOrderSeconds is ended (#255): the order waits for its arrow, and an aim that ended without a
//   shot and without a failure (the bow lowered, the turn on the spot not matched) left it waiting for good; while it
//   waits, the instinct does not send the archer to fight (PlayerOrdersFirst), so it stood frozen.
// - A loop of failed tasks: a worker whose tasks fail again and again (a block no one can get to, a build that has run
//   out of planks, an item that fell off the map) lets go of what it holds, and when the loop comes back within two
//   minutes it waits longer before it looks again. A worker locked to a task goes free (it stays a member of the task, so
//   it comes back when the task has work again, as a worker helping other tasks always did): the game only skipped the
//   failed task for a moment, and a locked worker tried it again for ever. A locked worker that stands without any task
//   (the failure came before a task was made, so nothing is counted) is freed by the reset button.
// - A task whose target is gone: a log that rolled off the map (below the world) is taken out of the game, a destroyed
//   target ends the task, so the worker does not walk to it for ever.
// A player's order to a worker ends its run of failed tasks (and a loop found but not yet handled), so the loop's
// handling never throws out the order (#143).
// - A task that ignores being cancelled (ForceFree): the game ends a task by a signal that only some steps of the task
//   listen for, so a task stuck in a step that does not (a worker that stood next to a weapon stand for 15 minutes) kept
//   its worker through every cancel, a player's order and the reset. The worker's behaviour is restarted and the task
//   dropped, with its reservations: by the reset and the failsafe of a destroyed target (when the task is still there
//   RecoveryRules.ResetGraceSeconds after and the worker has not moved), by StuckReset (a cancelled task that stays) and by a player's order that
//   waits behind a task that can be interrupted.
// Host only; the player's workers (builders and the like), never soldiers or members of a raid.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
internal sealed class BricktronRecovery : MonoBehaviour
{
	private const short ResetMessage = 214;

	private const float CheckSeconds = 1f;

	private const float VoidSeconds = 3f;

	private sealed class ResetNetMessage : MessageBase
	{
	}

	private static readonly NetworkMessageDelegate ResetHandler = Multiplayer.ModMessages.Guard("StuckReset", ResetReceived);

	// The failed tasks in a row of one worker on one task area or goal.
	private sealed class Run
	{
		public object Key;

		public readonly List<float> Times = new List<float>();
	}

	private static readonly Dictionary<Labor, Run> Failures = new Dictionary<Labor, Run>();


	// A worker whose task target looked destroyed at the last check (it must look so twice).
	private static readonly Dictionary<Labor, Task> GoneSeen = new Dictionary<Labor, Task>();

	private static readonly Dictionary<Labor, float> LastLoop = new Dictionary<Labor, float>();

	// Workers a loop was found for, handled in Update (not while their task is ending).
	private static readonly List<KeyValuePair<Labor, bool>> Loops = new List<KeyValuePair<Labor, bool>>();

	// When each team asked for a reset last (host, the clients' commands).
	private static readonly Dictionary<Faction, float> LastReset = new Dictionary<Faction, float>();

	// Teams whose reset was asked for while the game was paused (host): reset once it runs again.
	private static readonly HashSet<Faction> PendingResets = new HashSet<Faction>();

	// The task each worker was cancelled on (the reset, a destroyed target), where the worker stood and since when: still
	// its task after RecoveryRules.ResetGraceSeconds without moving, it ignored the cancel. A worker that moves (a walk,
	// a climb, a fall that ends) starts the wait afresh, so a step that is only slow to end is not cut off.
	private sealed class CancelWatch
	{
		public Task Task;

		public float Since;

		public Vector3 Anchor;
	}

	private const float StillMeters = 0.5f;

	private static readonly Dictionary<Labor, CancelWatch> Cancelled = new Dictionary<Labor, CancelWatch>();

	// How many tasks were dropped by force (DevTools tests, the log).
	internal static int Forced;

	// What the last reset asked for from this game did (the settings sidebar button's tooltip).
	internal static string LastResult;

	// How many teams wait for the game to run again to be reset (DevTools tests).
	internal static int PendingResetCount => PendingResets.Count;

	private readonly List<Labor> _labors = new List<Labor>();

	private float _next;

	private static void Enable()
	{
		GameSession.OnLeave(() =>
		{
			Failures.Clear();
			LastLoop.Clear();
			GoneSeen.Clear();
			Cancelled.Clear();
			Loops.Clear();
			LastReset.Clear();
			PendingResets.Clear();
			LastResult = null;
		});
		// The in-game settings sidebar (#142): the Escape menu, where the button was first, pauses a single player game.
		GameUi.GameMenuItems.Extend((GameUi.GameMenuModel menu) =>
		{
			GameUi.UiSection section = menu.Settings.SectionAfter("buildtasks", "bricktrons", () => "Bricktrons");
			section.Add(new GameUi.UiButton
			{
				Id = "resetBricktrons",
				Label = () => "Reset bricktrons",
				Icon = () => GameUi.GameUiState.Icon(IconKeys.UI_Reset),
				Tooltip = () => "Every bricktron of your team lets go of its task, queued task and reservations and looks for work afresh (what it carries stays in its hands); soldiers let go of the order or fight they hang in. Use it when bricktrons stand frozen." + (string.IsNullOrEmpty(LastResult) ? string.Empty : "\n" + LastResult),
				OnClick = (bool shift, bool ctrl) => LastResult = Request()
			});
		});
		GameSession.OnLevelReady(LevelReady);
		Plugin.Root.AddComponent<BricktronRecovery>();
	}

	private static void LevelReady()
	{
		if (NetworkServer.active)
		{
			NetworkServer.UnregisterHandler(ResetMessage);
			NetworkServer.RegisterHandler(ResetMessage, ResetHandler);
		}
	}

	// Host: the clients' reset command is handled here, also when the network server started (or started again) after
	// the level was ready, and not by ModMessages' handler that ignores it (#255).
	private static void KeepHandler()
	{
		if (NetworkServer.handlers.TryGetValue(ResetMessage, out NetworkMessageDelegate handler) && handler == ResetHandler)
		{
			return;
		}
		NetworkServer.UnregisterHandler(ResetMessage);
		NetworkServer.RegisterHandler(ResetMessage, ResetHandler);
	}

	// ---- the reset

	// The settings page's button. Answers what happened, for the page's text.
	internal static string Request()
	{
		User user = User.LocalUser;
		Faction team = (user != null) ? user.faction : null;
		if (team == null)
		{
			return "No game is running.";
		}
		if (NetworkServer.active)
		{
			if (!RecoveryRules.CanResetNow(Time.timeScale))
			{
				PendingResets.Add(team);
				Plugin.Log.LogInfo("BricktronRecovery: reset of " + team.name + " asked for while paused: done when the game runs again");
				return "The game is paused: your bricktrons are reset as soon as it runs again.";
			}
			return "Reset " + ResetTeam(team) + " bricktrons.";
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null)
		{
			return "Not connected to a host.";
		}
		// A host without the mod (or before it said its version) has no handler: the message would cost it the rest of the packet.
		if (!Multiplayer.PeerMessages.HostKnows(ResetMessage))
		{
			return "The host does not have Castle Story Plus (or has not said its version yet): your bricktrons were not reset.";
		}
		// UNet drops the message when the client is not connected (its error goes to Unity's log only, not BepInEx's).
		if (!client.Send(ResetMessage, new ResetNetMessage()))
		{
			Plugin.Log.LogWarning("BricktronRecovery: the reset of the bricktrons of " + team.name + " could not be sent to the host (connected " + client.isConnected + ")");
			return "Could not reach the host: your bricktrons were not reset.";
		}
		Plugin.Log.LogInfo("BricktronRecovery: asked the host to reset the bricktrons of " + team.name);
		return "Asked the host to reset your bricktrons (the host needs the StuckReset feature on).";
	}

	// Host: a client's button. Only the sender's own team is reset.
	private static void ResetReceived(NetworkMessage netMsg)
	{
		if (!NetworkServer.active)
		{
			return;
		}
		Faction team = Multiplayer.ConnectionTeams.TeamOf(netMsg.conn);
		float last = (team != null && LastReset.TryGetValue(team, out float at)) ? at : -1f;
		string from = "connection " + ((netMsg.conn != null) ? netMsg.conn.connectionId.ToString() : "?");
		if (!RecoveryRules.AcceptResetCommand(team != null, last, Time.time))
		{
			Plugin.Log.LogInfo("BricktronRecovery: a reset asked for by " + from + " ignored (" + ((team == null) ? "no team found for it" : "asked again too soon") + ")");
			return;
		}
		LastReset[team] = Time.time;
		Plugin.Log.LogInfo("BricktronRecovery: " + from + " asked for a reset of the bricktrons of " + team.name);
		if (!RecoveryRules.CanResetNow(Time.timeScale))
		{
			PendingResets.Add(team);
			return;
		}
		ResetTeam(team);
	}

	// Host: the resets asked for while the game was paused, on the first frame it runs again.
	private static void RunPendingResets()
	{
		if (PendingResets.Count == 0 || !RecoveryRules.CanResetNow(Time.timeScale))
		{
			return;
		}
		List<Faction> teams = new List<Faction>(PendingResets);
		PendingResets.Clear();
		foreach (Faction team in teams)
		{
			if (team == null)
			{
				continue;
			}
			int count = ResetTeam(team);
			if (User.LocalUser != null && User.LocalUser.faction == team)
			{
				LastResult = "Reset " + count + " bricktrons.";
			}
		}
	}

	// A player's order to the worker: its run of failed tasks and a loop found but not handled yet are dropped, so the
	// loop's handling does not let go of the order, and the stuck watch starts afresh (#143).
	internal static void OrderGiven(Labor labor)
	{
		if (!NetworkServer.active || labor == null)
		{
			return;
		}
		Failures.Remove(labor);
		Loops.RemoveAll((KeyValuePair<Labor, bool> loop) => loop.Key == labor);
		StuckReset.Forget(labor);
	}

	// Host: how many bricktrons of the team were reset.
	internal static int ResetTeam(Faction team)
	{
		List<Labor> labors = new List<Labor>();
		Live<Labor>.Active(labors);
		int count = 0;
		foreach (Labor labor in labors)
		{
			if (labor == null || labor.faction != team)
			{
				continue;
			}
			Forget(labor);
			try
			{
				if (Unstick(labor) || UnstickSoldier(labor))
				{
					count++;
				}
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("BricktronRecovery: " + labor.name + ": " + ex.Message);
			}
		}
		Plugin.Log.LogInfo("BricktronRecovery: reset of " + count + " bricktrons of " + team.name);
		return count;
	}

	// Host: the reset of one worker as the reset button does it, except that a worker the player put on a task stays
	// locked to it (IdleWatchdog: the player's crews are the player's). True when it was reset.
	internal static bool ResetOne(Labor labor)
	{
		if (!NetworkServer.active || labor == null)
		{
			return false;
		}
		Forget(labor);
		return Unstick(labor, free: false);
	}

	private static void Forget(Labor labor)
	{
		Failures.Remove(labor);
		LastLoop.Remove(labor);
		GoneSeen.Remove(labor);
	}

	// A worker of the player's: not a soldier (their tasks fail when the enemy dies or runs off, and they belong to a raid
	// task), not a member of a raid.
	internal static bool Eligible(Labor labor)
	{
		if (labor.IsNullOrReleased() || labor.faction == null || labor.faction.isAI || labor.Project is RaidProject2)
		{
			return false;
		}
		Profession profession = (labor.Occupation != null) ? labor.Occupation.GetProfession() : null;
		return profession != null && profession.IsWorker();
	}

	// The reset of one worker. A worker marked as fighting is reset too (#156): a builder only fights on the player's
	// order, and one left marked as fighting without a fight neither looks for work nor was touched by the reset. Its
	// legs are put back on their feet when they cannot move (LocomotionRecovery), so the next task does not wait for
	// them for good.
	private static bool Unstick(Labor labor, bool free = true)
	{
		if (!Eligible(labor) || labor.IsPhasedOut)
		{
			return false;
		}
		StoppedBehaviour.Revive(labor, "reset");
		LetGo(labor);
		if (free)
		{
			Free(labor);
		}
		if (labor.Activity == Activity.Fighting)
		{
			labor.Activity = Activity.Idle;
		}
		LocomotionRecovery.ResetLegs(labor, "reset");
		return true;
	}

	// A soldier of the player's (#255; soldiers were left out, so one that hung in an order stayed frozen until the game
	// was loaded again): its queued order and its order or fight are let go of, and legs that cannot move are put back on
	// their feet. Its stance (holding its position, waiting for orders) stays: the end of the order moves it on as the
	// end of any order does, and one left waiting for an order without any goes back to its instinct the same way.
	private static bool UnstickSoldier(Labor labor)
	{
		if (!IsPlayersSoldier(labor) || labor.IsPhasedOut)
		{
			return false;
		}
		StoppedBehaviour.Revive(labor, "reset");
		labor.PendingTask = null;
		HoldAfterOrder.Release(labor);
		PlayerOrdersFirst.Forget(labor);
		if (labor.CurrentTask != null && labor.Operable == null)
		{
			labor.AbortWorkSignal.Invoke(TaskResult.ProjectCancelledTask);
		}
		else if (labor.CurrentTask == null && labor.Autonomy != null && (labor.Autonomy.Id == AutonomyStatus.Ids.waitForOrder || labor.Autonomy.Id == AutonomyStatus.Ids.waitForOrderDefensive))
		{
			labor.Autonomy = labor.Autonomy.OnTaskEnded;
		}
		LocomotionRecovery.ResetLegs(labor, "reset");
		return true;
	}

	// A bricktron of a player's that is not a worker (a soldier).
	internal static bool IsPlayersSoldier(Labor labor)
	{
		if (labor.IsNullOrReleased() || labor.faction == null || labor.faction.isAI)
		{
			return false;
		}
		Profession profession = (labor.Occupation != null) ? labor.Occupation.GetProfession() : null;
		return profession != null && !profession.IsWorker();
	}

	// A locked worker goes free but stays a member of its task (the task's work brings it back, as with the game's
	// helping of other tasks); a worker holding its position keeps to it.
	private static void Free(Labor labor)
	{
		if (labor.Autonomy == AutonomyStatus.HoldingPosition || labor.Operable != null)
		{
			return;
		}
		labor.Autonomy = AutonomyStatus.FreeAgent;
	}

	// The worker's task, queued task, reservations and wait for an order are let go; it looks for work afresh.
	private static void LetGo(Labor labor)
	{
		TaskPrediction.LetGoUnstarted(labor, "reset");
		Task pending = labor.PendingTask;
		if (pending != null)
		{
			Goal goal = (pending.Giver != null) ? pending.Giver.GetComponent<Goal>() : null;
			if (goal != null)
			{
				goal.UnassignWorker(pending);
			}
			labor.PendingTask = null;
		}
		ReleaseHolds(labor);
		if (labor.CurrentTask != null && labor.Operable == null)
		{
			Expect(labor);
			labor.AbortWorkSignal.Invoke(TaskResult.ProjectCancelledTask);
		}
		labor.DelayBeforeAvailable = 0f;
	}

	// What the worker holds on to besides its tasks: its reservations (tasks, resources, chores, kits), the wait after a
	// player's order and a player's order kept through a break-off. Shared with StoppedBehaviour's start of a stopped
	// bricktron.
	internal static void ReleaseHolds(Labor labor)
	{
		TaskReservation.Release(labor);
		ResourceReservation.Release(labor);
#if !ESSENTIALS
		AutoCleanup.Release(labor);
		AutoRepair.Release(labor);
		StockpileConsolidation.Release(labor);
#endif
		KitReservation.Release(labor);
		HoldAfterOrder.Release(labor);
		PlayerOrdersFirst.Forget(labor);
	}

	// A cancel was sent to the worker's task: the task must be gone RecoveryRules.ResetGraceSeconds later.
	internal static void Expect(Labor labor)
	{
		if (labor != null && labor.CurrentTask != null)
		{
			Cancelled[labor] = new CancelWatch { Task = labor.CurrentTask, Since = Time.time, Anchor = labor.transform.position };
		}
	}

	// Host: drops the worker's current task whatever it is stuck in. The behaviour tree of a worker is halted and made
	// again, as the game makes it when it starts (the unit's decisions begin afresh), through StoppedBehaviour.Restart:
	// the task ends as the game ends one, its goal and the worker's reservations are let go, and what the worker carries
	// stays in its hands. keepOrder: the worker's queued task is kept, and becomes its task at once (a queued player's
	// order is kept either way); the orders queued behind it stay either way. A bricktron the player steers by hand is
	// left alone. A worker whose behaviour has stopped is left to StoppedBehaviour's
	// watch, which starts it again with its own wait between starts. True when the task was dropped.
	internal static bool ForceFree(Labor labor, string why, bool keepOrder)
	{
		Task task = (labor != null) ? labor.CurrentTask : null;
		if (task == null || labor.IsNullOrReleased() || labor.IsPhasedOut || labor.Operable != null || labor.Tree == null || StoppedBehaviour.WillRevive(labor) || StoppedBehaviour.Possessed(labor))
		{
			return false;
		}
		// A player's order queued behind the task is kept also when the drop was not for it (it came in after the cancel).
		Task pending = labor.PendingTask;
		bool playersOrder = pending != null && pending.InitialPackage != null && pending.InitialPackage.DecisionSource == Labor.DecisionSource.User;
		Task order = (keepOrder || playersOrder) ? pending : null;
		Cancelled.Remove(labor);
		StoppedBehaviour.Restart(labor, order, true);
		Forced++;
		Plugin.Log.LogInfo("BricktronRecovery: " + labor.name + " ignored the cancel of '" + task.Description + "' (" + why + "): task dropped by force, behaviour restarted" + ((order != null && labor.PendingTask == order) ? ", its order goes on" : string.Empty));
		return true;
	}

	// The tasks cancelled a moment ago that are still there.
	private static void CheckCancelled()
	{
		if (Cancelled.Count == 0)
		{
			return;
		}
		List<Labor> due = null;
		foreach (KeyValuePair<Labor, CancelWatch> entry in Cancelled)
		{
			Labor labor = entry.Key;
			if (labor == null || !labor.gameObject.activeInHierarchy || labor.CurrentTask != entry.Value.Task)
			{
				(due ?? (due = new List<Labor>())).Add(labor);
				continue;
			}
			Vector3 at = labor.transform.position;
			if ((at - entry.Value.Anchor).sqrMagnitude > StillMeters * StillMeters)
			{
				entry.Value.Anchor = at;
				entry.Value.Since = Time.time;
			}
			else if (RecoveryRules.CancelIgnored(Time.time - entry.Value.Since, RecoveryRules.ResetGraceSeconds))
			{
				(due ?? (due = new List<Labor>())).Add(labor);
			}
		}
		if (due == null)
		{
			return;
		}
		foreach (Labor labor in due)
		{
			try
			{
				if (labor != null && Cancelled.TryGetValue(labor, out CancelWatch watch) && labor.CurrentTask == watch.Task)
				{
					ForceFree(labor, "still its task " + RecoveryRules.ResetGraceSeconds + " s after it was cancelled, standing still", false);
				}
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("BricktronRecovery: dropping " + ((labor != null) ? labor.name : "a bricktron") + "'s task by force failed: " + ex.GetType().Name + ": " + ex.Message);
			}
			Cancelled.Remove(labor);
		}
	}

	// ---- a loop of failed tasks

	internal static void TaskEnded(Labor labor, Task task)
	{
		if (!NetworkServer.active || GameTeardown.Active || labor == null || task == null || !Eligible(labor))
		{
			return;
		}
		Labor.DecisionSource source = (task.InitialPackage != null) ? task.InitialPackage.DecisionSource : Labor.DecisionSource.Unspecified;
		if (source != Labor.DecisionSource.Project && source != Labor.DecisionSource.User)
		{
			return;
		}
		// The failures count for one task area or goal: a worker that fails on different tasks is only unlucky.
		object key = KeyOf(task);
		if (!Failures.TryGetValue(labor, out Run run))
		{
			run = new Run();
			Failures[labor] = run;
		}
		if (run.Key != key)
		{
			run.Key = key;
			run.Times.Clear();
		}
		if (!RecoveryRules.RecordOutcome(run.Times, Time.time, IsFailure(task.result)))
		{
			return;
		}
		bool hard = LastLoop.TryGetValue(labor, out float last) && RecoveryRules.Escalates(last, Time.time);
		LastLoop[labor] = Time.time;
		Loops.Add(new KeyValuePair<Labor, bool>(labor, hard));
	}

	private static object KeyOf(Task task)
	{
		GameObject giver = (task.Giver != null) ? task.Giver : task.Target;
		if (giver == null)
		{
			return null;
		}
		Project project = giver.GetComponent<Project>();
		if (project == null)
		{
			Goal goal = giver.GetComponent<Goal>();
			project = (goal != null) ? goal.project : null;
		}
		return (object)project ?? giver;
	}

	private static bool IsFailure(TaskResult result)
	{
		return result == TaskResult.WorkerFailed || result == TaskResult.PathFailed || result == TaskResult.CouldNotReach || result == TaskResult.InvalidSearch || result == TaskResult.BlockedByTransferable;
	}

	private static void HandleLoop(Labor labor, bool hard)
	{
		if (!Eligible(labor) || labor.Activity == Activity.Fighting)
		{
			return;
		}
		string where = (labor.CurrentTask != null) ? labor.CurrentTask.Description : "no task";
		LetGo(labor);
		// The first loop only lets go of the tasks (a worker locked to its task stays on it, the failures may be passing);
		// a loop that comes back within two minutes frees it, still a member of its task.
		if (hard || labor.Autonomy != AutonomyStatus.LockedToOperable)
		{
			Free(labor);
		}
		// A repeated loop waits longer before the next look, so other tasks get their turn.
		labor.DelayBeforeAvailable = hard ? 10f : 3f;
		Plugin.Log.LogInfo("BricktronRecovery: " + labor.name + " failed " + RecoveryRules.FailureLimit + " tasks in a row (" + where + "): tasks let go" + (hard ? ", free to take other work" : string.Empty));
	}

	// ---- a task whose target is gone

	private void Update()
	{
		if (!NetworkServer.active || GameTeardown.Active)
		{
			return;
		}
		KeepHandler();
		RunPendingResets();
		if (Loops.Count > 0)
		{
			List<KeyValuePair<Labor, bool>> loops = new List<KeyValuePair<Labor, bool>>(Loops);
			Loops.Clear();
			foreach (KeyValuePair<Labor, bool> loop in loops)
			{
				try
				{
					HandleLoop(loop.Key, loop.Value);
				}
				catch (System.Exception ex)
				{
					Plugin.Log.LogWarning("BricktronRecovery: " + ex.Message);
				}
			}
		}
		if (Time.time < _next)
		{
			return;
		}
		_next = Time.time + CheckSeconds;
		Live<Labor>.Active(_labors);
		foreach (Labor labor in _labors)
		{
			try
			{
				CheckShootOrder(labor);
				CheckTarget(labor);
				StoppedBehaviour.Check(labor, Time.time);
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("BricktronRecovery: " + ex.Message);
			}
		}
		CheckCancelled();
		Prune();
		StoppedBehaviour.Prune();
		CheckVoidItems();
	}

	// ---- a player's shot that never ends (#255)

	// Host: a player's "shoot at" order that has run for RecoveryRules.ShootOrderSeconds is ended. The order waits for
	// its arrow to be let off or the aim to fail; an aim that ended without either (the bow lowered, a turn on the spot
	// that did not reach its target) left the archer waiting for good, and while a player's order runs the instinct does
	// not send it to fight (PlayerOrdersFirst).
	private static void CheckShootOrder(Labor labor)
	{
		Task task = (labor != null) ? labor.CurrentTask : null;
		if (task == null || task.Status != TaskProgression.Running || task.InitialPackage == null || task.InitialPackage.DecisionSource != Labor.DecisionSource.User)
		{
			return;
		}
		if (task.Description != Order.Combat.ShootAt.Description || labor.IsPhasedOut || labor.faction == null || labor.faction.isAI)
		{
			return;
		}
		if (!RecoveryRules.ShootOrderHung(task.TaskStartedTimestamp, Time.time))
		{
			return;
		}
		Plugin.Log.LogInfo("BricktronRecovery: " + labor.name + "'s shot ordered by the player has not ended after " + Mathf.RoundToInt(Time.time - task.TaskStartedTimestamp) + " s (legs " + LegsState(labor) + "): order ended");
		labor.AbortWorkSignal.Invoke(TaskResult.WorkerFailed);
	}

	private static string LegsState(Labor labor)
	{
		Locomotion4 legs = LocomotionRecovery.LegsOf(labor);
		return (legs != null) ? legs.state.ToString() : "-";
	}

	private static void CheckTarget(Labor labor)
	{
		Task task = (labor != null) ? labor.CurrentTask : null;
		if (task == null || !Eligible(labor) || labor.IsPhasedOut || labor.Operable != null || labor.Activity == Activity.Fighting)
		{
			GoneSeen.Remove(labor);
			return;
		}
		if (task.InitialPackage == null || task.InitialPackage.DecisionSource == Labor.DecisionSource.Character || task.Status != TaskProgression.Running)
		{
			GoneSeen.Remove(labor);
			return;
		}
		GameObject target = (task.Target != null) ? task.Target : task.Giver;
		if ((object)target != null && target != null && RecoveryRules.InVoid(target.transform.position.y))
		{
			// A loose item that fell off the map stays a valid goal for ever: it is taken out of the game.
			Plugin.Log.LogInfo("BricktronRecovery: the target of " + labor.name + "'s '" + task.Description + "' is off the map: taken out, task ended");
			ReleaseVoidItem(target);
			Expect(labor);
			labor.AbortWorkSignal.Invoke(TaskResult.GoalWasRemoved);
			GoneSeen.Remove(labor);
			return;
		}
		// A destroyed target must look so at two checks in a row (a task that ends well destroys its target too).
		if (Destroyed(task.Target) || Destroyed(task.Giver))
		{
			if (GoneSeen.TryGetValue(labor, out Task seen) && seen == task)
			{
				Plugin.Log.LogInfo("BricktronRecovery: " + labor.name + "'s target of '" + task.Description + "' is destroyed: task ended");
				Expect(labor);
				labor.AbortWorkSignal.Invoke(TaskResult.GoalWasRemoved);
				GoneSeen.Remove(labor);
			}
			else
			{
				GoneSeen[labor] = task;
			}
			return;
		}
		GoneSeen.Remove(labor);
	}

	private static bool Destroyed(GameObject target)
	{
		return (object)target != null && target == null;
	}

	// Entries of workers that are gone (the pool reuses the objects).
	private static void Prune()
	{
		if (Failures.Count + LastLoop.Count + GoneSeen.Count + Cancelled.Count == 0)
		{
			return;
		}
		Drop(Failures);
		Drop(LastLoop);
		Drop(GoneSeen);
		Drop(Cancelled);
	}

	private static void Drop<T>(Dictionary<Labor, T> map)
	{
		List<Labor> gone = null;
		foreach (Labor labor in map.Keys)
		{
			if (labor == null || !labor.gameObject.activeInHierarchy)
			{
				(gone ?? (gone = new List<Labor>())).Add(labor);
			}
		}
		if (gone != null)
		{
			foreach (Labor labor in gone)
			{
				map.Remove(labor);
			}
		}
	}

	// ---- items off the map

	private readonly List<Goal> _goals = new List<Goal>();

	private float _nextVoid;

	// The loose items of the clean-up areas that lie below the map are taken out of the game, so every worker and every
	// area drops them (nothing destroyed them: they kept falling and stayed valid tasks).
	private void CheckVoidItems()
	{
		if (Time.time < _nextVoid)
		{
			return;
		}
		_nextVoid = Time.time + VoidSeconds;
		foreach (GameObject go in BrixSingleton<AutoList>.Instance.GetInstances(Groupes.Cleanup))
		{
			Project project = (go != null) ? go.GetComponent<Project>() : null;
			if (project == null || !project.IsStillAlive)
			{
				continue;
			}
			_goals.Clear();
			foreach (IGoalProvider provider in project.GetGoalProviders())
			{
				provider?.GetAll(_goals);
			}
			foreach (Goal goal in _goals)
			{
				if (goal is CleanUpGoal && !goal.IsNullOrReleased() && RecoveryRules.InVoid(goal.transform.position.y))
				{
					Plugin.Log.LogInfo("BricktronRecovery: " + goal.gameObject.name + " lies off the map: taken out of the game");
					ReleaseVoidItem(goal.gameObject);
				}
			}
		}
		_goals.Clear();
	}

	// Takes a loose thing below the map out of the game as the game does with its own: off the network, back to its pool.
	internal static void ReleaseVoidItem(GameObject item)
	{
		if (item == null || item.IsNullOrReleased() || !RecoveryRules.InVoid(item.transform.position.y) || item.GetComponentInParent<Labor>() != null || item.GetComponent<Apparence>() == null)
		{
			return;
		}
		if (NetworkServer.active && item.GetComponent<NetworkIdentity>() != null)
		{
			NetworkServer.UnSpawn(item);
		}
		ObjectPoolSingleton.Release(item);
	}
}

// A task ended: a run of failed ones is a loop.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.OnTaskEnded))]
internal static class BricktronRecoveryEndPatch
{
	private static void Postfix(Labor __instance, Task t)
	{
		BricktronRecovery.TaskEnded(__instance, t);
	}
}

// A player's order to a worker ends its loop of failed tasks (#143).
[Feature(Features.StuckReset, Features.StuckResetInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.SendOrder))]
internal static class BricktronRecoveryOrderPatch
{
	private static void Postfix(Labor __instance, Labor.DecisionSource source)
	{
		if (source != Labor.DecisionSource.User)
		{
			return;
		}
		try
		{
			BricktronRecovery.OrderGiven(__instance);
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("BricktronRecovery: " + ex.Message);
		}
	}
}

// An item that lies below the map is no job for a clean-up area's worker.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
[HarmonyPatch(typeof(CleanUpGoal), nameof(CleanUpGoal.IsMatchFor))]
internal static class BricktronRecoveryVoidItemPatch
{
	private static void Postfix(CleanUpGoal __instance, ref bool __result)
	{
		if (__result && RecoveryRules.InVoid(__instance.transform.position.y))
		{
			__result = false;
		}
	}
}
