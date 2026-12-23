using System;
using System.Collections.Generic;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// The mod's network messages are numbered 200 to 227 (the game's own end at 63). A message that reaches a player with
// no handler for its number makes UNet stop reading the packet and throw the rest of it away, and other messages (the
// game's own among them) were in it. So every client gets a handler that ignores the message as soon as it connects
// (before the level loads), whatever features are on; a feature that wants its message registers its own handler
// after it, which replaces this one. The host gets the same for the messages a client sends to it.
[Feature]
internal static class ModMessages
{
	internal const short First = ModMessageRange.First;

	internal const short Last = ModMessageRange.Last;

	// A client's messages to the host (DesyncProtection, Sprint's command, the reset of all bricktrons, EditionCheck's
	// refusal, the system log's request for the team's bricktrons, a pause request, the "Share my storage" choice, the heartbeat, the match table request, the request
	// for the host's settings, the client's last message number, the request for the objects' extra data, the vote to skip
	// to the next wave).
	private static readonly short[] ToHost = { 203, 212, 214, 215, 217, 219, 220, 221, 222, 223, 224, 225, 227 };

	private static NetworkClient _client;

	private static bool _server;

	private static void Enable()
	{
		Plugin.Root.AddComponent<ModMessagesDriver>();
	}

	internal static void Update()
	{
		NetworkClient client = (Brix.Network.UNetManager.instance != null) ? Brix.Network.UNetManager.instance.LocalNetworkClient : null;
		if (client == null)
		{
			_client = null;
		}
		else if (client != _client)
		{
			_client = client;
			for (short id = First; id <= Last; id++)
			{
				if (!client.handlers.ContainsKey(id))
				{
					client.RegisterHandler(id, Ignore);
				}
			}
		}
		if (!NetworkServer.active)
		{
			_server = false;
		}
		else if (!_server)
		{
			_server = true;
			foreach (short id in ToHost)
			{
				if (!NetworkServer.handlers.ContainsKey(id))
				{
					NetworkServer.RegisterHandler(id, Ignore);
				}
			}
		}
		// Message 207 (the host's edition and last message number, which every client waits for before it sends the host
		// anything of the mod's): its handler and the host's broadcast, whatever features are on.
		CheatGuard.Link();
	}

	private static void Ignore(NetworkMessage message)
	{
	}

	// The features whose handler has thrown, so the log says it once per feature.
	private static readonly HashSet<string> Thrown = new HashSet<string>();

	// A mod message's handler that cannot throw into UNet: an exception there makes UNet stop reading the packet, and the
	// messages after it in the same packet (the game's own among them) are lost. Logged once per feature.
	internal static NetworkMessageDelegate Guard(string feature, NetworkMessageDelegate handler)
	{
		return (NetworkMessage message) =>
		{
			try
			{
				handler(message);
			}
			catch (Exception ex)
			{
				if (Thrown.Add(feature))
				{
					Plugin.Log.LogWarning(feature + ": message " + ((message != null) ? message.msgType.ToString() : "?") + " could not be read: " + ex);
				}
			}
		};
	}
}

internal sealed class ModMessagesDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			ModMessages.Update();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("ModMessages: " + ex.Message);
		}
	}
}
