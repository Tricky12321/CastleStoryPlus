using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace CastleStoryPlus.Presets;

// How one value of a game mode preset (a JSON file of the game's or a player's own) goes into the game mode script's
// settings (sv_Settings), as a pure decision (no game, no Lua). The game set every value as it came: one value the
// script could not take (a list or an object) threw and left the rest of the preset unset, and a number written in
// quotes ("600") stayed text, so the script's arithmetic with it failed. Now each value is checked against the kind of
// value the script has for that setting by default: text that reads as a number becomes the number, "true" and "false"
// become a switch, and a value the script cannot use is left out (the script's default stays) with a reason for the log.
// Values that were fine stay exactly as they were. Unit tests: CastleStoryPlus.UnitTests/Presets.
internal static class PresetValueRules
{
	// The kind of value the script holds for a setting before the preset is applied (its config default).
	internal enum Kind
	{
		None,
		Number,
		Switch,
		Text
	}

	// The value to set for a preset's value, or false (left out) with the reason.
	internal static bool ToScriptValue(object value, Kind current, out object result, out string problem)
	{
		result = null;
		problem = null;
		if (value is JValue token)
		{
			value = token.Value;
		}
		if (value == null)
		{
			problem = "it has no value";
			return false;
		}
		if (value is JContainer)
		{
			problem = "it is a list or an object, not a single value";
			return false;
		}
		if (value is bool)
		{
			result = value;
			return true;
		}
		if (IsNumber(value))
		{
			result = Convert.ToDouble(value, CultureInfo.InvariantCulture);
			return true;
		}
		if (value is string text)
		{
			string trimmed = text.Trim();
			switch (current)
			{
				case Kind.Number:
					if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && !double.IsNaN(number) && !double.IsInfinity(number))
					{
						result = number;
						return true;
					}
					problem = "\"" + text + "\" is not a number";
					return false;
				case Kind.Switch:
					if (string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase))
					{
						result = true;
						return true;
					}
					if (string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase))
					{
						result = false;
						return true;
					}
					problem = "\"" + text + "\" is not true or false";
					return false;
				default:
					result = text;
					return true;
			}
		}
		problem = "a value of type " + value.GetType().Name + " is not one the script takes";
		return false;
	}

	internal static bool IsNumber(object value)
	{
		return value is long || value is int || value is double || value is float || value is decimal || value is short || value is byte || value is uint || value is ulong;
	}
}
