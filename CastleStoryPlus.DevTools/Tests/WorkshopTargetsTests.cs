using System;
using System.Collections;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.WorkerAI;

namespace CastleStoryPlus.DevTools.Tests;

// The workshops' auto-queue of the resource targets (WorkshopTargets): the orders it queues are told apart from the
// player's orders of the same recipe, so it takes off only its own. A chopping block without a worker or logs: its
// orders stay in the queue. Each check runs within one frame, so the auto-queue's own round (every 5 seconds) does not
// come in between.
[ParallelTests("Economy")]
internal static class WorkshopTargetsTests
{
	private static IEnumerator Block(TestContext t, Action<CraftingStation> made)
	{
		XYZ site = Scenario.Site(t, 8, 6);
		BuildProject build = Scenario.BuildProject(t, site);
		CraftingStation station = null;
		yield return Scenario.Building(t, Blueprints.ChoppingBlock, new XYZ(site.x + 2, site.y, site.z), build, go => station = go.GetComponent<CraftingStation>());
		t.NotNull(station, "The chopping block's crafting station");
		t.NotNull(station.craftingLabor, "The chopping block's crafting");
		made(station);
	}

	private static void PlayerQueues(CraftingStation station)
	{
		Scenario.ProjectCommands.CmdcraftingQueueRecipe(station.gameObject, CookBook.Planks.id, 1);
	}

	[GameTest("ResourceTargets", "Taking the targets' orders off leaves the player's orders of the same recipe, before and after them", TimeoutSeconds = 120f)]
	private static IEnumerator TakeOffLeavesThePlayersOrders(TestContext t)
	{
		CraftingStation station = null;
		yield return Block(t, made => station = made);
		CraftingLabor labor = station.craftingLabor;
		int kind = ResourcePriority.IndexOf("planks");
		t.True(kind >= 0, "Planks in the resource table");
		t.Cleanup(() => labor.ClearOrderQueue());
		labor.ClearOrderQueue();
		PlayerQueues(station);
		t.Equal(2, WorkshopTargets.QueueForTest(labor, CookBook.Planks, kind, 2), "Orders of the targets queued");
		PlayerQueues(station);
		t.Equal(4, labor.QueueCount(), "Orders in the queue");
		t.Equal(2, WorkshopTargets.OursForTest(labor), "Orders of the targets");
		t.Equal(2, WorkshopTargets.TakeOffForTest(labor, kind), "Orders taken off");
		t.Equal(2, labor.QueueCount(), "The player's two orders are left");
		t.Equal(0, WorkshopTargets.OursForTest(labor), "Orders of the targets left");
	}

	[GameTest("ResourceTargets", "The player taking an order of the targets off is followed: the targets' other order and the player's stay apart", TimeoutSeconds = 120f)]
	private static IEnumerator PlayerRemovalIsFollowed(TestContext t)
	{
		CraftingStation station = null;
		yield return Block(t, made => station = made);
		CraftingLabor labor = station.craftingLabor;
		int kind = ResourcePriority.IndexOf("planks");
		Faction faction = Faction.GetFaction(station.gameObject);
		t.Cleanup(() =>
		{
			labor.ClearOrderQueue();
			// The player's removal left planks to the player for 10 minutes: not for the tests after this one.
			WorkshopTargets.UnsnoozeForTest(faction, kind);
		});
		labor.ClearOrderQueue();
		PlayerQueues(station);
		WorkshopTargets.QueueForTest(labor, CookBook.Planks, kind, 2);
		// The queue: the player's, ours, ours. The player takes the last one off (the menu's command).
		Scenario.ProjectCommands.CmdcraftingRemoveAt(station.gameObject, 2);
		t.Equal(2, labor.QueueCount(), "Orders in the queue");
		t.Equal(1, WorkshopTargets.OursForTest(labor), "Orders of the targets after the player took one off");
		t.Equal(1, WorkshopTargets.TakeOffForTest(labor, kind), "Orders taken off");
		t.Equal(1, labor.QueueCount(), "The player's order is left");
	}
}
