using System;
using System.Collections.Generic;
using Brix.Components;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.KnowledgeSpace;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Lifecycle.Pooling;
using CastleStoryPlus.Core;
using UnityEngine;

namespace CastleStoryPlus.Economy;

// What a team's stockpiles and tool racks hold of a resource, counted at most once a second per team and resource
// when a cached count will do. Used by CraftLoopLimit (stock limits) and CraftRoundRobin (ingredients in stock), so it
// is a file of its own: the Essentials edition has CraftRoundRobin without CraftLoopLimit.
internal static class TeamStock
{
	private const float CacheSeconds = 1f;

	private struct Entry
	{
		public float At;

		public int Count;
	}

	// Per team, per resource type: the last count and when (nested, so no struct key is boxed on this hot path).
	private static readonly Dictionary<Faction, Dictionary<Type, Entry>> Cache = new Dictionary<Faction, Dictionary<Type, Entry>>();

	private static readonly HashSet<GameObject> Seen = new HashSet<GameObject>();

	private static bool _hooked;

	internal static int Count(Faction faction, Ressource resource, bool cached)
	{
		if (!_hooked)
		{
			_hooked = true;
			GameSession.OnLeave(Cache.Clear);
		}
		Type type = resource.GetType();
		if (faction == null)
		{
			return 0;
		}
		if (!Cache.TryGetValue(faction, out Dictionary<Type, Entry> counts))
		{
			counts = new Dictionary<Type, Entry>();
			Cache[faction] = counts;
		}
		if (cached && counts.TryGetValue(type, out Entry entry) && Time.time - entry.At < CacheSeconds)
		{
			return entry.Count;
		}
		int count = 0;
		AutoList list = BrixSingleton<AutoList>.Instance;
		if (list != null)
		{
			Seen.Clear();
			// Looked up once a count, not for every ally's storage.
			FireflyNest home = HomeCrystal.Of(faction);
			// Knowledge.storageObjects: every stockpile kind the workers store in (the mod adds warehouses and large
			// stockpiles to the game's pallets and racks); a count of pallets alone missed a warehouse full of iron.
			foreach (Factory.AssetKey storage in StorageKinds())
			{
				HashSet<GameObject> instances = list.GetInstances(storage);
				if (instances == null)
				{
					continue;
				}
				foreach (GameObject go in instances)
				{
					if (go == null || !go.activeInHierarchy || !Seen.Add(go) || !Owns(faction, go, home))
					{
						continue;
					}
					Recepteur recepteur = go.GetComponent<Recepteur>();
					if (recepteur != null)
					{
						count += recepteur.ContentDescription.Value(resource);
					}
				}
			}
		}
		Seen.Clear();
		counts[type] = new Entry { At = Time.time, Count = count };
		return count;
	}

	internal static IEnumerable<Factory.AssetKey> StorageKinds()
	{
		foreach (Factory.AssetKey key in Knowledge.storageObjects)
		{
			yield return key;
		}
		yield return ObjetsDynamiques.SingleToolrack;
	}

	// Whether the team's stock includes this stockpile or rack: its own, and with shared storage an ally's within the
	// reach its workers go for one ([Horde] SharedStorageRange, from the team's home crystal; none without one).
	internal static bool Owns(Faction faction, GameObject go)
	{
		return Owns(faction, go, null, true);
	}

	private static bool Owns(Faction faction, GameObject go, FireflyNest home, bool findHome = false)
	{
		Faction owner = Faction.GetFaction(go);
#if !ESSENTIALS
		if (owner == faction)
		{
			return true;
		}
		if (!Horde.SharedStorage.Shares(faction, owner))
		{
			return false;
		}
		if (findHome)
		{
			home = HomeCrystal.Of(faction);
		}
		// No home crystal (lost, or none yet): no reach to measure from, so an ally's storage does not count (it did,
		// however far across the map).
		return home != null && Horde.SharedStorageRules.InReach(Vector3.Distance(home.transform.position, go.transform.position), Horde.HordeSettings.SharedStorageRange);
#else
		return owner == faction;
#endif
	}

	// The cached count of a resource (after an order of it started).
	internal static void Forget(Faction faction, Ressource resource)
	{
		if (faction != null && Cache.TryGetValue(faction, out Dictionary<Type, Entry> counts))
		{
			counts.Remove(resource.GetType());
		}
	}
}
