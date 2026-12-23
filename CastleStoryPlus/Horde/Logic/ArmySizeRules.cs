using System;
using System.Collections.Generic;
using System.Globalization;

namespace CastleStoryPlus.Horde;

// Army size (#294) as pure decisions (no Unity, no game): which of a new world's game mode settings (sv_Settings) the
// multiplier scales and what they become. Both sides grow alike, so a game is bigger but as fair as before:
// - every player's starting workers, knights and archers and the bricktron limit (Invasion and Conquest);
// - Invasion's waves: the first wave's budget, the growth after each wave and its randomness. The game spends a wave's
//   budget on groups of enemies until none is affordable, and adds growth x multiplier +/- randomness after a wave, so
//   every wave has about this many times the enemies. The horde strength (HordeStrength) scales the budget it is
//   given on top of that, so the two settings multiply. Conquest's raids are left as they are (Conquest: units only).
// The game saves sv_Settings with the world, so a loaded save keeps the sizes it was made with; the mark (MarkKey) keeps
// a table from being scaled twice. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class ArmySizeRules
{
	internal const string Invasion = "invasion";

	internal const string Conquest = "conquest";

	// Written into the scaled sv_Settings (and so into the save): the army size it was scaled by.
	internal const string MarkKey = "cspArmySize";

	internal static readonly string[] UnitKeys = { "startingWorkersCount", "startingKnightCount", "startingArcherCount", "bricktronCap" };

	internal static readonly string[] WaveKeys = { "firstWaveBudget", "additionalWaveBudget", "waveBudgetRandom" };

	// Whether the game mode has army sizes (its start script spawns the players' bricktrons from sv_Settings).
	internal static bool AppliesTo(string gamemode)
	{
		string mode = (gamemode ?? string.Empty).ToLowerInvariant();
		return mode == Invasion || mode == Conquest;
	}

	// The settings that change, with their new values, for a mode's sv_Settings (values: the numbers it holds now). Empty
	// at x1, in another mode, or for a table that was scaled already (it has the mark).
	internal static Dictionary<string, double> Scaled(string gamemode, int armySize, IDictionary<string, double> values)
	{
		Dictionary<string, double> changed = new Dictionary<string, double>();
		int size = HordeRules.ClampArmySize(armySize);
		if (size <= 1 || !AppliesTo(gamemode) || values == null || values.ContainsKey(MarkKey))
		{
			return changed;
		}
		bool invasion = (gamemode ?? string.Empty).ToLowerInvariant() == Invasion;
		foreach (string key in UnitKeys)
		{
			if (values.TryGetValue(key, out double value))
			{
				// Bricktrons are whole: a count stays a count.
				changed[key] = Math.Round(value * size);
			}
		}
		if (invasion)
		{
			foreach (string key in WaveKeys)
			{
				if (values.TryGetValue(key, out double value))
				{
					changed[key] = value * size;
				}
			}
		}
		changed[MarkKey] = size;
		return changed;
	}

	internal static string Label(int armySize)
	{
		switch (HordeRules.ClampArmySize(armySize))
		{
			case 2:
				return "DOUBLE (X2)";
			case 3:
				return "TRIPLE (X3)";
			default:
				return "NORMAL (X1)";
		}
	}

	// The change for the log: "startingWorkersCount 3 -> 6, ...".
	internal static string Describe(IDictionary<string, double> before, IDictionary<string, double> after)
	{
		List<string> parts = new List<string>();
		foreach (KeyValuePair<string, double> value in after)
		{
			if (value.Key == MarkKey)
			{
				continue;
			}
			double old = (before != null && before.TryGetValue(value.Key, out double b)) ? b : 0;
			parts.Add(value.Key + " " + old.ToString("0.##", CultureInfo.InvariantCulture) + " -> " + value.Value.ToString("0.##", CultureInfo.InvariantCulture));
		}
		return string.Join(", ", parts.ToArray());
	}
}
