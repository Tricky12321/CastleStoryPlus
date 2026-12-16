using System;
using System.Collections.Generic;
using System.Globalization;

namespace CastleStoryPlus.Horde;

// What the game settings' rows in the lobby and the new game screen offer, as pure decisions (no Unity, no game): the
// choices of each dropdown, which choice a stored value is, how a choice reads. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class LobbyRowRules
{
	// The index of the choice nearest to the value (a config value between two choices shows as the closer one).
	internal static int NearestIndex(float[] choices, float value)
	{
		int best = 0;
		for (int i = 1; i < choices.Length; i++)
		{
			if (Math.Abs(choices[i] - value) < Math.Abs(choices[best] - value))
			{
				best = i;
			}
		}
		return best;
	}

	internal static string StrengthLabel(float strength)
	{
		return "x" + strength.ToString("0.##", CultureInfo.InvariantCulture);
	}

	internal static string PerPlayerLabel(float perPlayer)
	{
		return "+" + (int)Math.Round(perPlayer * 100f) + "%";
	}

	// The size of the icon PNG that suits the screen: 24 pixels up to a 1200 pixel high screen, 32 above (1440p and more).
	internal static int IconSize(int screenHeight)
	{
		return (screenHeight > 1200) ? 32 : 24;
	}

	internal static string OnOffLabel(bool on)
	{
		return on ? "ON" : "OFF";
	}

	internal static string[] Labels(float[] values, Func<float, string> label)
	{
		string[] labels = new string[values.Length];
		for (int i = 0; i < values.Length; i++)
		{
			labels[i] = label(values[i]);
		}
		return labels;
	}

	// Whether the lobby lets more than one player faction in: the preset's own limit (MP_MaxFactions; -1 is "as many as there
	// are"), or separate colours replacing the one-colour limit of a co-op preset. The menu has the preset of the host's pick,
	// the game's parameters (SettingScope) only the one that is loaded.
	internal static bool SeveralFactions(int presetMaxFactions, bool separateColoursActive)
	{
		return separateColoursActive || presetMaxFactions != 1;
	}

	// The preset's faction limit from its settings, or the game's "no limit" when the preset says nothing.
	internal static int PresetMaxFactions(object setting)
	{
		if (setting != null && int.TryParse(Convert.ToString(setting, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out int max))
		{
			return max;
		}
		return SeparateColoursRules.Unlimited;
	}
}
