using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Components;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.Damage;
using Brix.Game.AI.InstructionType;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Input;
using Brix.Lifecycle.Pooling;
using Brix.UI.Icons;
using CastleStoryPlus.Core;
using CastleStoryPlus.WorkerAI;
using HarmonyLib;
using Motus.Behavior;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Combat;

// Fear for unarmed workers (#211). A worker without a soldier's gear (a builder: no sword and shield, no bow) that an
// enemy comes near ([Fear] Trigger Near: within [Fear] Distance blocks; Attacked: only once an enemy hits it; a hit
// always counts) stops what it does and runs to safety: the team's home crystal, or the nearest of its healing wards
// and the crystal ([Fear] Shelter), leaving out a shelter with an enemy near it. On the way it ignores enemies and
// sprints if the team has researched Sprint; there it waits. Once no enemy has been near it for [Fear] CalmSeconds it
// goes back to what it did on its own before (its task, free agent). A worker with no way to safety (no shelter free
// of enemies, its run there failed for want of a route, it did not get there in FleeSeconds, or enemies reach it at
// the shelter) is cornered: it fights back against the enemies that reach it, as a last resort (Fallback Fight, the
// game's instinct; the UnarmedWorkers feature lets it), or stands still without fighting (Hold) until the danger is
// gone. A player's order always wins: a worker with an order of the player (or in a call to arms), on hold position or
// held after a move order is left alone, and an order given while it is afraid ends the fear. Retreating fighters
// (Retreat) are left to that feature. Enemies are snapshot once per check (four a second, FearRules.CheckSeconds), so
// a check costs workers x enemies distance tests and nothing in peace time. A worker sees enemies within [Fear]
// Distance (20 blocks by default, #312) and its run interrupts what it did at once; a shelter counts as taken only
// with an enemy within FearRules.ShelterRadius of it, so the farther sight does not corner more workers. Host only (the orders run there and the game syncs the
// units); not in the world editor.
[Feature(Features.WorkerFear, Features.WorkerFearInfo)]
internal class WorkerFear : MonoBehaviour
{
	private enum Phase
	{
		// Running to the shelter.
		Fleeing,

		// At the shelter, waiting for the danger to pass.
		Sheltering,

		// No way to safety: the fallback.
		Cornered
	}

	private class State
	{
		public Phase Phase;

		public Vector3 Destination;

		// When the phase began.
		public float Since;

		// When an enemy was last near (or hit it).
		public float DangerAt;

		// The autonomy before the fear's order, and the one the order left (the game treats it as a player's order).
		public AutonomyStatus Before;

		public AutonomyStatus Ordered;
	}

	private const float CheckSeconds = FearRules.CheckSeconds;

	private const float ArriveDistance = 4f;

	// Running ends after this even if the shelter was not reached (a long detour, a blocked way): cornered.
	private const float FleeSeconds = 60f;

	internal static ConfigEntry<FearTrigger> Trigger;

	internal static ConfigEntry<int> Distance;

	internal static ConfigEntry<FearShelter> Shelter;

	internal static ConfigEntry<FearFallback> Fallback;

	internal static ConfigEntry<float> CalmSeconds;

	private static readonly Dictionary<Labor, State> Afraid = new Dictionary<Labor, State>();

	// The units an afraid worker ended its fear with while the fear's order still ran: their autonomy is put back again
	// when that order ends (the game sets the order's end autonomy then).
	private static readonly Dictionary<Labor, AutonomyStatus> RestoreOnEnd = new Dictionary<Labor, AutonomyStatus>();

	// The enemies of this check: position and faction, one entry each.
	private static readonly List<Vector3> EnemyAt = new List<Vector3>();

	private static readonly List<Faction> EnemyFaction = new List<Faction>();

	private static readonly List<Labor> Units = new List<Labor>();

	private static readonly List<Labor> Workers = new List<Labor>();

	private static readonly List<Labor> Done = new List<Labor>();

	private static float _enemiesAt = -1f;

	private static readonly LaborInstruction<Vector3> FleeOrder = new LaborInstruction<Vector3>("Flee", IconKeys.DropThere, (Labor labor, Vector3 destination) => FleeNode(labor, destination));

	private static readonly LaborInstruction<Vector3> HoldOrder = new LaborInstruction<Vector3>("Afraid", IconKeys.DropThere, (Labor labor, Vector3 at) => HoldNode(labor));

	private float _nextCheck;

	private static void Enable()
	{
		Trigger = Plugin.Cfg.Bind("Fear", "Trigger", FearTrigger.Near, "What makes a worker without a soldier's gear afraid: Near (an enemy within Distance blocks, or a hit) or Attacked (only a hit by an enemy).");
		Distance = Plugin.Cfg.Bind("Fear", "Distance", FearRules.DefaultDistance, new ConfigDescription("Blocks: a worker sees an enemy this near and runs (Trigger Near), and stays afraid while one is this near.", new AcceptableValueRange<int>(3, 40)));
		// 10 was the default before #312 (workers saw a charging enemy too late): a config still holding it is moved to
		// the new default, once (a player who sets 10 again afterwards keeps it).
		ConfigEntry<bool> moved = Plugin.Cfg.Bind("Fear", "DistanceMovedTo20", false, "Set when Distance was moved from the old default 10 to 20.");
		if (!moved.Value)
		{
			Distance.Value = FearRules.MigratedDistance(Distance.Value);
			moved.Value = true;
		}
		Shelter = Plugin.Cfg.Bind("Fear", "Shelter", FearShelter.Crystal, "Where an afraid worker runs to: Crystal (the home crystal) or WardOrCrystal (the nearest of the team's healing wards and the home crystal). A shelter with an enemy near it is left out.");
		Fallback = Plugin.Cfg.Bind("Fear", "Fallback", FearFallback.Fight, "What a worker with no way to safety does: Fight (fights back against the enemies that reach it, as a last resort) or Hold (stands still without fighting until the danger is gone).");
		CalmSeconds = Plugin.Cfg.Bind("Fear", "CalmSeconds", 8f, new ConfigDescription("Seconds without an enemy near before an afraid worker goes back to work.", new AcceptableValueRange<float>(1f, 120f)));
		GameSession.OnLeave(() =>
		{
			Afraid.Clear();
			RestoreOnEnd.Clear();
			EnemyAt.Clear();
			EnemyFaction.Clear();
			_enemiesAt = -1f;
		});
		Plugin.Root.AddComponent<WorkerFear>();
	}

	internal static bool IsAfraid(Labor labor)
	{
		return labor != null && Afraid.Count > 0 && Afraid.ContainsKey(labor);
	}

	// Running or sheltering (not cornered): the worker does not fight.
	internal static bool IsFleeing(Labor labor)
	{
		return labor != null && Afraid.Count > 0 && Afraid.TryGetValue(labor, out State state) && state.Phase != Phase.Cornered;
	}

	// Cornered with Fallback Fight: the worker fights back (the UnarmedWorkers feature lets its instinct through).
	internal static bool FightsBack(Labor labor)
	{
		return labor != null && Afraid.Count > 0 && Afraid.TryGetValue(labor, out State state) && state.Phase == Phase.Cornered && FearRules.FightsWhenCornered(Fallback.Value);
	}

	// Whether the instinct is kept from sending the worker to fight: while it runs, shelters, or holds still cornered.
	internal static bool SuppressFight(Labor labor)
	{
		return IsAfraid(labor) && !FightsBack(labor);
	}

	internal static void Forget(Labor labor)
	{
		Afraid.Remove(labor);
		RestoreOnEnd.Remove(labor);
	}

	private static bool Active()
	{
		return NetworkServer.active && InputModeController.DefaultMode != InputMode.worldEditor;
	}

	// ---- who is afraid

	private static bool IsAlive(Labor labor)
	{
		if (labor.IsNullOrReleased() || labor.state == null || !labor.gameObject.activeInHierarchy)
		{
			return false;
		}
		Locomotion4 locomotion = (labor.navigation != null) ? labor.navigation.Locomotion : null;
		return locomotion == null || !locomotion.IsCorpse;
	}

	// A player's worker that may be afraid now: unarmed, alive, not in the hands of the player (an order, a call to
	// arms, hold position, held after a move) and not retreating.
	private static bool MayFear(Labor labor)
	{
		if (!UnarmedWorkersPatch.IsUnarmedWorker(labor) || !IsAlive(labor))
		{
			return false;
		}
		if (labor.Autonomy == AutonomyStatus.HoldingPosition || PlayerOrdersFirst.HasPlayerOrder(labor) || HoldAfterOrder.IsHeld(labor))
		{
			return false;
		}
		return !Retreat.IsRetreating(labor);
	}

	// A unit that can hurt a worker: any unit of another faction but an unarmed worker of a player, and but a treasure
	// chest's guardian that is calm (it does not attack until provoked, so workers may work next to the ruins).
	private static bool IsThreat(Labor labor)
	{
		return labor.faction != null && labor.Profession != null && !UnarmedWorkersPatch.IsUnarmedWorker(labor) && !CastleStoryPlus.Treasure.BeastTemper.IsCalm(labor);
	}

	// Takes the enemies' places once per check; fills Workers with the players' unarmed workers.
	private static void Snapshot()
	{
		EnemyAt.Clear();
		EnemyFaction.Clear();
		Workers.Clear();
		Live<Labor>.Active(Units);
		foreach (Labor labor in Units)
		{
			if (labor == null || labor.faction == null || !IsAlive(labor))
			{
				continue;
			}
			if (UnarmedWorkersPatch.IsUnarmedWorker(labor))
			{
				Workers.Add(labor);
			}
			else if (IsThreat(labor))
			{
				EnemyAt.Add(labor.transform.position);
				EnemyFaction.Add(labor.faction);
			}
		}
		Units.Clear();
		_enemiesAt = Time.time;
	}

	// Whether an enemy of the faction stands within radius of the place (of this check's snapshot).
	private static bool EnemyNear(Faction faction, Vector3 at, float radius)
	{
		for (int i = 0; i < EnemyAt.Count; i++)
		{
			Vector3 e = EnemyAt[i];
			if (FearRules.Near(at.x, at.y, at.z, e.x, e.y, e.z, radius) && Affiliation.IsEnemy(faction, EnemyFaction[i]))
			{
				return true;
			}
		}
		return false;
	}

	// ---- the shelter

	// The nearest shelter of the worker's team with no enemy near it ([Fear] Shelter); false when there is none.
	private static bool FindShelter(Labor labor, out Vector3 destination)
	{
		destination = Vector3.zero;
		Faction faction = labor.faction;
		float radius = FearRules.ShelterDangerRadius(Distance.Value);
		Vector3 position = labor.transform.position;
		float best = float.MaxValue;
		bool found = false;
		FireflyNest nest = HomeCrystal.Of(faction);
		if (nest != null && !EnemyNear(faction, nest.transform.position, radius))
		{
			destination = nest.transform.position;
			best = (destination - position).sqrMagnitude;
			found = true;
		}
		if (Shelter.Value != FearShelter.WardOrCrystal)
		{
			return found;
		}
		HashSet<GameObject> wards = BrixSingleton<AutoList>.Instance?.GetInstances(ObjetsDynamiques.HealingWard);
		if (wards == null)
		{
			return found;
		}
		foreach (GameObject ward in wards)
		{
			if (ward == null || !ward.activeInHierarchy || !faction.IsSame(ward))
			{
				continue;
			}
			Vector3 at = ward.transform.position;
			float distance = (at - position).sqrMagnitude;
			if (distance < best && !EnemyNear(faction, at, radius))
			{
				best = distance;
				destination = at;
				found = true;
			}
		}
		return found;
	}

	// ---- the fear

	// The worker becomes afraid: it runs to a shelter, or is cornered when there is none.
	private static void Scare(Labor labor)
	{
		State state = new State { Since = Time.time, DangerAt = Time.time, Before = labor.Autonomy };
		Afraid[labor] = state;
		RestoreOnEnd.Remove(labor);
		if (!FindShelter(labor, out Vector3 destination))
		{
			Plugin.Log.LogDebug("WorkerFear: " + labor.name + " is afraid and has no shelter");
			Corner(labor, state, "no shelter free of enemies");
			return;
		}
		state.Phase = Phase.Fleeing;
		state.Destination = destination;
		Plugin.Log.LogDebug("WorkerFear: " + labor.name + " flees to " + destination.ToString("0"));
		FleeOrder.Send(labor, destination, Labor.DecisionSource.User);
		state.Ordered = labor.Autonomy;
		BreakOffCurrentTask(labor);
		// Research > Sprint: a worker running to safety sprints if it can.
		CastleStoryPlus.Upgrades.Sprint.TryStart(labor, CastleStoryPlus.Upgrades.SprintTrigger.Flee);
	}

	// The run starts at once (#312): a task of the worker's own that may not be interrupted (a stroke) would otherwise
	// keep the run waiting behind it until it ends. PlayerOrdersFirst breaks such a task off for any order with the
	// player's source, the fear's run included; without that feature it is done here, the same way.
	private static void BreakOffCurrentTask(Labor labor)
	{
		if (Plugin.LoadedFeatures.TryGetValue(Features.PlayerOrdersFirst, out bool on) && on)
		{
			return;
		}
		Task current = labor.CurrentTask;
		if (current != null && current != labor.PendingTask && !current.CanInterrupt && current.Status == TaskProgression.Running && IsFearTask(labor.PendingTask))
		{
			Plugin.Log.LogDebug("WorkerFear: " + labor.name + " breaks off '" + current.Description + "' to run");
			PlayerOrdersFirst.BreakOff(labor);
		}
	}

	// No way to safety: fight back (the worker's own autonomy again, its instinct does the rest) or stand still.
	// orderRuns: the fear's run may still be going (false when it has just ended).
	private static void Corner(Labor labor, State state, string why, bool orderRuns = true)
	{
		state.Phase = Phase.Cornered;
		state.Since = Time.time;
		Plugin.Log.LogDebug("WorkerFear: " + labor.name + " is cornered (" + why + "), " + Fallback.Value);
		if (FearRules.FightsWhenCornered(Fallback.Value))
		{
			if (orderRuns && (IsFearTask(labor.CurrentTask) || IsFearTask(labor.PendingTask)))
			{
				labor.AbortWorkSignal.Invoke(TaskResult.ProjectCancelledTask);
			}
			Restore(labor, state);
			return;
		}
		// The hold replaces a run that is still going (the run's end is passed by: cornered).
		HoldOrder.Send(labor, labor.transform.position, Labor.DecisionSource.User);
		state.Ordered = labor.Autonomy;
	}

	// The fear is over: the worker goes back to what it did on its own before. A new order of the player meanwhile set
	// another autonomy, which is kept.
	private static void End(Labor labor, State state)
	{
		Afraid.Remove(labor);
		if (labor.IsNullOrReleased())
		{
			return;
		}
		Plugin.Log.LogDebug("WorkerFear: " + labor.name + " is calm again");
		if (state.Phase != Phase.Cornered || !FearRules.FightsWhenCornered(Fallback.Value))
		{
			Restore(labor, state);
			if (state.Before != null && (IsFearTask(labor.CurrentTask) || IsFearTask(labor.PendingTask)))
			{
				RestoreOnEnd[labor] = state.Before;
			}
			// Still on its way: the run would go on to the shelter (the wait there ends at once), however far it is.
			if (state.Phase == Phase.Fleeing && IsFearTask(labor.CurrentTask))
			{
				labor.AbortWorkSignal.Invoke(TaskResult.ProjectCancelledTask);
			}
		}
	}

	private static void Restore(Labor labor, State state)
	{
		if (labor == null || state.Before == null || state.Ordered == null)
		{
			return;
		}
		AutonomyStatus now = labor.Autonomy;
		if (now == state.Ordered || now == state.Ordered.OnTaskEnded)
		{
			labor.Autonomy = state.Before;
		}
	}

	internal static bool IsFearTask(Task task)
	{
		if (task == null || task.InitialPackage == null)
		{
			return false;
		}
		return task.InitialPackage is OrderPackage<Labor, Vector3> package && (package.InstructionValue == FleeOrder || package.InstructionValue == HoldOrder);
	}

	// Run to the shelter without stopping for enemies, then wait there until the fear is over.
	private static Node FleeNode(Labor labor, Vector3 destination)
	{
		return (StaticNode)Node.Sequence.Do(labor.RunToward(Location.Of(destination), precise: false, aggressive: false)).Do((Labor self) => Arrived(self), labor).Do(Node.WaitFor.Condition((Labor self) => !IsAfraid(self), labor));
	}

	// Stand still until the fear is over.
	private static Node HoldNode(Labor labor)
	{
		return (StaticNode)Node.Sequence.Do(Node.WaitFor.Condition((Labor self) => !IsAfraid(self), labor));
	}

	private static void Arrived(Labor labor)
	{
		if (Afraid.TryGetValue(labor, out State state) && state.Phase == Phase.Fleeing)
		{
			state.Phase = Phase.Sheltering;
			state.Since = Time.time;
		}
	}

	// ---- the game's events

	// Server: the worker took damage (attacker: who hit it, null for a fall or an unknown source).
	internal static void OnDamaged(BricktronDamageReceiver receiver, GameObject attacker)
	{
		if (!Active() || receiver == null || receiver.CurrentHP <= 0f)
		{
			return;
		}
		Labor labor = receiver.Labor;
		if (labor == null || labor.faction == null)
		{
			return;
		}
		bool afraid = Afraid.TryGetValue(labor, out State state);
		if (!afraid && !MayFear(labor))
		{
			return;
		}
		bool byEnemy;
		if (attacker != null)
		{
			byEnemy = Affiliation.IsEnemy(attacker, labor.gameObject);
		}
		else
		{
			if (Time.time - _enemiesAt > CheckSeconds)
			{
				Snapshot();
			}
			byEnemy = EnemyNear(labor.faction, labor.transform.position, Distance.Value);
		}
		if (!byEnemy)
		{
			return;
		}
		if (afraid)
		{
			state.DangerAt = Time.time;
			return;
		}
		if (FearRules.Scared(Trigger.Value, enemyNear: false, attacked: true))
		{
			Scare(labor);
		}
	}

	// Server: a task of the worker ended (after the game set the autonomy for the end of the order).
	internal static void OnTaskEnded(Labor labor, Task task)
	{
		if (labor == null || !IsFearTask(task))
		{
			return;
		}
		// The fear's order is no player order: no wait for the player's next one (WorkerAI).
		HoldAfterOrder.Release(labor);
		if (RestoreOnEnd.TryGetValue(labor, out AutonomyStatus before))
		{
			RestoreOnEnd.Remove(labor);
			if (labor.PendingTask == null)
			{
				labor.Autonomy = before;
			}
			return;
		}
		if (!Afraid.TryGetValue(labor, out State state))
		{
			return;
		}
		bool fearGoesOn = IsFearTask(labor.CurrentTask) || IsFearTask(labor.PendingTask);
		if (!fearGoesOn && PlayerOrdersFirst.HasPlayerOrder(labor))
		{
			// The player's order takes over (and set its own autonomy).
			Afraid.Remove(labor);
			return;
		}
		if (state.Phase == Phase.Cornered)
		{
			return;
		}
		if (task.result == TaskResult.PathFailed || task.result == TaskResult.CouldNotReach || task.result == TaskResult.WorkerFailed)
		{
			Corner(labor, state, "no route to the shelter (" + task.result + ")", orderRuns: false);
			return;
		}
		// Broken off by something else (a reset of the bricktrons, a task): the worker goes back to what it did.
		Afraid.Remove(labor);
		Restore(labor, state);
	}

	// ---- the check

	private void Update()
	{
		if (Time.time < _nextCheck || !Active())
		{
			return;
		}
		_nextCheck = Time.time + CheckSeconds;
		Snapshot();
		float now = Time.time;
		float radius = Distance.Value;
		float shelterRadius = FearRules.ShelterDangerRadius(radius);
		if (Afraid.Count > 0)
		{
			Done.Clear();
			foreach (KeyValuePair<Labor, State> entry in Afraid)
			{
				Labor labor = entry.Key;
				if (labor == null || !IsAlive(labor) || !UnarmedWorkersPatch.IsUnarmedWorker(labor))
				{
					// Dead, gone, or it took up a soldier's gear.
					Done.Add(labor);
					continue;
				}
				if (EnemyNear(labor.faction, labor.transform.position, radius))
				{
					entry.Value.DangerAt = now;
				}
			}
			foreach (Labor labor in Done)
			{
				if (labor != null && Afraid.TryGetValue(labor, out State gone))
				{
					Restore(labor, gone);
				}
				Forget(labor);
			}
			Done.Clear();
			foreach (KeyValuePair<Labor, State> entry in Afraid)
			{
				Labor labor = entry.Key;
				State state = entry.Value;
				if (FearRules.Calm(now, state.DangerAt, CalmSeconds.Value))
				{
					Done.Add(labor);
					continue;
				}
				if (state.Phase == Phase.Fleeing)
				{
					if (FearRules.Arrived((labor.transform.position - state.Destination).sqrMagnitude, ArriveDistance))
					{
						state.Phase = Phase.Sheltering;
						state.Since = now;
					}
					else if (now - state.Since > FleeSeconds)
					{
						Corner(labor, state, "did not reach the shelter in " + FleeSeconds + " s");
					}
					else if (EnemyNear(labor.faction, state.Destination, shelterRadius))
					{
						// The enemies got to the shelter first (an invasion makes for the crystal): no running into them.
						Corner(labor, state, "enemies at the shelter");
					}
				}
				else if (state.Phase == Phase.Sheltering && EnemyInReach(labor))
				{
					Corner(labor, state, "enemies reached the shelter");
				}
			}
			foreach (Labor labor in Done)
			{
				if (Afraid.TryGetValue(labor, out State state))
				{
					End(labor, state);
				}
			}
			Done.Clear();
		}
		if (EnemyAt.Count == 0 || Trigger.Value != FearTrigger.Near)
		{
			Workers.Clear();
			return;
		}
		foreach (Labor labor in Workers)
		{
			if (Afraid.ContainsKey(labor) || !EnemyNear(labor.faction, labor.transform.position, radius))
			{
				continue;
			}
			if (MayFear(labor) && FearRules.Scared(Trigger.Value, enemyNear: true, attacked: false))
			{
				Scare(labor);
			}
		}
		Workers.Clear();
	}

	// The game's instinct sees an enemy within the worker's reach.
	private static bool EnemyInReach(Labor labor)
	{
		LaborInstinct instinct = labor.instinct;
		return instinct != null && instinct.validEnemy != null && instinct.enemyIsClose == LaborInstinct.EnemyProximity.Close;
	}
}

[Feature(Features.WorkerFear, Features.WorkerFearInfo)]
[HarmonyPatch(typeof(BricktronDamageReceiver), nameof(BricktronDamageReceiver.ApplyDamage), new[] { typeof(float), typeof(DamageType), typeof(DamageReaction), typeof(Vector3), typeof(Vector3), typeof(float), typeof(GameObject) })]
internal static class WorkerFearDamagePatch
{
	private static void Postfix(BricktronDamageReceiver __instance, GameObject attacker)
	{
		WorkerFear.OnDamaged(__instance, attacker);
	}
}

// The instinct ("an enemy is near, fight it") is skipped while a worker runs from it, shelters or holds still.
[Feature(Features.WorkerFear, Features.WorkerFearInfo)]
[HarmonyPatch(typeof(Labor), "HasToFight")]
internal static class WorkerFearInstinctPatch
{
	private static bool Prefix(Labor __instance, ref bool __result)
	{
		if (WorkerFear.SuppressFight(__instance))
		{
			__result = false;
			return false;
		}
		return true;
	}
}

// The fear's order ended: cornered when it found no route, back to work when it was over. Last, after the game set the
// end autonomy and the hold after a player's order (HoldAfterOrder) was decided.
[Feature(Features.WorkerFear, Features.WorkerFearInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.OnTaskEnded))]
internal static class WorkerFearTaskEndPatch
{
	[HarmonyPriority(Priority.Last)]
	private static void Postfix(Labor __instance, Task t)
	{
		if (NetworkServer.active)
		{
			WorkerFear.OnTaskEnded(__instance, t);
		}
	}
}

// A unit taken from the pool starts fresh.
[Feature(Features.WorkerFear, Features.WorkerFearInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.OnRequested))]
internal static class WorkerFearResetPatch
{
	private static void Prefix(Labor __instance)
	{
		WorkerFear.Forget(__instance);
	}
}
