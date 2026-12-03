using Brix.Engine;
using Brix.Game;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Multiplayer;
using UnityEngine.Networking;

namespace CastleStoryPlus.Horde;

// "Share my storage" in the in-game settings sidebar: with shared storage on (the host's lobby setting), each player can
// keep their own stockpiles and weapon racks to themselves, whatever the setting says for the others. Off hides the
// player's stock from their allies' bricktrons and from the allies' stock counters (SharedStorage.Shares); the player's own
// bricktrons still use the allies' stock that is shared.
// The host keeps the list (HordeSettings.OptedOutFactions, by faction id): its own player's choice is set at once, a
// client's goes to the host as message 222 (the host judges by the sender's connection, so no one can speak for
// another), and the host sends the list to everyone with its other settings (HordeSync), so every machine's stock
// counters follow and a player who joins later gets it. A client sends only to a host of the same release (the message
// has no handler on another one: EditionCheck.HostSameRelease). The choice is for the game being played, not saved with
// the world or the config: a new game starts with everyone sharing.
// The toggle shows only with shared storage on and an allied player in the game.
[Feature(Features.SharedStorage, Features.SharedStorageInfo)]
internal static class StorageSharing
{
	private const short ShareMessage = 222;

	private static bool _warnedHost;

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
			_warnedHost = false;
		});
		GameSession.OnLevelReady(() =>
		{
			if (NetworkServer.active)
			{
				NetworkServer.UnregisterHandler(ShareMessage);
				NetworkServer.RegisterHandler(ShareMessage, Received);
			}
		});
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
				return;
			}
			NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
			if (client == null || !EditionCheck.HostSameRelease)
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
		if (team != null)
		{
			Set(team, message.Share);
		}
	}
}
