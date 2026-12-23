using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CastleStoryPlus.Presets;

// The Invasion preset's wave settings as lobby choices (WaveSettings, #283), as pure decisions (no game, no Unity): which
// settings there are, the choices each row offers (always with the preset's own value among them, so a row shows the
// preset exactly until the player picks something else), how a value is shown, how the host's values travel to the other
// players, and the file of a preset saved from them. Unit tests: CastleStoryPlus.UnitTests/Presets.
internal static class WaveSettingsRules
{
	internal enum Format
	{
		Count,
		Minutes,
		HeadStart,
		Budget,
		Multiplier,
		Randomness
	}

	internal sealed class Setting
	{
		// The name in the preset file and in the game mode's sv_Settings.
		internal string Key;

		internal string Label;

		// The Invasion game mode's own value (config.lua), for a preset that does not have the setting.
		internal double Default;

		internal Format Format;

		// The usual choices; the preset's own value is added to them.
		internal double[] Steps;

		// What the row's number box takes (#292), in the unit it shows (minutes for the times, stored as seconds).
		internal UI.NumberBoxRules.Range Range;

		// The row's tooltip.
		internal string Description;
	}

	internal const string Gamemode = "invasion";

	// The layout of the host's message; a message of another layout is ignored.
	internal const string Marker = "ws1";

	internal static readonly Setting[] All = new Setting[]
	{
		new Setting
		{
			Key = "startingWorkersCount", Label = "Starting workers", Default = 3, Format = Format.Count, Steps = Range(0, 15, 1),
			Range = Box(0, 30, 1, 1),
			Description = "Workers each player starts with, next to the crystal. A world needs at least one starting bricktron."
		},
		new Setting
		{
			Key = "startingKnightCount", Label = "Starting knights", Default = 2, Format = Format.Count, Steps = Range(0, 10, 1),
			Range = Box(0, 20, 1, 1),
			Description = "Knights each player starts with."
		},
		new Setting
		{
			Key = "startingArcherCount", Label = "Starting archers", Default = 1, Format = Format.Count, Steps = Range(0, 10, 1),
			Range = Box(0, 20, 1, 1),
			Description = "Archers each player starts with."
		},
		new Setting
		{
			Key = "firstWaveDurationBonus", Label = "First wave: extra time", Default = 240, Format = Format.HeadStart, Steps = new double[] { 0, 60, 120, 180, 240, 300, 420, 600, 900, 1200, 1800 },
			Range = Box(0, 60, 0.5, 60),
			Description = "Minutes added to the time before the first wave only, to build up a base (0: none)."
		},
		new Setting
		{
			Key = "waveDuration", Label = "Waves every", Default = 480, Format = Format.Minutes, Steps = new double[] { 180, 240, 300, 360, 420, 480, 600, 720, 900, 1200, 1500, 1800 },
			Range = Box(2, 60, 0.5, 60),
			Description = "Minutes between two waves."
		},
		new Setting
		{
			Key = "firstWaveBudget", Label = "First wave size", Default = 2, Format = Format.Budget, Steps = new double[] { 2, 5, 8, 10, 12, 15, 17, 20, 25, 30, 40, 50, 75, 100 },
			Range = Box(1, 300, 0.5, 1),
			Description = "The first wave's budget: the game spends it on groups of enemies (a corruptron costs 5, a minitron 3, a biftron 20, a magitron 30)."
		},
		new Setting
		{
			Key = "additionalWaveBudget", Label = "Wave growth", Default = 2, Format = Format.Budget, Steps = new double[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 12, 15, 20, 25, 30 },
			Range = Box(0, 100, 0.5, 1),
			Description = "Budget added after every wave (times the growth multiplier), so later waves are bigger."
		},
		new Setting
		{
			Key = "waveBudgetMultiplier", Label = "Growth multiplier", Default = 1, Format = Format.Multiplier, Steps = new double[] { 0.5, 0.75, 1, 1.1, 1.2, 1.3, 1.5, 1.75, 2, 2.5, 3 },
			Range = Box(0.1, 5, 0.05, 1),
			Description = "The wave growth is multiplied by this before it is added."
		},
		new Setting
		{
			Key = "waveBudgetRandom", Label = "Growth randomness", Default = 0, Format = Format.Randomness, Steps = new double[] { 0, 1, 2, 3, 4, 5, 8, 10 },
			Range = Box(0, 50, 0.5, 1),
			Description = "The growth after a wave varies by up to this much either way (never more than the growth, so a wave never shrinks)."
		}
	};

	private static UI.NumberBoxRules.Range Box(double min, double max, double step, double scale)
	{
		return new UI.NumberBoxRules.Range { Min = min, Max = max, Step = step, Scale = scale };
	}

	internal static Setting Find(string key)
	{
		foreach (Setting setting in All)
		{
			if (setting.Key == key)
			{
				return setting;
			}
		}
		return null;
	}

	// The preset's value of a setting (its file's numbers are long or double, a hand-written one may hold text), else the
	// game mode's own.
	internal static double PresetValue(Setting setting, IDictionary<string, object> presetSettings)
	{
		if (presetSettings != null && presetSettings.TryGetValue(setting.Key, out object value) && TryNumber(value, out double number))
		{
			return number;
		}
		return setting.Default;
	}

	internal static bool TryNumber(object value, out double number)
	{
		number = 0;
		if (value is JValue token)
		{
			value = token.Value;
		}
		if (value == null || value is bool)
		{
			return false;
		}
		if (value is string text)
		{
			return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !double.IsNaN(number) && !double.IsInfinity(number);
		}
		try
		{
			number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
			return !double.IsNaN(number) && !double.IsInfinity(number);
		}
		catch (Exception)
		{
			return false;
		}
	}

	// The choices of a row: the usual steps and the preset's own value (and the value now, if it is neither), in order.
	internal static double[] Options(Setting setting, double presetValue, double current)
	{
		List<double> options = new List<double>(setting.Steps);
		Add(options, presetValue);
		Add(options, current);
		options.Sort();
		return options.ToArray();
	}

	private static void Add(List<double> options, double value)
	{
		foreach (double option in options)
		{
			if (Math.Abs(option - value) < 0.0001)
			{
				return;
			}
		}
		options.Add(value);
	}

	internal static int IndexOf(double[] options, double value)
	{
		int best = 0;
		for (int i = 0; i < options.Length; i++)
		{
			if (Math.Abs(options[i] - value) < Math.Abs(options[best] - value))
			{
				best = i;
			}
		}
		return best;
	}

	internal static string Label(Setting setting, double value)
	{
		switch (setting.Format)
		{
			case Format.Minutes:
				return Minutes(value) + " MIN";
			case Format.HeadStart:
				return (value <= 0) ? "NONE" : "+" + Minutes(value) + " MIN";
			case Format.Multiplier:
				return "x" + value.ToString("0.0#", CultureInfo.InvariantCulture);
			case Format.Randomness:
				return (value <= 0) ? "NONE" : "+/- " + Number(value);
			default:
				return Number(value);
		}
	}

	private static string Minutes(double seconds)
	{
		int whole = (int)Math.Round(seconds);
		int minutes = whole / 60;
		int rest = whole % 60;
		return (rest == 0) ? minutes.ToString(CultureInfo.InvariantCulture) : minutes.ToString(CultureInfo.InvariantCulture) + ":" + rest.ToString("00", CultureInfo.InvariantCulture);
	}

	private static string Number(double value)
	{
		return value.ToString("0.##", CultureInfo.InvariantCulture);
	}

	// The values in force (the preset's, with the player's choices over them).
	internal static Dictionary<string, double> Effective(IDictionary<string, object> presetSettings, IDictionary<string, double> choices)
	{
		Dictionary<string, double> values = new Dictionary<string, double>();
		foreach (Setting setting in All)
		{
			values[setting.Key] = (choices != null && choices.TryGetValue(setting.Key, out double chosen)) ? chosen : PresetValue(setting, presetSettings);
		}
		return values;
	}

	private const string Workers = "startingWorkersCount";

	private const string Knights = "startingKnightCount";

	private const string Archers = "startingArcherCount";

	private const string Growth = "additionalWaveBudget";

	private const string Multiplier = "waveBudgetMultiplier";

	private const string Randomness = "waveBudgetRandom";

	// Whether a row may offer the value with the other values as they are: a world starts with at least one bricktron,
	// and the randomness of the growth is never more than the growth (a wave never shrinks the budget: the game adds
	// growth x multiplier +/- randomness after every wave).
	internal static bool Allowed(Setting setting, double value, IDictionary<string, double> values)
	{
		double Get(string key)
		{
			return (values != null && values.TryGetValue(key, out double v)) ? v : Find(key).Default;
		}
		switch (setting.Key)
		{
			case Workers:
				return value > 0 || Get(Knights) + Get(Archers) > 0;
			case Knights:
				return value > 0 || Get(Workers) + Get(Archers) > 0;
			case Archers:
				return value > 0 || Get(Workers) + Get(Knights) > 0;
			case Randomness:
				return value <= 0 || value <= Get(Growth) * Get(Multiplier) + 0.0001;
			case Growth:
				return Get(Randomness) <= 0 || value * Get(Multiplier) + 0.0001 >= Get(Randomness);
			case Multiplier:
				return Get(Randomness) <= 0 || Get(Growth) * value + 0.0001 >= Get(Randomness);
			default:
				return true;
		}
	}

	// The value a row takes for what the player typed (#292): inside the row's range and on its step, then made one a world
	// can start with given the other values (Allowed): a starting count that would leave no bricktron becomes 1, a
	// randomness above the growth comes down to it, a growth or multiplier below the randomness goes up to it. False for
	// text without a number (the row keeps its value).
	internal static bool Fit(Setting setting, string typed, IDictionary<string, double> values, out double value)
	{
		value = 0;
		if (!UI.NumberBoxRules.TryFit(setting.Range, typed, out value))
		{
			return false;
		}
		if (Allowed(setting, value, values))
		{
			return true;
		}
		double Get(string key)
		{
			return (values != null && values.TryGetValue(key, out double v)) ? v : Find(key).Default;
		}
		switch (setting.Key)
		{
			case Workers:
			case Knights:
			case Archers:
				value = 1;
				break;
			case Randomness:
				value = Math.Max(0, Get(Growth) * Get(Multiplier));
				break;
			case Growth:
				value = (Get(Multiplier) > 0) ? Get(Randomness) / Get(Multiplier) : value;
				break;
			case Multiplier:
				value = (Get(Growth) > 0) ? Get(Randomness) / Get(Growth) : value;
				break;
		}
		value = Math.Round(value, 6);
		return true;
	}

	// The values made safe to start a world with (a preset of its own may hold anything): at least one starting worker
	// when there would be no bricktron, the randomness at most the growth. The keys changed are returned.
	internal static List<string> Sanitize(IDictionary<string, double> values)
	{
		List<string> changed = new List<string>();
		if (values == null)
		{
			return changed;
		}
		double workers = values.TryGetValue(Workers, out double w) ? w : Find(Workers).Default;
		double knights = values.TryGetValue(Knights, out double k) ? k : Find(Knights).Default;
		double archers = values.TryGetValue(Archers, out double a) ? a : Find(Archers).Default;
		if (workers + knights + archers <= 0)
		{
			values[Workers] = 1;
			changed.Add(Workers);
		}
		double growth = values.TryGetValue(Growth, out double g) ? g : Find(Growth).Default;
		double multiplier = values.TryGetValue(Multiplier, out double m) ? m : Find(Multiplier).Default;
		if (values.TryGetValue(Randomness, out double random) && random > Math.Max(0, growth * multiplier))
		{
			values[Randomness] = Math.Max(0, growth * multiplier);
			changed.Add(Randomness);
		}
		return changed;
	}

	// The host's values for the other players: "ws1" and key=value pairs, numbers in the invariant culture.
	internal static string Pack(IDictionary<string, double> values)
	{
		StringBuilder text = new StringBuilder(Marker);
		foreach (Setting setting in All)
		{
			if (values != null && values.TryGetValue(setting.Key, out double value))
			{
				text.Append(';').Append(setting.Key).Append('=').Append(value.ToString("R", CultureInfo.InvariantCulture));
			}
		}
		return text.ToString();
	}

	// The values of a host's message; false for a message of another layout. Unknown keys are skipped.
	internal static bool Unpack(string text, out Dictionary<string, double> values)
	{
		values = new Dictionary<string, double>();
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		string[] parts = text.Split(';');
		if (parts[0] != Marker)
		{
			return false;
		}
		for (int i = 1; i < parts.Length; i++)
		{
			int at = parts[i].IndexOf('=');
			if (at <= 0)
			{
				continue;
			}
			string key = parts[i].Substring(0, at);
			if (Find(key) != null && double.TryParse(parts[i].Substring(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && !double.IsNaN(value) && !double.IsInfinity(value))
			{
				values[key] = value;
			}
		}
		return true;
	}

	// The name of a saved preset: "<base> (custom N)", the first N no preset has yet. A base that is itself a saved preset
	// loses its "(custom N)" first, so saving again gives "Normal (custom 2)", not "Normal (custom 1) (custom 1)".
	internal static string NextName(string baseName, ICollection<string> taken)
	{
		string stem = Regex.Replace((baseName ?? string.Empty).Trim(), @"(\s*\(custom \d+\))+$", string.Empty, RegexOptions.IgnoreCase).Trim();
		if (stem.Length == 0)
		{
			stem = "Invasion";
		}
		for (int n = 1; ; n++)
		{
			string name = stem + " (custom " + n + ")";
			if (taken == null || !taken.Contains(name))
			{
				return name;
			}
		}
	}

	// The file name of a saved preset: letters and digits of its name, lower case, and its id.
	internal static string FileName(string name, string id)
	{
		StringBuilder slug = new StringBuilder();
		foreach (char c in (name ?? string.Empty).ToLowerInvariant())
		{
			if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
			{
				slug.Append(c);
			}
			else if (slug.Length > 0 && slug[slug.Length - 1] != '_')
			{
				slug.Append('_');
			}
		}
		string stem = slug.ToString().Trim('_');
		return Gamemode + "_" + (stem.Length > 0 ? stem : "custom") + "_" + id + ".json";
	}

	// The text of a preset file the game's preset list reads (the layout of its own presets): the base preset's settings,
	// with the wave settings in force over them. playableContext: the base preset's (1 single player, 2 multiplayer).
	internal static string PresetJson(string name, string id, int playableContext, IDictionary<string, object> baseSettings, IDictionary<string, double> values)
	{
		JObject json = new JObject
		{
			["__CODENAME"] = Gamemode + "_custom_" + id,
			["__DISPLAYNAME"] = name,
			["__DESCRIPTION"] = "Saved from the lobby by Castle Story Plus",
			["__PRESET_GAMEMODE"] = Gamemode,
			["__PRESET_ORDER"] = 100,
			["__PRESET_ISDEFAULT"] = false,
			["__ASSETVERSION"] = 1,
			["__PLAYABLECONTEXT"] = (playableContext > 0) ? playableContext : 1
		};
		if (baseSettings != null)
		{
			foreach (KeyValuePair<string, object> setting in baseSettings)
			{
				if (setting.Key.StartsWith("__", StringComparison.Ordinal) || setting.Value == null)
				{
					continue;
				}
				json[setting.Key] = (setting.Value is JToken token) ? token.DeepClone() : JToken.FromObject(setting.Value);
			}
		}
		if (values != null)
		{
			foreach (Setting setting in All)
			{
				if (values.TryGetValue(setting.Key, out double value))
				{
					json[setting.Key] = IsWhole(value) ? (JToken)(long)Math.Round(value) : value;
				}
			}
		}
		return json.ToString(Formatting.Indented);
	}

	private static bool IsWhole(double value)
	{
		return Math.Abs(value - Math.Round(value)) < 0.000001;
	}

	private static double[] Range(int from, int to, int step)
	{
		List<double> values = new List<double>();
		for (int i = from; i <= to; i += step)
		{
			values.Add(i);
		}
		return values.ToArray();
	}
}
