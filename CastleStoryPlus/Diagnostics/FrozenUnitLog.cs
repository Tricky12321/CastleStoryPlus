using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using Brix.Lifecycle.Pooling;
using CastleStoryPlus.Combat;
using CastleStoryPlus.Core;
using CastleStoryPlus.WorkerAI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Diagnostics;

// Diagnostic log for bricktrons that freeze (issue #199: a bricktron put on a task the moment the task ended froze for
// good in a co-op game; VanishedTask fixed the cases found, but the freeze could not be reproduced). Log only: nothing
// here changes what a bricktron does. Every peer (host and clients) writes its own view to the BepInEx log
// (CastleStoryPlus-Unity6/BepInEx/LogOutput.log), each episode once, as a warning; a client only of its own player's
// bricktrons (#255: it has not got the other players' task groups, so their copies always sat without one): a player's bricktron that is not dead or pooled but for a
// few seconds (FrozenUnitRules.HierarchySeconds) is switched off, sits under a pool's container or under a task
// released to the pool, has no task group (or one that is gone), or sits outside its task group's crew holder; and
// when such a bricktron is fine again. With [Debug] FrozenUnitStallLog (default off) the host also writes, as
// information, a bricktron with no task, no order and no movement for FrozenUnitRules.StallSeconds that is not in the
// idle group, holding its position, held, fighting or sitting (a worker in a task with nothing to do stands so too).
// The line holds a compact state dump: name, net id, team, the active flags, the parent path, its task group (and
// whether it is gone), autonomy, activity, current and pending task with where the order came from, position, the
// legs, and what holds it. The host also logs a player's command that puts a bricktron on a task that is already
// gone (the race of #199). The host also reports a bricktron whose behaviour no longer runs (switched off by an error,
// or ended on a failure nothing caught) and one that waits for a player's order it no longer has (#274: it took no
// order, no task and no reset; StoppedBehaviour starts such a bricktron again). [Debug] FrozenUnitLog switches it all
// off (default on).
[Feature]
internal sealed class FrozenUnitLog : MonoBehaviour
{
	private sealed class Episode
	{
		public FrozenUnitRules.Kind Kind;

		public float Since;

		public bool Reported;

		public Vector3 LastPosition;

		public bool HasPosition;
	}

	private static ConfigEntry<bool> _on;

	private static ConfigEntry<bool> _stall;

	private static readonly Dictionary<Labor, Episode> Episodes = new Dictionary<Labor, Episode>();

	private static readonly List<Labor> Labors = new List<Labor>();

	private static readonly List<Labor> Gone = new List<Labor>();

	// When each repeated line (by key) was last written.
	private static readonly Dictionary<string, float> LastLines = new Dictionary<string, float>();

	private static readonly List<string> OldLines = new List<string>();

	// AssignNow's bricktrons that are being watched start on a task (its private Watches), read only.
	private static IDictionary _assignNowWatches;

	private static bool _assignNowLooked;

	// Whether an error of the watchdog was written with its stack trace already.
	private static bool _stackWritten;

	private float _next;

	// Who is putting a bricktron on a task right now: a player's command while one runs on this peer, else null (the
	// game's own search or other game or mod code).
	internal static string Asker;

	internal static bool On => _on != null && _on.Value;

	private static void Enable()
	{
		_on = Plugin.Cfg.Bind("Debug", "FrozenUnitLog", true, "Write bricktrons that look frozen (switched off, in a pool or a task that is gone, without a task group or outside its crew) to the BepInEx log (LogOutput.log), with their state; and, on the host, a player's command that puts a bricktron on a task that is gone (#199). Log only.");
		_stall = Plugin.Cfg.Bind("Debug", "FrozenUnitStallLog", false, "With FrozenUnitLog: the host also writes a bricktron standing without a task, order or reason to wait for 20 s (also a worker in a task with nothing to do). Log only.");
		GameSession.OnLeave(() =>
		{
			Episodes.Clear();
			LastLines.Clear();
			Asker = null;
		});
		Plugin.Root.AddComponent<FrozenUnitLog>();
	}

	private void Update()
	{
		if (!On || Time.time < _next || (!NetworkServer.active && !NetworkClient.active))
		{
			return;
		}
		_next = Time.time + FrozenUnitRules.CheckSeconds;
		try
		{
			Check();
		}
		catch (System.Exception ex)
		{
			Error("check", ex);
		}
	}

	// An error of the watchdog: once every FrozenUnitRules.RepeatSeconds per place and kind, with the stack trace the
	// first time.
	internal static void Error(string where, System.Exception ex)
	{
		if (!Once("error " + where + " " + ex.GetType().Name))
		{
			return;
		}
		string stack = _stackWritten ? string.Empty : ("\n" + ex.StackTrace);
		_stackWritten = true;
		Plugin.Log.LogWarning("FrozenUnit: error in " + where + ": " + ex.GetType().Name + ": " + ex.Message + stack);
	}

	private static void Check()
	{
		Live<Labor>.All(Labors);
		bool host = NetworkServer.active;
		bool watchStall = host && _stall != null && _stall.Value;
		float now = Time.time;
		Faction own = (User.LocalUser != null) ? User.LocalUser.faction : null;
		foreach (Labor labor in Labors)
		{
			try
			{
				if (!FrozenUnitRules.Watches(host, own != null && labor.faction == own))
				{
					continue;
				}
				Look(labor, host, watchStall, now);
			}
			catch (System.Exception ex)
			{
				Error("look", ex);
			}
		}
		Gone.Clear();
		foreach (KeyValuePair<Labor, Episode> entry in Episodes)
		{
			if (entry.Key == null || entry.Key.IsNullOrReleased())
			{
				Gone.Add(entry.Key);
			}
		}
		foreach (Labor labor in Gone)
		{
			Episodes.Remove(labor);
		}
		Labors.Clear();
		PruneLines();
	}

	private static void Look(Labor labor, bool host, bool watchStall, float now)
	{
		if (labor.faction == null || labor.faction.isAI)
		{
			return;
		}
		// A client is sent the task groups of its own faction only: another player's bricktrons (SeparateColours) have
		// no group there at all, and were all written as frozen (NoGroup) while they worked on the host.
		if (!host && User.LocalUser != null && labor.faction != User.LocalUser.faction)
		{
			return;
		}
		if (!Episodes.TryGetValue(labor, out Episode episode))
		{
			episode = new Episode();
			Episodes[labor] = episode;
		}
		Vector3 position = labor.transform.position;
		bool moved = !episode.HasPosition || (position - episode.LastPosition).sqrMagnitude > FrozenUnitRules.MoveMetres * FrozenUnitRules.MoveMetres;
		episode.LastPosition = position;
		episode.HasPosition = true;
		FrozenUnitRules.Kind kind = FrozenUnitRules.Classify(FactsOf(labor, host, watchStall, moved));
		if (kind != episode.Kind)
		{
			if (episode.Reported)
			{
				Plugin.Log.LogInfo("FrozenUnit: " + labor.name + " is no longer " + episode.Kind + " after " + (now - episode.Since).ToString("0") + " s (now " + kind + ") | " + Brief(labor));
			}
			episode.Kind = kind;
			episode.Since = now;
			episode.Reported = false;
		}
		if (FrozenUnitRules.Report(kind, episode.Since, now, episode.Reported))
		{
			episode.Reported = true;
			string line = "FrozenUnit: " + labor.name + " looks frozen: " + kind + " for " + (now - episode.Since).ToString("0") + " s (" + (host ? "host" : "client") + ") | " + Dump(labor);
			if (FrozenUnitRules.IsAnomaly(kind))
			{
				Plugin.Log.LogWarning(line);
			}
			else
			{
				Plugin.Log.LogInfo(line);
			}
		}
	}

	// What the watchdog makes of a bricktron right now, without the stall watch (DevTools tests).
	internal static FrozenUnitRules.Kind KindOf(Labor labor)
	{
		return FrozenUnitRules.Classify(FactsOf(labor, NetworkServer.active, false, true));
	}

	private static FrozenUnitRules.Facts FactsOf(Labor labor, bool host, bool watchStall, bool moved)
	{
		Locomotion4 legs = LocomotionRecovery.LegsOf(labor);
		AutonomyStatus autonomy = labor.Autonomy;
		AutonomyStatus.Ids autonomyId = (autonomy != null) ? autonomy.Id : AutonomyStatus.Ids.freeAgent;
		Project group = labor.Project;
		bool hasGroup = group != null && VanishedTask.MayJoin(group);
		bool active = labor.gameObject.activeInHierarchy;
		bool underPool = false;
		bool underReleased = false;
		bool inOwnHolder = true;
		// The common case (active, in its own live group's crew holder) needs no walk up the parents.
		Transform parent = labor.transform.parent;
		bool released = labor.IsNullOrReleased();
		if (!released && !labor.IsPhasedOut && (!active || !hasGroup || parent == null || parent != VanishedTask.CrewHolder(group)))
		{
			ParentFlags(labor.transform, out underPool, out underReleased, out Project holding);
			inOwnHolder = holding == group;
		}
		bool stallFacts = watchStall && hasGroup && inOwnHolder && active;
		return new FrozenUnitRules.Facts
		{
			Released = released,
			PhasedOut = labor.IsPhasedOut,
			Dead = legs != null && legs.IsDead,
			Players = true,
			ActiveInHierarchy = active,
			UnderPool = underPool,
			UnderReleased = underReleased,
			HasGroup = hasGroup,
			InOwnHolder = inOwnHolder,
			WatchStall = watchStall,
			HasWork = stallFacts && (labor.CurrentTask != null || labor.PendingTask != null || labor.InstructionQueue.Count > 0),
			InIdleGroup = group is IdleProject,
			HoldsPosition = autonomyId == AutonomyStatus.Ids.holdingPosition || autonomyId == AutonomyStatus.Ids.waitForOrder || autonomyId == AutonomyStatus.Ids.waitForOrderDefensive,
			Held = stallFacts && (HoldAfterOrder.IsHeld(labor) || PlayerOrdersFirst.HasPlayerOrder(labor) || AssignNowWatching(labor)),
			Fighting = labor.Activity == Activity.Fighting,
			Chilling = labor.Activity == Activity.Chilling,
			Moved = moved,
			BehaviourStopped = host && !released && StoppedBehaviour.Why(labor) != null,
			WaitsForLostOrder = host && !released && StoppedBehaviour.WaitsForLostOrder(labor)
		};
	}

	// Whether a parent of the bricktron is a pool's container (it has the game's PoolMonitor) or a game component
	// released to the pool, and the nearest task above it.
	private static void ParentFlags(Transform transform, out bool underPool, out bool underReleased, out Project holding)
	{
		underPool = false;
		underReleased = false;
		holding = null;
		for (Transform parent = transform.parent; parent != null; parent = parent.parent)
		{
			if (parent.GetComponent<PoolMonitor>() != null)
			{
				underPool = true;
			}
			if (parent.IsNullOrReleased())
			{
				underReleased = true;
			}
			if ((object)holding == null)
			{
				holding = parent.GetComponent<Project>();
			}
		}
	}

	private static bool AssignNowWatching(Labor labor)
	{
		if (!_assignNowLooked)
		{
			_assignNowLooked = true;
			FieldInfo field = AccessTools.Field(typeof(AssignNow), "Watches");
			_assignNowWatches = (field != null) ? field.GetValue(null) as IDictionary : null;
		}
		return _assignNowWatches != null && _assignNowWatches.Contains(labor);
	}

	// The full state of a bricktron, on one line.
	internal static string Dump(Labor labor)
	{
		StringBuilder text = new StringBuilder();
		Vector3 at = labor.transform.position;
		Locomotion4 legs = LocomotionRecovery.LegsOf(labor);
		AutonomyStatus autonomy = labor.Autonomy;
		bool host = NetworkServer.active;
		text.Append("netId ").Append(NetId(labor))
			.Append(" | team ").Append((labor.faction != null) ? labor.faction.name : "-")
			.Append(" | active self/hierarchy ").Append(labor.gameObject.activeSelf).Append('/').Append(labor.gameObject.activeInHierarchy)
			.Append(" | released ").Append(labor.IsNullOrReleased()).Append(" phased out ").Append(labor.IsPhasedOut)
			.Append(" | parent ").Append(ParentPath(labor.transform))
			.Append(" | group ").Append(Describe(labor.Project))
			.Append(" | autonomy ").Append((autonomy != null) ? autonomy.Id.ToString() : "-")
			.Append(" | activity ").Append(host ? labor.Activity.ToString() : "- (host only)")
			.Append(" | task ").Append(Describe(labor.CurrentTask))
			.Append(" | pending ").Append(Describe(labor.PendingTask))
			.Append(" | queued ").Append(labor.InstructionQueue.Count)
			.Append(" | operable ").Append((labor.Operable != null) ? labor.Operable.GetType().Name : "-")
			.Append(" | at ").Append(Mathf.FloorToInt(at.x)).Append(',').Append(Mathf.FloorToInt(at.y)).Append(',').Append(Mathf.FloorToInt(at.z))
			.Append(" | legs ").Append((legs != null) ? (legs.state + (legs.IsDead ? " dead" : string.Empty)) : "-");
		if (host)
		{
			text.Append(" | behaviour ").Append(StoppedBehaviour.Why(labor) ?? "running")
				.Append(" (enabled ").Append(labor.enabled).Append(')');
		}
		if (host)
		{
			text.Append(" | held after order ").Append(HoldAfterOrder.IsHeld(labor))
				.Append(" player order ").Append(PlayerOrdersFirst.HasPlayerOrder(labor))
				.Append(" assign now ").Append(AssignNowWatching(labor));
		}
		return text.ToString();
	}

	// A short state of a bricktron: net id, team, group, task, position.
	internal static string Brief(Labor labor)
	{
		Vector3 at = labor.transform.position;
		return "netId " + NetId(labor) + " | team " + ((labor.faction != null) ? labor.faction.name : "-")
			+ " | active " + labor.gameObject.activeInHierarchy
			+ " | group " + Describe(labor.Project)
			+ " | task " + Describe(labor.CurrentTask)
			+ " | at " + Mathf.FloorToInt(at.x) + "," + Mathf.FloorToInt(at.y) + "," + Mathf.FloorToInt(at.z);
	}

	// A task group: its kind, name, net id and whether it is gone.
	internal static string Describe(Project project)
	{
		if ((object)project == null)
		{
			return "-";
		}
		if (project == null)
		{
			return "(destroyed task)";
		}
		return project.GetType().Name + " '" + project.name + "' netId " + NetId(project) + (VanishedTask.MayJoin(project) ? string.Empty : " GONE");
	}

	private static string Describe(Task task)
	{
		if (task == null)
		{
			return "-";
		}
		IOrderPackage package = task.InitialPackage;
		GameObject giver = task.Giver;
		return (string.IsNullOrEmpty(task.Description) ? task.GetType().Name : task.Description)
			+ " (" + task.Status
			+ ", from " + ((package != null) ? package.DecisionSource.ToString() : "-")
			+ ", " + ((task.TaskStartedTimestamp > 0f) ? "started" : "not started")
			+ ", giver " + (((object)giver == null) ? "-" : (giver.IsNullOrReleased() ? "gone" : giver.name)) + ")";
	}

	private static string NetId(Component component)
	{
		NetworkIdentity identity = (component != null) ? component.GetComponent<NetworkIdentity>() : null;
		return (identity != null) ? identity.netId.Value.ToString() : "-";
	}

	// The names of the bricktron's parents, nearest first; (off) for one switched off, (released) for one in the pool,
	// (pool) for a pool's container.
	private static string ParentPath(Transform transform)
	{
		StringBuilder path = new StringBuilder();
		int depth = 0;
		for (Transform parent = transform.parent; parent != null; parent = parent.parent)
		{
			if (depth++ > 0)
			{
				path.Append(" < ");
			}
			if (depth > 8)
			{
				path.Append("...");
				break;
			}
			path.Append(parent.name);
			if (!parent.gameObject.activeSelf)
			{
				path.Append(" (off)");
			}
			if (parent.IsNullOrReleased())
			{
				path.Append(" (released)");
			}
			if (parent.GetComponent<PoolMonitor>() != null)
			{
				path.Append(" (pool)");
			}
		}
		return (path.Length > 0) ? path.ToString() : "(scene root)";
	}

	// Drops the repeated lines' times that no longer hold anything back.
	private static void PruneLines()
	{
		if (LastLines.Count == 0)
		{
			return;
		}
		float now = Time.unscaledTime;
		OldLines.Clear();
		foreach (KeyValuePair<string, float> entry in LastLines)
		{
			if (FrozenUnitRules.Repeat(entry.Value, now))
			{
				OldLines.Add(entry.Key);
			}
		}
		foreach (string key in OldLines)
		{
			LastLines.Remove(key);
		}
	}

	// Whether a line about the same thing is written now (once every FrozenUnitRules.RepeatSeconds).
	internal static bool Once(string key)
	{
		float now = Time.unscaledTime;
		if (LastLines.TryGetValue(key, out float last) && !FrozenUnitRules.Repeat(last, now))
		{
			return false;
		}
		LastLines[key] = now;
		return true;
	}

	// A hire into a task that is gone, refused by VanishedTask: who the bricktron is, the task, and who asked.
	internal static void HireRefused(Project project, Labor labor)
	{
		// A client's refusal only keeps its own copy of the bricktron out of the task; the host's hire is the one that
		// counts and is logged there. The client's were the game's pool putting its tasks away as a game is left (#255).
		if (!NetworkServer.active)
		{
			return;
		}
		if (!Once("hire " + labor.InstanceId() + " " + (((object)project != null) ? project.InstanceId() : 0)))
		{
			return;
		}
		Plugin.Log.LogWarning("VanishedTask: hire refused: " + labor.name + " was not put on " + Describe(project) + ", the task is gone (#199)"
			+ " | asked by " + (Asker ?? ("the game (" + Callers() + ")"))
			+ " | host | " + Brief(labor));
	}

	// The game's methods that asked, nearest first: those outside the mod, past the hire itself.
	private static string Callers()
	{
		StackTrace trace = new StackTrace(1, false);
		Assembly mod = typeof(FrozenUnitLog).Assembly;
		StringBuilder text = new StringBuilder();
		int count = 0;
		for (int i = 0; i < trace.FrameCount && count < 4; i++)
		{
			MethodBase method = trace.GetFrame(i).GetMethod();
			if (method == null)
			{
				continue;
			}
			System.Type type = method.DeclaringType;
			if ((type != null && type.Assembly == mod) || method.Name.Contains("Hire"))
			{
				continue;
			}
			if (count++ > 0)
			{
				text.Append(" < ");
			}
			text.Append((type != null) ? (type.Name + ".") : string.Empty).Append(method.Name);
		}
		return (count > 0) ? text.ToString() : "unknown";
	}

	// Host: a player's command that puts a bricktron on a task arrived for a task that is already gone (it ended while
	// the command was on its way; #199).
	internal static void CommandForGoneTask(GameObject laborGO, GameObject projectGO)
	{
		if (!On || !NetworkServer.active || (object)projectGO == null)
		{
			return;
		}
		Project project = (projectGO != null) ? projectGO.GetComponent<Project>() : null;
		bool gone = projectGO == null || projectGO.IsNullOrReleased() || (project != null && !VanishedTask.MayJoin(project));
		if (!gone)
		{
			return;
		}
		Labor labor = (laborGO != null) ? laborGO.GetComponent<Labor>() : null;
		string laborName = (labor != null) ? labor.name : "(no bricktron)";
		if (!Once("command " + ((labor != null) ? labor.InstanceId() : 0) + " " + ((projectGO != null) ? projectGO.InstanceId() : 0)))
		{
			return;
		}
		Plugin.Log.LogWarning("FrozenUnit: the host got a command from " + Asker + " to put " + laborName + " on "
			+ ((project != null) ? Describe(project) : "a task that no longer exists") + ", a task that is already gone (#199)"
			+ ((labor != null) ? (" | " + Brief(labor)) : string.Empty));
	}
}

// Server: a player's command that puts a bricktron on a task (the task bar, a right-click on a task). While it runs, a
// refused hire is put down to it; one for a task that is already gone is logged.
[Feature]
[HarmonyPatch(typeof(UNetProjectCmd), nameof(UNetProjectCmd.CmdChangeProject))]
internal static class FrozenUnitCommandPatch
{
	private static void Prefix(UNetProjectCmd __instance, GameObject laborGO, GameObject projectGO)
	{
		User user = __instance.GetComponent<User>();
		FrozenUnitLog.Asker = "player " + ((user != null) ? user.ScreenName : "?") + " (" + (__instance.isLocalPlayer ? "the host's own command" : "a client's command") + ", CmdChangeProject)";
		try
		{
			FrozenUnitLog.CommandForGoneTask(laborGO, projectGO);
		}
		catch (System.Exception ex)
		{
			FrozenUnitLog.Error("command", ex);
		}
	}

	private static void Finalizer()
	{
		FrozenUnitLog.Asker = null;
	}
}
