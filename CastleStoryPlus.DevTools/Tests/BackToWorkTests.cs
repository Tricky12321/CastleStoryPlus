using System.Collections;
using System.Collections.Generic;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Legacy;
using CastleStoryPlus.Army;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// Back to Work (#246): each soldier goes back to work the moment its own kit is away, without waiting for the others,
// and a builder a call to arms sent off is called back too.
internal static class BackToWorkTests
{
	private static readonly Factory.AssetKey Toolrack = new Factory.AssetKey("Blueprints", "Toolrack");

	private static IEnumerator NewRack(TestContext t, System.Action<ToolRack> built)
	{
		XYZ site = Scenario.Site(t, 4, 4);
		ToolRack rack = null;
		yield return Scenario.Building(t, Toolrack, site, Scenario.BuildProject(t, site), go => rack = go.GetComponent<ToolRack>());
		t.NotNull(rack, "The weapon stand built for the test");
		// Its room is set up a moment after it is built.
		yield return t.Frames(30);
		built(rack);
	}

	private static void HandBack(Labor labor, ToolRack rack)
	{
		if (labor.IsNullOrReleased() || labor.Profession == null || rack == null)
		{
			return;
		}
		List<GameObject> tools = new List<GameObject>();
		labor.Profession.toolbag.Tools(ref tools);
		if (tools.Count > 0)
		{
			ToolNode.StoreToolsIn(labor, rack.gameObject);
		}
	}

	[GameTest("Army", "Back to Work: a knight next to the weapon stand is a free agent the moment its kit is away, while a knight far off is still on its way (#246)", TimeoutSeconds = 120f)]
	private static IEnumerator EachSoldierResumesOnItsOwn(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.WorkerAI))
		{
			t.Skip("WorkerAI is switched off");
		}
		ToolRack rack = null;
		yield return NewRack(t, r => rack = r);
		XYZ at = XYZ.FromVector3(rack.transform.position);
		Labor near = Scenario.Bricktron(t, Occupation.Type.Knight, at + new XYZ(0, 0, -2));
		Labor far = Scenario.Bricktron(t, Occupation.Type.Knight, Scenario.GroundAround(t, at, 25));
		t.Cleanup(() =>
		{
			HandBack(near, rack);
			HandBack(far, rack);
		});
		yield return t.Frames(10);
		t.True(near.Occupation.CurrentOccupation != Occupation.Type.Builder, "The near knight has no kit");
		t.True(far.Occupation.CurrentOccupation != Occupation.Type.Builder, "The far knight has no kit");
		t.Log("Stand room for the near knight: " + KitReservation.RoomFor(rack, near));
		if (KitReservation.RoomFor(rack, near) < 2)
		{
			t.Skip("The weapon stand has no room for two knight kits");
		}
		yield return t.UntilGame(() => Brix.Game.AI.KnowledgeSpace.Knowledge.Instance.CanReach(near, rack) && Brix.Game.AI.KnowledgeSpace.Knowledge.Instance.CanReach(far, rack), 20f, "the knights to know the way to the stand");

		Scenario.ProjectCommands.CallCmdAddBackToWorkGoal(near.gameObject);
		Scenario.ProjectCommands.CallCmdAddBackToWorkGoal(far.gameObject);
		yield return t.UntilGame(() => near.Occupation.CurrentOccupation == Occupation.Type.Builder, 30f, "the near knight to put its kit away");
		t.Record("nearAutonomy", near.Autonomy.Description);
		t.Record("farIsSoldier", far.Occupation.CurrentOccupation != Occupation.Type.Builder);
		// The game made it InstinctOnly for 3 s; now it is free to work at once (the far one's errand does not matter).
		yield return t.UntilGame(() => near.Autonomy == AutonomyStatus.FreeAgent, 0.5f, "the near builder to be a free agent");
		if (far.Occupation.CurrentOccupation == Occupation.Type.Builder)
		{
			t.Log("The far knight was already back too: the test shows no difference in timing this time");
		}
		yield return t.UntilGame(() => far.Occupation.CurrentOccupation == Occupation.Type.Builder, 60f, "the far knight to put its kit away");
		yield return t.UntilGame(() => far.Autonomy == AutonomyStatus.FreeAgent, 0.5f, "the far builder to be a free agent");
	}

#if !ESSENTIALS
	[GameTest("Army", "Back to Work calls back a builder a call to arms sent to the crystal: it stops its run and is a free agent (#246)", TimeoutSeconds = 60f)]
	private static IEnumerator CallToArmsRunIsCalledBack(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.WorkerAI) || !Plugin.IsEnabled(Features.CallToArms))
		{
			t.Skip("WorkerAI or CallToArms is switched off");
		}
		GameObject crystal = null;
		foreach (SpawnerCristal c in Object.FindObjectsOfType<SpawnerCristal>())
		{
			if (c != null && c.faction == Scenario.Player)
			{
				crystal = c.gameObject;
				break;
			}
		}
		if (crystal == null)
		{
			t.Skip("The player has no crystal");
		}
		XYZ site = Scenario.Site(t, 4, 4, away: 30);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, site);
		yield return t.Frames(10);
		builder.AssignToIdle();
		CallToArmsNetwork.SendRally(builder.gameObject, crystal, CallToArms.NoKit, Vector3.zero, Vector3.zero, 0);
		yield return t.UntilGame(() => BackToWork.OnCallToArmsRun(builder), 5f, "the builder to run to the crystal");
		Vector3 start = builder.transform.position;

		// What BackToWork.Send sends to a builder in the idle group (only to this one: the save's own soldiers stay put).
		t.True(BackToWorkRules.SendOrder(true, builder.Project == null || builder.Project is IdleProject), "The builder on the run is not in the idle group");
		Scenario.ProjectCommands.CallCmdAddBackToWorkGoal(builder.gameObject);
		yield return t.UntilGame(() => !BackToWork.OnCallToArmsRun(builder), 5f, "the builder to stop its run");
		yield return t.UntilGame(() => builder.Autonomy == AutonomyStatus.FreeAgent, 2f, "the builder to be a free agent");
		t.Record("ran", (builder.transform.position - start).magnitude);
	}
#endif
}
