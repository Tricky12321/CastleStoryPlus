namespace CastleStoryPlus.Multiplayer;

// Which mod versions play together, as a pure function (no Unity, no game): the host's settings, sync layouts and
// messages change with a release (major.minor); a patch release (0.3.1 against 0.3.0) keeps them. Unit tests:
// CastleStoryPlus.UnitTests/Multiplayer.
internal static class VersionRules
{
	// The major and minor number of a version text ("0.3.1", "v0.3.1-beta", "0.3"); false when there are none.
	internal static bool TryRelease(string version, out int major, out int minor)
	{
		major = 0;
		minor = 0;
		if (string.IsNullOrEmpty(version))
		{
			return false;
		}
		string text = version.Trim();
		if (text.Length > 0 && (text[0] == 'v' || text[0] == 'V'))
		{
			text = text.Substring(1);
		}
		string[] parts = text.Split('.');
		return parts.Length >= 2 && Leading(parts[0], out major) && Leading(parts[1], out minor);
	}

	// The patch number of a version text ("0.11.4" 4, "v0.11.4-beta" 4); 0 when there is none.
	internal static int Patch(string version)
	{
		if (string.IsNullOrEmpty(version))
		{
			return 0;
		}
		string text = version.Trim();
		if (text.Length > 0 && (text[0] == 'v' || text[0] == 'V'))
		{
			text = text.Substring(1);
		}
		string[] parts = text.Split('.');
		return (parts.Length >= 3 && Leading(parts[2], out int patch)) ? patch : 0;
	}

	// Whether two versions are of one release (same major and minor). A version that cannot be read is not held against
	// the other: no warning for what cannot be judged.
	internal static bool SameRelease(string a, string b)
	{
		if (!TryRelease(a, out int majorA, out int minorA) || !TryRelease(b, out int majorB, out int minorB))
		{
			return true;
		}
		return majorA == majorB && minorA == minorB;
	}

	// The number at the start of a part ("3", "3-beta").
	private static bool Leading(string part, out int number)
	{
		number = 0;
		int digits = 0;
		while (digits < part.Length && part[digits] >= '0' && part[digits] <= '9')
		{
			digits++;
		}
		return digits > 0 && digits < 9 && int.TryParse(part.Substring(0, digits), out number);
	}
}
