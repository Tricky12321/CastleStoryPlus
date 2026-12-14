#if UNITY6
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Brix.Engine;
using Brix.Game.AI;
using Brix.Pathfinding;
using CastleStoryPlus.Core;
using CastleStoryPlus.Pathfinding;
using HarmonyLib;

namespace CastleStoryPlus.Treasure;

// The players' bricktrons' own routes go round the ruin of a chest its guardians still guard (#273). TreasureKeepOut
// turns away every walk of a bricktron's own whose goal lies in a guarded ruin, but a walk to a place beyond the ruin,
// or at its edge (a tree, a stone or a store on the far side of the ruin's clearing), was routed the shortest way:
// straight across the clearing and past the chest, so the bricktrons still went "to the chest" while its guardians
// lived (the route of a walk let through counts as passing through, and SteerOut leaves such a walk alone). The
// clearing is the only open ground round a ruin in the forest, so the shortest way often led through it.
// Now the route search of such a walk (SearchPathRequest's coarse-to-fine A*, through the weight function its builders
// let add to every step, GetWeightFunc) pays for every step into and inside a guarded ruin as for a no-go zone of the
// default strength (NoGoRules.StepPenalty with TreasureRules.RouteStrength; across only, as the keep-out round the
// chest): a route goes round the ruin when that is at most about 60 blocks longer, and one that has no other way (or
// starts in the ruin and leads out of it) still finds it. A coarse place of the graph that reaches into a ruin pays as
// a whole (TreasureRules.RuinCoverage): its voxels are unrolled later without these weights. StraightPaths does not pull a line across a ruin the route
// kept out of. A player's order and a fight (TreasureKeepOut.RoutesRound) take the straight way, and so do all routes
// once the guardians are dead. Wraps whatever weight function the other patches set (NoGoZonesSearch,
// EnemyForestCost); host only, where the routes are searched. Routes over the navigation mesh (NavMeshRoutes, on by
// default) do not pay for the ruins: a mesh route of such a walk that leads through a guarded ruin is not taken, and the
// search with these weights finds the route instead (CrossesRuin).
[Feature(Features.Treasure, Features.TreasureInfo)]
[HarmonyPatch]
internal static class TreasureRoutes
{
	internal sealed class Cost
	{
		public Func<PathBranch, PathLink, int, int> Inner;

		public List<float> Guarded;

		public readonly Func<PathBranch, PathLink, int, int> Weight;

		public Cost()
		{
			Weight = Add;
		}

		private int Add(PathBranch head, PathLink tail, int weight)
		{
			if (Inner != null)
			{
				weight = Inner(head, tail, weight);
			}
			PathNode to = head.Node;
			List<float> guarded = Guarded;
			if (to == null || tail == null || guarded == null || guarded.Count == 0)
			{
				return weight;
			}
			float into = Coverage(to, guarded);
			if (into <= 0f)
			{
				return weight;
			}
			PathNode from = tail.head.Node;
			float was = (from != null) ? Coverage(from, guarded) : 0f;
			return weight + NoGoRules.StepPenalty(was, into, 1 << to.Lod, TreasureRules.RouteStrength);
		}
	}

	private static readonly ConditionalWeakTable<SearchPathRequest, Cost> Costs = new ConditionalWeakTable<SearchPathRequest, Cost>();

	// For the DevTools' tests: route searches that paid for guarded ruins in this game, and how many of them each
	// bricktron's were.
	internal static int Searches { get; private set; }

	private static readonly Dictionary<Labor, int> SearchesOf = new Dictionary<Labor, int>();

	internal static int SearchesFor(Labor labor)
	{
		return (labor != null && SearchesOf.TryGetValue(labor, out int count)) ? count : 0;
	}

	internal static void Clear()
	{
		Searches = 0;
		SearchesOf.Clear();
	}

	// The share of the place's columns in a guarded ruin (a voxel: 0 or 1).
	private static float Coverage(PathNode node, List<float> guarded)
	{
		int lod = node.Lod;
		if (lod <= 0)
		{
			XYZ p = node.RepresentativePosition;
			return TreasureRules.RuinCoverage(p.x, p.z, 1, guarded);
		}
		XYZ low = node.LowResPosition;
		return TreasureRules.RuinCoverage(low.x << lod, low.z << lod, 1 << lod, guarded);
	}

	// Whether the walker's route to the place (null: not known) goes round the guarded ruins (StraightPaths asks too).
	internal static bool RoutesRound(Navigation navigation, Location location)
	{
		return navigation != null && TreasureKeepOut.RoutesRound(navigation.Labor, location);
	}

	// Whether a route of the walker (the voxels' places, from its start to its end) leads through a guarded ruin it should
	// go round (NavMeshRoutes asks: the navigation mesh's routes do not pay for the ruins, so such a route is left to
	// the search that does). A route that starts or ends in a ruin may cross it, as the search's would.
	internal static bool CrossesRuin(Navigation navigation, Location location, List<XYZ> route)
	{
		if (route == null || route.Count < 2 || !RoutesRound(navigation, location))
		{
			return false;
		}
		List<float> guarded = TreasureChests.GuardedPlaces;
		if (InRuin(route[0], guarded) || InRuin(route[route.Count - 1], guarded))
		{
			return false;
		}
		for (int i = 1; i < route.Count - 1; i++)
		{
			if (InRuin(route[i], guarded))
			{
				return true;
			}
		}
		return false;
	}

	private static bool InRuin(XYZ cell, List<float> guarded)
	{
		return TreasureRules.RuinCoverage(cell.x, cell.z, 1, guarded) > 0f;
	}

	// Each search starts with no weight function of an earlier search of the pooled request: the patches below and the
	// others' (NoGoZonesSearch, EnemyForestCost) each wrap the function the ones before them left, so one left over
	// from another unit's search would be wrapped too.
	[HarmonyPatch(typeof(SearchPathRequest), "InitSearch")]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.First)]
	private static void Reset(SearchPathRequest __instance)
	{
		if (__instance.DirectBuilder != null)
		{
			__instance.DirectBuilder.GetWeightFunc = null;
		}
		if (__instance.ImproveBuilder != null)
		{
			__instance.ImproveBuilder.GetWeightFunc = null;
		}
	}

	// After the no-go zones (which set their own function), before the enemies' forest cost (which wraps the one left).
	[HarmonyPatch(typeof(SearchPathRequest), "InitSearch")]
	[HarmonyPostfix]
	[HarmonyPriority(Priority.Low)]
	private static void InitSearch(SearchPathRequest __instance)
	{
		if (__instance.SearchAway || __instance.DirectBuilder == null)
		{
			return;
		}
		Navigation navigation = __instance.Navigation;
		if (!RoutesRound(navigation, __instance.Location))
		{
			return;
		}
		SearchPathRequest.LodBuilder builder = __instance.DirectBuilder;
		Cost cost = Costs.GetValue(__instance, (SearchPathRequest r) => new Cost());
		// Its own function would be one left from the search before, wrapped again: nothing else is set then.
		cost.Inner = (builder.GetWeightFunc != cost.Weight) ? builder.GetWeightFunc : null;
		cost.Guarded = TreasureChests.GuardedPlaces;
		builder.GetWeightFunc = cost.Weight;
		if (__instance.ImproveBuilder != null)
		{
			__instance.ImproveBuilder.GetWeightFunc = builder.GetWeightFunc;
		}
		Searches++;
		Labor labor = navigation.Labor;
		SearchesOf[labor] = SearchesFor(labor) + 1;
	}

	// The finer search's builder (made by LoopImprovePath) gets the same function.
	[HarmonyPatch(typeof(SearchPathRequest), "LoopImprovePath")]
	[HarmonyPostfix]
	[HarmonyPriority(Priority.Low)]
	private static void Improve(SearchPathRequest __instance)
	{
		if (__instance.ImproveBuilder == null || __instance.SearchAway || __instance.DirectBuilder == null)
		{
			return;
		}
		if (Costs.TryGetValue(__instance, out Cost cost) && __instance.DirectBuilder.GetWeightFunc == cost.Weight)
		{
			__instance.ImproveBuilder.GetWeightFunc = cost.Weight;
		}
	}
}
#endif
