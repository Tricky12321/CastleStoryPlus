using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Failsafe for workers standing idle while there is work. The other failsafes only watch a worker hanging in a task
// (StuckReset) or a build task with a crew that stopped (BuildWatchdog); a worker that never takes a task in the first
// place, as after a save was loaded and the game did not yet know what could be reached, was left standing.
// A worker counts as idle while it is a free worker of a player's team (or one locked to a task, see below) with no
// task, or only an idle chore of the idle task (a stroll, a sit), carrying nothing, not waiting for the player's order,
// not holding its position, not fighting or fleeing (tasks of its own instinct are not chores) and not manning a
// workshop or a siege weapon. Each worker's idle time is kept on its own; a worker idle for [IdleWatchdog] Seconds (30)
// without a break while there are goals nobody is on (for a free worker: in any task of its team; for a worker the
// player put on a task: in that task, it does not help elsewhere on its own) is one the watchdog acts on, per team in
// two steps, Seconds apart, each written to the log:
// 1. Refresh what the workers decide from: what each region of the map can reach is mapped again at once
//    (KnowledgeAtLoad), every task judged unreachable is tried again (UnreachableTasks), the job board forgets its
//    memos of those workers' asks that came to nothing, and they look for work at full pace again.
// 2. The workers that were idle before the refresh and still are: reset as the reset button resets them
//    (BricktronRecovery: tasks, reservations and waits let go, behaviour started again if it had stopped; what they
//    carry stays in their hands), a worker put on a task staying on it.
// A task with goals nobody can do (a blueprint without material, trees out of reach) also looks like work, so after
// each round the team's next round waits twice as long, up to MaxBackoffSeconds; the wait goes back to Seconds only
// once the team has had no such worker for CalmSeconds (or the wait, if longer): a refresh sends workers off to tasks
// tried again, which ends their idle time for a while without anything being fixed. Host only; paused (and its watch
// dropped) while the in-game tests run.
[Feature(Features.StuckReset, Features.StuckResetInfo)]
internal sealed class IdleWatchdog : MonoBehaviour
{
	private const float CheckSeconds = 5f;

	private const float MaxBackoffSeconds = 600f;

	private const float CalmSeconds = 300f;

	private sealed class Team
	{
		// The step done last in this round: 0 none, 1 refreshed, 2 reset.
		public int Step;

		// When the next step may be taken.
		public float NextStep;

		// When the last refresh was (the reset only takes workers idle since before it).
		public float RefreshedAt;

		// The wait after a reset before the next round, doubled each round.
		public float Backoff;

		// When the team last had a worker idle with work around.
		public float LastSeen;
	}

	internal static ConfigEntry<float> Seconds;

	// Set by the in-game test runner: tests leave workers idle on purpose, and a reset would upset other tests.
	internal static bool Paused;

	private static readonly Dictionary<Labor, float> IdleSince = new Dictionary<Labor, float>();

	private static readonly Dictionary<Faction, Team> Teams = new Dictionary<Faction, Team>();

	private static readonly Dictionary<Faction, List<Labor>> Due = new Dictionary<Faction, List<Labor>>();

	private static readonly Dictionary<IOperable<Labor>, int> OpenByProject = new Dictionary<IOperable<Labor>, int>();

	private static readonly Dictionary<Faction, int> OpenByTeam = new Dictionary<Faction, int>();

	private static readonly List<Labor> Labors = new List<Labor>();

	private static readonly List<IOperable<Labor>> Projects = new List<IOperable<Labor>>();

	private static readonly List<Goal> Goals = new List<Goal>();

	private static readonly List<Labor> Gone = new List<Labor>();

	private static readonly List<Faction> Calm = new List<Faction>();

	private float _next;

	// For tests and the log: how often each step was taken.
	internal static int Refreshes;

	internal static int Resets;

	private static void Enable()
	{
		Seconds = Plugin.Cfg.Bind("IdleWatchdog", "Seconds", 30f, new ConfigDescription("Free workers standing idle this long while their team's tasks have goals nobody is on: what they decide from is refreshed, and if they still stand idle after as long again, they are reset (0: off).", new AcceptableValueRange<float>(0f, 600f)));
		GameSession.OnLeave(Clear);
		Plugin.Root.AddComponent<IdleWatchdog>();
	}

	internal static void Clear()
	{
		IdleSince.Clear();
		Teams.Clear();
		Due.Clear();
		OpenByProject.Clear();
		OpenByTeam.Clear();
	}

	private void Update()
	{
		if (!NetworkServer.active || Seconds.Value <= 0f)
		{
			return;
		}
		if (Paused)
		{
			// Idle times and rounds from before the pause would act at once after it.
			if (IdleSince.Count > 0 || Teams.Count > 0)
			{
				Clear();
			}
			return;
		}
		if (Time.time < _next)
		{
			return;
		}
		_next = Time.time + CheckSeconds;
		try
		{
			Check(Time.time);
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("IdleWatchdog: " + ex.Message);
			Clear();
		}
	}

	internal static void Check(float now)
	{
		float seconds = Seconds.Value;
		OpenByProject.Clear();
		OpenByTeam.Clear();
		foreach (List<Labor> list in Due.Values)
		{
			list.Clear();
		}
		Labors.Clear();
		Live<Labor>.Active(Labors);
		foreach (Labor labor in Labors)
		{
			if (!IsIdle(labor))
			{
				IdleSince.Remove(labor);
				continue;
			}
			if (!IdleSince.TryGetValue(labor, out float since))
			{
				IdleSince[labor] = now;
				continue;
			}
			if (now - since < seconds || !HasWork(labor))
			{
				continue;
			}
			if (!Due.TryGetValue(labor.faction, out List<Labor> due))
			{
				due = new List<Labor>();
				Due[labor.faction] = due;
			}
			due.Add(labor);
		}
		Gone.Clear();
		foreach (Labor labor in IdleSince.Keys)
		{
			if (labor.IsNullOrReleased() || !labor.gameObject.activeInHierarchy)
			{
				Gone.Add(labor);
			}
		}
		foreach (Labor labor in Gone)
		{
			IdleSince.Remove(labor);
		}

		foreach (KeyValuePair<Faction, List<Labor>> pair in Due)
		{
			if (pair.Value.Count == 0)
			{
				continue;
			}
			if (!Teams.TryGetValue(pair.Key, out Team team))
			{
				team = new Team { Backoff = seconds, NextStep = now };
				Teams[pair.Key] = team;
			}
			team.LastSeen = now;
			if (now >= team.NextStep)
			{
				Act(pair.Key, team, pair.Value, now, seconds);
			}
		}
		Calm.Clear();
		foreach (KeyValuePair<Faction, Team> pair in Teams)
		{
			if (now - pair.Value.LastSeen >= Mathf.Max(CalmSeconds, pair.Value.Backoff))
			{
				Calm.Add(pair.Key);
			}
		}
		foreach (Faction faction in Calm)
		{
			Teams.Remove(faction);
		}
	}

	private static void Act(Faction faction, Team team, List<Labor> due, float now, float seconds)
	{
		if (team.Step != 1)
		{
			// A new round: refresh first.
			team.Step = 1;
			team.RefreshedAt = now;
			team.NextStep = now + seconds;
			Refreshes++;
			Plugin.Log.LogInfo("IdleWatchdog: " + due.Count + " workers of " + faction.name + " idle for " + seconds.ToString("0") + " s or more while there are goals nobody is on (" + Names(due) + "): refreshing what they can reach and the tasks judged unreachable");
			Refresh(due);
			return;
		}
		team.Step = 2;
		team.NextStep = now + team.Backoff;
		int count = 0;
		int stillIdle = 0;
		foreach (Labor labor in due)
		{
			// Only those idle since before the refresh: the refresh did not help them.
			if (!IdleSince.TryGetValue(labor, out float since) || since > team.RefreshedAt)
			{
				continue;
			}
			stillIdle++;
			try
			{
				if (BricktronRecovery.ResetOne(labor))
				{
					count++;
					IdleSince[labor] = now;
				}
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("IdleWatchdog: reset of " + labor.name + ": " + ex.Message);
			}
		}
		Resets++;
		Plugin.Log.LogInfo("IdleWatchdog: " + stillIdle + " workers of " + faction.name + " still idle after the refresh: reset " + count + " (" + Names(due) + "); next round in " + Mathf.RoundToInt(team.Backoff) + " s");
		team.Backoff = Mathf.Min(team.Backoff * 2f, MaxBackoffSeconds);
	}

	private static void Refresh(List<Labor> due)
	{
		KnowledgeAtLoad.MapNow();
		UnreachableTasks.ForgetAll();
		JobBoard.RoutesChanged();
		JobBoard.StorageChanged();
		foreach (Labor labor in due)
		{
			JobBoard.Forget(labor);
			IdleSearchBackoff.Forget(labor);
			labor.DelayBeforeAvailable = 0f;
		}
	}

	// A free worker (or one locked to a task) of a player's team with nothing to do: no task or an idle chore, nothing
	// in its hands, not fighting, not waiting for an order, not holding its position and not manning anything.
	internal static bool IsIdle(Labor labor)
	{
		if (!BricktronRecovery.Eligible(labor) || labor.IsPhasedOut || labor.Operable != null || labor.Activity == Activity.Fighting)
		{
			return false;
		}
		AutonomyStatus autonomy = labor.Autonomy;
		if (autonomy == null || (autonomy.Id != AutonomyStatus.Ids.freeAgent && autonomy.Id != AutonomyStatus.Ids.lockedToOperable))
		{
			return false;
		}
		if (labor.recepteur != null && !labor.recepteur.IsEmpty())
		{
			return false;
		}
		return IsChore(labor.CurrentTask) && IsChore(labor.PendingTask);
	}

	// No task, or a chore a task gave without a goal (the idle task's stroll or sit): not a task of a goal, not the
	// player's order and not the worker's instinct (a flight from an enemy).
	private static bool IsChore(Task task)
	{
		if (task == null)
		{
			return true;
		}
		if (task.Giver != null && task.Giver.GetComponent<Goal>() != null)
		{
			return false;
		}
		return task.InitialPackage != null && task.InitialPackage.DecisionSource == Labor.DecisionSource.Project;
	}

	// Goals nobody is on that this worker may take: a free worker any task of its team's, a worker the player put on a
	// task only that task's.
	private static bool HasWork(Labor labor)
	{
		if (labor.Autonomy.Id == AutonomyStatus.Ids.lockedToOperable && labor.Project != null && !(labor.Project is IdleProject))
		{
			return OpenGoalsOf(labor.Project) > 0;
		}
		if (!OpenByTeam.TryGetValue(labor.faction, out int open))
		{
			open = OpenGoals(labor.faction);
			OpenByTeam[labor.faction] = open;
		}
		return open > 0;
	}

	// The goals of the team's tasks (not the idle task, not raids) that are valid and have nobody on them.
	internal static int OpenGoals(Faction team)
	{
		Projects.Clear();
		ProjectDatabase.For(team).Projects().AddTo(Projects);
		int open = 0;
		foreach (IOperable<Labor> operable in Projects)
		{
			open += OpenGoalsOf(operable);
		}
		Projects.Clear();
		return open;
	}

	private static int OpenGoalsOf(IOperable<Labor> operable)
	{
		if (OpenByProject.TryGetValue(operable, out int known))
		{
			return known;
		}
		Project project = operable as Project;
		int open = 0;
		if (project != null && project.IsStillAlive && !(project is IdleProject) && !(project is RaidProject2))
		{
			Goals.Clear();
			foreach (IGoalProvider provider in project.GetGoalProviders())
			{
				provider?.GetAll(Goals);
			}
			foreach (Goal goal in Goals)
			{
				if (!goal.IsNullOrReleased() && goal.IsValid() && goal.AssignedWorkerCount() == 0)
				{
					open++;
				}
			}
			Goals.Clear();
		}
		OpenByProject[operable] = open;
		return open;
	}

	private static string Names(List<Labor> idle)
	{
		List<string> names = new List<string>();
		for (int i = 0; i < idle.Count && i < 8; i++)
		{
			names.Add(idle[i].name);
		}
		if (idle.Count > 8)
		{
			names.Add("+" + (idle.Count - 8));
		}
		return string.Join(", ", names.ToArray());
	}
}
