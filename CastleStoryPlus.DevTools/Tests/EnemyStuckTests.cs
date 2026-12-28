#if UNITY6
using System.Collections;
using System.Collections.Generic;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Lua;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Endpoints;
using CastleStoryPlus.DevTools.Pathing;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Invasion;
#if !ESSENTIALS
using CastleStoryPlus.Treasure;
#endif
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// Enemies with no route to their raid's target dig their way there (#260, EnemyDigThrough), and a stuck wave unit is
// put back at a spawn point (#213, EnemyStuckReset); a corruptron whose way is lost does not pick a treasure ruin's block
// to break (#307).
[ParallelTests("Combat")]
internal static class EnemyStuckTests
{
	private const int PitDepth = 6;

	[GameTest("Combat", "A corruptron in a raid, shut in a pit 6 deep and 2 wide with its target on the ground 18 blocks off, digs its way out to the target (#260)", TimeoutSeconds = 300f)]
	private static IEnumerator CorruptronDigsOutOfPit(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.EnemyDigThrough))
		{
			t.Skip("EnemyDigThrough is off");
		}
		XYZ site = Scenario.Site(t, 25, 11, 4);
		Scenario.LeavesMess(t);
		List<XYZ> pit = new List<XYZ>();
		for (int d = 1; d <= PitDepth; d++)
		{
			for (int dx = 0; dx <= 1; dx++)
			{
				for (int dz = 0; dz <= 1; dz++)
				{
					pit.Add(new XYZ(site.x - 8 + dx, site.y - d, site.z + dz));
				}
			}
		}
		Kill(pit);
		yield return TestWorld.WaitForGraph(t);
		float seconds = EnemyDigThrough.StuckSeconds.Value;
		EnemyDigThrough.StuckSeconds.Value = 5f;
		t.Cleanup(() => EnemyDigThrough.StuckSeconds.Value = seconds);
		Labor corruptron = Scenario.Corruptron(t, new XYZ(site.x - 8, site.y - PitDepth, site.z));
		XYZ goal = new XYZ(site.x + 10, site.y, site.z);
		RaidProject raid = CheatEndpoints.NewRaid(Scenario.EnemyFaction(), goal.ToVector3());
		t.Cleanup(() =>
		{
			if (raid != null && raid.gameObject.activeInHierarchy)
			{
				Scenario.Release(raid.gameObject);
			}
		});
		CheatEndpoints.Hire(raid, corruptron);
		int plansBefore = EnemyDigThrough.Plans;
		int dugBefore = EnemyDigThrough.BlocksDug;
		float started = Time.time;
		yield return t.UntilGame(() => !Scenario.Alive(corruptron) || Units.VoxelOf(corruptron).y >= site.y, 240f, "the corruptron to get out of the pit", 15f, () =>
		{
			t.Log(corruptron.name + " at " + Units.VoxelOf(corruptron) + ", " + corruptron.navigation.Locomotion.state + ", digging: " + EnemyDigThrough.IsDigging(corruptron) + ", plans " + (EnemyDigThrough.Plans - plansBefore) + ", blocks dug " + (EnemyDigThrough.BlocksDug - dugBefore));
		});
		t.True(Scenario.Alive(corruptron), "The corruptron died in the pit");
		t.Record("outAfter", Mathf.Round(Time.time - started));
		t.Record("plans", EnemyDigThrough.Plans - plansBefore);
		t.Record("blocksDug", EnemyDigThrough.BlocksDug - dugBefore);
	}

	[GameTest("Combat", "A stuck wave unit is put back at one of the map's enemy spawn points and stays in its raid (#213)", TimeoutSeconds = 60f)]
	private static IEnumerator StuckCorruptronIsPutBackAtSpawn(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.EnemyStuckReset))
		{
			t.Skip("EnemyStuckReset is off");
		}
		List<LuaMarker> markers = LuaMarker.GetGroup("Corruptron Spawn Point");
		if (markers.Count == 0)
		{
			t.Skip("The map has no enemy spawn point");
		}
		XYZ site = Scenario.Site(t, 5, 5, 4);
		Labor corruptron = Scenario.Corruptron(t, site);
		RaidProject raid = CheatEndpoints.NewRaid(Scenario.EnemyFaction(), new Vector3(site.x + 40, site.y, site.z));
		t.Cleanup(() =>
		{
			if (raid != null && raid.gameObject.activeInHierarchy)
			{
				Scenario.Release(raid.gameObject);
			}
		});
		CheatEndpoints.Hire(raid, corruptron);
		yield return t.Seconds(1f);
		int before = EnemyStuckReset.Resets;
		t.True(EnemyStuckReset.ResetToSpawn(corruptron), "The corruptron was not put back at a spawn point");
		yield return t.Seconds(1f);
		Vector3 at = corruptron.transform.position;
		float nearest = float.MaxValue;
		foreach (LuaMarker marker in markers)
		{
			Vector2 across = new Vector2(marker.position.x - at.x, marker.position.z - at.z);
			nearest = Mathf.Min(nearest, across.magnitude);
		}
		t.Log(corruptron.name + " is at " + Units.VoxelOf(corruptron) + ", " + nearest + " blocks from the nearest spawn point");
		t.True(nearest <= 6f, "The corruptron is " + nearest + " blocks from the nearest spawn point");
		t.True(EnemyStuckReset.Resets == before + 1, "The reset was not counted");
		t.True(corruptron.Project == raid, "The corruptron left its raid");
	}

#if !ESSENTIALS
	[GameTest("Combat", "A corruptron whose way is lost does not pick a treasure ruin's block to break (it cannot), but a block of anyone else's it does (#307)", TimeoutSeconds = 60f)]
	private static IEnumerator CorruptronDoesNotPickRuinBlockToBreak(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.Treasure))
		{
			t.Skip("Treasure is off");
		}
		Faction neutral = Faction.DefaultNeutral;
		if (neutral == null)
		{
			t.Skip("No neutral faction in this game");
		}
		XYZ site = Scenario.Site(t, 7, 7, 4);
		XYZ column = new XYZ(site.x + 1, site.y, site.z);
		TestWorld.PlaceBlocks(t, new List<XYZ> { column });
		yield return TestWorld.WaitForGraph(t);
		GameObject placed;
		using (IBlockData block = Voxel.GetBlockData(column))
		{
			placed = (block != null) ? (block.RootOrSelf as BlockData)?.PlacedBlock : null;
		}
		t.True(placed != null, "The brick beside the corruptron has no placed block");
		AffiliationComponent affiliation = placed.GetComponent<AffiliationComponent>();
		t.True(affiliation != null, "The brick has no faction to set");
		// The test world's blocks are the neutral faction's, as a ruin's are: the brick is made the player's first.
		Faction was = affiliation.faction;
		t.Cleanup(() =>
		{
			if (affiliation != null)
			{
				affiliation.faction = was;
			}
		});
		affiliation.faction = Scenario.Player;
		Labor corruptron = Scenario.Corruptron(t, site);
		yield return t.Seconds(1f);
		NavigationNodes.FindObstacleMode mode = NavigationNodes.FindObstacleMode.BreakVoxel;
		// A player's brick: the game's way out breaks it.
		t.True(!TreasureRuins.EnemyMayNotBreak(corruptron, column), "The player's brick counts as a ruin's");
		NavigationNodes.ObstacleSearchResult open = NavigationNodes.FindObstacleInColumn(column, corruptron, mode, site);
		t.Log("Brick of " + ((affiliation.faction != null) ? affiliation.faction.name : "no faction") + ": " + open.SearchMode + " at " + open.Prospect);
		t.True(open.SearchMode == NavigationNodes.FindObstacleMode.BreakVoxel && open.Prospect == column, "The corruptron did not pick the test's brick to break: " + open.SearchMode + " at " + open.Prospect);
		// The same brick as a ruin's (the neutral faction's): passed over.
		affiliation.faction = neutral;
		t.True(TreasureRuins.EnemyMayNotBreak(corruptron, column), "The brick does not count as a ruin's");
		NavigationNodes.ObstacleSearchResult ruin = NavigationNodes.FindObstacleInColumn(column, corruptron, mode, site);
		t.Log("Ruin's brick: " + ruin.SearchMode + " at " + ruin.Prospect);
		t.True(ruin.SearchMode != NavigationNodes.FindObstacleMode.BreakVoxel, "The corruptron picked the ruin's brick at " + ruin.Prospect + " to break");
	}
#endif

	// The voxels broken as digging breaks them (their own damage receivers), so the route graph hears of it.
	private static void Kill(List<XYZ> voxels)
	{
		foreach (XYZ at in voxels)
		{
			using (IVoxel voxel = Voxel.GetVoxel(at))
			{
				if (voxel != null && voxel.DamageReceiver != null)
				{
					voxel.DamageReceiver.Kill();
				}
			}
		}
	}
}
#endif
