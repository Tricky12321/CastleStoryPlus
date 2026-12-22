using System;
using System.Collections.Generic;
using Brix.Network;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// Data the mod keeps on a game object that a player of an older release would not read: a furnace's fuel, a workshop's
// "Auto queue" switch, a team's resource targets. Written into the object's own sync data (OnSerialize), it would sit in
// the one stream every player reads, and a player of another release would read past it or stop short of it and misread
// everything after it. So it travels in a message of its own (225), which goes only to players that have a handler for
// it (PeerMessages):
// - the host sends an object's data of a channel when a feature marks it changed (MarkDirty), a few times a second;
// - a client asks for every object's data when its level is ready (an empty message: the host answers that client), for a
//   player who joins a running game; and the host sends every object's data to every player once its own level is ready
//   (after the players' loading), for a game the players load together.
// A feature registers its channel in Enable(); data for an object the client does not have yet is kept and tried again
// for PendingSeconds (the object may be spawned a moment later).
[Feature]
internal static class ObjectExtras
{
	internal const short Message = 225;

	private const byte AskAll = 255;

	private const float SendSeconds = 0.25f;

	private const float PendingSeconds = 30f;

	// A channel and an object: the key of the changed objects (a struct of its own, compared without boxing).
	private struct Key : IEquatable<Key>
	{
		public byte Channel;

		public NetworkBehaviour Owner;

		public bool Equals(Key other)
		{
			return Channel == other.Channel && ReferenceEquals(Owner, other.Owner);
		}

		public override bool Equals(object obj)
		{
			return obj is Key other && Equals(other);
		}

		public override int GetHashCode()
		{
			return (Owner != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Owner) : 0) * 31 + Channel;
		}
	}

	private sealed class Pending
	{
		public ExtrasNetMessage Message;

		public float Until;
	}

	internal sealed class Channel
	{
		public byte Id;

		// The objects with data that is not the default (what a player who just came needs).
		public Func<IEnumerable<NetworkBehaviour>> All;

		public Action<NetworkBehaviour, NetworkWriter> Write;

		// The object the data is for (found by its network id), and the data.
		public Action<GameObject, NetworkReader> Read;
	}

	private sealed class ExtrasNetMessage : MessageBase
	{
		public byte Channel;

		public NetworkInstanceId Id;

		public byte[] Data = new byte[0];

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write(Channel);
			writer.Write(Id);
			writer.WriteBytesAndSize(Data, Data.Length);
		}

		public override void Deserialize(NetworkReader reader)
		{
			Channel = reader.ReadByte();
			Id = reader.ReadNetworkId();
			Data = reader.ReadBytesAndSize() ?? new byte[0];
		}
	}

	private static readonly Dictionary<byte, Channel> Channels = new Dictionary<byte, Channel>();

	private static readonly HashSet<Key> Dirty = new HashSet<Key>();

	private static readonly List<Key> Sending = new List<Key>();

	// A client: data for objects it did not have yet.
	private static readonly List<Pending> Waiting = new List<Pending>();

	private static bool _server;

	private static NetworkClient _client;

	private static bool _asked;

	private static bool _levelReady;

	private static float _next;

	private static bool _warnedRead;

	private static void Enable()
	{
		Plugin.Root.AddComponent<ObjectExtrasDriver>();
		GameSession.OnLevelReady(() =>
		{
			_levelReady = true;
			_asked = false;
			// The host's level is ready after its players loaded: everything goes to every player once.
			if (NetworkServer.active)
			{
				foreach (Channel channel in Channels.Values)
				{
					foreach (NetworkBehaviour owner in channel.All())
					{
						MarkDirty(channel.Id, owner);
					}
				}
			}
		});
		GameSession.OnLeave(() =>
		{
			_levelReady = false;
			Dirty.Clear();
			Waiting.Clear();
		});
	}

	internal static void Register(Channel channel)
	{
		Channels[channel.Id] = channel;
	}

	// Host: the object's data of the channel changed and goes to the players soon.
	internal static void MarkDirty(byte channel, NetworkBehaviour owner)
	{
		if (NetworkServer.active && owner != null)
		{
			Dirty.Add(new Key { Channel = channel, Owner = owner });
		}
	}

	internal static void Update()
	{
		if (NetworkServer.active)
		{
			if (!_server)
			{
				_server = true;
				NetworkServer.RegisterHandler(Message, ModMessages.Guard("ObjectExtras", HostReceived));
			}
			if (Dirty.Count > 0 && Time.unscaledTime >= _next)
			{
				_next = Time.unscaledTime + SendSeconds;
				Sending.Clear();
				Sending.AddRange(Dirty);
				Dirty.Clear();
				foreach (Key entry in Sending)
				{
					ExtrasNetMessage message = Make(entry.Channel, entry.Owner);
					if (message == null)
					{
						continue;
					}
					foreach (NetworkConnection connection in NetworkServer.connections)
					{
						// The host's own client shares the host's objects.
						if (connection != null && connection.hostId != -1)
						{
							PeerMessages.Send(connection, Message, message);
						}
					}
				}
				Sending.Clear();
			}
			return;
		}
		_server = false;
		Dirty.Clear();
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null || !client.isConnected)
		{
			_client = null;
			return;
		}
		if (client != _client)
		{
			_client = client;
			_asked = false;
			if (client.handlers.ContainsKey(Message))
			{
				client.UnregisterHandler(Message);
			}
			client.RegisterHandler(Message, ModMessages.Guard("ObjectExtras", ClientReceived));
		}
		if (Waiting.Count > 0)
		{
			RetryWaiting();
		}
		// Once per level, as soon as the host is known to read the request.
		if (!_asked && _levelReady && PeerMessages.HostKnows(Message))
		{
			_asked = true;
			client.Send(Message, new ExtrasNetMessage { Channel = AskAll });
		}
	}

	private static ExtrasNetMessage Make(byte channelId, NetworkBehaviour owner)
	{
		if (owner == null || !Channels.TryGetValue(channelId, out Channel channel))
		{
			return null;
		}
		NetworkWriter writer = new NetworkWriter();
		channel.Write(owner, writer);
		return new ExtrasNetMessage { Channel = channelId, Id = owner.netId, Data = writer.ToArray() };
	}

	// Host: a client asks for every object's data.
	private static void HostReceived(NetworkMessage netMsg)
	{
		ExtrasNetMessage message = netMsg.ReadMessage<ExtrasNetMessage>();
		if (message.Channel != AskAll || netMsg.conn == null)
		{
			return;
		}
		foreach (Channel channel in Channels.Values)
		{
			foreach (NetworkBehaviour owner in channel.All())
			{
				ExtrasNetMessage reply = Make(channel.Id, owner);
				if (reply != null)
				{
					PeerMessages.Send(netMsg.conn, Message, reply);
				}
			}
		}
	}

	private static void ClientReceived(NetworkMessage netMsg)
	{
		ExtrasNetMessage message = netMsg.ReadMessage<ExtrasNetMessage>();
		if (NetworkServer.active || !Channels.TryGetValue(message.Channel, out Channel channel))
		{
			return;
		}
		// A newer message for the same object replaces one still waiting.
		Waiting.RemoveAll((Pending pending) => pending.Message.Channel == message.Channel && pending.Message.Id == message.Id);
		if (!Apply(message))
		{
			Waiting.Add(new Pending { Message = message, Until = Time.unscaledTime + PendingSeconds });
		}
	}

	// The data on its object; false when the client does not have the object (yet). Data that cannot be read is dropped
	// (logged once), so it is not tried again every frame.
	private static bool Apply(ExtrasNetMessage message)
	{
		if (!Channels.TryGetValue(message.Channel, out Channel channel))
		{
			return true;
		}
		GameObject go = ClientScene.FindLocalObject(message.Id);
		if (go == null)
		{
			return false;
		}
		try
		{
			channel.Read(go, new NetworkReader(message.Data));
		}
		catch (Exception ex)
		{
			if (!_warnedRead)
			{
				_warnedRead = true;
				Plugin.Log.LogWarning("ObjectExtras: the data of channel " + message.Channel + " could not be read: " + ex.Message);
			}
		}
		return true;
	}

	private static void RetryWaiting()
	{
		float now = Time.unscaledTime;
		for (int i = Waiting.Count - 1; i >= 0; i--)
		{
			Pending pending = Waiting[i];
			if (now > pending.Until || Apply(pending.Message))
			{
				Waiting.RemoveAt(i);
			}
		}
	}
}

internal sealed class ObjectExtrasDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			ObjectExtras.Update();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("ObjectExtras: " + ex.Message);
		}
	}
}
