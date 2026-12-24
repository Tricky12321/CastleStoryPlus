using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Components;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.InstructionType;
using Brix.Game.AI.KnowledgeSpace;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Input;
using Brix.Lifecycle.Pooling;
using Brix.Pathfinding;
using Brix.Pathfinding.Test;
using Brix.UI.Icons;
using Brix.Utils;
using CastleStoryPlus.Army;
using CastleStoryPlus.Core;
using CastleStoryPlus.Giant;
using HarmonyLib;
using Motus.Behavior;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Idle chore: pick up loose items lying on the ground near the base (home crystal and stockpiles) and store them,
// without a cleanup zone. Items round the worker itself no longer count: a worker that had gone out (or had walked
// out to an item) found the next loose item round it, then the next, and so walked across the map for logs from
// trees that enemies or other players had felled (issue #43). Items of another player's faction (logs they felled)
// are theirs and left alone. Only offered by IdleProject, so any real work comes first. An item
// the worker cannot get to (on top of a building or a stockpile, or pushed partly into a wall) is picked up from the
// foot of it instead, from a place beside it, level with it or up to 12 blocks lower (the ground beside a building
// for an item on its roof), that the worker can stand on.
[Feature(Features.AutoCleanup, Features.AutoCleanupInfo)]
internal static class AutoCleanup
{
	internal static ConfigEntry<int> Radius;

	// Same layers as the game's cleanup zones: loose stones, free blocks and accessories.
	private const int Layers = 1073152;

	private const float RefreshSeconds = 5f;

	// A claim expires on its own in case a task is dropped without running its Finally.
	private const float ClaimSeconds = 60f;

	private static readonly Collider[] Hits = new Collider[512];

	private static readonly List<GameObject> PlanItems = new List<GameObject>();

	private static readonly HashSet<GameObject> PlanSeen = new HashSet<GameObject>();

	private static Vector3 SortFrom;

	private static readonly System.Comparison<GameObject> NearestFirst = (GameObject a, GameObject b) => (a.transform.position - SortFrom).sqrMagnitude.CompareTo((b.transform.position - SortFrom).sqrMagnitude);

	private static readonly Dictionary<Faction, List<GameObject>> Candidates = new Dictionary<Faction, List<GameObject>>();

	private static readonly Dictionary<Faction, float> RefreshedAt = new Dictionary<Faction, float>();

	private static readonly Dictionary<GameObject, float> Claims = new Dictionary<GameObject, float>();

	private static readonly Dictionary<Labor, GameObject> Plans = new Dictionary<Labor, GameObject>();

	// Items a worker set out for and did not get stored, left alone for a while (until the time given).
	private static readonly Dictionary<GameObject, float> Failed = new Dictionary<GameObject, float>();

	private const float FailedSeconds = 120f;

	// Items a worker could not pick up from the foot of what they lie on either, left alone for a while.
	private static readonly Dictionary<GameObject, float> FootFailed = new Dictionary<GameObject, float>();

	// Where a worker stands to pick up an item it cannot walk to.
	private static readonly Dictionary<Labor, XYZ> Feet = new Dictionary<Labor, XYZ>();

	// How far up a worker reaches from where it stands, in blocks: far enough to take an item off the roof of a
	// building from the ground beside it.
	private const int ReachUp = 12;

	// How many columns out from the item a place to stand is looked for.
	private const int Beside = 2;

	// Places to stand that failed for an item (the worker could not get there): the next try uses another one.
	private static readonly Dictionary<GameObject, List<XYZ>> BadFeet = new Dictionary<GameObject, List<XYZ>>();

	public static readonly LaborInstruction<GameObject> Cleanup = new LaborInstruction<GameObject>("AutoCleanup", IconKeys.PickUp, (Labor labor, GameObject item) => CleanupNode(labor, item));

	private static void Enable()
	{
		Radius = Plugin.Cfg.Bind("AutoCleanup", "Radius", 15, "Idle workers pick up loose items within this many blocks of the home crystal or a stockpile (" + BaseRanges.Min + " to " + BaseRanges.Max + "; also set on the home crystal's task).");
		BaseRanges.Register(Features.AutoCleanup, Radius, "Auto cleanup range (blocks)", "PickUp", new Color(0.3f, 0.65f, 1f, 1f), false);
		// The help page about both ranges; whichever of the two features is on adds it.
		LuaUi.ModHelp.AddPage(Features.AutoCleanup, "PlusBaseRanges");
		// A changed range applies at once, not after the cached item lists expire.
		Radius.SettingChanged += (object sender, System.EventArgs args) => RefreshedAt.Clear();
		GameSession.OnLeave(() =>
		{
			Candidates.Clear();
			RefreshedAt.Clear();
			Claims.Clear();
			Plans.Clear();
			Failed.Clear();
			FootFailed.Clear();
			Feet.Clear();
			BadFeet.Clear();
		});
	}

	// Finds the nearest loose item this worker can pick up and store, and claims it. Returns null if none.
	public static GameObject TryPlan(Labor labor)
	{
		if (!NetworkServer.active || labor == null || !labor.recepteur.IsEmpty() || InputModeController.DefaultMode == InputMode.worldEditor)
		{
			return null;
		}
		ExpireClaims();
		// Asked by every idle worker each time it looks for work: one list, set and comparer reused for all.
		List<GameObject> items = PlanItems;
		items.Clear();
		PlanSeen.Clear();
		foreach (GameObject candidate in BaseCandidates(labor.faction))
		{
			if (PlanSeen.Add(candidate))
			{
				items.Add(candidate);
			}
		}
		PlanSeen.Clear();
		SortFrom = labor.transform.position;
		items.Sort(NearestFirst);
		// Nearest first by the worker's walk, not the straight line (#69), when it has a choice.
		if (items.Count > 1 && Plugin.IsEnabled(Features.WorkerAI))
		{
			SortByWalk(labor, items);
		}
		// Resource priorities: what is at 0 is left alone, the rest by distance / weight (stable, so equals keep the walk order).
		if (Plugin.IsEnabled(Features.ResourcePriority) && ResourcePriority.Customised(labor.faction))
		{
			WeighPriorities(labor, items);
		}
		foreach (GameObject item in items)
		{
			if (!IsLoose(item) || Claims.ContainsKey(item) || Knowledge.Instance.IsReserved(item) || ResourceReservation.IsReservedByOther(item, labor))
			{
				continue;
			}
			// Inside the base's fixed cleanup task the task's crew picks it up; outside it is still this chore's.
			if (BaseJobs.CoversCleanup(labor.faction, item.transform.position))
			{
				continue;
			}
			// In the ruin of a treasure chest whose guardians are near: no walk out to it (#58).
			if (Treasure.TreasureChests.InGuardedRuin(item.transform.position))
			{
				continue;
			}
			// Enemies standing by it: no walk into them for a loose item (#181).
			if (BaseArea.NearEnemy(labor.faction, item.transform.position))
			{
				continue;
			}
			GameComponent component = item.GetComponent<GameComponent>();
			if (component == null || OtherPlayers(component, labor.faction) || !labor.recepteur.HasRoomFor(item) || labor.BestRecepteurToStore(item) == null)
			{
				continue;
			}
			if (!UnreachableTasks.ItemReachable(labor, item))
			{
				continue;
			}
			bool fromFoot = false;
			XYZ foot = XYZ.zero;
			if (!CanReach(labor, item, component))
			{
				if (Waiting(FootFailed, item) || !FindFoot(item, out foot))
				{
					continue;
				}
				fromFoot = true;
			}
			Claims[item] = Time.time + ClaimSeconds;
			Plans[labor] = item;
			if (fromFoot)
			{
				Feet[labor] = foot;
			}
			else
			{
				Feet.Remove(labor);
			}
			return item;
		}
		return null;
	}

	private static readonly List<KeyValuePair<long, GameObject>> Walks = new List<KeyValuePair<long, GameObject>>();

	private static readonly System.Comparison<KeyValuePair<long, GameObject>> LowestFirst = (KeyValuePair<long, GameObject> a, KeyValuePair<long, GameObject> b) => a.Key.CompareTo(b.Key);

	private static readonly List<KeyValuePair<float, GameObject>> Costs = new List<KeyValuePair<float, GameObject>>();

	private static readonly System.Comparison<KeyValuePair<float, GameObject>> CheapestFirst = (KeyValuePair<float, GameObject> a, KeyValuePair<float, GameObject> b) => a.Key.CompareTo(b.Key);

	// The items by resource priority: those at 0 out, the rest by cost (the worker's walk to them, as SortByWalk, or the
	// straight line, over the weight of the item's priority); the order they have breaks ties. In place.
	private static void WeighPriorities(Labor labor, List<GameObject> items)
	{
		RouteDistance.Field field = (items.Count > 1 && Plugin.IsEnabled(Features.WorkerAI)) ? RouteDistance.For(labor) : null;
		Vector3 from = labor.transform.position;
		Costs.Clear();
		for (int i = 0; i < items.Count; i++)
		{
			int priority = ResourcePriority.Get(labor.faction, Apparence.PrincipaleOf(items[i]));
			if (priority == ResourcePriority.Never)
			{
				continue;
			}
			float distance = (field != null) ? RouteDistance.Rank(field, from, items[i].transform.position) : Vector3.Distance(from, items[i].transform.position);
			Costs.Add(new KeyValuePair<float, GameObject>(ResourcePriority.Cost(distance, priority) + i * 0.0001f, items[i]));
		}
		Costs.Sort(CheapestFirst);
		items.Clear();
		foreach (KeyValuePair<float, GameObject> cost in Costs)
		{
			items.Add(cost.Value);
		}
		Costs.Clear();
	}

	// The items (already nearest first in a straight line) nearest first by the worker's walk to them; equal walks keep
	// the straight line's order.
	private static void SortByWalk(Labor labor, List<GameObject> items)
	{
		RouteDistance.Field field = RouteDistance.For(labor);
		if (field == null)
		{
			return;
		}
		Vector3 from = labor.transform.position;
		Walks.Clear();
		for (int i = 0; i < items.Count; i++)
		{
			long key = ((long)RouteDistance.Rank(field, from, items[i].transform.position) << 20) | (long)i;
			Walks.Add(new KeyValuePair<long, GameObject>(key, items[i]));
		}
		Walks.Sort(LowestFirst);
		items.Clear();
		foreach (KeyValuePair<long, GameObject> walk in Walks)
		{
			items.Add(walk.Value);
		}
		Walks.Clear();
	}

	// For the developer tools: every loose item the worker would consider, nearest first, with why it would not
	// pick it up (null: it would).
	internal static List<KeyValuePair<GameObject, string>> Explain(Labor labor)
	{
		List<KeyValuePair<GameObject, string>> result = new List<KeyValuePair<GameObject, string>>();
		List<GameObject> items = new List<GameObject>(BaseCandidates(labor.faction));
		Vector3 position = labor.transform.position;
		items.Sort((GameObject a, GameObject b) => (a.transform.position - position).sqrMagnitude.CompareTo((b.transform.position - position).sqrMagnitude));
		foreach (GameObject item in items)
		{
			string why = null;
			GameComponent component = item.GetComponent<GameComponent>();
			if (!IsLoose(item))
			{
				why = "not loose";
			}
			else if (BaseJobs.CoversCleanup(labor.faction, item.transform.position))
			{
				why = "inside the Auto cleanup task's zone: its crew picks it up";
			}
			else if (Treasure.TreasureChests.InGuardedRuin(item.transform.position))
			{
				why = "in the ruin of a treasure chest its guardians still guard";
			}
			else if (BaseArea.NearEnemy(labor.faction, item.transform.position))
			{
				why = "enemies stand near it";
			}
			else if (Claims.ContainsKey(item))
			{
				why = "claimed by another worker's cleanup";
			}
			else if (KitBundleCleanupPatch.WaitingFor(item) > 0f)
			{
				why = "a worker could not get to it; left alone for " + Mathf.CeilToInt(KitBundleCleanupPatch.WaitingFor(item)) + " s more";
			}
			else if (Knowledge.Instance.IsReserved(item))
			{
				why = "reserved by a task";
			}
			else if (ResourceReservation.IsReservedByOther(item, labor))
			{
				why = "reserved by another worker";
			}
			else if (component == null)
			{
				why = "no game component";
			}
			else if (OtherPlayers(component, labor.faction))
			{
				why = "belongs to another player";
			}
			else if (!labor.recepteur.IsEmpty() || !labor.recepteur.HasRoomFor(item))
			{
				why = "the worker's hands are not free";
			}
			else if (labor.BestRecepteurToStore(item) == null)
			{
				why = "no storage with room for it";
			}
			else if (UnreachableTasks.IsMarked(item))
			{
				why = "out of reach (marked unreachable)";
			}
			else if (!CanReach(labor, item, component))
			{
				if (Waiting(FootFailed, item))
				{
					why = "the worker cannot reach it, nor pick it up from the foot of it";
				}
				else if (!FindFoot(item, out XYZ foot))
				{
					why = "the worker cannot reach it and there is no place to stand right below it";
				}
				else
				{
					why = null;
				}
			}
			result.Add(new KeyValuePair<GameObject, string>(item, why));
		}
		return result;
	}

	// An item of another player's faction (logs from trees that player felled, what its bricktrons dropped). The
	// enemy waves' items (logs from trees they felled on their way) and neutral ones may be taken.
	private static bool OtherPlayers(GameComponent component, Faction own)
	{
		Faction faction = component.faction;
		return faction != null && faction != own && faction != Faction.DefaultNeutral && !faction.isAI;
	}

	// The workers' knowledge only tracks some kinds of items (logs, planks, bricks, ...); for those its regions
	// tell whether the worker can get there. Weapons, armour and the like it does not track, and asking it about
	// them always says no, so for those the worker tries, and an item it did not get stored is left alone for a
	// while.
	private static bool CanReach(Labor labor, GameObject item, GameComponent component)
	{
		// An item pushed partly into a wall or a block has its place inside that block, where no worker can stand:
		// walking to it fails at once, every time. It is picked up from beside it instead.
		if (Voxel.IsFull(XYZ.FromVector3(item.transform.position)))
		{
			return false;
		}
		if (Knowledge.Instance.KnowsAbout(item))
		{
			return Knowledge.Instance.CanReach(labor, component);
		}
		return !Waiting(Failed, item);
	}

	private static bool Waiting(Dictionary<GameObject, float> table, GameObject item)
	{
		return table.TryGetValue(item, out float until) && Time.time <= until;
	}

	// A place beside the item (its own column or up to Beside columns out), level with it or 1 to ReachUp blocks
	// lower, that a worker can stand on: from there it reaches out or up and takes the item. The nearest one to the
	// item that has not already failed for it (a roof next to the item, which no worker can get onto, then the ground).
	internal static bool FindFoot(GameObject item, out XYZ foot)
	{
		foot = XYZ.zero;
		TestPathfinding pathfinding = TestPathfinding.Instance;
		if (pathfinding == null || !pathfinding.Initialized || pathfinding.terrainLod == null)
		{
			return false;
		}
		XYZ at = XYZ.FromVector3(item.transform.position);
		float best = float.MaxValue;
		bool found = false;
		BadFeet.TryGetValue(item, out List<XYZ> bad);
		for (int dx = -Beside; dx <= Beside; dx++)
		{
			for (int dz = -Beside; dz <= Beside; dz++)
			{
				for (int down = (dx == 0 && dz == 0) ? 1 : 0; down <= ReachUp; down++)
				{
					XYZ p = new XYZ(at.x + dx, at.y - down, at.z + dz);
					if (!(pathfinding.terrainLod.GetPathNode(p) is WalkablePathNode node) || node.IsEmpty || Voxel.IsFull(p))
					{
						continue;
					}
					if (bad != null && bad.Contains(p))
					{
						continue;
					}
					// The highest place in the column: the one under the item's support.
					float distance = dx * dx + dz * dz + down * down;
					if (distance < best)
					{
						best = distance;
						foot = p;
						found = true;
					}
					break;
				}
			}
		}
		return found;
	}

	// The worker is carrying a loose item to storage.
	public static bool IsCarrying(Labor labor)
	{
		return labor != null && labor.CurrentTask != null && Plans.ContainsKey(labor);
	}

	public static void Release(Labor labor)
	{
		if (labor != null && Plans.TryGetValue(labor, out GameObject item))
		{
			Plans.Remove(labor);
			Feet.Remove(labor);
			if (item != null)
			{
				Claims.Remove(item);
			}
		}
	}

	private static Node CleanupNode(Labor labor, GameObject item)
	{
		if (item == null || !IsLoose(item))
		{
			Release(labor);
			return Node.Empty;
		}
		GameComponent itemComponent = item.GetComponent<GameComponent>();
		bool fromFoot = Feet.TryGetValue(labor, out XYZ foot);
		return Node.Sequence.Label("Auto cleanup")
			.Do((Labor l) => fromFoot ? PickUpFromFoot(l, itemComponent, foot) : l.GoPickUp(itemComponent, -1), labor)
			.Label(fromFoot ? "Pick up loose item from below" : "Pick up loose item")
			.Do((Labor l) =>
			{
				// Carrying now: stop being interruptible so the load is not dropped again.
				l.Activity = Activity.Idle;
			}, labor)
			.Do(labor.GoStoreInBestStorage())
			.Label("Store loose item")
			.Finally((Labor l) =>
			{
				// Still lying where it was: the worker could not get to it or was called away.
				if (IsLoose(item))
				{
					if (fromFoot)
					{
						if (!BadFeet.TryGetValue(item, out List<XYZ> bad))
						{
							bad = new List<XYZ>();
							BadFeet[item] = bad;
						}
						bad.Add(foot);
						// No other place to stand: wait a while, then try them all again.
						if (!FindFoot(item, out XYZ _))
						{
							FootFailed[item] = Time.time + FailedSeconds;
							BadFeet.Remove(item);
						}
					}
					else
					{
						Failed[item] = Time.time + FailedSeconds;
					}
				}
				else
				{
					BadFeet.Remove(item);
				}
				Release(l);
			}, labor);
	}

	// As the game's pick-up, but the worker walks to the foot instead of to the item, and takes it from there.
	internal static Node PickUpFromFoot(Labor labor, GameComponent item, XYZ foot)
	{
		return Node.Sequence
			.Do((Labor l, GameComponent target) =>
			{
				Knowledge.Instance.ReserveUntil(target.gameObject, l.signal.WorkEnded);
			}, labor, item)
			.Do((Labor l, XYZ at) => l.RunToExactly(new SpaceLocation(at.ToVector3(), Quaternion.identity)), labor, foot)
			.Do((Labor l, GameComponent target) => (!IsLoose(target.gameObject) || !l.recepteur.HasRoomFor(target.gameObject)) ? (Node)Node.FailWork<Exceptions.NullTarget>() : l.TakeSome(target, -1), labor, item);
	}

	// Loose items around the home crystal and the stockpiles, cached per faction for a few seconds.
	private static List<GameObject> BaseCandidates(Faction faction)
	{
		if (Candidates.TryGetValue(faction, out List<GameObject> cached) && RefreshedAt.TryGetValue(faction, out float at) && Time.time - at < RefreshSeconds)
		{
			return cached;
		}
		List<GameObject> result = new List<GameObject>();
		HashSet<GameObject> seen = new HashSet<GameObject>();
		FireflyNest nest = GiantBricktron.HomeNest(faction);
		if (nest != null)
		{
			Collect(nest.transform.position, result, seen);
		}
		HashSet<GameObject> stockpiles = BrixSingleton<AutoList>.Instance?.GetInstances(ObjetsDynamiques.Palette);
		if (stockpiles != null)
		{
			foreach (GameObject pile in stockpiles)
			{
				if (pile == null || !pile.activeInHierarchy)
				{
					continue;
				}
				GameComponent component = pile.GetComponent<GameComponent>();
				if (component != null && component.faction == faction)
				{
					Collect(pile.transform.position, result, seen);
				}
			}
		}
		Candidates[faction] = result;
		RefreshedAt[faction] = Time.time;
		return result;
	}

	private static void Collect(Vector3 center, List<GameObject> result, HashSet<GameObject> seen)
	{
		int count = Physics.OverlapSphereNonAlloc(center, BaseRanges.Clamped(Radius), Hits, Layers);
		for (int i = 0; i < count; i++)
		{
			GameObject go = SignificantParent.Of(Hits[i].gameObject);
			if (go.IsNullOrReleased() || !IsLoose(go) || !Storable(go))
			{
				continue;
			}
			if (seen == null ? !result.Contains(go) : seen.Add(go))
			{
				result.Add(go);
			}
		}
		System.Array.Clear(Hits, 0, count);
	}

	// Not inside a stockpile, rack or crystal, not carried or worn by a unit.
	private static bool IsLoose(GameObject go)
	{
		if (go.IsNullOrReleased() || !go.activeInHierarchy || RecoveryRules.InVoid(go.transform.position.y))
		{
			return false;
		}
		Transform parent = go.transform.parent;
		return parent == null || (parent.GetComponentInParent<Recepteur>() == null && parent.GetComponentInParent<Labor>() == null);
	}

	// Same rules as the game's cleanup zones.
	private static bool Storable(GameObject go)
	{
		if (Apparence.Is<Fireflies>(go) || Apparence.Is<Granulaire>(go))
		{
			return false;
		}
		return !Apparence.Is<ExplosiveBarrel>(go) || Brix.Game.Rules.GeneralRules.AllowStoringBarrels;
	}

	private static void ExpireClaims()
	{
		List<GameObject> expired = null;
		foreach (KeyValuePair<GameObject, float> pair in Claims)
		{
			if (pair.Key == null || Time.time > pair.Value)
			{
				if (expired == null)
				{
					expired = new List<GameObject>();
				}
				expired.Add(pair.Key);
			}
		}
		if (expired == null)
		{
			return;
		}
		foreach (GameObject item in expired)
		{
			Claims.Remove(item);
		}
		List<Labor> stale = new List<Labor>();
		foreach (KeyValuePair<Labor, GameObject> pair in Plans)
		{
			if (pair.Key == null || pair.Value == null || !Claims.ContainsKey(pair.Value))
			{
				stale.Add(pair.Key);
			}
		}
		foreach (Labor labor in stale)
		{
			Plans.Remove(labor);
			Feet.Remove(labor);
		}
	}
}

// Before tidying stockpiles or going to the gather point, an idle worker picks up loose items nearby.
// Runs before StockpileConsolidationPatch, which skips when this one has given an order.
[Feature(Features.AutoCleanup, Features.AutoCleanupInfo)]
[HarmonyPatch(typeof(IdleProject), nameof(IdleProject._GetInstruction))]
[HarmonyPriority(Priority.High)]
internal static class AutoCleanupPatch
{
	private static bool Prefix(IdleProject __instance, Labor labor, Var<OrderPackage<Labor>> result, bool __runOriginal)
	{
		// An earlier patch already gave the worker an order: keep it.
		if (!__runOriginal || !labor.recepteur.IsEmpty() || !__instance.GatherAtIdlePoint(labor) || !AssignedWork.IdleChoresFor(labor))
		{
			return __runOriginal;
		}
		GameObject item = AutoCleanup.TryPlan(labor);
		if (item == null)
		{
			return true;
		}
		OrderPackage<Labor> package = Order.Package.OfGameObject(AutoCleanup.Cleanup, item, Labor.DecisionSource.Project);
		// Interruptible until the worker picks something up, so real work always wins.
		package.SetPrepare((BaseLabor worker) => __instance.Prepare(worker as Labor, false, Activity.Chilling));
		result.Set(package);
		return false;
	}
}
