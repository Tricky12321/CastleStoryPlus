using System.Collections;
using Brix.External.Factories;
using Brix.Input;
using Brix.Legacy;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Nature;

namespace CastleStoryPlus.DevTools.Tests;

// The "Tree farm" button's flag ends with its placement (#228): the Landscape button of the C# menu (and its hotkey,
// both Instructions.Execute("Tool_Landscape")) places a landscape task, not a farm, and a farm placement put away
// leaves no flag behind. Not parallel: it uses the player's placement tool.
internal static class TreeFarmPlacementTests
{
	[GameTest("Tasks", "The Landscape tool started after the Tree farm tool places a landscape task, and a tree farm placement put away leaves no farm flag behind (#228)", TimeoutSeconds = 30f)]
	private static IEnumerator LandscapeAfterTreeFarmIsNoFarm(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.Saplings))
		{
			t.Skip("Saplings is off");
		}
		t.Cleanup(() =>
		{
			TreeFarm.PlacingFarm = false;
			Picking.Instance.ClearPick();
		});

		// The "Tree farm" button: the landscape tool, for a farm.
		TreeFarm.StartPlacing();
		yield return t.Frames(2);
		t.True(InputModeController.ProjectBeingPlaced() == Groupes.Landscape, "The Tree farm button did not start the landscape tool");
		t.True(TreeFarm.IsPlacingFarm, "Not placing a tree farm after the Tree farm button");

		// The C# menu's Landscape button (and hotkey) while the farm is out: a landscape task.
		Instructions.Execute("Tool_Landscape");
		yield return t.Frames(2);
		t.True(InputModeController.ProjectBeingPlaced() == Groupes.Landscape, "The Landscape button did not start the landscape tool");
		t.False(TreeFarm.IsPlacingFarm, "Still placing a tree farm after the Landscape button");

		// A farm placement put away (right-click, Esc): no flag left for the next landscape task.
		TreeFarm.StartPlacing();
		yield return t.Frames(2);
		t.True(TreeFarm.IsPlacingFarm, "Not placing a tree farm after the Tree farm button again");
		Picking.Instance.ClearPick();
		yield return t.Frames(2);
		t.False(TreeFarm.IsPlacingFarm, "Still placing a tree farm after the tool was put away");
		t.False(TreeFarm.PlacingFarm, "The farm flag was left after the tool was put away");
	}
}
