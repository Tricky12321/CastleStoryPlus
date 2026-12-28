using System.Collections;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Building;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.WorkerAI;
using UnityEngine.Networking;
using FactoryBlocks = Brix.External.Factories.Blocks;

namespace CastleStoryPlus.DevTools.Tests;

// Workers idle while their team's tasks have goals nobody is on are refreshed and then reset by the idle watchdog. A
// stone brick blueprint with no stone bricks anywhere in the world is such a goal: a free builder and one the player put
// on its build task stand idle next to it. The watchdog refreshes first, resets them in its next step, and the builder
// the player put on the task stays on it. Not parallel: the watchdog watches the whole team, and the runner keeps it
// paused for the other tests.
internal static class IdleWatchdogTests
{
	private static readonly Factory.AssetKey StoneBlueprint = new Factory.AssetKey("Blueprints", FactoryBlocks.Stone_Brick.Name);

	[GameTest("StuckReset", "Builders idle next to a blueprint without material are refreshed, then reset by the idle watchdog; the one the player put on the build task stays on it", TimeoutSeconds = 240f)]
	private static IEnumerator IdleWorkersAreRefreshedThenReset(TestContext t)
	{
		if (!NetworkServer.active)
		{
			t.Skip("The idle watchdog runs on the host only");
		}
		if (!Plugin.IsEnabled(Features.StuckReset))
		{
			t.Skip("StuckReset is off");
		}
		float seconds = IdleWatchdog.Seconds.Value;
		bool paused = IdleWatchdog.Paused;
		t.Cleanup(() =>
		{
			IdleWatchdog.Paused = paused;
			IdleWatchdog.Seconds.Value = seconds;
			IdleWatchdog.Clear();
		});

		XYZ site = Scenario.Site(t, 10, 6);
		int removed = Scenario.RemoveAll(FactoryBlocks.Stone_DoubleBrick);
		t.Log("Stone bricks taken out of the world: " + removed);
		t.Equal(0, Scenario.Count(FactoryBlocks.Stone_DoubleBrick), "Stone bricks left in the world");
		BuildProject build = Scenario.BuildProject(t, site);
		BlueprintPlacer.Result placed = BlueprintPlacer.Place(StoneBlueprint, new XYZ(site.x + 3, site.y, site.z), 0, build, force: false);
		t.True(placed.Placed, "The blueprint: " + placed.Outcome + " " + placed.Detail);
		Blueprint blueprint = placed.Blueprint;
		t.Cleanup(() =>
		{
			if (blueprint != null && !blueprint.Released)
			{
				User.LocalUser.GetComponent<UNetBlueprint>().CmdDestroyBluePrint(blueprint.gameObject);
			}
		});
		Labor free = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 3, site.y, site.z));
		Labor hired = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 3, site.y, site.z + 2));
		yield return t.Frames(5);
		Scenario.Hire(build, hired);
		t.True(hired.Project == build, hired.name + " is not on the build task");

		yield return t.UntilGame(() => IdleWatchdog.IsIdle(free) && IdleWatchdog.IsIdle(hired), 20f, "both builders to stand idle");
		t.True(IdleWatchdog.OpenGoals(free.faction) > 0, "The blueprint without material does not count as a goal nobody is on");

		int refreshes = IdleWatchdog.Refreshes;
		int resets = IdleWatchdog.Resets;
		IdleWatchdog.Seconds.Value = 3f;
		IdleWatchdog.Paused = false;
		yield return t.UntilGame(() => IdleWatchdog.Refreshes > refreshes, 30f, "the idle watchdog's refresh");
		t.True(IdleWatchdog.Resets == resets, "The idle watchdog reset the builders before it refreshed");
		yield return t.UntilGame(() => IdleWatchdog.Resets > resets, 30f, "the idle watchdog's reset of the builders still idle");
		IdleWatchdog.Paused = true;
		t.True(hired.Project == build, "The reset took " + hired.name + " off the build task the player put it on");
		t.True(hired.Autonomy == AutonomyStatus.LockedToOperable, "The reset set " + hired.name + " free of its build task: " + hired.Autonomy.Id);
	}
}
