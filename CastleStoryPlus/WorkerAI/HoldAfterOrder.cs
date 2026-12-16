using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.InstructionType;
using Brix.Game.Components;
using Brix.Game.Network;
using Brix.UI;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// A bricktron the player gave an order that leaves it carrying something (pick up a pylon, take from a stockpile)
// waits a moment for the player's next order before it goes back to work. The game made a bricktron InstinctOnly
// once a player's order ended (a builder turned FreeAgent again after 3 s, other jobs never), which gave the player
// time to say where to put it down. The mod (FasterWorkers) makes it FreeAgent at once, and idle workers look for
// work every 2 ticks: the bricktron joined a task with the item in its hands (or stored it) before the player could
// give the drop order. Now it does not look for project work for 15 s (HoldRules.CarrySeconds) after such an order, or until its hands
// are empty or the player gives it another order. A bricktron told to dig a voxel waits 10 s (DigSeconds) after the dig,
// carrying something or not, so the player can point it at the next voxel before it goes back to a task (issue #73).
// A bricktron the player moved somewhere (a move order to a spot or onto a building) stays there [WorkerAI]
// MoveHoldSeconds (15, was 60 before #256; 0: until the player's next order) instead of taking a job a moment after it arrived (#211).
// The wait ends early when the player gives the bricktron something else: puts it on a task (also one it is already
// on), on a concrete task (DirectTask), sets its stance (free agent, instinct only, hold position), or resets all
// bricktrons; the wait after a move also ends for all of the player's bricktrons when the player makes a new task
// (marks trees, a quarry, a build task...) or raises a task's priority: bricktrons moved to the forest and then given
// trees to cut stood there for the rest of the minute, on the host and on a client alike; a new order holds it again when that order ends. An order broken off by a task or a reset does not hold,
// nor a move that ends with the bricktron already put on a task. A bricktron taken from the pool again does not wait. The idle group is no release: a
// bricktron moved there keeps waiting. The instinct (fighting) is not held back. Host only (the tasks run on the
// host; a client's orders arrive there as commands), the players' bricktrons.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
internal static class HoldAfterOrder
{
	private static ConfigEntry<float> _moveSeconds;

	// When each held bricktron may look for work again.
	private static readonly Dictionary<Labor, float> Until = new Dictionary<Labor, float>();

	// Why each held bricktron waits (a carry's wait ends with empty hands, a dig's or move's does not).
	private static readonly Dictionary<Labor, HoldRules.Kind> Kinds = new Dictionary<Labor, HoldRules.Kind>();

	private static void Enable()
	{
		_moveSeconds = Plugin.Cfg.Bind("WorkerAI", "MoveHoldSeconds", HoldRules.MoveSeconds, new ConfigDescription("Seconds a bricktron the player moved somewhere stays there before it looks for work again, unless the player gives it another task first (0: until the player's next order).", new AcceptableValueRange<float>(0f, 600f)));
		// 60 was the default before #256: a config still holding it is moved to the new default, once (a player who sets
		// 60 again afterwards keeps it).
		ConfigEntry<bool> moved = Plugin.Cfg.Bind("WorkerAI", "MoveHoldMovedTo15", false, "Set when MoveHoldSeconds was moved from the old default 60 to 15.");
		if (!moved.Value)
		{
			if (_moveSeconds.Value == HoldRules.OldMoveSeconds)
			{
				_moveSeconds.Value = HoldRules.MoveSeconds;
			}
			moved.Value = true;
		}
		GameSession.OnLeave(() =>
		{
			Until.Clear();
			Kinds.Clear();
		});
	}

	// [WorkerAI] MoveHoldSeconds (0: until the player's next order).
	internal static float MoveSeconds => (_moveSeconds != null) ? _moveSeconds.Value : HoldRules.MoveSeconds;

	internal static void TaskEnded(Labor labor, Task task)
	{
		if (labor == null)
		{
			return;
		}
		bool players = labor.faction != null && !labor.faction.isAI;
		bool userOrder = task != null && task.InitialPackage != null && task.InitialPackage.DecisionSource == Labor.DecisionSource.User;
		bool cancelled = task != null && task.result == TaskResult.ProjectCancelledTask;
		bool carrying = labor.recepteur != null && !labor.recepteur.IsEmpty();
		// Put on a task while it walked (without AssignNow, or a move that could not be broken off): it goes to work.
		bool onTask = labor.Project != null && !(labor.Project is IdleProject) && labor.Autonomy == AutonomyStatus.LockedToOperable;
		HoldRules.Kind kind = HoldRules.Decide(NetworkServer.active, players, userOrder, labor.PendingTask != null, cancelled, userOrder && IsDigOrder(task), userOrder && IsMoveOrder(task), carrying, onTask);
		if (kind == HoldRules.Kind.None)
		{
			Until.Remove(labor);
			Kinds.Remove(labor);
			return;
		}
		Until[labor] = HoldRules.Until(kind, Time.time, MoveSeconds);
		Kinds[labor] = kind;
	}

	// The bricktron looks for work again at once: the player gave it something else to do, or reset all bricktrons.
	internal static void Release(Labor labor)
	{
		if (labor != null && Until.Remove(labor))
		{
			Kinds.Remove(labor);
			Plugin.Log.LogDebug("HoldAfterOrder: " + labor.name + " no longer waits for an order");
		}
	}

	// Server: a player of this faction made a new task or raised a task's priority; its bricktrons that wait after a
	// move look for work again.
	internal static void TaskOrdered(Faction faction)
	{
		if (Until.Count == 0 || faction == null)
		{
			return;
		}
		List<Labor> moved = null;
		foreach (KeyValuePair<Labor, HoldRules.Kind> pair in Kinds)
		{
			if (HoldRules.EndsWithTaskOrder(pair.Value) && !pair.Key.IsNullOrReleased() && pair.Key.faction == faction)
			{
				(moved ?? (moved = new List<Labor>())).Add(pair.Key);
			}
		}
		if (moved == null)
		{
			return;
		}
		foreach (Labor labor in moved)
		{
			Release(labor);
		}
		Plugin.Log.LogInfo("HoldAfterOrder: " + moved.Count + " bricktrons of " + faction.name + " moved by the player look for work again (a new task or a raised priority)");
	}

	internal static bool IsHeld(Labor labor)
	{
		if (Until.Count == 0 || !Until.TryGetValue(labor, out float until))
		{
			return false;
		}
		// Time is up or (after a carry) the hands are empty. A later order ends the hold or renews it when that order's
		// task ends (TaskEnded).
		Kinds.TryGetValue(labor, out HoldRules.Kind kind);
		if (labor.IsNullOrReleased() || !HoldRules.StillHeld(kind, Time.time, until, labor.recepteur == null || labor.recepteur.IsEmpty()))
		{
			Until.Remove(labor);
			Kinds.Remove(labor);
			return false;
		}
		return true;
	}

	// Whether the bricktron waits after a move order.
	internal static bool IsHeldAfterMove(Labor labor)
	{
		return IsHeld(labor) && Kinds.TryGetValue(labor, out HoldRules.Kind kind) && kind == HoldRules.Kind.Move;
	}

	// The player's "dig here" (the secondary right-click on the ground, or the dig command).
	private static bool IsDigOrder(Task task)
	{
		return task.InitialPackage is OrderPackage<Labor, Location> package && package.InstructionValue == Order.ForLabor.GoDig;
	}

	// The player's "go there": a right-click on the ground (UNetProjectCmd.CmdAddMoveToGoal) or on a building
	// (CmdAddMoveToVolumeGoal). The "hold position" move keeps its own stance and needs no wait.
	private static bool IsMoveOrder(Task task)
	{
		if (task.InitialPackage is OrderPackage<Labor, Location> spot)
		{
			WorkInstruction<Labor, Location> instruction = spot.InstructionValue;
			return instruction == Order.Move.RunToward || instruction == Order.Move.RunToExactly || instruction == Order.Move.WalkToward || instruction == Order.Move.WalkToExactly;
		}
		if (task.InitialPackage is OrderPackage<Labor, GameObject> target)
		{
			return target.InstructionValue == Order.Move.MoveToVolume;
		}
		return false;
	}
}

// A player's order has ended: hold the bricktron if it carries something, or after a dig or move order.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.OnTaskEnded))]
internal static class HoldAfterOrderEndPatch
{
	private static void Postfix(Labor __instance, Task t)
	{
		HoldAfterOrder.TaskEnded(__instance, t);
	}
}

// A held bricktron does not look for project work (the idle task's storing and chores included).
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.LookingForWork))]
internal static class HoldAfterOrderLookPatch
{
	private static void Postfix(Labor __instance, ref bool __result)
	{
		if (__result && HoldAfterOrder.IsHeld(__instance))
		{
			__result = false;
		}
	}
}

// Server: the player put the bricktron on a task (a client's assign arrives as this command) and the task took it; it
// goes to work. The idle group is no release: a bricktron moved there keeps waiting for the player.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(UNetProjectCmd), nameof(UNetProjectCmd.CmdChangeProject))]
internal static class HoldAfterOrderAssignPatch
{
	private static void Postfix(GameObject laborGO, GameObject projectGO)
	{
		if (laborGO.IsNullOrReleased() || projectGO.IsNullOrReleased())
		{
			return;
		}
		Labor labor = laborGO.GetComponent<Labor>();
		Project project = projectGO.GetComponent<Project>();
		if (labor != null && project != null && !(project is IdleProject) && labor.Project == project)
		{
			HoldAfterOrder.Release(labor);
		}
	}
}

// Host: the player put the bricktron on the task it is already on (the game sends no command then); it goes to work.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(UIGameActor), nameof(UIGameActor.AssignCharacterToProject))]
internal static class HoldAfterOrderCrewPatch
{
	private static void Prefix(Project project, Labor labor)
	{
		if (NetworkServer.active && project != null && !(project is IdleProject) && !labor.IsNullOrReleased() && project.Crew().Contains(labor))
		{
			HoldAfterOrder.Release(labor);
		}
	}
}

// Server: the player set the bricktron's stance (free agent, instinct only, hold position); the stance decides now.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(UNetProjectCmd), nameof(UNetProjectCmd.CmdSetAutonomy))]
internal static class HoldAfterOrderAutonomyPatch
{
	private static void Postfix(UNetProjectCmd __instance, GameObject laborGO)
	{
		if (!laborGO.IsNullOrReleased() && Affiliation.IsOwnedBy(laborGO, __instance.gameObject))
		{
			HoldAfterOrder.Release(laborGO.GetComponent<Labor>());
		}
	}
}

// The player made the selected bricktrons free agents (alt-click on the idle group, the task list's "unassign").
// The game sets the stance where the click is, with no command: on the host that is the stance, and the wait ends
// here. On a client it only changed the client's copy, which the host never saw: the bricktrons kept their stance
// (and their wait) on the host, so a client had no "back to work". A client now sends the game's stance command for
// each of its selected bricktrons (CmdSetAutonomy, which the game's own stance buttons use), and the host's patch
// above ends the wait.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(UIGameActor), nameof(UIGameActor.MakeSelectionFreeAgents))]
internal static class HoldAfterOrderFreeAgentsPatch
{
	private static bool Prefix()
	{
		if (UIGameObserver.bricktrons == null)
		{
			return true;
		}
		if (!NetworkServer.active)
		{
			UNetProjectCmd command = (User.LocalUser != null) ? User.LocalUser.GetComponent<UNetProjectCmd>() : null;
			if (command == null)
			{
				return true;
			}
			foreach (Labor labor in new List<Labor>(UIGameObserver.bricktrons.CheckSelection()))
			{
				if (!labor.IsNullOrReleased() && Affiliation.BelongsToMe(labor.gameObject))
				{
					command.CallCmdSetAutonomy(labor.gameObject, (int)AutonomyStatus.FreeAgent.Id);
				}
			}
			return false;
		}
		foreach (Labor labor in UIGameObserver.bricktrons.CheckSelection())
		{
			if (!labor.IsNullOrReleased() && labor.faction != null && !labor.faction.isAI)
			{
				HoldAfterOrder.Release(labor);
			}
		}
		return true;
	}
}

// Server: a player made a new task (a build task, trees or other things to harvest, a quarry, a landscaping area) or
// raised a task's priority; the bricktrons that player moved somewhere look for work again.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch]
internal static class HoldAfterOrderTaskPatch
{
	private static IEnumerable<MethodBase> TargetMethods()
	{
		yield return AccessTools.Method(typeof(UNetGroupe), nameof(UNetGroupe.CmdSpawnGoupe), new[] { typeof(string), typeof(string), typeof(Vector3), typeof(Quaternion), typeof(bool) });
		yield return AccessTools.Method(typeof(UNetGroupe), nameof(UNetGroupe.CmdSpawnHarvestProject));
		yield return AccessTools.Method(typeof(UNetGroupe), nameof(UNetGroupe.CmdSpawnMineProject));
		yield return AccessTools.Method(typeof(UNetGroupe), nameof(UNetGroupe.CmdSpawnLandscapeProject));
		yield return AccessTools.Method(typeof(UNetGroupe), nameof(UNetGroupe.CmdRaisePriority));
	}

	private static void Postfix(UNetGroupe __instance)
	{
		User user = __instance.GetComponent<User>();
		if (user != null)
		{
			HoldAfterOrder.TaskOrdered(user.faction);
		}
	}
}

// A pooled bricktron that is used again (one killed while it waited never looked for work, which ends a wait) does
// not wait.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.OnRequested))]
internal static class HoldAfterOrderPoolPatch
{
	private static void Prefix(Labor __instance)
	{
		HoldAfterOrder.Release(__instance);
	}
}
