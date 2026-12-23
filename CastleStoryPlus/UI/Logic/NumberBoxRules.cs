using System;
using System.Globalization;
using System.Text;

namespace CastleStoryPlus.UI;

// The number boxes of the lobby's settings rows (#292), as pure decisions (no Unity, no game): what a player typed as a
// number, the value it makes (brought into the row's range and onto its step) and the text the box shows while it is
// typed in. A row's value is kept in the unit the game uses (seconds, a share of 1); the player types it in the unit the
// row shows (minutes, a percentage): Scale is how many stored units one typed unit is. Unit tests:
// CastleStoryPlus.UnitTests/GameUi.
internal static class NumberBoxRules
{
	internal sealed class Range
	{
		// In the typed unit.
		internal double Min;

		internal double Max;

		internal double Step = 1;

		// Stored value = typed value x Scale (60 for minutes stored as seconds, 0.01 for a percentage stored as a share).
		internal double Scale = 1;
	}

	// The number in what was typed: a decimal point or comma, a sign, and whatever the row's label puts around the number
	// ("x1.5", "+25%", "8 MIN") left out. False for text without a number.
	internal static bool TryParse(string text, out double typed)
	{
		typed = 0;
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		StringBuilder number = new StringBuilder();
		bool started = false;
		bool point = false;
		foreach (char c in text.Trim())
		{
			if (c >= '0' && c <= '9')
			{
				number.Append(c);
				started = true;
			}
			else if ((c == '.' || c == ',') && !point)
			{
				number.Append('.');
				point = true;
				started = true;
			}
			else if (c == '-' && !started)
			{
				number.Append('-');
				started = true;
			}
			else if (started && c != ' ')
			{
				// The number ends at the first other character after it ("8 MIN", "25%").
				break;
			}
		}
		string digits = number.ToString();
		return digits.Length > 0 && double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out typed) && !double.IsNaN(typed) && !double.IsInfinity(typed);
	}

	// The stored value of a typed one: inside the range and on its step (counted from Min), in the stored unit.
	internal static double Fit(Range range, double typed)
	{
		double step = (range.Step > 0) ? range.Step : 0;
		double value = Math.Max(range.Min, Math.Min(range.Max, typed));
		if (step > 0)
		{
			value = range.Min + Math.Round((value - range.Min) / step, MidpointRounding.AwayFromZero) * step;
			if (value > range.Max + 1e-9)
			{
				value -= step;
			}
		}
		return Clean(value * Scale(range));
	}

	// What the box shows to be typed over: the stored value in the typed unit, without trailing zeros.
	internal static string EditText(Range range, double stored)
	{
		double typed = Clean(stored / Scale(range));
		return typed.ToString("0.###", CultureInfo.InvariantCulture);
	}

	// Whether a typed text makes a value (it has a number): the box keeps the old value for one that does not.
	internal static bool TryFit(Range range, string text, out double stored)
	{
		stored = 0;
		if (!TryParse(text, out double typed))
		{
			return false;
		}
		stored = Fit(range, typed);
		return true;
	}

	// The range for a tooltip, in the typed unit: "Type a number from 0.5 to 3." (unit: " minutes", "%", ...).
	internal static string Hint(Range range, string unit)
	{
		string from = Clean(range.Min).ToString("0.###", CultureInfo.InvariantCulture);
		string to = Clean(range.Max).ToString("0.###", CultureInfo.InvariantCulture);
		return "Type a number from " + from + " to " + to + (unit ?? string.Empty) + ".";
	}

	private static double Scale(Range range)
	{
		return (range.Scale > 0) ? range.Scale : 1;
	}

	// Rid of the floating point dust of a step (0.1 x 3 = 0.30000000000000004).
	private static double Clean(double value)
	{
		return Math.Round(value, 6);
	}
}
