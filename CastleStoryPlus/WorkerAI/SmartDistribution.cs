using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using CastleStoryPlus.Economy;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// How the work is shared out by what the team lacks (host only, players' teams only): with [Workers] ScarcityBoost a
// resource of ResourcePriority's table that the team's stock (its stockpiles and racks, an ally's too with shared
// storage) holds none of goes up 2 priority steps, under [Workers] ScarceBelow 1 step, on top of the player's setting
// (0, never, stays never). The workers then dig, chop and fetch a bit of everything that is short instead of sticking
// to one resource, and the ranking returns to the player's once the stock is there. Where it acts is
// ResourcePriority's (which block, tree, rock, loose item, ingredient).
[Feature(Features.SmartDistribution, Features.SmartDistributionInfo)]
internal static class SmartDistribution
{
	private const float ShortCacheSeconds = 1f;

	private static ConfigEntry<bool> _scarcity;

	private static ConfigEntry<int> _scarceBelow;

	private static readonly Dictionary<Faction, KeyValuePair<float, bool>> Short = new Dictionary<Faction, KeyValuePair<float, bool>>();

	private static void Enable()
	{
		_scarcity = Plugin.Cfg.Bind("Workers", "ScarcityBoost", false, "Off by default (as the game). On: a resource the team has none of in its stockpiles goes up 2 priority steps, one it has little of (under ScarceBelow) 1 step, so the workers get a bit of everything that is short going instead of sticking to one resource. 0 (never) stays never. Needs the ResourcePriority feature.");
		_scarceBelow = Plugin.Cfg.Bind("Workers", "ScarceBelow", DistributionRules.DefaultScarceBelow, new ConfigDescription("Under this many in stock a resource counts as short.", new AcceptableValueRange<int>(1, 500)));
		// The first default was on: a config still holding it is moved to off, once.
		ConfigEntry<bool> moved = Plugin.Cfg.Bind("Workers", "ScarcityBoostMovedToOff", false, "Set when ScarcityBoost was moved from its first default (on) to off.");
		if (!moved.Value)
		{
			_scarcity.Value = false;
			moved.Value = true;
		}
		GameSession.OnLeave(() => Short.Clear());
	}

	// Priority steps added to a kind of ResourcePriority's table for the team.
	internal static int Boost(Faction faction, int kind)
	{
		// A resource with a target goes by the target (ResourceTargets), not by both.
		if (_scarcity == null || !_scarcity.Value || faction == null || faction.isAI || !NetworkServer.active || ResourceTargets.Has(faction, kind))
		{
			return 0;
		}
		ResourcePriority.Kind[] kinds = ResourcePriority.Kinds;
		if (kind < 0 || kind >= kinds.Length || kinds[kind].Items == null)
		{
			return 0;
		}
		int stock = 0;
		foreach (Ressource item in kinds[kind].Items)
		{
			stock += TeamStock.Count(faction, item, cached: true);
		}
		return DistributionRules.ScarcityBoost(stock, _scarceBelow.Value);
	}

	// Whether the team is short of anything or a target moves a resource, once a second (asked for every goal a worker
	// weighs).
	internal static bool AnyBoost(Faction faction)
	{
		if (faction == null || faction.isAI || !NetworkServer.active)
		{
			return false;
		}
		if (Short.TryGetValue(faction, out KeyValuePair<float, bool> entry) && Time.time - entry.Key < ShortCacheSeconds)
		{
			return entry.Value;
		}
		bool any = false;
		for (int i = 0; i < ResourcePriority.Kinds.Length && !any; i++)
		{
			any = Boost(faction, i) > 0 || ResourceTargets.Adjust(faction, i) != 0;
		}
		Short[faction] = new KeyValuePair<float, bool>(Time.time, any);
		return any;
	}
}

// A task's priority for a worker: moved by the target of the resource the task yields (ResourceTargets). A locked task
// stays locked.
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(Project), nameof(Project.PriorityInput))]
internal static class SmartDistributionProjectPatch
{
	private static void Postfix(Project __instance, Labor labor, ref ProjectPriority __result)
	{
		if (__result.manualBias > (float)ProjectPriority.Bias.Locked)
		{
			__result.manualBias = TargetRules.TaskBias(__result.manualBias, ResourceTargets.TaskAdjust(labor, __instance));
		}
	}
}

[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingStation), nameof(CraftingStation.PriorityInput))]
internal static class SmartDistributionWorkshopPatch
{
	// After WorkshopPriorityInputPatch, which sets the workshop's own priority: the target moves that one.
	[HarmonyPriority(Priority.Last)]
	private static void Postfix(CraftingStation __instance, Labor labor, ref ProjectPriority __result)
	{
		if (__result.manualBias > (float)ProjectPriority.Bias.Locked)
		{
			__result.manualBias = TargetRules.TaskBias(__result.manualBias, ResourceTargets.TaskAdjust(labor, __instance));
		}
	}
}
