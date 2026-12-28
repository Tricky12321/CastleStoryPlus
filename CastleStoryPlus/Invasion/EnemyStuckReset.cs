using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using Brix.Lua;
using Brix.Pathfinding;
using Brix.Pathfinding.Test;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Invasion;

// A failsafe for enemy waves (#213): a unit of a wave's raid that has not moved more than [EnemyStuckReset] Blocks (15)
// from where it was for [EnemyStuckReset] Minutes (20) is stuck somewhere (a pit, a ledge, a place no dig gets it out
// of) and holds the wave up, as the next wave waits for the enemies left. It is put back at a random enemy spawn point
// of the map ("Corruptron Spawn Point" markers, the nearest left out when there are others) and its raid sends it on
// from there. Not a unit in its raid's target zone (it waits or fights there), one digging its way (EnemyDigThrough),
// one that fought or broke something in the last minute (a wall it sieges stops it, but it is working; for 5 minutes past
// the set time at most, #307: hacking at a cliff or a ruin it cannot get through, or a fight stance at defenders out of
// reach, is no work), a defending raid's, a treasure guard or a beast. A dig puts the reset off but does not start the
// time again (#307). Moved as the game moves a unit out of an obstacle (Locomotion4's forced
// SetPosition, PopOuterOfObstacle), its synced position set at once, so the move reaches every player. Host
// only: the enemies' AI runs there, and the host's settings apply in multiplayer.
[Feature(Features.EnemyStuckReset, Features.EnemyStuckResetInfo)]
internal sealed class EnemyStuckReset : MonoBehaviour
{
	private const float CheckSeconds = 5f;

	// How far round a spawn point's marker (across) and up or down a place to stand is looked for.
	private const int GroundReach = 3;

	private const int GroundAbove = 8;

	private const int GroundBelow = 16;

	private const string SpawnGroup = "Corruptron Spawn Point";

	internal static ConfigEntry<int> Blocks;

	internal static ConfigEntry<float> Minutes;

	// For the DevTools: units put back at a spawn point.
	internal static int Resets;

	private static readonly Dictionary<Labor, EnemyStuckRules.MoveClock> Clocks = new Dictionary<Labor, EnemyStuckRules.MoveClock>();

	private static readonly Dictionary<Labor, float> LastBusy = new Dictionary<Labor, float>();

	private static readonly List<Labor> Gone = new List<Labor>();

	private static readonly List<Vector3> Spawns = new List<Vector3>();

	private float _nextCheck;

	private static void Enable()
	{
		Blocks = Plugin.Cfg.Bind("EnemyStuckReset", "Blocks", EnemyStuckRules.DefaultResetBlocks, new ConfigDescription("Blocks an enemy wave unit must move away from where it was within [EnemyStuckReset] Minutes; one that does not is put back at a random enemy spawn point.", new AcceptableValueRange<int>(1, 200)));
		Minutes = Plugin.Cfg.Bind("EnemyStuckReset", "Minutes", EnemyStuckRules.DefaultResetMinutes, new ConfigDescription("Minutes of game time an enemy wave unit may stay within [EnemyStuckReset] Blocks of one place (outside its raid's target zone) before it is put back at a random enemy spawn point; 0: never.", new AcceptableValueRange<float>(0f, 240f)));
		GameSession.OnLeave(Clear);
		Plugin.Root.AddComponent<EnemyStuckReset>();
	}

	private static void Disable()
	{
		Clear();
	}

	private static void Clear()
	{
		Clocks.Clear();
		LastBusy.Clear();
	}

	private void Update()
	{
		if (!NetworkServer.active)
		{
			if (Clocks.Count > 0)
			{
				Clear();
			}
			return;
		}
		float now = Time.time;
		if (now < _nextCheck)
		{
			return;
		}
		_nextCheck = now + CheckSeconds;
		float seconds = ((Minutes != null) ? Minutes.Value : EnemyStuckRules.DefaultResetMinutes) * 60f;
		float blocks = (Blocks != null) ? Blocks.Value : EnemyStuckRules.DefaultResetBlocks;
		foreach (Labor labor in Live<Labor>.Active())
		{
			if (!WaveRaiders.Is(labor, false, out RaidProject2 raid))
			{
				continue;
			}
			try
			{
				Check(labor, raid, now, blocks, seconds);
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("EnemyStuckReset: " + ex.Message);
			}
		}
		foreach (Labor labor in Clocks.Keys)
		{
			if (labor.IsNullOrReleased() || !labor.gameObject.activeInHierarchy)
			{
				Gone.Add(labor);
			}
		}
		foreach (Labor labor in Gone)
		{
			Clocks.Remove(labor);
			LastBusy.Remove(labor);
		}
		Gone.Clear();
	}

	private static void Check(Labor labor, RaidProject2 raid, float now, float blocks, float seconds)
	{
		if (!Clocks.TryGetValue(labor, out EnemyStuckRules.MoveClock clock))
		{
			clock = new EnemyStuckRules.MoveClock();
			Clocks[labor] = clock;
		}
		Vector3 at = labor.transform.position;
		bool inZone = WaveRaiders.InZone(raid, at);
#if UNITY6
		bool digging = EnemyDigThrough.IsDigging(labor);
#else
		bool digging = false;
#endif
		if (inZone)
		{
			clock.Restart(at.x, at.y, at.z, now);
			return;
		}
		if (WaveRaiders.IsBusy(labor))
		{
			LastBusy[labor] = now;
		}
		// A dig (EnemyDigThrough) only puts the reset off: it used to start the time again, and a unit whose digs were
		// given up (four minutes at most, planned again a minute later) never stayed the set time (#307). A dig that gets
		// it somewhere moves it farther than the blocks, which starts the time again by itself.
		if (!clock.Update(at.x, at.y, at.z, now, blocks, seconds))
		{
			return;
		}
		float sinceBusy = LastBusy.TryGetValue(labor, out float busy) ? now - busy : float.MaxValue;
		if (!EnemyStuckRules.ResetsNow(now - clock.Since, seconds, sinceBusy, digging))
		{
			// Digging, or fighting or breaking its way (for a while past the set time): looked at again at the next check.
			return;
		}
		Locomotion4 locomotion = (labor.navigation != null) ? labor.navigation.Locomotion : null;
		if (locomotion != null && locomotion.IsAirborne)
		{
			// Falling, jumping or climbing: looked at again at the next check (it used to start the time again).
			return;
		}
		if (ResetToSpawn(labor))
		{
			Vector3 to = labor.transform.position;
			clock.Restart(to.x, to.y, to.z, now);
		}
		else
		{
			// No spawn point to stand on: looked at again after another while.
			clock.Restart(at.x, at.y, at.z, now);
		}
	}

	// Puts the unit at a random enemy spawn point (the nearest left out when there are others) and has its raid send
	// it on from there. False when the map has no spawn point with ground to stand on, or the unit cannot be moved now.
	internal static bool ResetToSpawn(Labor labor)
	{
		Locomotion4 locomotion = (labor != null && labor.navigation != null) ? labor.navigation.Locomotion : null;
		if (locomotion == null || locomotion.IsAirborne)
		{
			return false;
		}
		Vector3 from = labor.transform.position;
		Spawns.Clear();
		foreach (LuaMarker marker in LuaMarker.GetGroup(SpawnGroup))
		{
			if (marker != null && marker.gameObject.activeInHierarchy)
			{
				Spawns.Add(marker.position);
			}
		}
		if (Spawns.Count > 1)
		{
			int nearest = 0;
			for (int i = 1; i < Spawns.Count; i++)
			{
				if ((Spawns[i] - from).sqrMagnitude < (Spawns[nearest] - from).sqrMagnitude)
				{
					nearest = i;
				}
			}
			Spawns.RemoveAt(nearest);
		}
		while (Spawns.Count > 0)
		{
			int pick = Random.Range(0, Spawns.Count);
			Vector3 spawn = Spawns[pick];
			Spawns.RemoveAt(pick);
			if (!Ground(XYZ.FromVector3(spawn), out XYZ ground))
			{
				continue;
			}
			Vector3 to = ground.ToVector3();
			if (locomotion.GetFloorHeight(to, out float floor))
			{
				to.y = floor;
			}
			locomotion.ClearPath();
			locomotion.SetPosition(to, true);
			// The clients' copy follows at once: a client snaps a unit to its last synced place only when it is more
			// than 10 away from it, and the host sends it a few times a second (UNetTransform), as RoofItems does.
			UNetTransform synced = labor.GetComponent<UNetTransform>();
			if (synced != null)
			{
				synced.NetworkLastServerPosition = labor.transform.position;
				synced.NetworkLastServerRotation = labor.transform.rotation;
			}
			labor.AbortWorkSignal.Invoke(TaskResult.ReceivedNewInstruction);
			Resets++;
			Plugin.Log.LogInfo("EnemyStuckReset: " + labor.name + " had not moved " + ((Blocks != null) ? Blocks.Value : EnemyStuckRules.DefaultResetBlocks) + " blocks in " + ((Minutes != null) ? Minutes.Value : EnemyStuckRules.DefaultResetMinutes) + " minutes at " + XYZ.FromVector3(from) + ": put back at the spawn point " + ground);
			return true;
		}
		return false;
	}

	// A place of the route graph to stand on at the marker, or round it.
	private static bool Ground(XYZ marker, out XYZ ground)
	{
		ground = XYZ.zero;
		TestPathfinding pathfinding = TestPathfinding.Instance;
		if (pathfinding == null || pathfinding.terrainLod == null)
		{
			return false;
		}
		for (int r = 0; r <= GroundReach; r++)
		{
			for (int dx = -r; dx <= r; dx++)
			{
				for (int dz = -r; dz <= r; dz++)
				{
					if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r)
					{
						continue;
					}
					for (int y = marker.y + GroundAbove; y >= marker.y - GroundBelow; y--)
					{
						XYZ p = new XYZ(marker.x + dx, y, marker.z + dz);
						if (pathfinding.terrainLod.GetPathNode(p) is WalkablePathNode node && !node.IsEmpty && !Voxel.IsFull(p))
						{
							ground = p;
							return true;
						}
					}
				}
			}
		}
		return false;
	}
}
