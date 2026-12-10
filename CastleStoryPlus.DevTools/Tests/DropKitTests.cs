using System.Collections;
using System.Collections.Generic;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Network;
using Brix.Legacy;
using CastleStoryPlus.Army;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// Drop kit (#257): a soldier told to drop its kit drops it where it stands, becomes a builder and goes back to work,
// with no weapon stand needed.
internal static class DropKitTests
{
	// The wheel's condition with only these bricktrons selected.
	private static bool ButtonShows(params Labor[] selected)
	{
		MonoBehaviour[] before = Instructions.sujets;
		try
		{
			Instructions.sujets = selected;
			return (bool)Instructions.conditions["Condition_CanUnequipTools"]();
		}
		finally
		{
			Instructions.sujets = before;
		}
	}

	[GameTest("Army", "Drop kit: the button shows for a selected knight, not for a builder; the knight drops its kit where it stands, is a builder and a free agent at once (#257)", TimeoutSeconds = 60f)]
	private static IEnumerator KnightDropsItsKit(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.DropKit))
		{
			t.Skip("DropKit is switched off");
		}
		XYZ site = Scenario.Site(t, 4, 4);
		Labor knight = Scenario.Bricktron(t, Occupation.Type.Knight, site);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, site + new XYZ(2, 0, 0));
		yield return t.Frames(10);
		t.True(knight.Occupation.CurrentOccupation != Occupation.Type.Builder, "The knight has no kit");
		t.True(ButtonShows(knight), "Drop kit does not show for a selected knight");
		t.False(ButtonShows(builder), "Drop kit shows for a selected builder");

		Vector3 at = knight.transform.position;
		// What the button sends (the game's Action_UnequipTools); the host carries it out.
		User.LocalUser.GetComponent<UNetContextualCmd>().CallCmdUnequipAllTools(knight.gameObject);
		yield return t.UntilGame(() => knight.Occupation.CurrentOccupation == Occupation.Type.Builder, 10f, "the knight to drop its kit");
		List<GameObject> tools = new List<GameObject>();
		knight.Profession.toolbag.Tools(ref tools);
		t.Equal(0, tools.Count, "Gear the knight still holds");
		t.True((knight.transform.position - at).magnitude < 3f, "The knight walked off to drop its kit");
		yield return t.UntilGame(() => knight.Autonomy == AutonomyStatus.FreeAgent, 0.5f, "the new builder to be a free agent");
		t.Record("autonomy", knight.Autonomy.Description);
	}
}
