using System.Collections.Generic;
using Brix.Components;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Components.Volumes;
using Brix.Game.Network;
using Brix.Game.Semantique;
using Brix.Lifecycle.Pooling;
using Brix.Utils;
using CastleStoryPlus.Core;
using CastleStoryPlus.Pathfinding;
using CastleStoryPlus.WorkerAI;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Building;

// Logs (felled trees roll and fall everywhere) and other loose items came to rest on the roofs of the mod's buildings
// (market, research station, smithy, armoury, warehouse), where no worker can stand: they stayed there for ever (#128).
// The host looks at the roof of the mod's large buildings every few seconds; a loose item that has lain still on it for a
// while is put on open ground next to the building (the nearest place workers can reach, else the nearest ground),
// where the cleanup picks it up. Generic: every building made by CustomBuilding that sets RoofCleanup is looked at,
// whatever its model.
[Feature(Features.RoofItems, Features.RoofItemsInfo)]
internal static class RoofItems
{
	private const float ScanSeconds = 2f;

	// An item must lie still on a roof this long before it is moved (a log still rolling off needs no help).
	private const float RestSeconds = 3f;

	// The roof zone: from this far under the building's top up to this far over it, and this far beyond its edges.
	private const float Depth = 0.4f;

	private const float Above = 3f;

	private const float Margin = 0.5f;

	// Same layers as the game's cleanup zones (and AutoCleanup): loose stones, free blocks and accessories.
	private const int Layers = 1073152;

	private static readonly Collider[] Hits = new Collider[256];

	private static readonly Dictionary<GameObject, float> Resting = new Dictionary<GameObject, float>();

	private static readonly HashSet<GameObject> Seen = new HashSet<GameObject>();

	private static readonly Dictionary<XYZ, int> Placed = new Dictionary<XYZ, int>();

	private static float _nextScan;

	// How many items were moved off roofs this game (for the tests and the log).
	internal static int Moved { get; private set; }

	private static void Enable()
	{
		Plugin.Root.AddComponent<RoofItemsDriver>();
		GameSession.OnLeave(() =>
		{
			Resting.Clear();
			Seen.Clear();
			Placed.Clear();
			Moved = 0;
		});
	}

	internal static void Update()
	{
		if (!NetworkServer.active || Time.time < _nextScan)
		{
			return;
		}
		_nextScan = Time.time + ScanSeconds;
		AutoList list = BrixSingleton<AutoList>.Instance;
		if (list == null)
		{
			return;
		}
		Seen.Clear();
		Placed.Clear();
		foreach (CustomBuilding building in CustomBuilding.All)
		{
			if (!building.RoofCleanup)
			{
				continue;
			}
			HashSet<GameObject> instances = list.GetInstances(building.BuildingKey);
			if (instances == null)
			{
				continue;
			}
			foreach (GameObject go in instances)
			{
				if (go != null && go.activeInHierarchy)
				{
					ScanRoof(go);
				}
			}
		}
		// Items no longer on a roof (moved, picked up) are forgotten.
		List<GameObject> gone = null;
		foreach (KeyValuePair<GameObject, float> pair in Resting)
		{
			if (pair.Key == null || !Seen.Contains(pair.Key))
			{
				if (gone == null)
				{
					gone = new List<GameObject>();
				}
				gone.Add(pair.Key);
			}
		}
		if (gone != null)
		{
			foreach (GameObject item in gone)
			{
				Resting.Remove(item);
			}
		}
	}

	// The loose items lying on the roof of the building now (the scan's check, also used by the tests).
	internal static List<GameObject> ItemsOnRoof(GameObject building)
	{
		List<GameObject> result = new List<GameObject>();
		BoxCollider box = building.GetComponent<BoxCollider>();
		if (box == null)
		{
			return result;
		}
		Bounds bounds = box.bounds;
		Vector3 center = new Vector3(bounds.center.x, bounds.max.y + (Above - Depth) / 2f, bounds.center.z);
		Vector3 half = new Vector3(bounds.extents.x + Margin, (Above + Depth) / 2f, bounds.extents.z + Margin);
		int count = Physics.OverlapBoxNonAlloc(center, half, Hits, Quaternion.identity, Layers);
		for (int i = 0; i < count; i++)
		{
			GameObject item = SignificantParent.Of(Hits[i].gameObject);
			if (item == null || item == building || result.Contains(item) || !IsLooseItem(item))
			{
				continue;
			}
			Vector3 p = item.transform.position;
			if (RoofRules.OnRoof(bounds.min.x, bounds.max.x, bounds.min.z, bounds.max.z, bounds.max.y, p.x, p.y, p.z, Margin, Depth, Above))
			{
				result.Add(item);
			}
		}
		System.Array.Clear(Hits, 0, count);
		return result;
	}

	private static void ScanRoof(GameObject building)
	{
		foreach (GameObject item in ItemsOnRoof(building))
		{
			Seen.Add(item);
			if (!IsStill(item))
			{
				Resting.Remove(item);
				continue;
			}
			if (!Resting.TryGetValue(item, out float since))
			{
				Resting[item] = Time.time;
			}
			else if (Time.time - since >= RestSeconds)
			{
				MoveToGround(building, item);
				Resting.Remove(item);
			}
		}
	}

	// A physical item lying free: not inside a storage, not carried or worn, not a building or a unit.
	private static bool IsLooseItem(GameObject go)
	{
		return StrandedItems.IsLooseItem(go);
	}

	private static bool IsStill(GameObject item)
	{
		return StrandedItems.IsStill(item);
	}

	// Puts the item on the nearest open ground beside the building.
	internal static bool MoveToGround(GameObject building, GameObject item)
	{
		BoxCollider box = building.GetComponent<BoxCollider>();
		if (box == null || item.IsNullOrReleased())
		{
			return false;
		}
		if (!StrandedItems.PutBeside(box.bounds, Faction.GetFaction(building), item, Placed))
		{
			return false;
		}
		Moved++;
		Plugin.Log.LogInfo("RoofItems: " + item.name + " moved from the roof of " + building.name + " to the ground at " + item.transform.position);
		return true;
	}
}

internal class RoofItemsDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			RoofItems.Update();
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("RoofItems: " + ex.Message);
			enabled = false;
		}
	}
}
