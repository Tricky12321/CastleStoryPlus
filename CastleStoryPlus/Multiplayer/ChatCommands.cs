using System;
using System.Collections.Generic;
using Brix.Engine;
using Brix.Game;
using Brix.Game.Rules;
using Brix.Network;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// The slash commands of the chat, in the lobby and in a game (/teams, /team N, /kick NAME, /pause, /stats). The game
// carries a chat message to the host as a command (LobbyPlayer.CmdSendChatMessage in the lobby, User.CmdSendChatMessage
// in a game), which runs on the host: this reads the message there. A message that is a command one of the features
// below handles is not sent on to the other players (the game's own body is skipped); one that no feature handles (its
// switch is off, or it is not a command) goes on as an ordinary message. Features register their handler in Enable().
internal static class ChatCommands
{
	// A game command: true when handled. senderIsHost: the sender is the host's own player.
	internal delegate bool GameHandler(ChatCommand command, User sender, bool senderIsHost);

	internal delegate bool LobbyHandler(ChatCommand command, LobbyPlayer sender, bool senderIsHost);

	private static readonly List<GameHandler> GameHandlers = new List<GameHandler>();

	private static readonly List<LobbyHandler> LobbyHandlers = new List<LobbyHandler>();

	internal static void OnGame(GameHandler handler)
	{
		if (!GameHandlers.Contains(handler))
		{
			GameHandlers.Add(handler);
		}
	}

	internal static void OnLobby(LobbyHandler handler)
	{
		if (!LobbyHandlers.Contains(handler))
		{
			LobbyHandlers.Add(handler);
		}
	}

	// The number of teams the game being set up has (the lobby's team numbers run from 0 up to it).
	internal static int TeamSlots
	{
		get { return Math.Max(1, (GameParam.CurrentTeamInfos != null) ? GameParam.CurrentTeamInfos.Length : 4); }
	}

	// The text of a line the host sends to everyone, in the game's chat colour.
	internal static string Colour(string text)
	{
		return "<color=#" + Brix.UI.Builder.Menu.BaseMenu.HexCastleYellow + ">" + text + "</color>";
	}

	// The host's answer to a lobby command, in the chat of the player who typed it only (the game's chat call goes to
	// every player): the same message the game's own call sends, to that player's connection.
	internal static void Reply(LobbyPlayer to, string text)
	{
		if (to == null)
		{
			return;
		}
		if (to.isLocalPlayer || to.connectionToClient == null)
		{
			Local(text);
			return;
		}
		NetworkIdentity identity = to.GetComponent<NetworkIdentity>();
		if (identity == null)
		{
			return;
		}
		NetworkWriter writer = new NetworkWriter();
		writer.StartMessage(2);
		writer.WritePackedUInt32((uint)LobbyPlayer.kRpcRpcServerNewChatMessage);
		writer.Write(identity.netId);
		writer.Write(Colour("Castle Story Plus: " + text));
		writer.FinishMessage();
		to.connectionToClient.SendWriter(writer, 0);
	}

	// The host's answer to a game command, in the chat of the player who typed it only: the game's chat call of the
	// host's own player, sent to that player's connection (shown as a line of the host's).
	internal static void Reply(User to, string text)
	{
		if (to == null)
		{
			return;
		}
		User host = User.LocalUser;
		if (to == host || to.connectionToClient == null)
		{
			Local(text);
			return;
		}
		NetworkIdentity identity = (host != null) ? host.GetComponent<NetworkIdentity>() : null;
		if (identity == null)
		{
			return;
		}
		NetworkWriter writer = new NetworkWriter();
		writer.StartMessage(2);
		writer.WritePackedUInt32((uint)User.kRpcRpcNewChatMessage);
		writer.Write(identity.netId);
		writer.Write(host.gameObject);
		writer.Write(Colour("Castle Story Plus: " + text));
		writer.FinishMessage();
		to.connectionToClient.SendWriter(writer, 0);
	}

	// A line only this player's own chat shows (the host's reply to itself).
	internal static void Local(string text)
	{
		GameSignals.Invoke(UNetManager.LobbyNewChatMessage, "Castle Story Plus: " + text);
	}

	internal static bool RunGame(User sender, string message)
	{
		ChatCommand command = ChatCommandRules.Parse(message, TeamSlots);
		if (command.Kind == ChatCommandKind.None || !NetworkServer.active || sender == null)
		{
			return false;
		}
		bool host = sender == User.LocalUser;
		foreach (GameHandler handler in GameHandlers)
		{
			try
			{
				if (handler(command, sender, host))
				{
					return true;
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Chat command " + command.Kind + ": " + ex.Message);
				return true;
			}
		}
		return false;
	}

	internal static bool RunLobby(LobbyPlayer sender, string message)
	{
		ChatCommand command = ChatCommandRules.Parse(message, TeamSlots);
		if (command.Kind == ChatCommandKind.None || !NetworkServer.active || sender == null)
		{
			return false;
		}
		bool host = sender.isLocalPlayer;
		foreach (LobbyHandler handler in LobbyHandlers)
		{
			try
			{
				if (handler(command, sender, host))
				{
					return true;
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Lobby chat command " + command.Kind + ": " + ex.Message);
				return true;
			}
		}
		return false;
	}
}

[Feature]
[HarmonyPatch(typeof(User), nameof(User.CmdSendChatMessage))]
internal static class GameChatCommandPatch
{
	// False: the message was a command that was handled, so the game does not send it on.
	private static bool Prefix(User __instance, string message)
	{
		return !ChatCommands.RunGame(__instance, message);
	}
}

[Feature]
[HarmonyPatch(typeof(LobbyPlayer), nameof(LobbyPlayer.CmdSendChatMessage))]
internal static class LobbyChatCommandPatch
{
	private static bool Prefix(LobbyPlayer __instance, string message)
	{
		return !ChatCommands.RunLobby(__instance, message);
	}
}
