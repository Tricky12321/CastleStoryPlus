using System;
using System.Collections.Generic;
using Brix.Engine;
using Brix.Game;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Multiplayer;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Horde;

// "Share my storage" in the in-game settings sidebar: with shared storage on (the host's lobby setting), each player can
// keep their own stockpiles and weapon racks to themselves, whatever the setting says for the others. Off hides the
// player's stock from their allies' bricktrons and from the allies' stock counters (SharedStorage.Shares); the player's own
// bricktrons still use the allies' stock that is shared.
// The host keeps the list (HordeSettings.OptedOutFactions, by faction id): its own player's choice is set at once, a
// client's goes to the host as message 222 (the host judges by the sender's connection, so no one can speak for
// another), and the host sends the list to everyone with its other settings (HordeSync), so every machine's stock
// counters follow and a player who joins later gets it. A client sends only to a host that has a handler for the
// message (PeerMessages.HostKnows). The choice is for the game being played, not saved with
// the world or the config: a new game starts with everyone sharing. The host notes who kept a faction's storage (its
// own player, or a client's connection); when a client's connection goes and nobody else on that faction (another
// co-op player, or the host's own player) kept it, the faction shares again, so a player who later gets the same
// faction id starts sharing as everyone does.
// The toggle shows only with shared storage on and an allied player in the game.
[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
internal static class StorageSharing
{
	private const short ShareMessage = 222;

	private static bool _warnedHost;

	// The host: the faction id each client's connection keeps to itself, and the one the host's own player keeps (-1: none).
	private static readonly Dictionary<NetworkConnection, int> ByConnection = new Dictionary<NetworkConnection, int>();

	private static int _hostKeeps = -1;

	private static readonly List<NetworkConnection> Gone = new List<NetworkConnection>();

	private sealed class ShareNetMessage : MessageBase
	{
		public bool Share = true;

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write(Share);
		}

		public override void Deserialize(NetworkReader reader)
		{
			Share = reader.ReadBoolean();
		}
	}

	private static void Enable()
	{
		GameSession.OnLeave(() =>
		{
			HordeSettings.OptedOutFactions.Clear();
			ByConnection.Clear();
			_hostKeeps = -1;
			_warnedHost = false;
		});
		GameSession.OnLevelReady(() =>
		{
			if (NetworkServer.active)
			{
				NetworkServer.UnregisterHandler(ShareMessage);
				NetworkServer.RegisterHandler(ShareMessage, ModMessages.Guard("StorageSharing", Received));
			}
		});
		Plugin.Root.AddComponent<StorageSharingDriver>();
		GameUi.GameMenuItems.Extend((GameUi.GameMenuModel menu) =>
		{
			GameUi.UiSection section = menu.Settings.SectionAfter("settings", "sharedStorage", () => "Shared storage");
			section.Visible = () => Available;
			// The icon of the choice: the shared stockpile, or the same locked while this player keeps their storage to themselves.
			section.Add(new GameUi.UiRow
			{
				Id = "shareMyStorageIcon",
				Icon = () => CastleStoryPlus.UI.ModIcons.Get(Mine ? "shared-storage" : "share-my-storage-off", 32),
				Text = () => Mine ? "Allies use your storage" : "Your storage is kept to you"
			});
			section.Add(new GameUi.UiChoice
			{
				Id = "shareMyStorage",
				Label = () => "Share my storage",
				Options = new[] { "On", "Off" },
				Selected = () => Mine ? 0 : 1,
				Select = (int option) => Mine = option == 0
			});
		});
	}

	// The toggle is for a multiplayer game with shared storage on, with an allied player to share with.
	private static bool Available
	{
		get
		{
			User local = User.LocalUser;
			return Neo.IsMultiplayer && HordeSettings.CurrentSharedStorage && local != null && SharedStorage.HasAllyPlayer(local.faction);
		}
	}

	// Whether the local player shares their storage (the default).
	internal static bool Mine
	{
		get
		{
			User local = User.LocalUser;
			return local == null || local.faction == null || !HordeSettings.OptedOutFactions.Contains(local.faction.ID);
		}
		set
		{
			User local = User.LocalUser;
			if (local == null || local.faction == null || value == Mine)
			{
				return;
			}
			if (NetworkServer.active)
			{
				Set(local.faction, value);
				Note(null, local.faction.ID, value);
				return;
			}
			NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
			if (client == null || !PeerMessages.HostKnows(ShareMessage))
			{
				if (!_warnedHost)
				{
					_warnedHost = true;
					Plugin.Log.LogWarning("StorageSharing: the host does not have this release of the mod (or has not said which), so the choice cannot be sent to it");
				}
				return;
			}
			client.Send(ShareMessage, new ShareNetMessage { Share = value });
			// Shown at once; the host's list (HordeSync) confirms it a moment later, or puts it back.
			Set(local.faction, value);
		}
	}

	private static void Set(Faction faction, bool share)
	{
		bool changed = share ? HordeSettings.OptedOutFactions.Remove(faction.ID) : HordeSettings.OptedOutFactions.Add(faction.ID);
		if (changed)
		{
			Plugin.Log.LogInfo("StorageSharing: " + faction.name + " " + (share ? "shares" : "keeps") + " its storage");
			SharedStorage.RefreshCounters();
		}
	}

	// Host: a client's choice, for the sender's own team only.
	private static void Received(NetworkMessage netMsg)
	{
		ShareNetMessage message = netMsg.ReadMessage<ShareNetMessage>();
		Faction team = NetworkServer.active ? ConnectionTeams.TeamOf(netMsg.conn) : null;
		if (team == null)
		{
			return;
		}
		Set(team, message.Share);
		Note(netMsg.conn, team.ID, message.Share);
	}

	// The host: who keeps a faction's storage (connection null: the host's own player). A faction that shares again
	// shares for every player on it, so nobody is noted for it any more.
	private static void Note(NetworkConnection connection, int faction, bool share)
	{
		if (!share)
		{
			if (connection == null)
			{
				_hostKeeps = faction;
			}
			else
			{
				ByConnection[connection] = faction;
			}
			return;
		}
		if (_hostKeeps == faction)
		{
			_hostKeeps = -1;
		}
		foreach (KeyValuePair<NetworkConnection, int> pair in ByConnection)
		{
			if (pair.Value == faction)
			{
				Gone.Add(pair.Key);
			}
		}
		foreach (NetworkConnection gone in Gone)
		{
			ByConnection.Remove(gone);
		}
		Gone.Clear();
	}

	// The host, now and then: the choice of a client that is gone is taken off the list.
	internal static void HostTick()
	{
		if (ByConnection.Count == 0)
		{
			return;
		}
		if (!NetworkServer.active)
		{
			ByConnection.Clear();
			return;
		}
		foreach (KeyValuePair<NetworkConnection, int> pair in ByConnection)
		{
			if (!pair.Key.isConnected || !NetworkServer.connections.Contains(pair.Key))
			{
				Gone.Add(pair.Key);
			}
		}
		foreach (NetworkConnection connection in Gone)
		{
			int faction = ByConnection[connection];
			ByConnection.Remove(connection);
			// Another player on the faction (a co-op client, or the host's own player) still keeps it.
			if (faction == _hostKeeps || ByConnection.ContainsValue(faction))
			{
				continue;
			}
			if (HordeSettings.OptedOutFactions.Remove(faction))
			{
				Plugin.Log.LogInfo("StorageSharing: the player of faction " + faction + " left; its storage is shared again for whoever takes it");
				SharedStorage.RefreshCounters();
			}
		}
		Gone.Clear();
	}
}

internal sealed class StorageSharingDriver : MonoBehaviour
{
	private void Update()
	{
		if (Time.frameCount % 60 != 0)
		{
			return;
		}
		try
		{
			StorageSharing.HostTick();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("StorageSharing: " + ex.Message);
		}
	}
}
