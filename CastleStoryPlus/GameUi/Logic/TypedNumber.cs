namespace CastleStoryPlus.GameUi;

// A number typed into a counter ("-  20  +") in place of pressing "+" many times (#293): only digits may be typed,
// the field starts with the value shown (empty while it shows "Off"), and what is typed is read as a whole number
// from 0 (an empty field: off) up to the counter's highest value. Pure logic; unit tests:
// CastleStoryPlus.UnitTests/GameUi.
internal static class TypedNumber
{
	// The character as typed when it is a digit, else '\0' (InputField.onValidateInput leaves it out).
	internal static char Digit(char typed)
	{
		return (typed >= '0' && typed <= '9') ? typed : '\0';
	}

	// What the field starts with: the value shown when it is a number above 0, else nothing ("Off", "-").
	internal static string Prefill(string shown)
	{
		if (string.IsNullOrEmpty(shown))
		{
			return string.Empty;
		}
		foreach (char c in shown)
		{
			if (Digit(c) == '\0')
			{
				return string.Empty;
			}
		}
		return (Parse(shown, int.MaxValue) > 0) ? shown.TrimStart('0') : string.Empty;
	}

	// The typed text as a number from 0 to max: empty is 0, characters that are not digits are skipped (pasted
	// text), and a number past max (or too long for an int) is max.
	internal static int Parse(string text, int max)
	{
		if (max < 0)
		{
			max = 0;
		}
		if (string.IsNullOrEmpty(text))
		{
			return 0;
		}
		long value = 0;
		foreach (char c in text)
		{
			if (Digit(c) == '\0')
			{
				continue;
			}
			value = value * 10 + (c - '0');
			if (value > max)
			{
				return max;
			}
		}
		return (int)value;
	}

	// How many digits the highest value has (the field's character limit).
	internal static int Digits(int max)
	{
		int digits = 1;
		while (max >= 10)
		{
			max /= 10;
			digits++;
		}
		return digits;
	}
}
