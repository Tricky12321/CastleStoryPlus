using System;
using System.Collections;
using Brix.External.Factories;
using Brix.Input;
using Brix.Legacy;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.GameUi;
using CastleStoryPlus.Nature;

namespace CastleStoryPlus.DevTools.Tests;

// The "Tree farm" button's flag lasts as long as its placement and no longer (#228): it survives the frames before the
// game switches to the landscape tool (with the C# menu's buttons asked for their highlight meanwhile), the Landscape
// button of the C# menu (and its hotkey, both Instructions.Execute("Tool_Landscape")) places a landscape task, not a
// farm, and a farm placement put away leaves no flag behind. Not parallel: it uses the player's placement tool.
internal static class TreeFarmPlacementTests
{
	// The highlight of a C# new-task button, as the menu's views ask for it every frame (false without the C# menu).
	private static bool Highlight(string section, string id)
	{
		UiSection items = (CsGameMenu.Model != null && CsGameMenu.Model.NewTask != null) ? CsGameMenu.Model.NewTask.Find(section) : null;
		if (items == null)
		{
			return false;
		}
		foreach (UiItem item in items.Items)
		{
			if (item is UiButton button && button.Id == id && button.Highlight != null)
			{
				return button.Highlight();
			}
		}
		return false;
	}

	private static bool LandscapeOut()
	{
		return InputModeController.ProjectBeingPlaced() == Groupes.Landscape;
	}

	// Starts the Tree farm tool and waits for the game to switch to it, asking the menu's highlights every frame as its
	// views do: the farm flag must outlast the frames before the switch.
	private static IEnumerator StartFarm(TestContext t, Func<bool> ok)
	{
		TreeFarm.StartPlacing();
		float end = UnityEngine.Time.realtimeSinceStartup + 10f;
		while (!LandscapeOut())
		{
			Highlight("newMiningTask", "newTreeFarmTask");
			Highlight("newMiningTask", "newLandscapeTask");
			t.True(TreeFarm.PlacingFarm, "The farm flag was lost before the landscape tool came out");
			t.True(UnityEngine.Time.realtimeSinceStartup < end, "Waited 10 s for the Tree farm button's landscape tool");
			yield return null;
		}
		yield return t.Frames(2);
		t.True(ok(), "Not placing a tree farm once the landscape tool is out");
	}

	[GameTest("Tasks", "The Tree farm tool keeps its farm flag until its landscape tool is out; the Landscape tool started after it places a landscape task, and a tree farm placement put away leaves no farm flag behind (#228)", TimeoutSeconds = 40f)]
	private static IEnumerator LandscapeAfterTreeFarmIsNoFarm(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.Saplings))
		{
			t.Skip("Saplings is off");
		}
		t.Cleanup(() =>
		{
			TreeFarm.PlacingFarm = false;
			TreeFarm.FarmToolSeen = false;
			Picking.Instance.ClearPick();
		});
		Picking.Instance.ClearPick();
		yield return t.Frames(2);

		// The "Tree farm" button: the landscape tool, for a farm, from no tool out.
		yield return StartFarm(t, () => TreeFarm.IsPlacingFarm);
		if (CsGameMenu.Model != null)
		{
			t.True(Highlight("newMiningTask", "newTreeFarmTask"), "The Tree farm button is not lit while placing a farm");
			t.False(Highlight("newMiningTask", "newLandscapeTask"), "The Landscape button is lit while placing a farm");
		}

		// The C# menu's Landscape button (and hotkey) while the farm is out: a landscape task.
		Instructions.Execute("Tool_Landscape");
		yield return t.Frames(3);
		t.True(LandscapeOut(), "The Landscape button did not keep the landscape tool out");
		t.False(TreeFarm.IsPlacingFarm, "Still placing a tree farm after the Landscape button");
		if (CsGameMenu.Model != null)
		{
			t.True(Highlight("newMiningTask", "newLandscapeTask"), "The Landscape button is not lit while placing a landscape task");
		}

		// The Tree farm button with the landscape tool already out: still a farm.
		yield return StartFarm(t, () => TreeFarm.IsPlacingFarm);

		// A farm placement put away (right-click, Esc): no flag left for the next landscape task.
		Picking.Instance.ClearPick();
		yield return t.Until(() => !LandscapeOut(), 10f, "the landscape tool to be put away");
		yield return t.Frames(2);
		t.False(TreeFarm.PlacingFarm, "The farm flag was left after the tool was put away");
	}
}
