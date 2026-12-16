using System;
using System.Collections.Generic;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Lua;
using CastleStoryPlus.Core;
using CastleStoryPlus.Economy;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Workshops that keep the targets on their own (ResourceTargets.Auto, the window's "queue recipes themselves"), on the
// host, every few seconds, for the players' teams: a resource under its minimum gets its recipe queued at a workshop
// of the team that can make it and has no such recipe queued, as many orders as bring the stock (with what is being
// made and on its way) up to the maximum, as far as the queue has room; once the stock is there, the orders still
// queued are taken off again. Only the orders queued here are taken off: they are counted per workshop and recipe
// (not saved: after a load they are the player's), and a recipe the workshop is working on is left to finish. With
// "priority only" nothing is queued or taken off; the targets weigh the queued recipes either way
// (ResourceTargets.TaskAdjust).
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
internal sealed class WorkshopTargets : MonoBehaviour
{
	private const float Seconds = 5f;

	// The workshops' crafting (WorkshopTargetsLaborPatch adds each as it starts).
	internal static readonly HashSet<CraftingLabor> Labors = new HashSet<CraftingLabor>();

	// Per workshop and recipe id: the orders queued here that are still in its queue.
	private static readonly Dictionary<CraftingLabor, Dictionary<int, int>> Queued = new Dictionary<CraftingLabor, Dictionary<int, int>>();

	// Per team and kind: the workshops are filling the stock (TargetRules.Filling).
	private static readonly HashSet<KeyValuePair<Faction, int>> Filling = new HashSet<KeyValuePair<Faction, int>>();

	private static readonly List<Faction> Teams = new List<Faction>();

	// A player took orders queued here off (or cleared the queue): that kind is left to the player for a while.
	private const float SnoozeSeconds = 600f;

	private static readonly Dictionary<KeyValuePair<Faction, int>, float> Snoozed = new Dictionary<KeyValuePair<Faction, int>, float>();

	// The kind each recipe id queued here makes.
	private static readonly Dictionary<int, int> KindOfId = new Dictionary<int, int>();

	private static readonly List<int> Order = new List<int>();

	private static readonly List<int> Needy = new List<int>();

	private static readonly List<int> Ids = new List<int>();

	private float _at;

	private static void Enable()
	{
		GameSession.OnLeave(() =>
		{
			Labors.Clear();
			Queued.Clear();
			Filling.Clear();
			Snoozed.Clear();
		});
		Plugin.Root.AddComponent<WorkshopTargets>();
		WorkshopAutoChoice.Enable();
	}

	private void Update()
	{
		if (!NetworkServer.active || !ResourceTargets.Enabled || Time.time < _at)
		{
			return;
		}
		_at = Time.time + Seconds;
		try
		{
			Labors.RemoveWhere((CraftingLabor labor) => labor == null);
			foreach (Faction faction in Faction.GetAllFactions())
			{
				ResourceTargets.Start(faction);
			}
			Teams.Clear();
			Teams.AddRange(ResourceTargets.Factions);
			foreach (Faction faction in Teams)
			{
				if (faction != null && !faction.isAI)
				{
					Tend(faction);
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("WorkshopTargets: " + ex.Message);
		}
	}

	private static void Tend(Faction faction)
	{
		bool auto = ResourceTargets.Auto(faction);
		NoticeRemoved(faction);
		LeaveOptedOut(faction);
		// The neediest kind first (the largest share of its minimum missing): a workshop takes one recipe of its own at
		// a time, so it makes what is short most.
		Order.Clear();
		for (int kind = 0; kind < ResourcePriority.Kinds.Length; kind++)
		{
			Order.Add(kind);
		}
		Order.Sort((int a, int b) => Need(faction, b).CompareTo(Need(faction, a)));
		Needy.Clear();
		foreach (int kind in Order)
		{
			KeyValuePair<Faction, int> key = new KeyValuePair<Faction, int>(faction, kind);
			int min = ResourceTargets.Min(faction, kind);
			int max = ResourceTargets.Max(faction, kind);
			int stock = ResourceTargets.Stock(faction, kind);
			bool snoozed = Snoozed.TryGetValue(key, out float until) && Time.time < until;
			if (!auto || snoozed || ResourceTargets.Manual(faction, kind) || !TargetRules.Filling(Filling.Contains(key), stock, min, max))
			{
				Filling.Remove(key);
				TakeOff(faction, kind);
				continue;
			}
			Filling.Add(key);
			Needy.Add(kind);
		}
		// In rounds, the neediest first: each kind short takes one free workshop a round, so four looms with rope and
		// fabric short make two of each, and one kind alone spreads over all of them.
		bool placed = true;
		while (placed)
		{
			placed = false;
			foreach (int kind in Needy)
			{
				placed |= QueueOne(faction, kind);
			}
		}
		foreach (int kind in Needy)
		{
			Spread(faction, kind);
		}
	}

	// A workshop that can make the kind and is free (a new one, or one put back in the auto queue) takes half the
	// waiting orders of the kind's busiest workshop: ten ingots in one furnace become five and five when a second is
	// built. Only orders queued here move; one being worked on stays.
	private static void Spread(Faction faction, int kind)
	{
		CraftingLabor free = null;
		CraftingLabor busiest = null;
		RecipeInfo recipe = null;
		int most = 0;
		foreach (CraftingLabor labor in Labors)
		{
			if (!Mine(labor, faction) || !WorkshopAutoChoice.Takes(labor))
			{
				continue;
			}
			RecipeInfo makes = Makes(labor, kind);
			if (makes == null)
			{
				continue;
			}
			if (!Busy(labor) && Count(labor.QueuedRecipes, makes.id) == 0)
			{
				free = free ?? labor;
				continue;
			}
			if (Queued.TryGetValue(labor, out Dictionary<int, int> marks) && marks.TryGetValue(makes.id, out int own))
			{
				int waiting = Math.Min(own, Count(labor.QueuedRecipes, makes.id) - ((labor.CurrentRecipe != null && labor.CurrentRecipe.Info != null && labor.CurrentRecipe.Info.id == makes.id) ? 1 : 0));
				if (waiting > most)
				{
					most = waiting;
					busiest = labor;
					recipe = makes;
				}
			}
		}
		int move = most / 2;
		if (free == null || busiest == null || move <= 0)
		{
			return;
		}
		Dictionary<int, int> from = Queued[busiest];
		int taken = 0;
		List<RecipeInfo> queue = busiest.QueuedRecipes;
		for (int i = queue.Count - 1; i >= 0 && taken < move; i--)
		{
			if (queue[i] != null && queue[i].id == recipe.id && !(i == 0 && busiest.CurrentRecipe != null))
			{
				busiest.RemoveRecipeAt(i);
				taken++;
			}
		}
		if (taken <= 0)
		{
			return;
		}
		from[recipe.id] -= taken;
		if (from[recipe.id] <= 0)
		{
			from.Remove(recipe.id);
		}
		int before = free.QueueCount();
		free.QueueRecipe(recipe, taken);
		int added = free.QueueCount() - before;
		if (added > 0)
		{
			if (!Queued.TryGetValue(free, out Dictionary<int, int> own))
			{
				own = new Dictionary<int, int>();
				Queued[free] = own;
			}
			own[recipe.id] = added;
			KindOfId[recipe.id] = kind;
		}
		Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + taken + " x " + ResourcePriority.Kinds[kind].Name + " moved from " + busiest.name + " to " + free.name);
	}

	// The share of the kind's minimum that is missing (0: none missing or no minimum).
	private static float Need(Faction faction, int kind)
	{
		int min = ResourceTargets.Min(faction, kind);
		return (min <= 0) ? 0f : Mathf.Max(0f, min - ResourceTargets.Stock(faction, kind)) / (float)min;
	}

	// A workshop taken out of the auto queue (its menu's "Auto queue: Off"): the orders queued there by the targets
	// are taken off (one being worked on stays) and it is forgotten here.
	private static void LeaveOptedOut(Faction faction)
	{
		foreach (CraftingLabor labor in Labors)
		{
			if (!Mine(labor, faction) || WorkshopAutoChoice.Takes(labor) || !Queued.TryGetValue(labor, out Dictionary<int, int> marks))
			{
				continue;
			}
			foreach (KeyValuePair<int, int> mark in marks)
			{
				int left = mark.Value;
				List<RecipeInfo> queue = labor.QueuedRecipes;
				for (int i = queue.Count - 1; i >= 0 && left > 0; i--)
				{
					if (queue[i] != null && queue[i].id == mark.Key && !(i == 0 && labor.CurrentRecipe != null))
					{
						labor.RemoveRecipeAt(i);
						left--;
					}
				}
			}
			Queued.Remove(labor);
			Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + labor.name + " left the auto queue; its orders from the targets taken off");
		}
	}

	// Orders queued here that left a queue without being made were taken off by the player: their kind waits.
	private static void NoticeRemoved(Faction faction)
	{
		foreach (CraftingLabor labor in Labors)
		{
			if (!Mine(labor, faction) || !Queued.TryGetValue(labor, out Dictionary<int, int> marks))
			{
				continue;
			}
			Ids.Clear();
			Ids.AddRange(marks.Keys);
			foreach (int id in Ids)
			{
				if (Count(labor.QueuedRecipes, id) == 0)
				{
					marks.Remove(id);
					Snooze(faction, id, labor);
				}
			}
		}
	}

	private static void Snooze(Faction faction, int id, CraftingLabor labor)
	{
		if (faction == null || !KindOfId.TryGetValue(id, out int kind))
		{
			return;
		}
		Snoozed[new KeyValuePair<Faction, int>(faction, kind)] = Time.time + SnoozeSeconds;
		Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + ((labor != null) ? labor.name : "?") + ": the player took " + ResourcePriority.Kinds[kind].Name + " off; not queued again for " + (int)(SnoozeSeconds / 60f) + " min");
	}

	// The kind a recipe makes, or -1.
	private static int KindOf(RecipeInfo recipe)
	{
		return ResourcePriority.KindOf(CraftLoopLimit.Product(recipe));
	}

	private static int Count(List<RecipeInfo> queue, int id)
	{
		int count = 0;
		foreach (RecipeInfo queued in queue)
		{
			if (queued != null && queued.id == id)
			{
				count++;
			}
		}
		return count;
	}

	private static bool Mine(CraftingLabor labor, Faction faction)
	{
		return labor != null && labor.gameObject.activeInHierarchy && labor.state != null && Faction.GetFaction(labor.gameObject) == faction;
	}

	// Whether the workshop has an order of its own still queued (it holds one recipe of its own at a time).
	private static bool Busy(CraftingLabor labor)
	{
		if (!Queued.TryGetValue(labor, out Dictionary<int, int> marks) || marks.Count == 0)
		{
			return false;
		}
		foreach (RecipeInfo queued in labor.QueuedRecipes)
		{
			if (queued != null && marks.ContainsKey(queued.id))
			{
				return true;
			}
		}
		return false;
	}

	// Queues the kind's recipe at one free workshop of the team that can make it (the shortest queue), its share of
	// what is missing: what is missing up to the goal (counting what is made and queued already) over all the
	// workshops that can make it. False: nothing queued (none free, or enough coming).
	private static bool QueueOne(Faction faction, int kind)
	{
		CraftingLabor best = null;
		RecipeInfo recipe = null;
		int able = 0;
		foreach (CraftingLabor labor in Labors)
		{
			if (!Mine(labor, faction))
			{
				continue;
			}
			if (!WorkshopAutoChoice.Takes(labor))
			{
				continue;
			}
			RecipeInfo makes = Makes(labor, kind);
			if (makes == null)
			{
				continue;
			}
			able++;
			if (Busy(labor) || Count(labor.QueuedRecipes, makes.id) > 0)
			{
				continue;
			}
			if (best == null || labor.QueuedRecipes.Count < best.QueuedRecipes.Count)
			{
				best = labor;
				recipe = makes;
			}
		}
		if (best == null)
		{
			return TopUp(faction, kind, able);
		}
		int min = ResourceTargets.Min(faction, kind);
		int max = ResourceTargets.Max(faction, kind);
		int stock = ResourceTargets.Stock(faction, kind);
		Ressource product = CraftLoopLimit.Product(recipe);
		int batch = CraftLoopLimit.Batch(recipe);
		int missing = TargetRules.Orders(TargetRules.Remaining(stock + CraftLoopLimit.Coming(faction, product, recipe.Creates, cached: false), min, max), batch);
		if (missing <= 0)
		{
			return false;
		}
		int share = (TargetRules.Orders(TargetRules.Remaining(stock, min, max), batch) + able - 1) / Math.Max(1, able);
		int before = best.QueueCount();
		best.QueueRecipe(recipe, Math.Max(1, Math.Min(missing, share)));
		int added = best.QueueCount() - before;
		if (added <= 0)
		{
			return false;
		}
		if (!Queued.TryGetValue(best, out Dictionary<int, int> own))
		{
			own = new Dictionary<int, int>();
			Queued[best] = own;
		}
		own[recipe.id] = added;
		KindOfId[recipe.id] = kind;
		Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + best.name + " queues " + added + " x " + ResourcePriority.Kinds[kind].Name + " (stock " + stock + ", target " + min + " to " + max + ", " + able + " workshops can)");
		return true;
	}

	// No workshop is free but the target went up: the workshop holding the fewest of its own orders of the kind gets
	// more, up to its share of what is missing.
	private static bool TopUp(Faction faction, int kind, int able)
	{
		CraftingLabor least = null;
		RecipeInfo recipe = null;
		int fewest = int.MaxValue;
		foreach (CraftingLabor labor in Labors)
		{
			if (!Mine(labor, faction) || !WorkshopAutoChoice.Takes(labor) || !Queued.TryGetValue(labor, out Dictionary<int, int> marks))
			{
				continue;
			}
			RecipeInfo makes = Makes(labor, kind);
			if (makes != null && marks.TryGetValue(makes.id, out int own) && own < fewest)
			{
				fewest = own;
				least = labor;
				recipe = makes;
			}
		}
		if (least == null)
		{
			return false;
		}
		int min = ResourceTargets.Min(faction, kind);
		int max = ResourceTargets.Max(faction, kind);
		int stock = ResourceTargets.Stock(faction, kind);
		int batch = CraftLoopLimit.Batch(recipe);
		int missing = TargetRules.Orders(TargetRules.Remaining(stock + CraftLoopLimit.Coming(faction, CraftLoopLimit.Product(recipe), recipe.Creates, cached: false), min, max), batch);
		int share = (TargetRules.Orders(TargetRules.Remaining(stock, min, max), batch) + able - 1) / Math.Max(1, able);
		int more = Math.Min(missing, share - fewest);
		if (more <= 0)
		{
			return false;
		}
		int before = least.QueueCount();
		least.QueueRecipe(recipe, more);
		int added = least.QueueCount() - before;
		if (added <= 0)
		{
			return false;
		}
		Queued[least][recipe.id] = fewest + added;
		Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + least.name + " gets " + added + " more x " + ResourcePriority.Kinds[kind].Name + " (target raised)");
		return true;
	}

	// The recipe of the workshop's menu that makes the kind (one that is a single recipe: not a kit), or null.
	private static RecipeInfo Makes(CraftingLabor labor, int kind)
	{
		List<LuaCrafting.LuaRecipe> recipes = GameUi.CraftingCatalog.RecipesOf(labor.GetComponent<CraftingStation>());
		if (recipes == null)
		{
			return null;
		}
		GameUi.CraftingCatalog.EnsureMapped();
		foreach (LuaCrafting.LuaRecipe recipe in recipes)
		{
			List<RecipeInfo> infos = LuaCrafting.ToRecipeInfo(recipe);
			if (infos != null && infos.Count == 1 && KindOf(infos[0]) == kind)
			{
				return infos[0];
			}
		}
		return null;
	}

	// Takes the orders of the kind queued here off the team's queues; one being worked on stays.
	private static void TakeOff(Faction faction, int kind)
	{
		if (Queued.Count == 0)
		{
			return;
		}
		foreach (CraftingLabor labor in Labors)
		{
			if (!Mine(labor, faction) || !Queued.TryGetValue(labor, out Dictionary<int, int> marks))
			{
				continue;
			}
			Ids.Clear();
			Ids.AddRange(marks.Keys);
			foreach (int id in Ids)
			{
				List<RecipeInfo> queue = labor.QueuedRecipes;
				int at = queue.FindIndex((RecipeInfo queued) => queued != null && queued.id == id);
				if (at < 0)
				{
					marks.Remove(id);
					continue;
				}
				if (KindOf(queue[at]) != kind)
				{
					continue;
				}
				int left = Math.Min(marks[id], Count(queue, id));
				int taken = 0;
				for (int i = queue.Count - 1; i >= 0 && left > 0; i--)
				{
					if (queue[i].id != id || (i == 0 && labor.CurrentRecipe != null))
					{
						continue;
					}
					labor.RemoveRecipeAt(i);
					left--;
					taken++;
				}
				if (left > 0)
				{
					marks[id] = left;
				}
				else
				{
					marks.Remove(id);
				}
				if (taken > 0)
				{
					Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + labor.name + " takes off " + taken + " x " + ResourcePriority.Kinds[kind].Name + " (enough in stock)");
				}
			}
		}
	}

	// An order of the workshop is done (a looping queue puts it back, so nothing changes there).
	internal static void Finished(CraftingLabor labor, RecipeInfo recipe)
	{
		if (recipe == null || labor.LoopRecipe || !Queued.TryGetValue(labor, out Dictionary<int, int> marks) || !marks.TryGetValue(recipe.id, out int left))
		{
			return;
		}
		if (left > 1)
		{
			marks[recipe.id] = left - 1;
		}
		else
		{
			marks.Remove(recipe.id);
		}
	}

	internal static void Cleared(CraftingLabor labor)
	{
		if (Queued.TryGetValue(labor, out Dictionary<int, int> marks))
		{
			Faction faction = (labor != null) ? Faction.GetFaction(labor.gameObject) : null;
			foreach (int id in marks.Keys)
			{
				Snooze(faction, id, labor);
			}
		}
		Queued.Remove(labor);
	}

	// For the developer tools: "workshop: recipe id x orders".
	internal static List<string> Describe()
	{
		List<string> lines = new List<string>();
		foreach (KeyValuePair<CraftingLabor, Dictionary<int, int>> entry in Queued)
		{
			foreach (KeyValuePair<int, int> mark in entry.Value)
			{
				lines.Add(((entry.Key != null) ? entry.Key.name : "?") + ": recipe " + mark.Key + " x " + mark.Value);
			}
		}
		return lines;
	}
}

[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.Initialize))]
internal static class WorkshopTargetsLaborPatch
{
	private static void Postfix(CraftingLabor __instance)
	{
		WorkshopTargets.Labors.Add(__instance);
	}
}

[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.FinishRecipe))]
internal static class WorkshopTargetsFinishPatch
{
	// Before the game's own: it gives the recipe back to its pool.
	private static void Prefix(CraftingLabor __instance, Recipe recipe)
	{
		WorkshopTargets.Finished(__instance, (recipe != null) ? recipe.Info : null);
	}
}

[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.ClearOrderQueue))]
internal static class WorkshopTargetsClearPatch
{
	private static void Postfix(CraftingLabor __instance)
	{
		WorkshopTargets.Cleared(__instance);
	}
}
