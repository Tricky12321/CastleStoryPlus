using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using CastleStoryPlus.Economy;
using CastleStoryPlus.Experience;
using CastleStoryPlus.Metallurgy;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// How the work is shared out, by what the team lacks and how many workers it has (host only, players' teams only):
// - Scarcity ([Workers] ScarcityBoost): a resource of ResourcePriority's table that the team's stock (its stockpiles
//   and racks, an ally's too with shared storage) holds none of goes up 2 priority steps, under [Workers] ScarceBelow
//   1 step, on top of the player's setting (0, never, stays never). The workers then dig, chop and fetch a bit of
//   everything that is short instead of sticking to one resource, and the ranking returns to the player's once the
//   stock is there. Where it acts is ResourcePriority's (which block, tree, rock, loose item, ingredient).
// - Specialists ([Workers] Specialists): a free worker weighs a task by its mastery of the task's profession
//   (WorkerExperience tiers) only when the team is large: up to [Workers] SpecialistsFrom workers everyone does
//   everything (the game's choice), from [Workers] SpecialistsFull on a grandmaster adds [Workers] SpecialistBonus to
//   the task's priority (2 = one priority step), linear between. A task the player raised still wins.
[Feature]
internal static class SmartDistribution
{
	private const float WorkersCacheSeconds = 5f;

	private const float ShortCacheSeconds = 1f;

	private static ConfigEntry<bool> _scarcity;

	private static ConfigEntry<int> _scarceBelow;

	private static ConfigEntry<bool> _specialists;

	private static ConfigEntry<int> _from;

	private static ConfigEntry<int> _full;

	private static ConfigEntry<float> _bonus;

	private static readonly Dictionary<Faction, KeyValuePair<float, int>> WorkerCounts = new Dictionary<Faction, KeyValuePair<float, int>>();

	private static readonly Dictionary<Faction, KeyValuePair<float, bool>> Short = new Dictionary<Faction, KeyValuePair<float, bool>>();

	private static readonly List<Labor> Scratch = new List<Labor>();

	private static void Enable()
	{
		_scarcity = Plugin.Cfg.Bind("Workers", "ScarcityBoost", true, "A resource the team has none of in its stockpiles goes up 2 priority steps, one it has little of (under ScarceBelow) 1 step, so the workers get a bit of everything that is short going instead of sticking to one resource. 0 (never) stays never. Needs the ResourcePriority feature.");
		_scarceBelow = Plugin.Cfg.Bind("Workers", "ScarceBelow", DistributionRules.DefaultScarceBelow, new ConfigDescription("Under this many in stock a resource counts as short.", new AcceptableValueRange<int>(1, 500)));
		_specialists = Plugin.Cfg.Bind("Workers", "Specialists", true, "In a large team a free worker prefers the tasks of the profession it has mastered (woodcutting, mining, building, hauling, workshops). A small team does everything as before.");
		_from = Plugin.Cfg.Bind("Workers", "SpecialistsFrom", DistributionRules.DefaultSpecialistsFrom, new ConfigDescription("Up to this many workers in the team nobody specialises.", new AcceptableValueRange<int>(1, 200)));
		_full = Plugin.Cfg.Bind("Workers", "SpecialistsFull", DistributionRules.DefaultSpecialistsFull, new ConfigDescription("From this many workers on mastery counts in full.", new AcceptableValueRange<int>(1, 200)));
		_bonus = Plugin.Cfg.Bind("Workers", "SpecialistBonus", DistributionRules.DefaultSpecialistBonus, new ConfigDescription("Task priority a grandmaster adds to its profession's tasks at full weight (2 = one priority step).", new AcceptableValueRange<float>(0f, 8f)));
		GameSession.OnLeave(() =>
		{
			WorkerCounts.Clear();
			Short.Clear();
		});
	}

	// ---- scarcity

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

	// ---- specialists

	internal static float TaskBias(Labor labor, int profession)
	{
		if (_specialists == null || !_specialists.Value || profession < 0 || !LoadRelief.IsPlayers(labor) || !NetworkServer.active)
		{
			return 0f;
		}
		float weight = DistributionRules.SpecialistWeight(Workers(labor.faction), _from.Value, _full.Value);
		if (weight <= 0f)
		{
			return 0f;
		}
		return DistributionRules.SkillBias(WorkerExperience.Mastery(labor, profession), weight, _bonus.Value);
	}

	// The team's bricktrons, counted every few seconds.
	private static int Workers(Faction faction)
	{
		if (WorkerCounts.TryGetValue(faction, out KeyValuePair<float, int> entry) && Time.time - entry.Key < WorkersCacheSeconds)
		{
			return entry.Value;
		}
		Live<Labor>.Active(Scratch);
		int count = 0;
		foreach (Labor labor in Scratch)
		{
			if (labor.faction == faction)
			{
				count++;
			}
		}
		Scratch.Clear();
		WorkerCounts[faction] = new KeyValuePair<float, int>(Time.time, count);
		return count;
	}

	internal static int ProfessionOf(Project project)
	{
		if (project is MineProject || project is LandscapeProject)
		{
			return ProgressionRules.Mining;
		}
		if (project is HarvestProject harvest)
		{
			return OreMine.IsOreMine(harvest) ? ProgressionRules.Mining : ProgressionRules.Woodcutting;
		}
		if (project is BuildProject || project is RepairProject)
		{
			return ProgressionRules.Building;
		}
		return (project is CleanupProject) ? ProgressionRules.Hauling : -1;
	}
}

// A task's priority for a worker: moved by the target of the resource the task yields (ResourceTargets), then its
// mastery of the task's profession, in a large team. A locked task stays locked.
[Feature]
[HarmonyPatch(typeof(Project), nameof(Project.PriorityInput))]
internal static class SmartDistributionProjectPatch
{
	private static void Postfix(Project __instance, Labor labor, ref ProjectPriority __result)
	{
		if (__result.manualBias > (float)ProjectPriority.Bias.Locked)
		{
			__result.manualBias = TargetRules.TaskBias(__result.manualBias, ResourceTargets.TaskAdjust(labor, __instance));
			__result.manualBias += SmartDistribution.TaskBias(labor, SmartDistribution.ProfessionOf(__instance));
		}
	}
}

[Feature]
[HarmonyPatch(typeof(CraftingStation), nameof(CraftingStation.PriorityInput))]
internal static class SmartDistributionWorkshopPatch
{
	private static void Postfix(CraftingStation __instance, Labor labor, ref ProjectPriority __result)
	{
		if (__result.manualBias > (float)ProjectPriority.Bias.Locked)
		{
			__result.manualBias = TargetRules.TaskBias(__result.manualBias, ResourceTargets.TaskAdjust(labor, __instance));
			__result.manualBias += SmartDistribution.TaskBias(labor, WorkerExperience.ProfessionOfStation(__instance));
		}
	}
}
