using System.Collections.Generic;
using Brix.Components;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Components.Volumes;
using Brix.Game.Network;
using Brix.Game.Semantique;
using Brix.Pathfinding;
using Brix.Pathfinding.Test;
using Brix.Utils;
using CastleStoryPlus.Building;
using CastleStoryPlus.Core;
using CastleStoryPlus.Pathfinding;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Items thrown into the air (dropped by a destroyed stockpile or a killed carrier, popped out by the physics) came to
// rest on workshops, stockpiles and other placed buildings, where no worker can stand: a worker sent for one walked to
// the item's place, found no way there and gave up, every time, and the item stayed there for ever (#259). The host
// looks round every placed building every few seconds; a loose item that lies still on it (the building holds it up)
// and that the workers cannot walk to (the route map, when it is there) is put on open ground beside the building, the
// nearest place the workers can reach, else the nearest ground. Items stuck in a saved game are moved the same way
// soon after it is loaded. The roofs of the mod's large buildings are RoofItems' while it is on.
[Feature(Features.StrandedItems, Features.StrandedItemsInfo)]
internal static class StrandedItems
{
	private const float ScanSeconds = 2f;

	// An item must lie still on a building this long before it is moved (one still rolling off needs no help).
	private const float RestSeconds = 3f;

	// How far beyond the building's colliders, and how far over its top, items are looked for.
	private const float Margin = 0.4f;

	private const float Above = 3f;

	// An item this close over the building's foot lies on the ground beside it, not on it.
	private const float Lift = 0.6f;

	// How far under the item its support is looked for, from just above its middle.
	private const float RayUp = 0.3f;

	private const float RayLength = 1.3f;

	// Same layers as the game's cleanup zones (and AutoCleanup): loose stones, free blocks and accessories.
	private const int Layers = 1073152;

	// How far from the building's edge the ground is looked for, in blocks.
	private const int MaxRing = 6;

	// The factory of the placed buildings (stockpiles, workshops, stands, doors, wards...).
	private const string BuildingFactory = "ObjetsDynamiques";

	// Placed objects that are not something an item comes to rest on and stays stuck: workers walk on bridges, items on
	// a door, a window or a trap fall off, and trees and patches are not buildings.
	private static readonly HashSet<string> NotBuildings = new HashSet<string>
	{
		"DamagedTree", "RopeBridgeFrame", "RopeBridgePlacement", "DrawBridge", "MagicBridge", "Porte", "HeavyDoor", "ShakyDoor",
		"Window", "DoubleWindow", "BearTrap", "PumpkinPatch", "CrystalPatch", "PaintingBig", "PaintingSmall", "PaintingWide",
		"PaintingTall",
	};

	private static readonly Collider[] Hits = new Collider[256];

	private static readonly RaycastHit[] RayHits = new RaycastHit[16];

	private static readonly HashSet<GameObject> Buildings = new HashSet<GameObject>();

	private static readonly Dictionary<GameObject, float> Resting = new Dictionary<GameObject, float>();

	private static readonly HashSet<GameObject> Seen = new HashSet<GameObject>();

	private static readonly Dictionary<XYZ, int> Placed = new Dictionary<XYZ, int>();

	private static readonly List<GameObject> Found = new List<GameObject>();

	// Each building's box with the building's place and turn it was worked out at (worked out again when the building
	// has moved or turned, as a catapult does when it aims).
	private static readonly Dictionary<GameObject, KeyValuePair<Matrix4x4, Bounds>> Boxes = new Dictionary<GameObject, KeyValuePair<Matrix4x4, Bounds>>();

	private static readonly List<GameObject> Stale = new List<GameObject>();

	// The buildings of the pass under way, gone through a few per frame so that a big base costs no single long frame.
	private static readonly List<GameObject> Pass = new List<GameObject>();

	private const int BuildingsPerFrame = 24;

	private static int _passIndex;

	private static bool _passing;

	private static float _nextScan;

	// How many items were moved off buildings this game (for the tests and the log).
	internal static int Moved { get; private set; }

	private static void Enable()
	{
		Plugin.Root.AddComponent<StrandedItemsDriver>();
		GameSession.OnLeave(() =>
		{
			Buildings.Clear();
			Resting.Clear();
			Seen.Clear();
			Placed.Clear();
			Found.Clear();
			Boxes.Clear();
			Stale.Clear();
			Pass.Clear();
			_passIndex = 0;
			_passing = false;
			Moved = 0;
		});
	}

	internal static void Update()
	{
		if (!NetworkServer.active)
		{
			return;
		}
		if (!_passing)
		{
			if (Time.time < _nextScan)
			{
				return;
			}
			_nextScan = Time.time + ScanSeconds;
			StartPass();
		}
		int end = Mathf.Min(_passIndex + BuildingsPerFrame, Pass.Count);
		for (; _passIndex < end; _passIndex++)
		{
			GameObject building = Pass[_passIndex];
			if (!building.IsNullOrReleased() && building.activeInHierarchy)
			{
				Scan(building);
			}
		}
		if (_passIndex >= Pass.Count)
		{
			FinishPass();
		}
	}

	private static void StartPass()
	{
		Buildings.Clear();
		Pass.Clear();
		foreach (IVolume volume in VolumeRegistry._data.RegisteredVolumesData.Keys)
		{
			GameObject go = (volume != null) ? volume.GameObject : null;
			if (go != null && IsBuilding(go, volume.AssetKey) && Buildings.Add(go))
			{
				Pass.Add(go);
			}
		}
		Seen.Clear();
		Placed.Clear();
		_passIndex = 0;
		_passing = true;
	}

	private static void FinishPass()
	{
		_passing = false;
		// Boxes of buildings that are gone.
		Stale.Clear();
		foreach (GameObject building in Boxes.Keys)
		{
			if (building == null || !Buildings.Contains(building))
			{
				Stale.Add(building);
			}
		}
		foreach (GameObject building in Stale)
		{
			Boxes.Remove(building);
		}
		// Items no longer on a building (moved, picked up, rolled off) are forgotten.
		Stale.Clear();
		foreach (KeyValuePair<GameObject, float> pair in Resting)
		{
			if (pair.Key == null || !Seen.Contains(pair.Key))
			{
				Stale.Add(pair.Key);
			}
		}
		foreach (GameObject item in Stale)
		{
			Resting.Remove(item);
		}
		Stale.Clear();
		Buildings.Clear();
		Pass.Clear();
		_passIndex = 0;
	}

	// A finished, placed building (not a blueprint, not a unit), of the kinds an item can get stuck on.
	private static bool IsBuilding(GameObject go, Factory.AssetKey key)
	{
		if (key == null || key.Factory != BuildingFactory || NotBuildings.Contains(key.Name) || RoofCleaned(key))
		{
			return false;
		}
		return !go.IsNullOrReleased() && go.activeInHierarchy && go.GetComponent<Blueprint>() == null && go.GetComponent<Labor>() == null;
	}

	// The mod's large buildings whose roof RoofItems looks after (when it is on): their roof is all an item can rest on,
	// and two features moving the same item raced each other.
	private static bool RoofCleaned(Factory.AssetKey key)
	{
		if (!Plugin.IsEnabled(Features.RoofItems))
		{
			return false;
		}
		foreach (CustomBuilding building in CustomBuilding.All)
		{
			if (building.RoofCleanup && building.BuildingKey.Name == key.Name && building.BuildingKey.Factory == key.Factory)
			{
				return true;
			}
		}
		return false;
	}

	private static void Scan(GameObject building)
	{
		Matrix4x4 pose = building.transform.localToWorldMatrix;
		Bounds bounds;
		if (Boxes.TryGetValue(building, out KeyValuePair<Matrix4x4, Bounds> box) && box.Key == pose)
		{
			bounds = box.Value;
		}
		else
		{
			if (!BuildingBounds(building, out bounds))
			{
				return;
			}
			Boxes[building] = new KeyValuePair<Matrix4x4, Bounds>(pose, bounds);
		}
		foreach (GameObject item in ItemsOn(building, bounds))
		{
			Seen.Add(item);
			if (!IsStill(item) || Reachable(item, building))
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
				if (PutBeside(bounds, Faction.GetFaction(building), item, Placed))
				{
					Moved++;
					Plugin.Log.LogInfo("StrandedItems: " + item.name + " moved off " + building.name + " to the ground at " + item.transform.position);
				}
				Resting.Remove(item);
			}
		}
	}

	// The loose items the building holds up now (the scan's check, also used by the tests).
	internal static List<GameObject> ItemsOn(GameObject building)
	{
		if (!BuildingBounds(building, out Bounds bounds))
		{
			return new List<GameObject>();
		}
		return new List<GameObject>(ItemsOn(building, bounds));
	}

	private static List<GameObject> ItemsOn(GameObject building, Bounds bounds)
	{
		Found.Clear();
		Vector3 center = new Vector3(bounds.center.x, (bounds.min.y + bounds.max.y + Above) / 2f, bounds.center.z);
		Vector3 half = new Vector3(bounds.extents.x + Margin, (bounds.size.y + Above) / 2f, bounds.extents.z + Margin);
		int count = Physics.OverlapBoxNonAlloc(center, half, Hits, Quaternion.identity, Layers);
		for (int i = 0; i < count; i++)
		{
			GameObject item = SignificantParent.Of(Hits[i].gameObject);
			if (item == null || item == building || Found.Contains(item) || !IsLooseItem(item))
			{
				continue;
			}
			// Fireflies float by themselves and nothing holds them up (the game's cleanup leaves them too).
			if (Apparence.Is<Fireflies>(item))
			{
				continue;
			}
			// Lying on the ground at the building's foot.
			if (item.transform.position.y < bounds.min.y + Lift)
			{
				continue;
			}
			if (HeldBy(item, building))
			{
				Found.Add(item);
			}
		}
		System.Array.Clear(Hits, 0, count);
		return Found;
	}

	// The world box of the building's own colliders (not the triggers, not the items it stores).
	private static bool BuildingBounds(GameObject building, out Bounds bounds)
	{
		bounds = default(Bounds);
		bool found = false;
		foreach (Collider collider in building.GetComponentsInChildren<Collider>())
		{
			if (collider == null || !collider.enabled || collider.isTrigger || !PartOf(collider, building))
			{
				continue;
			}
			if (!found)
			{
				bounds = collider.bounds;
				found = true;
			}
			else
			{
				bounds.Encapsulate(collider.bounds);
			}
		}
		return found;
	}

	// The collider belongs to the building itself, not to an item stored in it or lying on it.
	private static bool PartOf(Collider collider, GameObject building)
	{
		Transform root = building.transform;
		if (!collider.transform.IsChildOf(root))
		{
			return false;
		}
		Rigidbody body = collider.attachedRigidbody;
		if (body != null && body.transform != root && body.GetComponent<GameComponent>() != null)
		{
			return false;
		}
		GameComponent owner = collider.GetComponentInParent<GameComponent>();
		return owner == null || owner.gameObject == building || owner.GetComponent<Rigidbody>() == null;
	}

	// What holds the item up is the building: the first thing under it is part of the building, or nothing is right
	// under it (it lies across a gap, held at its ends, inside the building's box).
	private static bool HeldBy(GameObject item, GameObject building)
	{
		Vector3 from = item.transform.position + Vector3.up * RayUp;
		int count = Physics.RaycastNonAlloc(from, Vector3.down, RayHits, RayLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
		float nearest = float.MaxValue;
		Collider under = null;
		for (int i = 0; i < count; i++)
		{
			Collider collider = RayHits[i].collider;
			if (collider == null || collider.transform.IsChildOf(item.transform))
			{
				continue;
			}
			// Another loose item under it: what holds that one up is looked at further down.
			GameObject other = SignificantParent.Of(collider.gameObject);
			if (other != null && other != building && IsLooseItem(other))
			{
				continue;
			}
			if (RayHits[i].distance < nearest)
			{
				nearest = RayHits[i].distance;
				under = collider;
			}
		}
		System.Array.Clear(RayHits, 0, count);
		return under == null || PartOf(under, building);
	}

	// The workers can walk to the item where it lies: a place of their route map in its own block or the one under it.
	// Without a route map (UnreachableTasks off, or a faction with no workers) a place of the route graph there.
	private static bool Reachable(GameObject item, GameObject building)
	{
		XYZ at = XYZ.FromVector3(item.transform.position);
		GameComponent component = item.GetComponent<GameComponent>();
		Faction faction = (component != null) ? component.faction : null;
		if (faction == null || !ReachMap.Has(faction))
		{
			faction = Faction.GetFaction(building);
		}
		if (faction != null && ReachMap.Has(faction))
		{
			return ReachMap.Near(faction, at, 0, 1, 0);
		}
		return Standable(at) || Standable(at - XYZ.up);
	}

	private static bool Standable(XYZ p)
	{
		TestPathfinding pathfinding = TestPathfinding.Instance;
		if (pathfinding == null || !pathfinding.Initialized || pathfinding.terrainLod == null)
		{
			return false;
		}
		return pathfinding.terrainLod.GetPathNode(p) is WalkablePathNode node && !node.IsEmpty && !Voxel.IsFull(p);
	}

	// A physical item lying free: not inside a storage, not carried or worn, not a building or a unit.
	internal static bool IsLooseItem(GameObject go)
	{
		if (go.IsNullOrReleased() || !go.activeInHierarchy || go.GetComponent<Labor>() != null || go.GetComponent<Blueprint>() != null)
		{
			return false;
		}
		Rigidbody body = go.GetComponent<Rigidbody>();
		if (body == null || body.isKinematic)
		{
			return false;
		}
		Transform parent = go.transform.parent;
		return parent == null || (parent.GetComponentInParent<Recepteur>() == null && parent.GetComponentInParent<Labor>() == null);
	}

	internal static bool IsStill(GameObject item)
	{
		Rigidbody body = item.GetComponent<Rigidbody>();
		return body != null && (body.IsSleeping() || body.velocity.sqrMagnitude < 0.04f);
	}

	// Puts the item on the nearest open ground beside the box (a building's), a place the workers of the faction can
	// reach first, else the nearest ground. placed counts the items already put in each column this scan, so they lie
	// side by side and in layers.
	internal static bool PutBeside(Bounds bounds, Faction faction, GameObject item, Dictionary<XYZ, int> placed)
	{
		if (item.IsNullOrReleased())
		{
			return false;
		}
		// Voxel columns are centred on whole numbers (XYZ.FromVector3 rounds): column x spans x - 0.5 to x + 0.5.
		int minX = Mathf.FloorToInt(bounds.min.x + 0.51f);
		int maxX = Mathf.FloorToInt(bounds.max.x + 0.49f);
		int minZ = Mathf.FloorToInt(bounds.min.z + 0.51f);
		int maxZ = Mathf.FloorToInt(bounds.max.z + 0.49f);
		int baseY = Mathf.FloorToInt(bounds.min.y + 0.5f);
		bool mapped = faction != null && ReachMap.Has(faction);
		Vector3 from = item.transform.position;
		bool found = false;
		bool foundReachable = false;
		XYZ bestColumn = XYZ.zero;
		float bestSurface = 0f;
		float bestDistance = float.MaxValue;
		for (int ring = 1; ring <= MaxRing && !foundReachable; ring++)
		{
			for (int x = minX - ring; x <= maxX + ring; x++)
			{
				for (int z = minZ - ring; z <= maxZ + ring; z++)
				{
					if (RoofRules.Ring(minX, maxX, minZ, maxZ, x, z) != ring || !Ground(x, z, baseY, out float surface))
					{
						continue;
					}
					XYZ stand = new XYZ(x, Mathf.FloorToInt(surface) + 1, z);
					bool reachable = !mapped || ReachMap.Near(faction, stand, 1, 2, 1);
					float distance = (new Vector3(x, 0f, z) - new Vector3(from.x, 0f, from.z)).sqrMagnitude;
					// A reachable place beats any unreachable one; then the nearest to the item.
					if (!found || (reachable && !foundReachable) || (reachable == foundReachable && distance < bestDistance))
					{
						found = true;
						foundReachable = reachable;
						bestColumn = new XYZ(x, 0, z);
						bestSurface = surface;
						bestDistance = distance;
					}
				}
			}
		}
		if (!found)
		{
			Plugin.Log.LogWarning("StrandedItems: no open ground beside " + bounds + " for " + item.name);
			return false;
		}
		placed.TryGetValue(bestColumn, out int slot);
		placed[bestColumn] = slot + 1;
		float ox = ((slot & 1) == 0) ? -0.25f : 0.25f;
		float oz = ((slot & 2) == 0) ? -0.25f : 0.25f;
		Vector3 at = new Vector3(bestColumn.x + ox, bestSurface + 0.3f + (slot / 4) * 0.35f, bestColumn.z + oz);
		item.transform.position = at;
		item.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
		item.Deposer();
		item.SetActive(true);
		// The item's synced position follows at once: its transform snaps back to the last synced one when it is more
		// than 10 away from it (UNetTransform.BrixUpdate).
		UNetTransform synced = item.GetComponent<UNetTransform>();
		if (synced != null)
		{
			synced.NetworkLastServerPosition = at;
			synced.NetworkLastServerRotation = item.transform.rotation;
		}
		Rigidbody body = item.GetComponent<Rigidbody>();
		if (body != null && !body.isKinematic)
		{
			body.velocity = Vector3.zero;
			body.angularVelocity = Vector3.zero;
		}
		return true;
	}

	// The top of the ground in the column near the building's foot (not the top of a wall), with room over it.
	private static bool Ground(int x, int z, int y, out float surface)
	{
		surface = 0f;
		if (!Architecte.VoxelDessus(new XZ(x, z), out XYZ top, y - 3, y + 2))
		{
			return false;
		}
		XYZ above = new XYZ(x, top.y + 1, z);
		if (top.y > y + 1 || !Voxel.IsEmpty(above) || !Voxel.IsEmpty(above + XYZ.up))
		{
			return false;
		}
		surface = top.y + 0.5f;
		return true;
	}
}

internal class StrandedItemsDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			StrandedItems.Update();
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("StrandedItems: " + ex.Message);
			enabled = false;
		}
	}
}
