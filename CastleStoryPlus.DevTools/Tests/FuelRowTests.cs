using System.Collections;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;

namespace CastleStoryPlus.DevTools.Tests;

// A furnace's Fuel row (FuelChoice) is there with an empty queue: the game sets the inventory's needsHeat only while a
// heat recipe is queued, so the row used to be missing until the furnace got its first order.
[ParallelTests("Economy")]
internal static class FuelRowTests
{
	[GameTest("Metallurgy", "A furnace with an empty queue counts as a furnace for its Fuel row; a chopping block does not", TimeoutSeconds = 120f)]
	private static IEnumerator FurnaceWithoutOrdersHasTheFuelRow(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.Metallurgy))
		{
			t.Skip("Metallurgy is off");
			yield break;
		}
		XYZ site = Scenario.Site(t, 14, 8);
		BuildProject build = Scenario.BuildProject(t, site);
		CraftingStation furnace = null;
		CraftingStation block = null;
		yield return Scenario.Building(t, Blueprints.Furnace, new XYZ(site.x - 3, site.y, site.z), build, go => furnace = go.GetComponent<CraftingStation>());
		yield return Scenario.Building(t, Blueprints.ChoppingBlock, new XYZ(site.x + 4, site.y, site.z), build, go => block = go.GetComponent<CraftingStation>());
		t.NotNull(furnace, "The furnace's crafting station");
		t.NotNull(block, "The chopping block's crafting station");
		furnace.craftingLabor.ClearOrderQueue();
		yield return t.Frames(2);
		t.Record("needsHeatWithEmptyQueue", furnace.inventory != null && furnace.inventory.needsHeat);
		t.True(Metallurgy.FuelChoice.Heated(furnace), "A furnace with an empty queue counts as a furnace");
		t.False(Metallurgy.FuelChoice.Heated(block), "A chopping block is no furnace");
	}
}
