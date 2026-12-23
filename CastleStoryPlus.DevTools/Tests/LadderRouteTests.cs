#if UNITY6 && !ESSENTIALS
using System.Collections;
using System.Collections.Generic;
using Brix.Components;
using Brix.Engine;
using Brix.Engine.Blocks;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Locomotion;
using Brix.Game.Network;
using Brix.Pathfinding;
using Brix.Pathfinding.Test;
using Brix.Utils;
using CastleStoryPlus.DevTools.Building;
using CastleStoryPlus.DevTools.Pathing;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Pathfinding;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// Wood ladders (Ladders) are for the players' own units: a corruptron's route never goes up a ladder (its search
// accepted the ladder branches, which sort above breaking, and it climbed up to the archers on the wall), a builder's
// does; and a ladder taken away under a climbing bricktron ends its climb at once.
internal static class LadderRouteTests
{
	private static readonly Factory.AssetKey LadderBlueprint = new Factory.AssetKey("Blueprints", Ladders.Name);

	private static BlockEngine Engine => BrixSingleton<BlockEngine>.Instance;

	private sealed class Tower
	{
		// The first voxel above the ground at the ladder's foot, west of the tower.
		public XYZ Foot;

		// The place on top of the tower, in its middle, and the ground west of the ladder.
		public XYZ Top;

		public XYZ Ground;

		public List<XYZ> Ladder = new List<XYZ>();
	}

	// A stone tower (5 x 5, height blocks high) with a wood ladder up its west face, in the middle; the top is reached
	// only up the ladder.
	private static IEnumerator BuildTower(TestContext t, Tower tower, int height)
	{
		XYZ center = Scenario.Site(t, 15, 11, 4);
		List<XYZ> blocks = new List<XYZ>();
		for (int x = center.x; x <= center.x + 4; x++)
		{
			for (int z = center.z - 2; z <= center.z + 2; z++)
			{
				for (int y = center.y; y < center.y + height; y++)
				{
					blocks.Add(new XYZ(x, y, z));
				}
			}
		}
		TestWorld.PlaceBlocks(t, blocks);
		yield return TestWorld.WaitForGraph(t);
		XYZ foot = new XYZ(center.x - 1, center.y, center.z);
		BuildProject project = Scenario.BuildProject(t, foot);
		for (int y = 0; y < height; y++)
		{
			XYZ at = foot + XYZ.up * y;
			BlueprintPlacer.Result placed = BlueprintPlacer.Place(LadderBlueprint, at, 0, project, force: false);
			t.True(placed.Placed, "The ladder at " + at + ": " + placed.Outcome + " " + placed.Detail);
			Blueprint blueprint = placed.Blueprint;
			t.Cleanup(() =>
			{
				if (blueprint != null && !blueprint.Released)
				{
					User.LocalUser.GetComponent<UNetBlueprint>().CmdDestroyBluePrint(blueprint.gameObject);
				}
			});
			RemoveBlockAfter(t, at);
			InstantBuild.Complete(new[] { blueprint });
			yield return t.Until(() => Engine.GetBlockID(at) == Ladders.Id, 5f, "the ladder at " + at + " to be built");
			tower.Ladder.Add(at);
		}
		yield return TestWorld.WaitForGraph(t);
		tower.Foot = foot;
		tower.Top = new XYZ(center.x + 2, center.y + height, center.z);
		tower.Ground = new XYZ(center.x - 5, center.y, center.z);
		if (!PathProbe.Ground(tower.Top.x, tower.Top.z, out XYZ top) || top != tower.Top)
		{
			t.Skip("The tower was not built where it should be (its top is at " + top + ")");
		}
		t.Log("Tower at " + center + ", ladder " + foot + " up " + height + ", top " + tower.Top);
	}

	private static void RemoveBlockAfter(TestContext t, XYZ voxel)
	{
		t.Cleanup(() =>
		{
			IBlockData block = Engine.GetBlockData(voxel);
			if (block != null && Engine.IsBlock(voxel))
			{
				block.RootOrSelf.DeBlock();
			}
		});
	}

	// The steps of a route that go along a ladder branch of the graph.
	private static int LadderSteps(List<XYZ> nodes)
	{
		TestTerrainLod lod = TestPathfinding.Instance.terrainLod;
		int steps = 0;
		for (int i = 1; i < nodes.Count; i++)
		{
			if (!(lod.GetPathNode(nodes[i - 1]) is TerrainPathNode from) || from.siblings == null)
			{
				continue;
			}
			foreach (PathBranch branch in from.siblings)
			{
				if (branch.Node.RepresentativePosition == nodes[i] && branch.Type == PathBranch.BranchType.Ladder)
				{
					steps++;
					break;
				}
			}
		}
		return steps;
	}

	[GameTest("Pathfinding", "A corruptron's route to the top of a tower does not go up the players' ladder; a builder's does", TimeoutSeconds = 120f)]
	private static IEnumerator CorruptronRouteAvoidsLadder(TestContext t)
	{
		Tower tower = new Tower();
		yield return BuildTower(t, tower, 3);
		// The corruptron first, alone (it would go for the builder), then gone before the builder comes.
		Labor corruptron = Scenario.Corruptron(t, tower.Ground);
		corruptron.Autonomy = AutonomyStatus.WaitForOrders;
		yield return t.Frames(10);
		int refusedBefore = Ladders.RefusedBranches;
		PathProbe.Report enemy = PathProbe.Run(corruptron, Units.VoxelOf(corruptron), tower.Top, false);
		int refused = Ladders.RefusedBranches - refusedBefore;
		t.True(enemy.Valid, "The corruptron's search: " + enemy.Problem);
		int enemySteps = enemy.AStar.Found ? LadderSteps(enemy.AStar.Nodes) : 0;
		t.Record("corruptronFound", enemy.AStar.Found);
		t.Record("corruptronLadderSteps", enemySteps);
		t.Record("ladderBranchesRefused", refused);
		Scenario.Discard(corruptron.gameObject);
		yield return t.Frames(5);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, tower.Ground);
		yield return t.Frames(10);
		PathProbe.Report own = PathProbe.Run(builder, Units.VoxelOf(builder), tower.Top, false);
		t.True(own.Valid, "The builder's search: " + own.Problem);
		int ownSteps = own.AStar.Found ? LadderSteps(own.AStar.Nodes) : 0;
		t.Record("builderLadderSteps", ownSteps);
		t.Equal(0, enemySteps, "Ladder steps on the corruptron's route");
		t.True(refused > 0, "The corruptron's search met no ladder branch to refuse (the ladder is right beside it)");
		t.True(own.AStar.Found, "The builder found no route to the top of the tower");
		t.AtLeast(tower.Ladder.Count, ownSteps, "Ladder steps on the builder's route");
	}

	[GameTest("Pathfinding", "A builder sent to the top of a tower climbs its ladder and gets there", TimeoutSeconds = 120f)]
	private static IEnumerator BuilderClimbsLadderToTop(TestContext t)
	{
		Tower tower = new Tower();
		yield return BuildTower(t, tower, 3);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, tower.Ground);
		yield return Scenario.WaitForOrders(t, builder);
		int refusedBefore = Ladders.RefusedClimbs;
		bool climbed = false;
		Send(builder, tower.Top);
		yield return t.UntilGame(() =>
		{
			climbed |= LaddersClimbPatch.IsClimbing(builder.navigation.Locomotion, out _);
			return Units.VoxelOf(builder) == tower.Top && builder.navigation.Locomotion.InPlace;
		}, 40f, "the builder to reach the top of the tower");
		t.True(climbed, "The builder got to the top without climbing the ladder");
		t.Equal(0, Ladders.RefusedClimbs - refusedBefore, "Climbs refused");
	}

	[GameTest("Pathfinding", "A ladder taken away under a climbing builder ends its climb at once, instead of leaving it hanging until the stuck check", TimeoutSeconds = 120f)]
	private static IEnumerator LadderTakenAwayEndsClimb(TestContext t)
	{
		Tower tower = new Tower();
		yield return BuildTower(t, tower, 6);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, tower.Ground);
		yield return Scenario.WaitForOrders(t, builder);
		Locomotion4 locomotion = builder.navigation.Locomotion;
		Send(builder, tower.Top);
		yield return t.UntilGame(() => LaddersClimbPatch.IsClimbing(locomotion, out _), 30f, "the builder to start climbing");
		// Above the builder, with ladder below and above it.
		XYZ gap = tower.Ladder[3];
		if (builder.transform.position.y > gap.y - 1f)
		{
			t.Skip("The builder was already at " + builder.transform.position + " when its climb was seen");
		}
		IBlockData block = Engine.GetBlockData(gap);
		t.NotNull(block, "The ladder block at " + gap);
		block.RootOrSelf.DeBlock();
		float taken = Time.time;
		yield return t.UntilGame(() => !LaddersClimbPatch.IsClimbing(locomotion, out _) && !locomotion.IsUsingLadder, 1f, "the climb to end");
		t.Record("endedAfter", System.Math.Round(Time.time - taken, 2));
		t.True(builder.transform.position.y < gap.y + 0.5f, "The builder climbed past the gap (at " + builder.transform.position + ")");
	}

	private static void Send(Labor labor, XYZ goal)
	{
		labor.AssignToIdle();
		Order.Package.OfLocation(Order.Move.RunToward, Location.Of(goal), Labor.DecisionSource.User).Send(labor);
	}
}
#endif
