using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Semantique;
using Brix.Network;
using CastleStoryPlus.Building;
using CastleStoryPlus.Core;
using HarmonyLib;

namespace CastleStoryPlus.WorkerAI;

// "Stockpiles full": when workers of the local team keep failing to find a stockpile for what they carry (the game's
// NoCorrespondingStorage, from harvest, quarry and clean-up goals), the player is told once in the game's chat, naming
// the resource, and not again for [Storage] FullWarningCooldown seconds. The game only showed a thought over each
// worker and the crew tried again and again. The AI runs on the host, which counts per team (StorageFullWatch) and
// tells every player of the team: the host's own player in its own chat, each client in that client's chat alone.
[Feature(Features.StorageFullWarning, Features.StorageFullWarningInfo)]
internal static class StorageFullWarning
{
	private static ConfigEntry<int> _failures;

	private static ConfigEntry<float> _window;

	private static ConfigEntry<float> _cooldown;

	private static readonly Dictionary<Faction, Dictionary<Type, StorageFullWatch>> Watches = new Dictionary<Faction, Dictionary<Type, StorageFullWatch>>();

	private static void Enable()
	{
		_failures = Plugin.Cfg.Bind("Storage", "FullWarningFailures", 6, new ConfigDescription("Storage failures (workers with nowhere to put what they carry) within the window that make the \"stockpiles are full\" notice.", new AcceptableValueRange<int>(1, 100)));
		_window = Plugin.Cfg.Bind("Storage", "FullWarningWindow", 60f, new ConfigDescription("The window (seconds) the failures are counted in.", new AcceptableValueRange<float>(5f, 600f)));
		_cooldown = Plugin.Cfg.Bind("Storage", "FullWarningCooldown", 180f, new ConfigDescription("Seconds before the notice for the same resource comes again.", new AcceptableValueRange<float>(10f, 3600f)));
		GameSession.OnLeave(() => Watches.Clear());
	}

	internal static void Failed(AIError error, Labor labor)
	{
		if (_failures == null || error == null || labor == null || error.thought != Exceptions.NoCorrespondingStorage.Thought)
		{
			return;
		}
		Faction faction = labor.faction;
		if (faction == null || faction.isAI || !UnityEngine.Networking.NetworkServer.active)
		{
			return;
		}
		if (!Watches.TryGetValue(faction, out Dictionary<Type, StorageFullWatch> watches))
		{
			watches = new Dictionary<Type, StorageFullWatch>();
			Watches[faction] = watches;
		}
		Ressource carried = (labor.recepteur != null) ? labor.recepteur.FirstResource() : null;
		Type key = (carried != null) ? carried.GetType() : typeof(Ressource);
		if (!watches.TryGetValue(key, out StorageFullWatch watch))
		{
			watch = new StorageFullWatch();
			watches[key] = watch;
		}
		if (!watch.Record(UnityEngine.Time.time, _failures.Value, _window.Value, _cooldown.Value))
		{
			return;
		}
		string what = (carried != null) ? StockpileFilter.NameOf(carried) : null;
		string text = "stockpiles are full" + ((what != null) ? " for " + what.ToLowerInvariant() : string.Empty) + ", workers cannot store what they carry. Build more stockpiles or empty some.";
		Plugin.Log.LogInfo("StorageFullWarning: " + faction.name + ": " + text);
		Tell(faction, text);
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
