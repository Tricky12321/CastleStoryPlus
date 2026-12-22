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
// host, every few seconds, for the players' teams: a resource under its goal gets its recipe queued at a workshop of
// the team that can make it and has no such recipe queued, as many orders as bring the stock (with what is being made
// and on its way) up to the maximum, as far as the queue has room; once the stock is there, the orders still queued
// are taken off again. Only the orders queued here are taken off: each order of a queue is marked as the targets' or
// the player's (QueueMarks), and the marks follow every change of the queue the workshop makes (an order added, one
// taken off by the player, one done), so a player's order of the same recipe is never taken for one of ours. The marks
// are not saved: after a load the orders are the player's. A recipe the workshop is working on is left to finish.
// With "priority only" nothing is queued or taken off; the targets weigh the queued recipes either way
// (ResourceTargets.TaskAdjust).
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
internal sealed class WorkshopTargets : MonoBehaviour
{
	private const float Seconds = 5f;

	// The workshops' crafting (WorkshopTargetsLaborPatch adds each as it starts; switched on mid-game, those standing
	// are looked up once).
	internal static readonly HashSet<CraftingLabor> Labors = new HashSet<CraftingLabor>();

	private sealed class Marks
	{
		public readonly List<int> Ids = new List<int>();

		public readonly List<bool> Ours = new List<bool>();
	}

	// Per workshop with orders of ours: the marks of its queue.
	private static readonly Dictionary<CraftingLabor, Marks> Queued = new Dictionary<CraftingLabor, Marks>();

	// Per team and kind: the workshops are filling the stock (TargetRules.Filling).
	private static readonly HashSet<KeyValuePair<Faction, int>> Filling = new HashSet<KeyValuePair<Faction, int>>();

	private static readonly List<Faction> Teams = new List<Faction>();

	// A player took orders queued here off (or cleared the queue): that kind is left to the player for a while.
	private const float SnoozeSeconds = 600f;

	private static readonly Dictionary<KeyValuePair<Faction, int>, float> Snoozed = new Dictionary<KeyValuePair<Faction, int>, float>();

	// The kind each recipe id queued here makes.
	private static readonly Dictionary<int, int> KindOfId = new Dictionary<int, int>();

	// In place of a recipe id: any recipe; and of an order without a recipe.
	private const int AnyId = int.MinValue;

	private const int NoRecipe = int.MinValue + 1;

	private static readonly List<int> Order = new List<int>();

	private static readonly List<int> Needy = new List<int>();

	private static readonly List<int> Current = new List<int>();

	private static readonly List<CraftingLabor> Scratch = new List<CraftingLabor>();

	// The queue is changed here (an order added is ours, one taken off is not the player's doing).
	private static bool _self;

	// A looping queue's order that is done goes to the back again: whether it was ours (-1: none).
	private static int _requeue = -1;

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
		FindLabors();
	}

	// Switched on again: the workshops built meanwhile were not seen starting, and the queues changed unseen (orders
	// done or taken off): the orders queued before are the player's now.
	private static void Resume()
	{
		Queued.Clear();
		FindLabors();
	}

	private static void Disable()
	{
		Queued.Clear();
		_self = false;
		_requeue = -1;
	}

	private static void FindLabors()
	{
		foreach (CraftingLabor labor in UnityEngine.Object.FindObjectsOfType<CraftingLabor>())
		{
			Labors.Add(labor);
		}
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
			Prune();
			ResourceTargets.Prune();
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

	// Workshops gone (destroyed, or back in the pool) and those with no order of ours left are forgotten.
	private static void Prune()
	{
		Scratch.Clear();
		foreach (KeyValuePair<CraftingLabor, Marks> entry in Queued)
		{
			CraftingLabor labor = entry.Key;
			if (labor == null || !labor.gameObject.activeInHierarchy || MarksOf(labor) == null || QueueMarks.Count(entry.Value.Ours) == 0)
			{
				Scratch.Add(labor);
			}
		}
		foreach (CraftingLabor labor in Scratch)
		{
			Queued.Remove(labor);
		}
		Scratch.Clear();
	}

	private static void Tend(Faction faction)
	{
		bool auto = ResourceTargets.Auto(faction);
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

	// A workshop that can make the kind, is free (a new one, or one put back in the auto queue) and has room takes half
	// the waiting orders of the kind's busiest workshop: ten ingots in one furnace become five and five when a second is
	// built. Only orders queued here move; one being worked on stays, and what the free one does not take goes back.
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
				if (free == null && labor.QueueCount() < WideRecipeIds.MaxOrders)
				{
					free = labor;
				}
				continue;
			}
			int waiting = Waiting(labor, makes.id);
			if (waiting > most)
			{
				most = waiting;
				busiest = labor;
				recipe = makes;
			}
		}
		if (free == null || busiest == null)
		{
			return;
		}
		int move = Math.Min(most / 2, WideRecipeIds.MaxOrders - free.QueueCount());
		if (move <= 0)
		{
			return;
		}
		int taken = TakeOurs(busiest, recipe.id, -1, move);
		if (taken <= 0)
		{
			return;
		}
		int added = Queue(free, recipe, kind, taken);
		if (added < taken)
		{
			Queue(busiest, recipe, kind, taken - added);
		}
		if (added > 0)
		{
			Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + added + " x " + ResourcePriority.Kinds[kind].Name + " moved from " + busiest.name + " to " + free.name);
		}
	}

	// The orders of ours of the recipe that wait (not the one being worked on).
	private static int Waiting(CraftingLabor labor, int id)
	{
		Marks marks = MarksOf(labor);
		if (marks == null)
		{
			return 0;
		}
		int waiting = QueueMarks.Count(marks.Ids, marks.Ours, id);
		if (waiting > 0 && labor.CurrentRecipe != null && marks.Ids.Count > 0 && marks.Ours[0] && marks.Ids[0] == id)
		{
			waiting--;
		}
		return waiting;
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
		if (Queued.Count == 0)
		{
			return;
		}
		Scratch.Clear();
		foreach (CraftingLabor labor in Queued.Keys)
		{
			if (Mine(labor, faction) && !WorkshopAutoChoice.Takes(labor))
			{
				Scratch.Add(labor);
			}
		}
		foreach (CraftingLabor labor in Scratch)
		{
			TakeOurs(labor, AnyId, -1, int.MaxValue);
			Queued.Remove(labor);
			Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + labor.name + " left the auto queue; its orders from the targets taken off");
		}
		Scratch.Clear();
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
		Marks marks = MarksOf(labor);
		return marks != null && QueueMarks.Count(marks.Ours) > 0;
	}

	// The workshop's marks, in line with its queue as it is now; null when nothing of it is queued here.
	private static Marks MarksOf(CraftingLabor labor)
	{
		if (labor == null || !Queued.TryGetValue(labor, out Marks marks))
		{
			return null;
		}
		IdsOf(labor.QueuedRecipes, Current);
		QueueMarks.Reconcile(marks.Ids, marks.Ours, Current);
		Current.Clear();
		return marks;
	}

	private static void IdsOf(List<RecipeInfo> queue, List<int> into)
	{
		into.Clear();
		foreach (RecipeInfo queued in queue)
		{
			into.Add((queued != null) ? queued.id : NoRecipe);
		}
	}

	// Queues orders of ours at the workshop (marked as they go in: WorkshopTargetsQueuePatch); how many went in.
	private static int Queue(CraftingLabor labor, RecipeInfo recipe, int kind, int qty)
	{
		if (MarksOf(labor) == null)
		{
			Marks marks = new Marks();
			IdsOf(labor.QueuedRecipes, marks.Ids);
			for (int i = 0; i < marks.Ids.Count; i++)
			{
				marks.Ours.Add(false);
			}
			Queued[labor] = marks;
		}
		KindOfId[recipe.id] = kind;
		int before = labor.QueueCount();
		_self = true;
		try
		{
			labor.QueueRecipe(recipe, qty);
		}
		finally
		{
			_self = false;
		}
		int added = labor.QueueCount() - before;
		if (added <= 0 && Queued.TryGetValue(labor, out Marks left) && QueueMarks.Count(left.Ours) == 0)
		{
			Queued.Remove(labor);
		}
		return Math.Max(0, added);
	}

	// Takes off up to 'most' orders of ours, of the recipe (AnyId: any) and of the kind (-1: any), from the back; one
	// being worked on stays. How many were taken off.
	private static int TakeOurs(CraftingLabor labor, int id, int kind, int most)
	{
		Marks marks = MarksOf(labor);
		if (marks == null)
		{
			return 0;
		}
		int taken = 0;
		_self = true;
		try
		{
			for (int i = marks.Ids.Count - 1; i >= 0 && taken < most; i--)
			{
				if (i >= marks.Ids.Count || !marks.Ours[i] || (i == 0 && labor.CurrentRecipe != null))
				{
					continue;
				}
				int at = marks.Ids[i];
				if ((id != AnyId && at != id) || (kind >= 0 && !(KindOfId.TryGetValue(at, out int made) && made == kind)))
				{
					continue;
				}
				// The patch takes the mark off with the order.
				labor.RemoveRecipeAt(i);
				taken++;
			}
		}
		finally
		{
			_self = false;
		}
		return taken;
	}

	// Queues the kind's recipe at one free workshop of the team that can make it (the shortest queue, one with room),
	// its share of what is missing: what is missing up to the goal (counting what is made and queued already) over all
	// the workshops that can make it. False: nothing queued (none free, or enough coming).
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
			if (Busy(labor) || Count(labor.QueuedRecipes, makes.id) > 0 || labor.QueueCount() >= WideRecipeIds.MaxOrders)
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
		int added = Queue(best, recipe, kind, Math.Max(1, Math.Min(missing, share)));
		if (added <= 0)
		{
			return false;
		}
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
			if (!Mine(labor, faction) || !WorkshopAutoChoice.Takes(labor) || labor.QueueCount() >= WideRecipeIds.MaxOrders)
			{
				continue;
			}
			Marks marks = MarksOf(labor);
			if (marks == null)
			{
				continue;
			}
			RecipeInfo makes = Makes(labor, kind);
			int own = (makes != null) ? QueueMarks.Count(marks.Ids, marks.Ours, makes.id) : 0;
			if (own > 0 && own < fewest)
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
		int added = Queue(least, recipe, kind, more);
		if (added <= 0)
		{
			return false;
		}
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
			if (!Mine(labor, faction) || !Queued.ContainsKey(labor))
			{
				continue;
			}
			int taken = TakeOurs(labor, AnyId, kind, int.MaxValue);
			if (taken > 0)
			{
				Plugin.Log.LogInfo("WorkshopTargets: " + faction.name + ": " + labor.name + " takes off " + taken + " x " + ResourcePriority.Kinds[kind].Name + " (enough in stock)");
			}
		}
	}

	// The queue is about to get orders (WorkshopTargetsQueuePatch): its length before, or -1 for a workshop without
	// orders of ours.
	internal static int BeforeQueue(CraftingLabor labor)
	{
		return (MarksOf(labor) != null) ? labor.QueueCount() : -1;
	}

	// ... and got them, at the back: ours when queued here (or a looping order of ours put back), else the player's.
	internal static void AfterQueue(CraftingLabor labor, RecipeInfo recipe, int before)
	{
		if (before < 0 || recipe == null || !Queued.TryGetValue(labor, out Marks marks))
		{
			return;
		}
		bool ours = _self || _requeue == 1;
		for (int added = labor.QueueCount() - before; added > 0; added--)
		{
			marks.Ids.Add(recipe.id);
			marks.Ours.Add(ours);
		}
	}

	// An order is taken off the queue (WorkshopTargetsRemovePatch): its mark goes with it; one of ours taken off by the
	// player leaves the kind to the player for a while (a looping queue turned round by CraftRoundRobin is not the
	// player: BeforeTurn).
	internal static void Removing(CraftingLabor labor, int index)
	{
		Marks marks = MarksOf(labor);
		if (marks == null || index < 0 || index >= marks.Ids.Count)
		{
			return;
		}
		bool ours = marks.Ours[index];
		int id = marks.Ids[index];
		marks.Ids.RemoveAt(index);
		marks.Ours.RemoveAt(index);
		if (ours && !_self)
		{
			Snooze(Faction.GetFaction(labor.gameObject), id, labor);
		}
	}

	// An order of the workshop is done: the game takes the first order of its recipe off (and a looping queue puts it
	// back at the end, with its mark).
	internal static void Finishing(CraftingLabor labor, RecipeInfo recipe)
	{
		_requeue = -1;
		Marks marks = (recipe != null) ? MarksOf(labor) : null;
		if (marks == null)
		{
			return;
		}
		// The game's List.Remove: the first order that is this very recipe object; when the queue holds another object
		// of the same recipe (read again from the synced ids), CraftFinishFix has the game take the first order of that
		// recipe instead (its prefix may run before or after this one).
		int at = labor.QueuedRecipes.IndexOf(recipe);
		if (at < 0 && Plugin.IsEnabled(Features.CraftFinishFix))
		{
			at = marks.Ids.IndexOf(recipe.id);
		}
		if (at < 0 || at >= marks.Ids.Count)
		{
			return;
		}
		bool ours = marks.Ours[at];
		marks.Ids.RemoveAt(at);
		marks.Ours.RemoveAt(at);
		if (labor.LoopRecipe)
		{
			_requeue = ours ? 1 : 0;
		}
	}

	internal static void Finished()
	{
		_requeue = -1;
	}

	// The player cleared the queue (or set a recipe to produce): the kinds of ours that were queued wait.
	internal static void Cleared(CraftingLabor labor)
	{
		if (labor == null || !Queued.TryGetValue(labor, out Marks marks))
		{
			return;
		}
		Faction faction = Faction.GetFaction(labor.gameObject);
		for (int i = 0; i < marks.Ids.Count && i < marks.Ours.Count; i++)
		{
			if (marks.Ours[i] && marks.Ids.IndexOf(marks.Ids[i]) == i)
			{
				Snooze(faction, marks.Ids[i], labor);
			}
		}
		Queued.Remove(labor);
	}

	// A looping queue is turned round (CraftRoundRobin): its first order is taken off (RemoveRecipeAt) and the queue
	// set again unseen, from order 'next' on, then the ones before it, then the first at the back. The marks are taken
	// along the same way, so an order of ours stays ours.
	internal static void BeforeTurn(CraftingLabor labor)
	{
		TurnIds.Clear();
		TurnOurs.Clear();
		Marks marks = MarksOf(labor);
		if (marks != null)
		{
			TurnIds.AddRange(marks.Ids);
			TurnOurs.AddRange(marks.Ours);
			_self = true;
		}
	}

	internal static void AfterTurn(CraftingLabor labor, int next)
	{
		_self = false;
		if (TurnIds.Count == 0 || labor == null || !Queued.TryGetValue(labor, out Marks marks))
		{
			TurnIds.Clear();
			TurnOurs.Clear();
			return;
		}
		marks.Ids.Clear();
		marks.Ours.Clear();
		for (int i = next; i < TurnIds.Count; i++)
		{
			marks.Ids.Add(TurnIds[i]);
			marks.Ours.Add(TurnOurs[i]);
		}
		for (int i = 1; i < next && i < TurnIds.Count; i++)
		{
			marks.Ids.Add(TurnIds[i]);
			marks.Ours.Add(TurnOurs[i]);
		}
		marks.Ids.Add(TurnIds[0]);
		marks.Ours.Add(TurnOurs[0]);
		TurnIds.Clear();
		TurnOurs.Clear();
		// Should the queue be other than expected, the marks are made good by their counts.
		MarksOf(labor);
	}

	private static readonly List<int> TurnIds = new List<int>();

	private static readonly List<bool> TurnOurs = new List<bool>();

	// For the in-game tests: a kind's snooze taken away again.
	internal static void UnsnoozeForTest(Faction faction, int kind)
	{
		Snoozed.Remove(new KeyValuePair<Faction, int>(faction, kind));
	}

	// For the in-game tests: orders of ours queued, taken off, and how many of the queue are ours.
	internal static int QueueForTest(CraftingLabor labor, RecipeInfo recipe, int kind, int qty)
	{
		return Queue(labor, recipe, kind, qty);
	}

	internal static int TakeOffForTest(CraftingLabor labor, int kind)
	{
		return TakeOurs(labor, AnyId, kind, int.MaxValue);
	}

	internal static int OursForTest(CraftingLabor labor)
	{
		Marks marks = MarksOf(labor);
		return (marks != null) ? QueueMarks.Count(marks.Ours) : 0;
	}

	// For the developer tools: "workshop: recipe id x orders".
	internal static List<string> Describe()
	{
		List<string> lines = new List<string>();
		foreach (KeyValuePair<CraftingLabor, Marks> entry in Queued)
		{
			List<int> ids = entry.Value.Ids;
			for (int i = 0; i < ids.Count; i++)
			{
				int count = QueueMarks.Count(ids, entry.Value.Ours, ids[i]);
				if (count > 0 && ids.IndexOf(ids[i]) == i)
				{
					lines.Add(((entry.Key != null) ? entry.Key.name : "?") + ": recipe " + ids[i] + " x " + count);
				}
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

// The marks follow the queue: orders added at the back...
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.QueueRecipe))]
internal static class WorkshopTargetsQueuePatch
{
	// Before the prefix that does the queueing (WorkshopQueueLength).
	[HarmonyPriority(Priority.First)]
	private static void Prefix(CraftingLabor __instance, out int __state)
	{
		__state = WorkshopTargets.BeforeQueue(__instance);
	}

	private static void Postfix(CraftingLabor __instance, RecipeInfo recipe, int __state)
	{
		WorkshopTargets.AfterQueue(__instance, recipe, __state);
	}
}

// ... an order taken off...
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.RemoveRecipeAt))]
internal static class WorkshopTargetsRemovePatch
{
	private static void Prefix(CraftingLabor __instance, int i)
	{
		WorkshopTargets.Removing(__instance, i);
	}
}

// ... an order done...
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.FinishRecipe))]
internal static class WorkshopTargetsFinishPatch
{
	// Before the game's own: it gives the recipe back to its pool.
	private static void Prefix(CraftingLabor __instance, Recipe recipe)
	{
		WorkshopTargets.Finishing(__instance, (recipe != null) ? recipe.Info : null);
	}

	private static void Postfix()
	{
		WorkshopTargets.Finished();
	}
}

// ... and the queue cleared.
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.ClearOrderQueue))]
internal static class WorkshopTargetsClearPatch
{
	private static void Postfix(CraftingLabor __instance)
	{
		WorkshopTargets.Cleared(__instance);
	}
}
