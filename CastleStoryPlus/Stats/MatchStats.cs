using System;
using System.Collections.Generic;
using Brix.Engine;
using Brix.External.Signals;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.GameUi;
using CastleStoryPlus.Multiplayer;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Stats;

// The match's numbers for each player's team: enemies killed, bricktrons lost, trees and plants harvested, ground
// dug, blocks and buildings built, orders crafted (not market trades), and the waves survived. Cheap counters
// (MatchTally): the hooks below add to them on the host, where the game's logic runs, and nothing is kept per
// object. The host's counters go to a player when he asks (the panel in the in-game menu asks every two seconds while
// it is open, /stats in the chat asks once and prints the table) and to everyone when the game is won or lost; a
// player's game shows the last table it got. The counters and the idea are Better Than Castle's match statistics
// (see CREDITS.md), kept to what is cheap to count. The waves survived come from the game's own count, which every
// player has (WaveWarning reports it), so they need that feature on. The counters are not kept in a save: a loaded game
// (also a multiplayer one) starts counting from zero when its level is ready, and the panel's button says so.
[Feature(Features.MatchStats, Features.MatchStatsInfo)]
internal static class MatchStats
{
	internal const short Message = 220;

	private sealed class StatsMessage : MessageBase
	{
		// A reply (the host's table) or a request (a client asks for it).
		public bool Reply;

		// The receiver prints the table in its chat.
		public bool Print;

		public string Text = string.Empty;

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write(Reply);
			writer.Write(Print);
			writer.Write(Text);
		}

		public override void Deserialize(NetworkReader reader)
		{
			Reply = reader.ReadBoolean();
			Print = reader.ReadBoolean();
			Text = reader.ReadString();
		}
	}

	// The host's own counters; on a client they hold the waves and what the host last sent.
	private static readonly MatchTally Tally = new MatchTally();

	private static NetworkClient _client;

	private static bool _serverHandler;

	private static SignalConnection? _won;

	private static SignalConnection? _lost;

	private static void Enable()
	{
		ChatCommands.OnGame(Command);
		GameSession.OnLevelReady(LevelReady);
		GameSession.OnLeave(Clear);
		GameMenuItems.Extend(MatchStatsPanel.Build);
		Plugin.Root.AddComponent<MatchStatsDriver>();
	}

	private static void Clear()
	{
		Tally.Clear();
		MatchStatsHarvestPatch.ForgetGoals();
		_client = null;
		_serverHandler = false;
		Disconnect();
	}

	private static void Disconnect()
	{
		if (_won != null)
		{
			_won.Value.Disconnect();
			_won = null;
		}
		if (_lost != null)
		{
			_lost.Value.Disconnect();
			_lost = null;
		}
	}

	private static void LevelReady()
	{
		Clear();
		_won = GameSignals.Connect(StatsTracker.OnGameWon, () => Ended(true));
		_lost = GameSignals.Connect(StatsTracker.OnGameLost, () => Ended(false));
	}

	// ---- counting (host)

	private static bool Counting(Faction team)
	{
		return team != null && !team.isAI && NetworkServer.active && Plugin.IsEnabled(Features.MatchStats);
	}

	internal static void Count(Faction team, int kind, int amount = 1)
	{
		if (Counting(team))
		{
			Tally.Add(team.ID, kind, amount);
		}
	}

	// An enemy was killed by a unit of the team (SoulsToCrystal knows the killer).
	internal static void Killed(Labor victim, Faction killer)
	{
		if (victim != null && victim.faction != null && victim.faction.isAI)
		{
			Count(killer, StatKind.Kills);
		}
	}

	// Every player: the game's count of waves survived.
	internal static void WavesSurvived(int waves)
	{
		if (Plugin.IsEnabled(Features.MatchStats))
		{
			Tally.NoteWaves(waves);
		}
	}

	// ---- telling

	// The table as the player should read it now: the host's own counters, or the last the host sent (a client).
	internal static string Text()
	{
		if (NetworkServer.active)
		{
			Names();
		}
		return Tally.TeamCount == 0 && Tally.Waves == 0 ? "Nothing counted yet." : Tally.Format();
	}

	private static void Names()
	{
		try
		{
			foreach (User user in UNetManager.instance.UserList)
			{
				if (user != null && user.faction != null && !user.faction.isAI)
				{
					Tally.SetName(user.faction.ID, user.ScreenName);
				}
			}
			if (User.LocalUser != null && User.LocalUser.faction != null)
			{
				Tally.SetName(User.LocalUser.faction.ID, User.LocalUser.ScreenName);
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("MatchStats: names: " + ex.Message);
		}
	}

	// A client asks the host for the table (a host has it already).
	internal static void Ask(bool print)
	{
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (NetworkServer.active || client == null || !client.isConnected || !PeerMessages.HostKnows(Message))
		{
			return;
		}
		Register(client);
		client.Send(Message, new StatsMessage { Reply = false, Print = print });
	}

	private static void Register(NetworkClient client)
	{
		if (client == _client)
		{
			return;
		}
		_client = client;
		if (client.handlers.ContainsKey(Message))
		{
			client.UnregisterHandler(Message);
		}
		client.RegisterHandler(Message, ModMessages.Guard("MatchStats", ClientReceived));
	}

	// Called while a game runs in multiplayer so the handlers are in before the first message.
	internal static void EnsureHandlers()
	{
		if (NetworkServer.active)
		{
			if (!_serverHandler)
			{
				_serverHandler = true;
				NetworkServer.RegisterHandler(Message, ModMessages.Guard("MatchStats", HostReceived));
			}
		}
		else if (Neo.IsMultiplayer)
		{
			NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
			if (client != null && client.isConnected)
			{
				Register(client);
			}
		}
	}

	private static void HostReceived(NetworkMessage netMsg)
	{
		StatsMessage message = netMsg.ReadMessage<StatsMessage>();
		if (!NetworkServer.active || message.Reply)
		{
			return;
		}
		Names();
		PeerMessages.Send(netMsg.conn, Message, new StatsMessage { Reply = true, Print = message.Print, Text = Tally.Serialize() });
	}

	private static void ClientReceived(NetworkMessage netMsg)
	{
		StatsMessage message = netMsg.ReadMessage<StatsMessage>();
		if (NetworkServer.active || !message.Reply || !MatchTally.TryParse(message.Text, out MatchTally received))
		{
			return;
		}
		int waves = Math.Max(received.Waves, Tally.Waves);
		Tally.Clear();
		foreach (int team in received.Teams)
		{
			Tally.SetName(team, received.NameOf(team));
			for (int kind = 0; kind < StatKind.Count; kind++)
			{
				Tally.Add(team, kind, received.Get(team, kind));
			}
		}
		Tally.NoteWaves(waves);
		if (message.Print)
		{
			Print();
		}
	}

	private static void Print()
	{
		foreach (string line in Text().Split('\n'))
		{
			ChatCommands.Local(line);
		}
	}

	// The game was won or lost: every player gets the final table (the host sends it, and each one prints it).
	private static void Ended(bool won)
	{
		try
		{
			if (!Plugin.IsEnabled(Features.MatchStats) || !NetworkServer.active)
			{
				return;
			}
			Names();
			Plugin.Log.LogInfo("MatchStats (" + (won ? "won" : "lost") + "): " + Tally.Serialize());
			if (Neo.IsMultiplayer)
			{
				PeerMessages.SendToAll(Message, new StatsMessage { Reply = true, Print = true, Text = Tally.Serialize() });
			}
			ChatCommands.Local(won ? "The game is won. The match:" : "The game is lost. The match:");
			Print();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("MatchStats: end: " + ex.Message);
		}
	}

	// The chat command /stats: the table is printed to the player who asked (not sent to the others).
	private static bool Command(ChatCommand command, User sender, bool senderIsHost)
	{
		if (!Plugin.IsEnabled(Features.MatchStats) || command.Kind != ChatCommandKind.Stats)
		{
			return false;
		}
		if (senderIsHost)
		{
			Print();
		}
		else if (sender.connectionToClient != null)
		{
			Names();
			PeerMessages.Send(sender.connectionToClient, Message, new StatsMessage { Reply = true, Print = true, Text = Tally.Serialize() });
		}
		return true;
	}
}

// What the hooks of the game's code add to the counters (host side).
[Feature(Features.MatchStats, Features.MatchStatsInfo)]
[HarmonyPatch(typeof(Corpse), nameof(Corpse.Spawn))]
internal static class MatchStatsLostPatch
{
	// A bricktron of a player's team died.
	private static void Postfix(GameObject original)
	{
		try
		{
			Labor labor = (original != null) ? original.GetComponent<Labor>() : null;
			if (labor != null)
			{
				MatchStats.Count(labor.faction, StatKind.Lost);
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("MatchStats: lost: " + ex.Message);
		}
	}
}

[Feature(Features.MatchStats, Features.MatchStatsInfo)]
[HarmonyPatch(typeof(StatsTracker), nameof(StatsTracker.DugVoxel))]
internal static class MatchStatsDugPatch
{
	private static void Prefix(GameObject murderer)
	{
		if (murderer != null)
		{
			MatchStats.Count(Faction.GetFaction(murderer), StatKind.Dug);
		}
	}
}

[Feature(Features.MatchStats, Features.MatchStatsInfo)]
[HarmonyPatch(typeof(Blueprint), nameof(Blueprint.MorphToObject))]
internal static class MatchStatsBuiltPatch
{
	private static void Postfix(Blueprint __instance, GameObject __result)
	{
		try
		{
			if (__result != null && !__instance.IsAnti)
			{
				MatchStats.Count(Faction.GetFaction(__instance.gameObject), StatKind.Built);
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("MatchStats: built: " + ex.Message);
		}
	}
}

// A finished order of a workshop (not a trade at a market, not a research).
[Feature(Features.MatchStats, Features.MatchStatsInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.FinishRecipe))]
internal static class MatchStatsCraftedPatch
{
	private static void Prefix(CraftingLabor __instance)
	{
		try
		{
			if (__instance != null && __instance.GetComponent<Market.MarketStation>() == null && __instance.GetComponent<Upgrades.UpgradeStation>() == null)
			{
				MatchStats.Count(Faction.GetFaction(__instance.gameObject), StatKind.Crafted);
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("MatchStats: crafted: " + ex.Message);
		}
	}
}

// A tree felled or a plant harvested: a worker's task that ended well.
[Feature(Features.MatchStats, Features.MatchStatsInfo)]
[HarmonyPatch(typeof(Goal), nameof(Goal.EndWork))]
internal static class MatchStatsHarvestPatch
{
	// When each tree or plant last counted (game seconds, by the goal object): several workers end work on the same one.
	private static readonly Dictionary<Goal, float> Counted = new Dictionary<Goal, float>(new ReferenceComparer());

	// The goals of the game that ended are not kept alive by this list.
	internal static void ForgetGoals()
	{
		Counted.Clear();
	}

	private sealed class ReferenceComparer : IEqualityComparer<Goal>
	{
		public bool Equals(Goal a, Goal b)
		{
			return ReferenceEquals(a, b);
		}

		public int GetHashCode(Goal goal)
		{
			return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(goal);
		}
	}

	private static void Prefix(Goal __instance, Task work)
	{
		try
		{
			if (!NetworkServer.active || work == null || work.result != TaskResult.Succes || work.Status != TaskProgression.Finished)
			{
				return;
			}
			if (!(__instance is TreeGoal) && !(__instance is NatureHarvestGoal))
			{
				return;
			}
			Labor labor = work.Worker as Labor;
			if (labor != null && (!Counted.TryGetValue(__instance, out float last) || Time.time - last > 10f))
			{
				if (Counted.Count > 2000)
				{
					Counted.Clear();
				}
				Counted[__instance] = Time.time;
				MatchStats.Count(labor.faction, StatKind.Harvested);
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("MatchStats: harvest: " + ex.Message);
		}
	}
}
