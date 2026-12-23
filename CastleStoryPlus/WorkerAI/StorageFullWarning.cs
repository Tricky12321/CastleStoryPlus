using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Network;
using Brix.Utils;
using CastleStoryPlus.Building;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.WorkerAI;

// "Stockpiles full": when workers of the local team keep finding no stockpile for what a dig or clean-up goal yields
// (the game's NoCorrespondingStorage), the player is told once in the game's chat, naming the resource, and not again
// for [Storage] FullWarningCooldown seconds. The game only showed a thought over each worker and the crew tried again
// and again. The AI runs on the host, which counts per team and resource (StorageFullWatch) and tells every player of
// the team: the host's own player in its own chat, each client in that client's chat alone.
//
// The game gives that error while a worker weighs a goal (DigGoal / CleanUpGoal.IsMatchFor), for every goal it weighs,
// and also when only the worker's own hands have no room for the yield: a worker carries one kind of resource at a
// time (Recepteur without _acceptMultipleResouceType), so one holding an orange crystal has no room for the stones of
// a dig, and StorableGoal.CanTakeAndStore fails on that. The notice used to count every such error and name what the
// worker carried, so a crew holding orange crystals next to empty stockpiles was told "stockpiles are full for orange
// crystal". Now the goal being weighed is known (StorageFullDigContextPatch, StorageFullCleanUpContextPatch) and each
// thing it yields is checked again (StorageFullRules.Classify): only "the worker has room but finds no stockpile"
// counts, under the yield's name, once a second per worker. And before the notice is shown, the team's stockpiles are
// looked through: when one that accepts the resource still has room, the notice says the workers cannot reach a
// stockpile with room instead of calling the stockpiles full.
[Feature(Features.StorageFullWarning, Features.StorageFullWarningInfo)]
internal static class StorageFullWarning
{
	private static ConfigEntry<int> _failures;

	private static ConfigEntry<float> _window;

	private static ConfigEntry<float> _cooldown;

	private static readonly Dictionary<Faction, Dictionary<Type, StorageFullWatch>> Watches = new Dictionary<Faction, Dictionary<Type, StorageFullWatch>>();

	// The dig or clean-up goal a worker is weighing now (set around DigGoal / CleanUpGoal.IsMatchFor), or null.
	internal static StorableGoal Evaluating;

	// Failures counted towards a notice since the start (for the game tests).
	internal static int Counted;

	private static void Enable()
	{
		_failures = Plugin.Cfg.Bind("Storage", "FullWarningFailures", 6, new ConfigDescription("Storage failures (workers who find no stockpile with room for what a dig or clean-up yields; once a second per worker) within the window that make the \"stockpiles are full\" notice.", new AcceptableValueRange<int>(1, 100)));
		_window = Plugin.Cfg.Bind("Storage", "FullWarningWindow", 60f, new ConfigDescription("The window (seconds) the failures are counted in.", new AcceptableValueRange<float>(5f, 600f)));
		_cooldown = Plugin.Cfg.Bind("Storage", "FullWarningCooldown", 180f, new ConfigDescription("Seconds before the notice for the same resource comes again.", new AcceptableValueRange<float>(10f, 3600f)));
		GameSession.OnLeave(() =>
		{
			Watches.Clear();
			Evaluating = null;
		});
	}

	internal static void Failed(AIError error, Labor labor)
	{
		if (_failures == null || error == null || labor == null || error.thought != Exceptions.NoCorrespondingStorage.Thought)
		{
			return;
		}
		Faction faction = labor.faction;
		if (faction == null || faction.isAI || !UnityEngine.Networking.NetworkServer.active || labor.recepteur == null)
		{
			return;
		}
		// Every source of this error is a goal being weighed (the game's DigGoal and CleanUpGoal, the mod's kit bundle
		// clean-up); without one there is nothing to check, and a guess would be the false notice this replaced.
		StorableGoal goal = Evaluating;
		if (goal == null)
		{
			return;
		}
		HashSet<Factory.AssetKey> keys = CollectionPool.RequestHashSet<Factory.AssetKey>();
		try
		{
			goal.UniqueItems(ref keys);
			foreach (Factory.AssetKey key in keys)
			{
				GameObject item = (key != null) ? Factory.Peek(key) : null;
				if (item == null)
				{
					continue;
				}
				StorageFullRules.Failure failure = StorageFullRules.Classify(labor.recepteur.HasRoomFor(key), labor.BestRecepteurToStore(item) != null);
				if (failure == StorageFullRules.Failure.NoStorage)
				{
					Count(faction, labor, item);
				}
			}
		}
		finally
		{
			keys.Dispose();
		}
	}

	private static void Count(Faction faction, Labor labor, GameObject item)
	{
		Counted++;
		if (!Watches.TryGetValue(faction, out Dictionary<Type, StorageFullWatch> watches))
		{
			watches = new Dictionary<Type, StorageFullWatch>();
			Watches[faction] = watches;
		}
		Ressource resource = Apparence.PrincipaleOf(item);
		Type key = (resource != null) ? resource.GetType() : typeof(Ressource);
		if (!watches.TryGetValue(key, out StorageFullWatch watch))
		{
			watch = new StorageFullWatch();
			watches[key] = watch;
		}
		if (!watch.Record(Time.time, labor.InstanceId(), _failures.Value, _window.Value, _cooldown.Value))
		{
			return;
		}
		bool roomElsewhere = AnyStockpileWithRoom(faction, item);
		string text = StorageFullRules.Message(StockpileFilter.NameOf(resource), roomElsewhere);
		Plugin.Log.LogInfo("StorageFullWarning: " + faction.name + ": " + text + " (" + item.name + ", worker " + labor.name + " at " + labor.transform.position + ")");
		Tell(faction, text);
	}

	// Whether any stockpile the team may store in (its own or a neutral one, as the game's storage search) accepts the
	// item and has room for it, wherever it is. Exclusions (the filter window, the wheel's "accept only" and "keep
	// empty") leave a stockpile no room for the resource, so they are counted in. Only asked when a notice is due.
	internal static bool AnyStockpileWithRoom(Faction faction, GameObject item)
	{
		foreach (Recepteur recepteur in UnityEngine.Object.FindObjectsOfType<Recepteur>())
		{
			if (recepteur == null || recepteur.Released || recepteur.Fonction != FonctionDeContenant.entrepot || recepteur.GetComponent<Labor>() != null)
			{
				continue;
			}
			if (!Affiliation.IsSameOrNeutral(recepteur.faction, faction))
			{
				continue;
			}
			if (recepteur.HasRoomFor(item))
			{
				return true;
			}
		}
		return false;
	}

	// Every player of the team: the host's own player in its own chat, each client of the team in that client's chat
	// alone (a co-op preset's team has several).
	private static void Tell(Faction faction, string text)
	{
		foreach (User user in UnityEngine.Object.FindObjectsOfType<User>())
		{
			if (user == null || user.faction != faction)
			{
				continue;
			}
			if (user == User.LocalUser)
			{
				Multiplayer.ChatCommands.Local(text);
				continue;
			}
			UnityEngine.Networking.NetworkConnection connection = user.connectionToClient;
			if (connection == null || UNetManager.instance == null)
			{
				continue;
			}
			foreach (Brix.Network.LobbyPlayer player in UNetManager.instance.LobbyPlayerList)
			{
				if (player != null && player.connectionToClient == connection)
				{
					Multiplayer.ChatCommands.Reply(player, text);
					break;
				}
			}
		}
	}
}

[Feature(Features.StorageFullWarning, Features.StorageFullWarningInfo)]
[HarmonyPatch(typeof(AIErrorsStore), nameof(AIErrorsStore.AddDecisionError))]
internal static class StorageFullWarningPatch
{
	private static void Prefix(AIError error, Labor labor)
	{
		StorageFullWarning.Failed(error, labor);
	}
}

// The goal a worker is weighing, for the notice to check what it yields. First, so it is set before any prefix that
// answers in the game's place (KitBundleCleanupPatch); it never skips the original itself.
[Feature(Features.StorageFullWarning, Features.StorageFullWarningInfo)]
[HarmonyPatch(typeof(DigGoal), nameof(DigGoal.IsMatchFor))]
[HarmonyPriority(Priority.First)]
internal static class StorageFullDigContextPatch
{
	private static void Prefix(DigGoal __instance, out StorableGoal __state)
	{
		__state = StorageFullWarning.Evaluating;
		StorageFullWarning.Evaluating = __instance;
	}

	private static void Finalizer(StorableGoal __state)
	{
		StorageFullWarning.Evaluating = __state;
	}
}

[Feature(Features.StorageFullWarning, Features.StorageFullWarningInfo)]
[HarmonyPatch(typeof(CleanUpGoal), nameof(CleanUpGoal.IsMatchFor))]
[HarmonyPriority(Priority.First)]
internal static class StorageFullCleanUpContextPatch
{
	private static void Prefix(CleanUpGoal __instance, out StorableGoal __state)
	{
		__state = StorageFullWarning.Evaluating;
		StorageFullWarning.Evaluating = __instance;
	}

	private static void Finalizer(StorableGoal __state)
	{
		StorageFullWarning.Evaluating = __state;
	}
}
