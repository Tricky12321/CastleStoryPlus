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

// The chat commands of the lobby and the game (/teams, /team N, /kick NAME or #N, /pause, /stats), read from a message and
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

	// The index of the name a /kick means: an exact match (any case), else "#N NAME" (the N-th name, from 1: the number
	// the host is shown when several names fit, with the name again, so a list that changed meanwhile never hits another
	// player), else the one name that starts with it, else the one that contains it.
	// -1: no such name; -2: several fit (Fitting lists them).
	internal static int FindName(IList<string> names, string typed)
	{
		List<int> fitting = Fitting(names, typed);
		if (fitting.Count == 0)
		{
			return -1;
		}
		return (fitting.Count == 1) ? fitting[0] : -2;
	}

	// The indexes of the names that fit what was typed, at the first step that finds any (see FindName).
	internal static List<int> Fitting(IList<string> names, string typed)
	{
		List<int> found = new List<int>();
		if (names == null || string.IsNullOrEmpty(typed))
		{
			return found;
		}
		for (int pass = 0; pass < 4; pass++)
		{
			if (pass == 1)
			{
				int number = Number(typed, out string name);
				if (number >= 1 && number <= names.Count && string.Equals(names[number - 1] ?? string.Empty, name, StringComparison.OrdinalIgnoreCase))
				{
					found.Add(number - 1);
					return found;
				}
				continue;
			}
			for (int i = 0; i < names.Count; i++)
			{
				string name = names[i] ?? string.Empty;
				bool fits = (pass == 0) ? string.Equals(name, typed, StringComparison.OrdinalIgnoreCase)
					: (pass == 2) ? name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
					: name.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0;
				if (fits)
				{
					found.Add(i);
				}
			}
			if (found.Count > 0)
			{
				return found;
			}
		}
		return found;
	}

	// The answer when several names fit: each with the number /kick #N takes.
	internal static string Several(IList<string> names, List<int> fitting, string typed)
	{
		List<string> listed = new List<string>();
		foreach (int i in fitting)
		{
			listed.Add("#" + (i + 1) + " " + names[i]);
		}
		return "More than one player fits \"" + typed + "\": " + string.Join(", ", listed.ToArray()) + ". Type /kick #N NAME with the number and name of the one you mean (for example /kick " + listed[0] + ").";
	}

	// "#3 Bob": 3 and "Bob"; anything else: 0.
	private static int Number(string typed, out string name)
	{
		name = string.Empty;
		int space = typed.IndexOf(' ');
		if (typed.Length < 2 || typed[0] != '#' || space < 2)
		{
			return 0;
		}
		name = typed.Substring(space + 1).Trim();
		return int.TryParse(typed.Substring(1, space - 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : 0;
	}
}
