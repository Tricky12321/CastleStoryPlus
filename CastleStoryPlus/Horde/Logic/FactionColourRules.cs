using System;
using System.Collections.Generic;
using System.Globalization;

namespace CastleStoryPlus.Horde;

// A colour as 0-255 red, green and blue.
internal readonly struct Rgb : IEquatable<Rgb>
{
	public readonly byte R;
	public readonly byte G;
	public readonly byte B;

	public Rgb(byte r, byte g, byte b)
	{
		R = r;
		G = g;
		B = b;
	}

	public bool Equals(Rgb other) => R == other.R && G == other.G && B == other.B;

	public override bool Equals(object obj) => obj is Rgb other && Equals(other);

	public override int GetHashCode() => (R << 16) | (G << 8) | B;

	public override string ToString() => "#" + R.ToString("X2", CultureInfo.InvariantCulture) + G.ToString("X2", CultureInfo.InvariantCulture) + B.ToString("X2", CultureInfo.InvariantCulture);
}

// Colours for a fifth to eighth player (issue #11), as pure decisions: the game mode has four faction colours
// (Invasion's factions.lua), so the extra ones are picked from a list in the config, each far enough from the colours
// already taken (the players' and the enemy's) to be told apart on the minimap and on the bricktrons. Distance is
// CIE76 (delta E in L*a*b*): about 2.3 is just visible, 25 and more is plainly another colour. Unit tests:
// CastleStoryPlus.UnitTests/Horde.
internal static class FactionColourRules
{
	// The most player colours a game has (MaxPlayers.Limit).
	internal const int MaxColours = 8;

	// The least distance an extra colour keeps from every colour taken, when the list has enough such colours.
	internal const double DefaultMinDistance = 25.0;

	// The candidates, in order of preference: orange, purple, teal, yellow, pink, brown, cyan, grey.
	internal const string DefaultCandidates = "#E67E22,#8E44AD,#16A085,#F1C40F,#EC407A,#795548,#00BCD4,#9E9E9E";

	// How many colours to add for this many players: the players beyond the colours there are, up to MaxColours.
	internal static int ExtraNeeded(int players, int colours)
	{
		int have = Math.Max(0, colours);
		int want = Math.Min(MaxColours, Math.Max(0, players));
		return Math.Max(0, want - have);
	}

	// "#RRGGBB" or "RRGGBB".
	internal static bool TryParse(string text, out Rgb colour)
	{
		colour = default;
		if (text == null)
		{
			return false;
		}
		string hex = text.Trim();
		if (hex.StartsWith("#", StringComparison.Ordinal))
		{
			hex = hex.Substring(1);
		}
		if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value))
		{
			return false;
		}
		colour = new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
		return true;
	}

	// The colours of a comma separated list, the unreadable ones left out.
	internal static List<Rgb> ParseList(string text)
	{
		List<Rgb> colours = new List<Rgb>();
		if (string.IsNullOrEmpty(text))
		{
			return colours;
		}
		foreach (string part in text.Split(','))
		{
			if (TryParse(part, out Rgb colour))
			{
				colours.Add(colour);
			}
		}
		return colours;
	}

	// CIE76 distance between two sRGB colours (D65 white).
	internal static double Distance(Rgb a, Rgb b)
	{
		Lab(a, out double l1, out double a1, out double b1);
		Lab(b, out double l2, out double a2, out double b2);
		return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));
	}

	// count colours from the candidates, in their order, each at least minDistance from the taken ones and from those
	// picked before it. When too few are that far, the rest are the candidates farthest from all the others, so there
	// are always count colours as long as there are that many candidates.
	internal static List<Rgb> PickExtra(IList<Rgb> taken, IList<Rgb> candidates, int count, double minDistance)
	{
		List<Rgb> picked = new List<Rgb>();
		if (candidates == null || count <= 0)
		{
			return picked;
		}
		List<Rgb> used = new List<Rgb>(taken ?? new Rgb[0]);
		List<Rgb> left = new List<Rgb>();
		foreach (Rgb candidate in candidates)
		{
			if (picked.Count < count && Nearest(candidate, used) >= minDistance)
			{
				picked.Add(candidate);
				used.Add(candidate);
			}
			else if (!used.Contains(candidate) && !left.Contains(candidate))
			{
				left.Add(candidate);
			}
		}
		while (picked.Count < count && left.Count > 0)
		{
			int best = 0;
			for (int i = 1; i < left.Count; i++)
			{
				if (Nearest(left[i], used) > Nearest(left[best], used))
				{
					best = i;
				}
			}
			picked.Add(left[best]);
			used.Add(left[best]);
			left.RemoveAt(best);
		}
		return picked;
	}

	// The distance to the nearest of the colours (none: infinitely far).
	internal static double Nearest(Rgb colour, IList<Rgb> others)
	{
		double nearest = double.PositiveInfinity;
		foreach (Rgb other in others)
		{
			nearest = Math.Min(nearest, Distance(colour, other));
		}
		return nearest;
	}

	private static void Lab(Rgb c, out double l, out double a, out double b)
	{
		double r = Linear(c.R);
		double g = Linear(c.G);
		double bl = Linear(c.B);
		double x = (0.4124564 * r + 0.3575761 * g + 0.1804375 * bl) / 0.95047;
		double y = 0.2126729 * r + 0.7151522 * g + 0.0721750 * bl;
		double z = (0.0193339 * r + 0.1191920 * g + 0.9503041 * bl) / 1.08883;
		double fx = F(x);
		double fy = F(y);
		double fz = F(z);
		l = 116.0 * fy - 16.0;
		a = 500.0 * (fx - fy);
		b = 200.0 * (fy - fz);
	}

	private static double Linear(byte channel)
	{
		double v = channel / 255.0;
		return (v <= 0.04045) ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
	}

	private static double F(double t)
	{
		const double e = 216.0 / 24389.0;
		const double k = 24389.0 / 27.0;
		return (t > e) ? Math.Pow(t, 1.0 / 3.0) : (k * t + 16.0) / 116.0;
	}
}
