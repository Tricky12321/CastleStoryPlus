using System;
using Brix.Engine;
using Brix.Network;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Horde;

// The host's co-op Invasion settings (HordeSettings) for every player. The host chooses them in the lobby (HordeLobby)
// and they are written back to its config; they are sent to the other players (message 201) when they change and
// every few seconds, so a player who joins later gets them as well, and they are in place before the map loads. A
// client's HordeSettings.Current* are the host's; the host and a single player use their own config. The payload
// starts with a marker that names its layout (HordeRules.Marker): a host of another version of the mod is ignored and
// the log says so once, instead of its numbers being read as other settings. The army size (ArmySize, #294) rides in
// free bits of the payload's switch field: an older client reads only the bits it knows, so no new message is needed,
// and a client needs it only to show the host's choice (the host applies it to the world, the limit reaches the clients
// with the game's rules, BricktronCapSync).
[Feature(Features.HordeLobby, Features.HordeLobbyInfo)]
internal static class HordeSync
{
	// The game's own messages end at 63; ModMessages gives the mod's numbers an ignoring handler on every client.
	private const short SyncMessage = 201;

	private const float BroadcastSeconds = 3f;

	private static NetworkClient _client;

	private static bool _received;

	private static bool _warnedLayout;

	private static float _nextBroadcast;

	private static string _sent = string.Empty;

	private sealed class HordeNetMessage : MessageBase
	{
		public int[] Values = new int[0];

		public override void Serialize(NetworkWriter writer)
		{
			writer.WritePackedUInt32((uint)Values.Length);
			foreach (int value in Values)
			{
				writer.WritePackedUInt32((uint)Mathf.Max(0, value));
			}
		}

		public override void Deserialize(NetworkReader reader)
		{
			int count = (int)reader.ReadPackedUInt32();
			// Bounded, so a message of another layout cannot make a huge array.
			Values = new int[Mathf.Min(count, 64)];
			for (int i = 0; i < count; i++)
			{
				int value = (int)reader.ReadPackedUInt32();
				if (i < Values.Length)
				{
					Values[i] = value;
				}
			}
		}
	}

	private static void Enable()
	{
		Plugin.Root.AddComponent<HordeSyncDriver>();
		// The host sends once more as the map is ready, whatever the timer says.
		GameSession.OnLevelReady(() => _nextBroadcast = 0f);
	}

	// A client of a multiplayer game: it shows and uses the host's values.
	private static bool IsClient => !NetworkServer.active && UNetManager.instance != null && UNetManager.instance.LocalNetworkClient != null;

	// Whether this player chooses the values: single player, or the host. A client shows the host's.
	internal static bool CanChoose => NetworkServer.active || !IsClient;

	// Host or single player: the lobby's change, saved in the config; the values every machine uses follow at once.
	internal static void Changed()
	{
		HordeSettings.ResetToLocal();
		_nextBroadcast = 0f;
		// A change made outside the lobby's rows (DevTools, the old panel) shows in them too.
		UI.NativeLobbyRows.RefreshOpen();
		Plugin.Log.LogInfo("HordeLobby: crystals together " + HordeSettings.CurrentCrystalsTogether + ", shared storage " + HordeSettings.CurrentSharedStorage + ", strength " + HordeSettings.CurrentStrengthMultiplier + "x + " + HordeSettings.CurrentPerPlayerStrength + " per player, separate colours " + HordeSettings.CurrentSeparateColours + ", shared buildings " + HordeSettings.CurrentSharedBuildings + ", army size x" + HordeSettings.CurrentArmySize);
	}

	internal static void Update()
	{
		SharedStorage.Watch();
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null)
		{
			_client = null;
		}
		else if (client != _client)
		{
			_client = client;
			if (client.handlers.ContainsKey(SyncMessage))
			{
				client.UnregisterHandler(SyncMessage);
			}
			client.RegisterHandler(SyncMessage, Multiplayer.ModMessages.Guard("HordeLobby", Received));
		}
		if (IsClient)
		{
			// Until the host's values arrive (a few seconds after joining at most) the defaults stand in.
			if (!_received)
			{
				HordeSettings.ResetToDefaults();
			}
			return;
		}
		// Host, single player, or no game: the own config. A client that left starts afresh with the next host.
		_received = false;
		_warnedLayout = false;
		HordeSettings.ResetToLocal();
		if (NetworkServer.active && Neo.IsMultiplayer)
		{
			int[] payload = HordeRules.Pack(HordeSettings.CurrentCrystalsTogether, HordeSettings.CurrentSharedStorage, HordeSettings.CurrentStrengthMultiplier, HordeSettings.CurrentSeparateColours, HordeSettings.CurrentPerPlayerStrength, HordeSettings.OptedOutFactions, HordeSettings.CurrentSharedBuildings, HordeSettings.CurrentArmySize);
			string key = string.Join(",", payload);
			if (key != _sent || Time.unscaledTime >= _nextBroadcast)
			{
				_sent = key;
				_nextBroadcast = Time.unscaledTime + BroadcastSeconds;
				NetworkServer.SendToAll(SyncMessage, new HordeNetMessage { Values = payload });
			}
		}
	}

	private static void Received(NetworkMessage netMsg)
	{
		HordeNetMessage message = netMsg.ReadMessage<HordeNetMessage>();
		if (NetworkServer.active)
		{
			return;
		}
		if (!HordeRules.Unpack(message.Values, out bool crystals, out bool storage, out float strength, out bool separate, out float perPlayer, out int[] optedOut, out bool buildings, out int armySize))
		{
			if (!_warnedLayout)
			{
				_warnedLayout = true;
				Plugin.Log.LogWarning("HordeLobby: the host's Invasion settings are of another version of the mod and are ignored (this is " + Plugin.Version + "); every player needs the same version");
			}
			return;
		}
		bool changed = !_received || crystals != HordeSettings.CurrentCrystalsTogether || storage != HordeSettings.CurrentSharedStorage || Math.Abs(strength - HordeSettings.CurrentStrengthMultiplier) > 0.001f || separate != HordeSettings.CurrentSeparateColours || Math.Abs(perPlayer - HordeSettings.CurrentPerPlayerStrength) > 0.001f || buildings != HordeSettings.CurrentSharedBuildings || armySize != HordeSettings.CurrentArmySize;
		if (changed)
		{
			Plugin.Log.LogInfo("HordeLobby: the host's Invasion settings: crystals together " + crystals + ", shared storage " + storage + ", strength " + strength + "x + " + perPlayer + " per player, separate colours " + separate + ", shared buildings " + buildings + ", army size x" + armySize);
		}
		_received = true;
		HordeSettings.CurrentCrystalsTogether = crystals;
		HordeSettings.CurrentSharedStorage = storage;
		HordeSettings.CurrentStrengthMultiplier = strength;
		HordeSettings.CurrentSeparateColours = separate;
		HordeSettings.CurrentPerPlayerStrength = perPlayer;
		HordeSettings.CurrentSharedBuildings = buildings;
		HordeSettings.CurrentArmySize = armySize;
		// The host's list of players that keep their storage to themselves; the stock counters follow it.
		if (!HordeSettings.OptedOutFactions.SetEquals(optedOut))
		{
			HordeSettings.OptedOutFactions.Clear();
			HordeSettings.OptedOutFactions.UnionWith(optedOut);
			SharedStorage.RefreshCounters();
		}
		if (changed)
		{
			// The lobby's rows show the host's new values (the game draws them again only on its own signals).
			UI.NativeLobbyRows.RefreshOpen();
		}
	}
}

internal sealed class HordeSyncDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			HordeSync.Update();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("HordeLobby: " + ex.Message);
		}
	}
}
