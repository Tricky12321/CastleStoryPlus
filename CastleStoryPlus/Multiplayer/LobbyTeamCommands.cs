using System.Collections.Generic;
using Brix.Network;
using CastleStoryPlus.Core;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// Lobby chat commands for the teams: the host's /teams puts every player into a team of his own, in the order of the
// lobby's list, and anyone's /team N moves himself into team N (0 to the number of the game's team slots, less one).
// The command and the idea are castle-story-multiplayer-plus's (MIT, see CREDITS.md); the game's own team buttons do
// the same one at a time. The team goes through the game's CmdSetTeam, so a loaded save's saved teams (SavedTeams) take
// it as the player's own choice.
[Feature(Features.LobbyTeamCommands, Features.LobbyTeamCommandsInfo)]
internal static class LobbyTeamCommands
{
	private static void Enable()
	{
		ChatCommands.OnLobby(Handle);
	}

	private static bool Handle(ChatCommand command, LobbyPlayer sender, bool senderIsHost)
	{
		if (!Plugin.IsEnabled(Features.LobbyTeamCommands) || (command.Kind != ChatCommandKind.Teams && command.Kind != ChatCommandKind.Team))
		{
			return false;
		}
		if (!command.Valid)
		{
			string how = (command.Kind == ChatCommandKind.Teams) ? "/teams takes no number." : "Wrong team number: /team N, N from 0 to " + (ChatCommands.TeamSlots - 1) + ".";
			sender.CallRpcServerNewChatMessage(ChatCommands.Colour(how));
			return true;
		}
		if (command.Kind == ChatCommandKind.Team)
		{
			Move(sender, command.Number);
			return true;
		}
		if (!senderIsHost)
		{
			sender.CallRpcServerNewChatMessage(ChatCommands.Colour(sender.playerName + " has no rights to issue this command!"));
			return true;
		}
		List<LobbyPlayer> players = new List<LobbyPlayer>(UNetManager.instance.LobbyPlayerList);
		int[] teams = ChatCommandRules.Spread(players.Count, ChatCommands.TeamSlots);
		for (int i = 0; i < players.Count; i++)
		{
			Move(players[i], teams[i]);
		}
		return true;
	}

	private static void Move(LobbyPlayer player, int team)
	{
		player.CmdSetTeam(team);
		player.CallRpcServerNewChatMessage(ChatCommands.Colour(player.playerName + " has changed team to " + team + "."));
	}
}
