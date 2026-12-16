using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Multiplayer;

internal enum ChatCommandKind
{
	// Not a command: an ordinary chat message.
	None,
	Teams,
	Team,
	Kick,
	Pause,
	Stats
}

internal struct ChatCommand
{
	internal ChatCommandKind Kind;

	// /team: the team number (valid when Valid).
	internal int Number;

	// /kick: the name typed.
	internal string Argument;

	// False for a command written wrong (a team number that is not a number or out of range, a /kick without a name).
	internal bool Valid;
}

// The chat commands of the lobby and the game (/teams, /team N, /kick NAME, /pause, /stats), read from a message and
// the names and teams they act on. Pure. /teams and /team are multiplayer-plus's (see CREDITS.md).
internal static class ChatCommandRules
{
	internal static ChatCommand Parse(string message, int teamSlots)
	{
		ChatCommand none = new ChatCommand { Kind = ChatCommandKind.None, Valid = true };
		if (string.IsNullOrEmpty(message) || message[0] != '/')
		{
			return none;
		}
		string text = message.Trim();
		int space = text.IndexOf(' ');
		string word = ((space < 0) ? text : text.Substring(0, space)).ToLowerInvariant();
		string rest = (space < 0) ? string.Empty : text.Substring(space + 1).Trim();
		switch (word)
		{
			case "/teams":
				return new ChatCommand { Kind = ChatCommandKind.Teams, Valid = rest.Length == 0 };
			case "/team":
				{
					bool ok = int.TryParse(rest, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) && number >= 0 && number < teamSlots;
					return new ChatCommand { Kind = ChatCommandKind.Team, Number = ok ? number : -1, Valid = ok };
				}
			case "/kick":
				return new ChatCommand { Kind = ChatCommandKind.Kick, Argument = rest, Valid = rest.Length > 0 };
			case "/pause":
				return new ChatCommand { Kind = ChatCommandKind.Pause, Valid = rest.Length == 0 };
			case "/stats":
				return new ChatCommand { Kind = ChatCommandKind.Stats, Valid = rest.Length == 0 };
			default:
				return none;
		}
	}

	// The team of each of `players` players when every player gets a team of his own, in order (/teams); with more
	// players than the game has team slots the extra ones start over from the first.
	internal static int[] Spread(int players, int teamSlots)
	{
		int[] teams = new int[Math.Max(0, players)];
		int slots = Math.Max(1, teamSlots);
		for (int i = 0; i < teams.Length; i++)
		{
			teams[i] = i % slots;
		}
		return teams;
	}

	// The index of the name a /kick means: an exact match (any case), else the one name that starts with it, else the
	// one that contains it. -1: no such name; -2: several fit.
	internal static int FindName(IList<string> names, string typed)
	{
		if (names == null || string.IsNullOrEmpty(typed))
		{
			return -1;
		}
		for (int pass = 0; pass < 3; pass++)
		{
			int found = -1;
			for (int i = 0; i < names.Count; i++)
			{
				string name = names[i] ?? string.Empty;
				bool fits = (pass == 0) ? string.Equals(name, typed, StringComparison.OrdinalIgnoreCase)
					: (pass == 1) ? name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
					: name.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0;
				if (!fits)
				{
					continue;
				}
				if (found >= 0)
				{
					found = -2;
					break;
				}
				found = i;
			}
			if (found != -1)
			{
				return found;
			}
		}
		return -1;
	}
}
