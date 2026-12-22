using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Engine;
using Brix.Game;
using Brix.Network;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// The state of the network link, from heartbeats. In a multiplayer game each player sends the host a small message every
// [Multiplayer] BeatSeconds (and the host sends one to everyone), on the real clock, so a game paused or slowed down
// still beats. A player who stops beating for [Multiplayer] SilentSeconds is named in the host's chat ("Dima has not
// answered for 9 s", then "Dima answers again"); a client says the same of the host. It does not drop anyone: it tells
// the host who to wait for, or to /kick (HostKick). The idea is Better Than Castle's network layer (see CREDITS.md);
// its transport tuning (a longer disconnect timeout) is not taken: the port's own transport already waits 10 seconds.
// Host and clients need the same release (a message a player has no handler for makes the network layer throw the rest
// of its packet away): a client sends only to a host of its release (EditionCheck).
[Feature(Features.NetworkWatch, Features.NetworkWatchInfo)]
internal sealed class NetworkWatch : MonoBehaviour
{
	internal const short Message = 223;

	private sealed class BeatMessage : MessageBase
	{
		public override void Serialize(NetworkWriter writer)
		{
		}

		public override void Deserialize(NetworkReader reader)
		{
		}
	}

	private static ConfigEntry<float> _beatSeconds;

	private static ConfigEntry<float> _silentSeconds;

	private static readonly Dictionary<int, PeerWatch> Clients = new Dictionary<int, PeerWatch>();

	private static readonly PeerWatch Host = new PeerWatch();

	private static readonly BeatMessage Beat = new BeatMessage();

	private static NetworkClient _client;

	private static bool _serverHandler;

	private static bool _inGame;

	private static float _nextBeat;

	private static void Enable()
	{
		_beatSeconds = Plugin.Cfg.Bind("Multiplayer", "BeatSeconds", 2f, new ConfigDescription("Seconds between the heartbeat messages of a multiplayer game.", new AcceptableValueRange<float>(0.5f, 10f)));
		_silentSeconds = Plugin.Cfg.Bind("Multiplayer", "SilentSeconds", 8f, new ConfigDescription("A player (or the host) that has sent no heartbeat for this many seconds is named in the chat.", new AcceptableValueRange<float>(3f, 120f)));
		GameSession.OnLevelReady(() =>
		{
			Reset();
			_inGame = Neo.IsMultiplayer;
		});
		GameSession.OnLeave(() =>
		{
			Reset();
			_inGame = false;
		});
		Plugin.Root.AddComponent<NetworkWatch>();
	}

	private static void Reset()
	{
		Clients.Clear();
		Host.Forget();
		_client = null;
		_serverHandler = false;
		_nextBeat = 0f;
	}

	private void Update()
	{
		if (!_inGame || !Neo.IsMultiplayer)
		{
			return;
		}
		try
		{
			Tick(Time.unscaledTime);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("NetworkWatch: " + ex.Message);
		}
	}

	private static void Tick(float now)
	{
		if (NetworkServer.active)
		{
			if (!_serverHandler)
			{
				_serverHandler = true;
				NetworkServer.RegisterHandler(Message, ModMessages.Guard("NetworkWatch", HostReceived));
			}
			if (now >= _nextBeat)
			{
				_nextBeat = now + _beatSeconds.Value;
				PeerMessages.SendToAll(Message, Beat);
			}
			DropLeft();
			foreach (KeyValuePair<int, PeerWatch> peer in Clients)
			{
				if (peer.Value.Check(now, _silentSeconds.Value) == PeerEvent.Silent)
				{
					ChatCommands.Local(NameOf(peer.Key) + " has not answered for " + Mathf.RoundToInt(peer.Value.SilentFor(now)) + " s.");
				}
			}
			return;
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null || !client.isConnected)
		{
			return;
		}
		if (client != _client)
		{
			_client = client;
			if (client.handlers.ContainsKey(Message))
			{
				client.UnregisterHandler(Message);
			}
			client.RegisterHandler(Message, ModMessages.Guard("NetworkWatch", ClientReceived));
		}
		if (now >= _nextBeat && PeerMessages.HostKnows(Message))
		{
			_nextBeat = now + _beatSeconds.Value;
			client.Send(Message, Beat);
		}
		if (Host.Check(now, _silentSeconds.Value) == PeerEvent.Silent)
		{
			ChatCommands.Local("The host has not answered for " + Mathf.RoundToInt(Host.SilentFor(now)) + " s.");
		}
	}

	// A player who left (the link is closed) is not waited for.
	private static void DropLeft()
	{
		List<int> left = null;
		foreach (int id in Clients.Keys)
		{
			NetworkConnection connection = (id >= 0 && id < NetworkServer.connections.Count) ? NetworkServer.connections[id] : null;
			if (connection == null || !connection.isConnected)
			{
				if (left == null)
				{
					left = new List<int>();
				}
				left.Add(id);
			}
		}
		if (left != null)
		{
			foreach (int id in left)
			{
				Clients.Remove(id);
			}
		}
	}

	// Host: a client's beat.
	private static void HostReceived(NetworkMessage netMsg)
	{
		int id = netMsg.conn.connectionId;
		if (!Clients.TryGetValue(id, out PeerWatch watch))
		{
			watch = new PeerWatch();
			Clients[id] = watch;
		}
		if (watch.Heard(Time.unscaledTime) == PeerEvent.Back)
		{
			ChatCommands.Local(NameOf(id) + " answers again.");
		}
	}

	// A client: the host's beat.
	private static void ClientReceived(NetworkMessage netMsg)
	{
		if (!NetworkServer.active && Host.Heard(Time.unscaledTime) == PeerEvent.Back)
		{
			ChatCommands.Local("The host answers again.");
		}
	}

	private static string NameOf(int connectionId)
	{
		try
		{
			foreach (User user in UNetManager.instance.UserList)
			{
				if (user != null && user.connectionToClient != null && user.connectionToClient.connectionId == connectionId)
				{
					return user.ScreenName;
				}
			}
		}
		catch (Exception)
		{
		}
		return "A player";
	}
}
