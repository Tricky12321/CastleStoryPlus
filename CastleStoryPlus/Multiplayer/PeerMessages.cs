using System;
using System.Collections.Generic;
using Brix.Network;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// Which of the mod's messages each other player can read (MessageVersionRules), so a message of a newer release never
// reaches an older player: a message with no handler there makes its network layer throw the rest of the packet away,
// the game's own messages with it, and the players' games drift apart.
// - The host says its last message number in its message 207 (EditionCheck); a client sends the host a message only when
//   the host said a number at or above it (HostKnows). A host that sent its edition but no number is an older release,
//   judged by its version (MessageVersionRules.HostLast); a host that sent no message 207 with its edition (vanilla, a
//   release before 0.10.0, or before its first one arrived) is sent none of the mod's messages.
// - A client answers that by saying its own version and last number to the host (message 224), once per connection and
//   only to a host that said its number (an older host has no handler for 224). The host keeps the number per
//   connection and sends its messages through Send/SendToAll, which leave out a connection that does not know the
//   message; a client that said nothing is taken for an older one. The host's own client knows every message.
[Feature]
internal static class PeerMessages
{
	internal const short Message = 224;

	// The last message number per connection of the host's clients.
	private static readonly Dictionary<NetworkConnection, int> Lasts = new Dictionary<NetworkConnection, int>();

	private static bool _server;

	// The client that told its host, and the host's last number as that client was told.
	private static NetworkClient _told;

	private static NetworkClient _hostClient;

	private static int _hostLast;

	private sealed class LastNetMessage : MessageBase
	{
		public string Version = string.Empty;

		public int Last;

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write(Version ?? string.Empty);
			writer.WritePackedUInt32((uint)Math.Max(0, Last));
		}

		public override void Deserialize(NetworkReader reader)
		{
			Version = reader.ReadString();
			Last = (int)reader.ReadPackedUInt32();
		}
	}

	private static void Enable()
	{
		Plugin.Root.AddComponent<PeerMessagesDriver>();
	}

	// A client, from the host's message 207: the host's version and last message number (0: the host did not say it).
	internal static void HostSaid(NetworkClient client, string version, int last)
	{
		_hostClient = client;
		_hostLast = MessageVersionRules.HostLast(version, last);
		TellHost();
	}

	// A client: says its version and last number to a host that reads it, once per connection (again on the next update
	// when the send failed).
	private static void TellHost()
	{
		NetworkClient client = _hostClient;
		if (client == null || _hostLast < Message || client == _told || !client.isConnected)
		{
			return;
		}
		try
		{
			if (client.Send(Message, new LastNetMessage { Version = Plugin.Version, Last = ModMessageRange.Last }))
			{
				_told = client;
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("PeerMessages: could not tell the host: " + ex.Message);
		}
	}

	// A client: whether its host has a handler for the message (false before the host's first message 207 and for a host
	// that sends none; for an older host, what its release reads). The host itself reads every message of this release.
	internal static bool HostKnows(short message)
	{
		if (NetworkServer.active)
		{
			return MessageVersionRules.IsMods(message);
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		return MessageVersionRules.HostKnows(client != null && client == _hostClient, _hostLast, message);
	}

	// The host: whether the connection's player has a handler for the message.
	internal static bool Knows(NetworkConnection connection, short message)
	{
		if (connection == null)
		{
			return false;
		}
		// The host's own client (a local connection) is this release.
		if (connection.hostId == -1)
		{
			return MessageVersionRules.Knows(ModMessageRange.Last, message);
		}
		Lasts.TryGetValue(connection, out int last);
		return MessageVersionRules.Knows(last, message);
	}

	// The host: the message to one player, if that player can read it. True when sent.
	internal static bool Send(NetworkConnection connection, short message, MessageBase body)
	{
		if (!Knows(connection, message) || !connection.isConnected)
		{
			return false;
		}
		connection.Send(message, body);
		return true;
	}

	// The host: the message to every player that can read it.
	internal static void SendToAll(short message, MessageBase body)
	{
		foreach (NetworkConnection connection in NetworkServer.connections)
		{
			if (connection != null)
			{
				Send(connection, message, body);
			}
		}
	}

	internal static void Update()
	{
		if (!NetworkServer.active)
		{
			if (_server)
			{
				_server = false;
				Lasts.Clear();
			}
			TellHost();
			return;
		}
		if (!_server)
		{
			_server = true;
			NetworkServer.RegisterHandler(Message, ModMessages.Guard("PeerMessages", Received));
		}
		if (Lasts.Count > 0 && Time.frameCount % 120 == 0)
		{
			List<NetworkConnection> gone = null;
			foreach (NetworkConnection connection in Lasts.Keys)
			{
				if (!connection.isConnected || !NetworkServer.connections.Contains(connection))
				{
					(gone ?? (gone = new List<NetworkConnection>())).Add(connection);
				}
			}
			if (gone != null)
			{
				foreach (NetworkConnection connection in gone)
				{
					Lasts.Remove(connection);
				}
			}
		}
	}

	private static void Received(NetworkMessage netMsg)
	{
		LastNetMessage message = netMsg.ReadMessage<LastNetMessage>();
		if (netMsg.conn == null)
		{
			return;
		}
		Lasts[netMsg.conn] = message.Last;
		Plugin.Log.LogInfo("PeerMessages: connection " + netMsg.conn.connectionId + " has " + Plugin.Name + " " + message.Version + " (mod messages up to " + message.Last + ")");
	}
}

internal sealed class PeerMessagesDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			PeerMessages.Update();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("PeerMessages: " + ex.Message);
		}
	}
}
