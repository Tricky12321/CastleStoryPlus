using System;
using System.Collections.Generic;
using System.Globalization;

namespace CastleStoryPlus.Multiplayer;

// The lobby's colour and settings decisions behind DevTools' /api/lobby/* (the co-op smoke test), as pure functions (no
// Unity, no game). Unit tests: CastleStoryPlus.UnitTests/Multiplayer.
internal static class LobbyRules
{
	// A faction (colour) count limit the game does not set: GameParam.MaxFactionCount then means "every colour there is".
	internal const int Unlimited = -1;

	// The most colours the lobby lets players take: the preset's limit, at most the colours the game mode has.
	internal static int EffectiveMax(int maxFactions, int colourSlots)
	{
		return (maxFactions == Unlimited || maxFactions > colourSlots) ? colourSlots : maxFactions;
	}

	// Whether every one of the players can have a colour of their own.
	internal static bool DistinctColoursPossible(int players, int maxFactions, int colourSlots)
	{
		return players <= EffectiveMax(maxFactions, colourSlots);
	}

	// The check the host makes on a player's choice of a colour in a new game (LobbyPlayer.CmdSetFaction): it is taken when
	// the lobby has fewer colours in use than the limit, or the colour is in use already, or the player is alone in his own.
	// assigned: the colours in use now. playersInOwnColour: how many players have the chooser's present colour.
	internal static bool ColourAccepted(ICollection<int> assigned, int maxFactions, int colourSlots, int colour, int playersInOwnColour)
	{
		if (colour < 0 || colour >= colourSlots)
		{
			return false;
		}
		return assigned.Count < EffectiveMax(maxFactions, colourSlots) || assigned.Contains(colour) || playersInOwnColour == 1;
	}

	// Why the host cannot start yet, one text per reason (empty: it can). colours and teams: each player's number.
	internal static List<string> StartProblems(IList<int> colours, IList<int> teams, bool allReady, int colourSlots, int teamSlots, int minFactions, int maxFactions, int minPerFaction, int maxPerFaction, int minTeams, int maxTeams, int minPerTeam, int maxPerTeam)
	{
		List<string> problems = new List<string>();
		if (colours.Count == 0)
		{
			problems.Add("no players in the lobby");
			return problems;
		}
		if (!TeamRules.IsValid(colours, colourSlots, minFactions, maxFactions, minPerFaction, maxPerFaction))
		{
			problems.Add("the colours break the preset's limits");
		}
		if (!TeamRules.IsValid(teams, teamSlots, minTeams, maxTeams, minPerTeam, maxPerTeam))
		{
			problems.Add("the teams break the preset's limits");
		}
		if (!allReady)
		{
			problems.Add("not every player is ready");
		}
		return problems;
	}

	// "true", "false", "1", "0", "on", "off", "yes", "no" (any case).
	internal static bool TryParseBool(string text, out bool value)
	{
		value = false;
		switch ((text ?? string.Empty).Trim().ToLowerInvariant())
		{
			case "true":
			case "1":
			case "on":
			case "yes":
				value = true;
				return true;
			case "false":
			case "0":
			case "off":
			case "no":
				return true;
			default:
				return false;
		}
	}

	internal static bool TryParseInt(string text, out int value)
	{
		return int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
	}

	// A decimal point only, whatever the computer's language.
	internal static bool TryParseFloat(string text, out float value)
	{
		return float.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
	}

	// "Name=Value,Name2=Value2" (also separated by semicolons): the pairs in order. A piece without "=" or with an empty name
	// is an error: the list is empty and error says which.
	internal static List<KeyValuePair<string, string>> ParseSettings(string text, out string error)
	{
		error = null;
		List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return pairs;
		}
		foreach (string piece in text.Split(',', ';'))
		{
			if (piece.Trim().Length == 0)
			{
				continue;
			}
			int at = piece.IndexOf('=');
			string name = (at > 0) ? piece.Substring(0, at).Trim() : string.Empty;
			if (name.Length == 0)
			{
				error = "'" + piece.Trim() + "' is not Name=Value";
				return new List<KeyValuePair<string, string>>();
			}
			pairs.Add(new KeyValuePair<string, string>(name, piece.Substring(at + 1).Trim()));
		}
		return pairs;
	}
}
