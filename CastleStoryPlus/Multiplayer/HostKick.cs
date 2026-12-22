using System.Collections.Generic;
using Brix.Game;
using Brix.Network;
using CastleStoryPlus.Core;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// The host's chat command /kick NAME, in the lobby and in a game: it puts the player out of the game (the name may be
// a start or a part of it, any case). When several fit (two players of one name too) none is kicked and the host is
// shown each with a number, which /kick #N takes. The lobby uses the game's own kick; in a game the
// player's connection is closed by the host. Only the host's own player can use it. Better Than Castle has a kick
// button in its connection list (see CREDITS.md); the chat command needs no window of its own.
[Feature(Features.HostKick, Features.HostKickInfo)]
internal static class HostKick
{
	private static void Enable()
	{
		ChatCommands.OnLobby(Lobby);
		ChatCommands.OnGame(Game);
	}

	private static bool Lobby(ChatCommand command, LobbyPlayer sender, bool senderIsHost)
	{
		if (!Plugin.IsEnabled(Features.HostKick) || command.Kind != ChatCommandKind.Kick)
		{
			return false;
		}
		if (!senderIsHost || !command.Valid)
		{
			ChatCommands.Reply(sender, senderIsHost ? "/kick needs a name." : sender.playerName + " has no rights to issue this command!");
			return true;
		}
		List<LobbyPlayer> others = new List<LobbyPlayer>();
		List<string> names = new List<string>();
		foreach (LobbyPlayer player in UNetManager.instance.LobbyPlayerList)
		{
			if (player != null && player != sender)
			{
				others.Add(player);
				names.Add(player.playerName);
			}
		}
		List<int> fitting = ChatCommandRules.Fitting(names, command.Argument);
		if (fitting.Count != 1)
		{
			ChatCommands.Reply(sender, Why(names, fitting, command.Argument));
			return true;
		}
		UNetManager.instance.KickPlayer(others[fitting[0]]);
		return true;
	}

	private static bool Game(ChatCommand command, User sender, bool senderIsHost)
	{
		if (!Plugin.IsEnabled(Features.HostKick) || command.Kind != ChatCommandKind.Kick)
		{
			return false;
		}
		if (!senderIsHost)
		{
			// Said to nobody else: a player's /kick does nothing and is not shown to the others; the player is told why.
			ChatCommands.Reply(sender, "Only the host can kick a player.");
			return true;
		}
		if (!command.Valid)
		{
			ChatCommands.Local("/kick needs a name.");
			return true;
		}
		List<User> others = new List<User>();
		List<string> names = new List<string>();
		foreach (User user in UNetManager.instance.UserList)
		{
			if (user != null && user != sender && user.connectionToClient != null)
			{
				others.Add(user);
				names.Add(user.ScreenName);
			}
		}
		List<int> fitting = ChatCommandRules.Fitting(names, command.Argument);
		if (fitting.Count != 1)
		{
			ChatCommands.Local(Why(names, fitting, command.Argument));
			return true;
		}
		User target = others[fitting[0]];
		string name = target.ScreenName;
		sender.CallRpcNewChatMessage(sender.gameObject, ChatCommands.Colour(name + " was kicked from the game."));
		UNetManager.instance.SafeDisconnectConnection(target.connectionToClient);
		return true;
	}

	private static string Why(List<string> names, List<int> fitting, string typed)
	{
		return (fitting.Count > 1) ? ChatCommandRules.Several(names, fitting, typed) : "No player \"" + typed + "\".";
	}
}
