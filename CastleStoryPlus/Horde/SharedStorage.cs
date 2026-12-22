using System;
using System.Collections.Generic;
using Brix.Components;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.KnowledgeSpace;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Lifecycle.Pooling;
using Brix.Utils;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Horde;

// Shared storage between allies (the host's HordeSettings.CurrentSharedStorage, the same on every machine). The game's
// co-op presets put the players in one faction, which shares everything; this is for allies that are separate factions
// (lobby teams, other modes): there each side's bricktrons only used their own faction's stockpiles and weapon racks.
// With the setting on, an allied player's stockpiles and racks count as their own for the search for material, storage
// and gear, for the stock counters and for the building costs shown. Off: nothing here does anything.
// The bricktrons' decisions run on the host only (MultiBehavior), so the search patches decide for everyone; the counters
// are worked out by each machine from the same replicated stockpiles and the same setting.
internal static class SharedStorage
{
	// What a search looks for: material to pick up, storage with room, a tool or kit to take, a rack with room.
	internal const int Pickup = 0;

	internal const int Store = 1;

	internal const int Tool = 2;

	internal const int Rack = 3;

	private static readonly Func<Labor, IGameComponent, float> PickupDistance = KnowledgeUtility.GetPickupDistance();

	private static readonly Func<Labor, IGameComponent, IGameComponent, float> StoreDistance = KnowledgeUtility.GetStorageDistance();

	private static readonly Func<Labor, IGameComponent, float> ToolDistance = KnowledgeUtility.GetBestToolDistance();

	internal static bool Active => HordeSettings.CurrentSharedStorage;

	// Whether user's bricktrons may use what owner owns (an allied player's, never their own: the game does that).
	internal static bool Shares(Faction user, Faction owner)
	{
		if (!Active || user == null || owner == null)
		{
			return false;
		}
		bool player = owner != Faction.DefaultNeutral && !owner.isAI && !owner.IsSpectator;
		return SharedStorageRules.Shares(true, user == owner, player, player && Affiliation.IsAllied(user, owner), HordeSettings.OptedOutFactions.Contains(owner.ID));
	}

	// Whether some other player's faction is allied to user's (whether it has anyone to share with), whatever they chose.
	internal static bool HasAllyPlayer(Faction user)
	{
		if (user == null)
		{
			return false;
		}
		List<Faction> all = Faction.GetAllFactions();
		for (int i = 0; i < all.Count; i++)
		{
			Faction other = all[i];
			if (other != null && other != user && other != Faction.DefaultNeutral && !other.isAI && !other.IsSpectator && other.HasOwner() && Affiliation.IsAllied(user, other))
			{
				return true;
			}
		}
		return false;
	}

	// The stock counters follow a change of who shares: the allied stockpiles that count are added to the local faction's
	// storage, the others taken out (the observer only decides when a stockpile is built or destroyed). With the setting
	// switched off every allied stockpile is taken out.
	internal static void RefreshCounters()
	{
		User local = User.LocalUser;
		AutoList list = BrixSingleton<AutoList>.Instance;
		if (local == null || local.faction == null || local.faction.Storage == null || list == null)
		{
			return;
		}
		foreach (GameObject go in StorageInstances(list))
		{
			Faction owner = (go != null) ? Faction.GetFaction(go) : null;
			Recepteur recepteur = (owner != null && owner != local.faction) ? go.GetComponent<Recepteur>() : null;
			if (recepteur == null)
			{
				continue;
			}
			if (IsAlliedStockpile(go.transform))
			{
				local.faction.Storage.storage.Add(recepteur);
			}
			else
			{
				local.faction.Storage.storage.Remove(recepteur);
			}
		}
	}

	private const float WatchSeconds = 1f;

	private static float _watchAt;

	private static long _shared;

	// Once a second (HordeSync's driver, every machine): who the local player shares with (the setting, the players'
	// choices, the alliances); a change refreshes the counters. The host's setting turned off, an ally that left the
	// alliance: their stockpiles left the counters only when a stockpile was built or destroyed.
	internal static void Watch()
	{
		if (Time.unscaledTime < _watchAt)
		{
			return;
		}
		_watchAt = Time.unscaledTime + WatchSeconds;
		User local = User.LocalUser;
		long shared = 0;
		if (local != null && local.faction != null)
		{
			shared = Active ? 1 : 2;
			List<Faction> all = Faction.GetAllFactions();
			for (int i = 0; i < all.Count; i++)
			{
				if (all[i] != null && Shares(local.faction, all[i]))
				{
					shared = shared * 31 + all[i].ID + 1;
				}
			}
			shared = shared * 31 + local.faction.ID;
		}
		if (shared == _shared)
		{
			return;
		}
		_shared = shared;
		if (shared != 0)
		{
			RefreshCounters();
		}
	}

	// Every stockpile kind the workers store in (pallets, large stockpiles, warehouses; tool racks excepted): the stock
	// counters took the allied pallets only, so an ally's warehouse full of rope did not show in the local counts.
	internal static List<GameObject> StorageInstances(AutoList list)
	{
		var result = new List<GameObject>();
		foreach (Factory.AssetKey key in Knowledge.storageObjects)
		{
			if (key == ObjetsDynamiques.Toolrack)
			{
				continue;
			}
			HashSet<GameObject> instances = list.GetInstances(key);
			if (instances != null)
			{
				result.AddRange(instances);
			}
		}
		return result;
	}

	// The own or an allied tool rack (the game's own test is Faction.IsSame).
	internal static bool UsesRack(Faction user, GameObject rack)
	{
		return user.IsSame(rack) || (Active && Shares(user, Faction.GetFaction(rack)));
	}

	// A stockpile of an allied player (the kinds the workers store in, tool racks excepted: the game's counters only
	// add up stockpiles).
	internal static bool IsAlliedStockpile(Component component)
	{
		User local = User.LocalUser;
		if (!Active || component == null || local == null)
		{
			return false;
		}
		FactoryImprint imprint = component.GetComponent<FactoryImprint>();
		return imprint != null && imprint.AssetKey != ObjetsDynamiques.Toolrack && Knowledge.storageObjects.Contains(imprint.AssetKey)
			&& Shares(local.faction, Faction.GetFaction(component.gameObject));
	}

	// Whether some other player is allied to the faction at all (a single player game or no allies: no extra search).
	private static bool HasAlly(Faction faction)
	{
		List<Faction> all = Faction.GetAllFactions();
		for (int i = 0; i < all.Count; i++)
		{
			if (Shares(faction, all[i]))
			{
				return true;
			}
		}
		return false;
	}

	// The game's search only takes what its faction owns. This looks again at the allied factions' stockpiles and racks
	// with the same tests (so the mod's reservations, base area and fetch range count too) and the same distance, and
	// takes one that is nearer than what the search found.
	internal static IGameComponent Nearest(Knowledge knowledge, int kind, Labor source, Faction faction, object what, IGameComponent found)
	{
		if (!Active || source == null || faction == null || !HasAlly(faction))
		{
			return found;
		}
		HashSet<IGameComponent> known = CollectionPool.RequestHashSet<IGameComponent>();
		try
		{
			knowledge.ReacheableObjectsFromWithKey(source, Knowledge.storageObjects, known);
			float best = (found != null) ? Distance(kind, source, found, what) : float.MaxValue;
			foreach (IGameComponent gc in known)
			{
				if (gc == null || gc.faction == faction || !Shares(faction, gc.faction) || !InReach(source, gc) || !LocalFactionVision.ObjectIsVisibleForFaction(gc, faction) || !Test(kind, gc, source, what))
				{
					continue;
				}
				float distance = Distance(kind, source, gc, what);
				if (distance < best)
				{
					best = distance;
					found = gc;
				}
			}
		}
		finally
		{
			known.Dispose();
		}
		if (found != null && found.faction != null && found.faction != faction)
		{
			NoteFirstUse(kind, faction, found.faction);
		}
		return found;
	}

	private static readonly HashSet<long> Noted = new HashSet<long>();

	// One log line the first time a faction's workers use an ally's stock of a kind (proof in the log that sharing works).
	private static void NoteFirstUse(int kind, Faction user, Faction owner)
	{
		long key = ((long)kind << 40) | ((long)(user.ID & 0xFFFFF) << 20) | (long)(owner.ID & 0xFFFFF);
		if (Noted.Add(key))
		{
			string[] kinds = { "takes material from", "stores in", "takes a tool from", "puts a tool on" };
			Plugin.Log.LogInfo("SharedStorage: a worker of faction " + user.ID + " " + kinds[Math.Max(0, Math.Min(3, kind))] + " faction " + owner.ID + "'s storage");
		}
	}

	// An ally's stockpile far from the worker is not used: without this, a worker whose own side had no room (or none
	// of a resource) carried its load to the ally's base however far it was, across the map.
	private static bool InReach(Labor source, IGameComponent gc)
	{
		GameObject go = gc.GameObject;
		return go != null && SharedStorageRules.InReach(Vector3.Distance(source.transform.position, go.transform.position), HordeSettings.SharedStorageRange);
	}

	private static bool Test(int kind, IGameComponent gc, Labor source, object what)
	{
		switch (kind)
		{
			case Pickup:
				return Knowledge._ClosestObjectToPickup_Test(gc, (Ressource)what);
			case Store:
				return Knowledge._ClosestStorageWithRoomFor_Test(gc, (IGameComponent)what);
			case Tool:
				return Knowledge._ClosestToolFrom_Test(gc, source);
			default:
				return Knowledge._CanStoreToolOnRack_Test(gc, source);
		}
	}

	private static float Distance(int kind, Labor source, IGameComponent gc, object what)
	{
		switch (kind)
		{
			case Pickup:
				return PickupDistance(source, gc);
			case Store:
				return StoreDistance(source, gc, (IGameComponent)what);
			default:
				return ToolDistance(source, gc);
		}
	}
}

// The searches: the game's (and the mod's replacement of them) first, then the allied stock.
[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(Knowledge), nameof(Knowledge.ClosestObjectToPickup))]
// First: the mods' other postfixes on this search (the base area's log) should see the answer.
[HarmonyPriority(Priority.First)]
internal static class SharedStoragePickupPatch
{
	private static void Postfix(Knowledge __instance, Labor source, Ressource resource, Faction faction, ref IGameComponent __result)
	{
		__result = SharedStorage.Nearest(__instance, SharedStorage.Pickup, source, faction, resource, __result);
	}
}

[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(Knowledge), nameof(Knowledge.ClosestStorageWithRoomFor))]
[HarmonyPriority(Priority.First)]
internal static class SharedStorageStorePatch
{
	private static void Postfix(Knowledge __instance, Labor source, IGameComponent itemToStore, Faction faction, ref IGameComponent __result)
	{
		__result = SharedStorage.Nearest(__instance, SharedStorage.Store, source, faction, itemToStore, __result);
	}
}

[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(Knowledge), nameof(Knowledge.ClosestToolFrom))]
[HarmonyPriority(Priority.First)]
internal static class SharedStorageToolPatch
{
	private static void Postfix(Knowledge __instance, Labor futureUser, Faction faction, ref IGameComponent __result)
	{
		__result = SharedStorage.Nearest(__instance, SharedStorage.Tool, futureUser, faction, null, __result);
	}
}

[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(Knowledge), nameof(Knowledge.ClosestToolRackWithSpace))]
[HarmonyPriority(Priority.First)]
internal static class SharedStorageRackPatch
{
	private static void Postfix(Knowledge __instance, Labor futureUser, Faction faction, ref IGameComponent __result)
	{
		__result = SharedStorage.Nearest(__instance, SharedStorage.Rack, futureUser, faction, null, __result);
	}
}

// A bricktron checks the rack again when it gets there (and the search's test calls this): the game answers no for a
// rack of another faction, so an allied rack is judged by the same rule as its own.
[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(ToolNode), nameof(ToolNode.CanEquipRackContent))]
internal static class SharedStorageEquipPatch
{
	private static void Postfix(Labor labor, GameObject rackGo, ref bool __result)
	{
		if (__result || !SharedStorage.Active || labor == null || rackGo == null || labor.faction.IsSame(rackGo) || !SharedStorage.UsesRack(labor.faction, rackGo))
		{
			return;
		}
		ToolRack rack = rackGo.GetComponent<ToolRack>();
		__result = rack != null && rack.HasEnoughTools() && rack.IsCompatibleWith(labor.Occupation.CurrentOccupation);
	}
}

[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(ToolNode), nameof(ToolNode.CanStoreToolOnRack))]
internal static class SharedStorageStoreToolPatch
{
	private static void Postfix(Labor labor, GameObject _rack, ref bool __result)
	{
		if (__result || !SharedStorage.Active || labor == null || _rack == null || labor.faction.IsSame(_rack) || !SharedStorage.UsesRack(labor.faction, _rack))
		{
			return;
		}
		ToolRack rack = _rack.GetComponent<ToolRack>();
		// Room for the bricktron's gear, or for its whole kit as one bundle (KitBundles' own patch only looks at the
		// bricktron's own stands).
		__result = rack != null && ((rack.recepteur.HasRoomForAllOf(labor.Profession.toolbag) && rack.HasRoomForKit())
			|| (Plugin.IsEnabled(Features.KitBundles) && Army.KitBundles.HasRoomForBundleOf(rack, labor)));
	}
}

// The counters: the faction storage the stock lists and the build menu read (FactionStorage.GetContent) adds up the
// local player's stockpiles only. The observer that feeds it takes an allied player's too (later ones as they are built).
[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(UIGameObserver), nameof(UIGameObserver.ResetAll))]
internal static class SharedStorageObserverPatch
{
	private static void Postfix()
	{
		if (UIGameObserver.storage == null)
		{
			return;
		}
		System.Predicate<Transform> own = UIGameObserver.storage.condition;
		UIGameObserver.storage.condition = (Transform t) => (own != null && own(t)) || SharedStorage.IsAlliedStockpile(t);
	}
}

// ... and the allied stockpiles that stood before the observer was made.
[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
[HarmonyPatch(typeof(FactionStorage), nameof(FactionStorage.AddStorages))]
internal static class SharedStorageAddPatch
{
	private static void Postfix(FactionStorage __instance)
	{
		User local = User.LocalUser;
		AutoList list = BrixSingleton<AutoList>.Instance;
		if (!SharedStorage.Active || local == null || local.faction == null || local.faction.Storage != __instance || list == null)
		{
			return;
		}
		foreach (GameObject go in SharedStorage.StorageInstances(list))
		{
			Recepteur recepteur = (go != null && SharedStorage.IsAlliedStockpile(go.transform)) ? go.GetComponent<Recepteur>() : null;
			if (recepteur != null)
			{
				__instance.storage.Add(recepteur);
			}
		}
	}
}
