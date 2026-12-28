using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.InstructionType;
using Brix.Game.AI.KnowledgeSpace;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Game.Semantique;
using CastleStoryPlus.Core;
using CastleStoryPlus.Economy;
using HarmonyLib;
using Motus.Behavior;
using Smooth.Slinq;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Less dead time between tasks, and transport thought into them:
// - a finished work task waits 1 tick instead of 10, and the worker is available again at once instead of after
//   0.05 s, so the next search starts right away;
// - materials are fetched from the stockpile that makes the shortest trip worker -> stockpile -> destination
//   (blueprint, workshop), instead of the stockpile nearest the worker;
// - a worker whose bag is full after digging, felling or harvesting stores it as the end of that task, instead of
//   waiting for a separate idle round that only comes once every project has turned it down;
// - a digger whose bag is not full and that finds no task right after a dig waits up to DigBagRules.HoldSeconds for
//   the area's next block instead of going to store at once (issue #305), and the area looks for newly opened blocks
//   at once (DigBagRules).
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
internal static class TaskFlow
{
	private const int DefaultDelayOnFinished = 10;

	// A player's digger that finished a dig without storing: where, and when.
	private sealed class DigHold
	{
		public Project Project;

		public bool FitsOnly;

		public float EndedAt;

		public float NextCheck;

		// Whether it has been held (it found no task after the dig) since.
		public bool Held;
	}

	private static readonly Dictionary<Labor, DigHold> DigHolds = new Dictionary<Labor, DigHold>();

	// When each dig area was last asked to look for newly opened blocks.
	private static readonly Dictionary<Project, float> Refreshed = new Dictionary<Project, float>();

	private static void Enable()
	{
		GameSession.OnLeave(() =>
		{
			DigHolds.Clear();
			Refreshed.Clear();
		});
	}

	private const int DelayOnFinished = 1;

	// Where the materials being fetched are going; set while a fetch picks its source.
	[ThreadStatic]
	private static bool _hasDestination;

	[ThreadStatic]
	private static Vector3 _destination;

	internal static void BeginFetch(Vector3 destination)
	{
		_hasDestination = true;
		_destination = destination;
	}

	internal static void EndFetch()
	{
		_hasDestination = false;
	}

	internal static bool TryGetDestination(out Vector3 destination)
	{
		destination = _destination;
		return _hasDestination;
	}

	internal static void ShortenFinish(Task task)
	{
		if (task.Giver != null && task.Giver.GetComponent<Goal>() != null && task.DelayOnFinished == DefaultDelayOnFinished)
		{
			task.DelayOnFinished = DelayOnFinished;
		}
	}

	// The materials' source, chosen with the destination in mind; the game's per-decision cache is skipped, it is
	// keyed by resource only and would return the source picked for another destination.
	internal static GameObject FindForDestination(Labor labor, Description wanted)
	{
#if !ESSENTIALS
		// A workshop's ingredients at different resource priorities: the lowest cost first (ResourcePriority).
		if (Plugin.IsEnabled(Features.ResourcePriority) && ResourcePriority.TryChoose(labor, wanted, cached: false, out GameObject chosen, out _))
		{
			return chosen;
		}
#endif
		foreach (Ressource resource in wanted.GetRessources().ToList())
		{
			if (resource.quantifiable.valeur == 0)
			{
				continue;
			}
			GameObject item = labor.FindOneResource(resource);
			if (!item.IsNullOrReleased() && labor.recepteur.HasRoomFor(item))
			{
				return item;
			}
		}
		return null;
	}

	// Ends a dig, tree or harvest task with storing the bag when it is full and a storage has room. After digging,
	// also when the bag is not full but none of the area's other blocks fits in it any more (the game digs only
	// what fits): the worker would only be turned down by every block and stand idle until it stored by itself.
	// project and fitsOnly: the dig's area and whether it digs only what fits, taken when the task began (the dug
	// block's goal may be released by now).
	internal static Node StoreIfFull(Labor labor, Goal goal, Project project, bool fitsOnly)
	{
		if (labor == null || labor.recepteur == null)
		{
			return Node.Empty;
		}
		DigGoal dig = goal as DigGoal;
		if (labor.recepteur.IsFull() || NoDigFits(labor, project, fitsOnly, goal))
		{
			foreach (IDescriptor item in labor.recepteur.StoredItems)
			{
				if (item != null && item.GameObject != null && labor.BestRecepteurToStore(item.GameObject) != null)
				{
					DigHolds.Remove(labor);
					return labor.GoStoreInBestStorage();
				}
				break;
			}
		}
		RecordDig(labor, dig, project, fitsOnly);
		return Node.Empty;
	}

	// A player's digger finished a dig and keeps its bag: if it finds no task next, it waits for the area's next block.
	private static void RecordDig(Labor labor, DigGoal dig, Project project, bool fitsOnly)
	{
		if (dig == null || project == null || !NetworkServer.active || labor.recepteur.IsEmpty() || labor.faction == null || labor.faction.isAI)
		{
			DigHolds.Remove(labor);
			return;
		}
		if (DigHolds.Count > 200)
		{
			PruneDigHolds();
		}
		DigHolds[labor] = new DigHold { Project = project, FitsOnly = fitsOnly, EndedAt = Time.time };
	}

	private static void PruneDigHolds()
	{
		List<Labor> gone = new List<Labor>();
		foreach (KeyValuePair<Labor, DigHold> pair in DigHolds)
		{
			if (pair.Key.IsNullOrReleased() || Time.time - pair.Value.EndedAt > DigBagRules.HoldSeconds)
			{
				gone.Add(pair.Key);
			}
		}
		foreach (Labor labor in gone)
		{
			DigHolds.Remove(labor);
		}
	}

	// Whether a worker that found no task (the idle task is asked) waits for its dig area's next block instead of going
	// to store its bag (issue #305). A quarry only has a task for a block that touches open air, and the game looks for
	// newly opened blocks once every 15 seconds: a digger that had dug the last open block of a layer, or of its corner
	// of it, found nothing to dig and went to store 3 or 15 pieces. Now it waits (DigBagRules.Holds) while the area
	// is asked to look for new blocks at once; it stores as before after DigBagRules.HoldSeconds, with a full bag, with
	// something else in its bag, when nothing takes its load, when none of the area's blocks fits in the bag any more,
	// or when it has been put on another task. Host only.
	internal static bool HoldForDig(Labor labor)
	{
		if (!NetworkServer.active || labor.IsNullOrReleased() || !DigHolds.TryGetValue(labor, out DigHold hold))
		{
			return false;
		}
		float now = Time.time;
		float since = now - hold.EndedAt;
		if (labor.recepteur == null || labor.recepteur.IsEmpty() || since > DigBagRules.HoldSeconds || hold.Project.IsNullOrReleased() || !OnProject(labor, hold.Project))
		{
			EndHold(labor, hold, "its wait is over");
			return false;
		}
		if (now < hold.NextCheck)
		{
			return hold.Held;
		}
		hold.NextCheck = now + DigBagRules.CheckSeconds;
		bool full = labor.recepteur.IsFull();
		int foreign = ForeignCarried(labor);
		// The cheap part first; the look through the area's blocks and the storage check only when it holds.
		bool holds = DigBagRules.Holds(since, full, foreign, true, false)
			&& DigBagRules.Holds(since, full, foreign, labor.BestRecepteurToStoreInventory() != null, NoDigFits(labor, hold.Project, hold.FitsOnly, null));
		if (!holds)
		{
			EndHold(labor, hold, "none of the area's blocks is for it");
			return false;
		}
		if (LookedAndEmpty(hold.Project, hold.EndedAt))
		{
			EndHold(labor, hold, "the area has nothing left to dig");
			return false;
		}
		if (!hold.Held)
		{
			hold.Held = true;
			Plugin.Log.LogInfo("TaskFlow: " + labor.name + " found nothing to dig in " + hold.Project.name + " with " + labor.recepteur.ContentString() + ": waits for the next block before it stores");
		}
		RequestRefresh(hold.Project);
		return true;
	}

	private static void EndHold(Labor labor, DigHold hold, string why)
	{
		DigHolds.Remove(labor);
		if (hold.Held && !labor.IsNullOrReleased() && labor.recepteur != null && !labor.recepteur.IsEmpty())
		{
			Plugin.Log.LogInfo("TaskFlow: " + labor.name + " stores " + labor.recepteur.ContentString() + " after waiting for a block (" + why + ")");
		}
	}

	// A free worker, or one the player put on the dig's area.
	private static bool OnProject(Labor labor, Project project)
	{
		Project own = labor.Project;
		return own == null || own is IdleProject || own == project;
	}

	// Asks the dig area to look for newly opened blocks now instead of at its next round (a quarry every 15 s, a tunnel
	// every 100 ticks), at most every DigBagRules.RefreshSeconds.
	private static void RequestRefresh(Project project)
	{
		float now = Time.time;
		if (Refreshed.TryGetValue(project, out float at) && !DigBagRules.MayRefresh(now - at))
		{
			return;
		}
		if (Refreshed.Count > 64)
		{
			List<Project> gone = new List<Project>();
			foreach (Project known in Refreshed.Keys)
			{
				if (known.IsNullOrReleased())
				{
					gone.Add(known);
				}
			}
			foreach (Project known in gone)
			{
				Refreshed.Remove(known);
			}
		}
		Refreshed[project] = now;
		if (project is TunnelProject tunnel)
		{
			tunnel.RefreshGoal();
			return;
		}
		foreach (IGoalProvider provider in project.GetGoalProviders())
		{
			// Only between two looks: asked during one, the game ends the look's wait for its spawns at once, does not
			// count the look as done (QuarryStairs never hears of it) and starts the next look over, dropping the spawns
			// still queued.
			if (provider is VoxelGoalProvider voxels && voxels.CanUpdate && BetweenLooks(voxels))
			{
				voxels.StartUpdate();
			}
		}
	}

	private static readonly List<Goal> DigGoals = new List<Goal>();

	// Not in the middle of a look for blocks (feeding its spawner or waiting for the spawns).
	private static bool BetweenLooks(VoxelGoalProvider voxels)
	{
		return voxels.enumerator == null || (voxels.enumerationDone && voxels.goalSpawner != null && voxels.goalSpawner.Done());
	}

	// A quarry whose look finished after the dig and found no block left: the digger has nothing more to wait for.
	private static bool LookedAndEmpty(Project project, float since)
	{
		if (project == null || project.IsNullOrReleased() || project is TunnelProject)
		{
			return false;
		}
		bool anyVoxels = false;
		DigGoals.Clear();
		foreach (IGoalProvider provider in project.GetGoalProviders())
		{
			if (provider is VoxelGoalProvider voxels)
			{
				anyVoxels = true;
				if (!BetweenLooks(voxels) || voxels.timeAtLastRefresh <= since)
				{
					DigGoals.Clear();
					return false;
				}
			}
			provider?.GetAll(DigGoals);
		}
		foreach (Goal goal in DigGoals)
		{
			if (goal is DigGoal dig && !dig.IsNullOrReleased() && dig.IsValid())
			{
				DigGoals.Clear();
				return false;
			}
		}
		DigGoals.Clear();
		return anyVoxels;
	}

	// A block the worker would not dig anyway (its resource is at the quarry's limit or at 0 in the resource
	// priorities): it does not count as a block that fits. A bag with room only for such blocks is stored at once, instead
	// of the worker standing about with a bag that no block can use (issue #124).
	private static bool LeftAlone(Labor labor, DigGoal dig)
	{
#if ESSENTIALS
		return false;
#else
		if (Plugin.IsEnabled(Features.QuarryLimit) && dig.ResourceSetting is QuarryData data && QuarryLimit.All(data) != null)
		{
			int flag = QuarryLimit.FlagOf(Voxel.GetBlockInfo(dig.voxel.position).ResourceKey);
			if (flag != 0 && QuarryLimit.Reached(data, flag))
			{
				return true;
			}
		}
		return Plugin.IsEnabled(Features.ResourcePriority) && ResourcePriority.Customised(labor.faction) && ResourcePriority.Applies(dig) && ResourcePriority.Get(labor.faction, dig) == ResourcePriority.Never;
#endif
	}

	// A piece a quarry gives: stone, crystals, ore, coal.
	private static bool IsDigYield(IDescriptor item)
	{
		Description d = item.Description;
		return d.Value<Stones>() + d.Value<BlueCrystal>() + d.Value<OrangeCrystal>() + d.Value<RawIron>() + d.Value<Clay>() > 0;
	}

	// How many pieces in the bag are not what a digger takes up (stone, crystals, ore, coal): glass from a furnace, planks...
	internal static int ForeignCarried(Labor labor)
	{
		if (labor == null || labor.recepteur == null || labor.recepteur.IsEmpty())
		{
			return 0;
		}
		int total = 0;
		int dug = 0;
		foreach (IDescriptor item in labor.recepteur.StoredItems)
		{
			if (item == null)
			{
				continue;
			}
			total++;
			if (IsDigYield(item))
			{
				dug++;
			}
		}
		return RecoveryRules.ForeignCount(total, dug);
	}

	// A foreign piece in the bag that a storage takes.
	private static bool CanStoreForeign(Labor labor)
	{
		foreach (IDescriptor item in labor.recepteur.StoredItems)
		{
			if (item != null && item.GameObject != null && !IsDigYield(item) && labor.BestRecepteurToStore(item.GameObject) != null)
			{
				return true;
			}
		}
		return false;
	}

	private static StaticNode DropBag(Labor labor)
	{
		return (StaticNode)Node.Sequence.Do((Labor l) =>
		{
			l.recepteur.DropAll();
		}, labor);
	}

	// Starts a dig task: what the bag holds that is not a digger's load is put into a storage first. The worker took
	// the glass from a furnace, joined a quarry with it in its hands and dug a few blocks before it went to store it,
	// and the dig's count of what still fits did not see the glass in the bag (issues #129 and #124). When no storage
	// takes the foreign piece the bag is put down where the worker stands (the clean-up picks it up again), so the dig
	// is never held up by it.
	internal static Node StoreForeignFirst(Labor labor, Goal goal)
	{
		if (ForeignCarried(labor) == 0)
		{
			return Node.Empty;
		}
		if (!CanStoreForeign(labor))
		{
			Plugin.Log.LogInfo("TaskFlow: " + labor.name + " carries " + labor.recepteur.ContentString() + " and no storage takes it: put down before it digs");
			return DropBag(labor);
		}
		Plugin.Log.LogInfo("TaskFlow: " + labor.name + " carries " + labor.recepteur.ContentString() + ": stores it before it digs");
		return (StaticNode)Node.Catcher.Do(labor.GoStoreInBestStorage()).Catch((Exceptions.CouldNotFindStorageForInventory e, Labor l) => DropBag(l), labor);
	}

	// Whether the area has blocks left that nobody else is on and none of them fits in the bag (the game digs only
	// what fits: fitsOnly, DigGoal.DigOnlyWhatFitsInBag). An area with no such block left at all is not "none fits".
	private static bool NoDigFits(Labor labor, Project project, bool fitsOnly, Goal finished)
	{
		if (!fitsOnly || project == null || project.IsNullOrReleased())
		{
			return false;
		}
		Description carried = labor.recepteur.ContentDescription;
		int space = DigBagRules.Space(carried.Value<Stones>(), carried.Value<BlueCrystal>(), carried.Value<OrangeCrystal>(), carried.Value<RawIron>());
		DigGoals.Clear();
		foreach (IGoalProvider provider in project.GetGoalProviders())
		{
			provider?.GetAll(DigGoals);
		}
		bool anyLeft = false;
		foreach (Goal goal in DigGoals)
		{
			if (goal == finished || !(goal is DigGoal dig) || dig.IsNullOrReleased() || !dig.IsValid() || dig.HasOtherWorkerAssigned(labor))
			{
				continue;
			}
			anyLeft = true;
			if (dig.AmountGarnotteInGround(dig.voxel.position) <= space && !LeftAlone(labor, dig))
			{
				DigGoals.Clear();
				return false;
			}
		}
		DigGoals.Clear();
		return anyLeft;
	}
}

// The 10-tick tail after a work task.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(Task), nameof(Task.WrapNode))]
internal static class TaskFlowFinishDelayPatch
{
	private static void Prefix(Task __instance)
	{
		TaskFlow.ShortenFinish(__instance);
	}
}

// The 0.05 s before a worker that finished a task may look for work again.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(Goal), nameof(Goal.UnassignWorker))]
internal static class TaskFlowAvailablePatch
{
	private static void Prefix(Task task, out BaseLabor __state)
	{
		__state = task?.Worker;
	}

	private static void Postfix(BaseLabor __state)
	{
		if (__state != null)
		{
			__state.DelayBeforeAvailable = 0f;
		}
	}
}

// Fetching for a blueprint (and anything else filling a recepteur): the destination is the recepteur.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(PickUpNode), nameof(PickUpNode.FindAndPickUp), new Type[] { typeof(Labor), typeof(Recepteur), typeof(int) })]
internal static class TaskFlowFetchForRecepteurPatch
{
	private static void Prefix(Recepteur toFill)
	{
		if (toFill != null)
		{
			TaskFlow.BeginFetch(toFill.transform.position);
		}
	}

	private static void Finalizer()
	{
		TaskFlow.EndFetch();
	}
}

// Fetching ingredients for a workshop: the destination is the task's giver.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(PickUpNode), nameof(PickUpNode.FindAndPickUp), new Type[] { typeof(Labor), typeof(Description), typeof(int) })]
internal static class TaskFlowFetchForDescriptionPatch
{
	private static void Prefix(Labor labor)
	{
		GameObject giver = labor?.CurrentTask?.Giver;
		if (giver != null)
		{
			TaskFlow.BeginFetch(giver.transform.position);
		}
	}

	private static void Finalizer()
	{
		TaskFlow.EndFetch();
	}
}

// With a destination, the source is searched for it instead of taken from the worker-only cache.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(Labor), "ClosestResource", new Type[] { typeof(GameObject), typeof(int), typeof(Description) }, new ArgumentType[] { ArgumentType.Out, ArgumentType.Out, ArgumentType.Normal })]
internal static class TaskFlowClosestResourcePatch
{
	private static bool Prefix(Labor __instance, ref GameObject closest, ref int qty, Description ingredients, ref bool __result)
	{
		if (!TaskFlow.TryGetDestination(out _))
		{
			return true;
		}
		closest = TaskFlow.FindForDestination(__instance, ingredients);
		qty = 0;
		__result = closest != null;
		return false;
	}
}

// Stockpile score for a fetch: the walk to the stockpile plus the walk from it to the destination.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(KnowledgeUtility), "PickupDistance")]
internal static class TaskFlowPickupDistancePatch
{
	private static void Postfix(Recepteur storage, ref float __result)
	{
		if (__result == float.MaxValue || storage == null || !TaskFlow.TryGetDestination(out Vector3 destination))
		{
			return;
		}
		__result += Vector3.Distance(storage.transform.position, destination);
	}
}

// Dig, tree and harvest tasks store a full bag as their last step.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch]
internal static class TaskFlowStoreAfterGatherPatch
{
	private static IEnumerable<MethodBase> TargetMethods()
	{
		yield return AccessTools.Method(typeof(DigGoal), nameof(DigGoal.GetWorkNode));
		yield return AccessTools.Method(typeof(TreeGoal), nameof(TreeGoal.GetWorkNode));
		yield return AccessTools.Method(typeof(NatureHarvestGoal), nameof(NatureHarvestGoal.GetWorkNode));
	}

	private static void Postfix(Goal __instance, Labor Worker, ref Node __result)
	{
		// Not an enemy's dig (EnemyDigThrough, the game's own MakeWay): what it carries is loot, not a load to store.
		if (__result == null || Worker == null || (Worker.faction != null && Worker.faction.isAI))
		{
			return;
		}
		// The dig's area now: when the block is dug its goal may be released and no longer know it.
		Project project = __instance.project;
		// Likewise whether the dig digs only what fits (read from the goal at the end it may be a reset pooled goal's).
		bool fitsOnly = __instance is DigGoal dig && dig.DigOnlyWhatFitsInBag;
		__result = (StaticNode)Node.Sequence.Label("Gather, then store a full bag")
			.Do((StaticNode)__result)
			.Do((Labor w, Goal g, Project p) => TaskFlow.StoreIfFull(w, g, p, fitsOnly), Worker, __instance, project)
			.Label("Store if full");
	}
}

// A digger that finds no task right after a dig, with a bag that is not full, waits for the area's next block instead
// of being sent to store (TaskFlow.HoldForDig, issue #305). After IdleChoreCarryPatch (Priority.First); the other
// idle-task prefixes look at __runOriginal.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(IdleProject), nameof(IdleProject._GetInstruction))]
internal static class TaskFlowDigHoldPatch
{
	[HarmonyPriority(Priority.VeryHigh)]
	private static bool Prefix(Labor labor, Var<OrderPackage<Labor>> result, bool __runOriginal)
	{
		if (!__runOriginal || !TaskFlow.HoldForDig(labor))
		{
			return __runOriginal;
		}
		result.Set(OrderPackage<Labor>.Empty);
		return false;
	}
}

// A dig task starts with storing what the bag holds that is no digger's load.
[Feature(Features.TaskFlow, Features.TaskFlowInfo)]
[HarmonyPatch(typeof(DigGoal), nameof(DigGoal.GetWorkNode))]
internal static class TaskFlowStoreForeignFirstPatch
{
	private static void Postfix(Goal __instance, Labor Worker, ref Node __result)
	{
		// Not an enemy's dig (EnemyDigThrough, the game's own MakeWay): what it carries is loot, not a load to store.
		if (__result == null || Worker == null || (Worker.faction != null && Worker.faction.isAI))
		{
			return;
		}
		__result = (StaticNode)Node.Sequence.Label("Store what is not a digger's load, then dig")
			.Do((Func<Labor, Goal, Node>)TaskFlow.StoreForeignFirst, Worker, __instance)
			.Label("Store carried things first")
			.Do((StaticNode)__result);
	}
}
