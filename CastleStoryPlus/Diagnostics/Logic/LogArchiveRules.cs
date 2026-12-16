using System;
using System.Collections.Generic;
using System.Globalization;

namespace CastleStoryPlus.Diagnostics;

// Pure rules of the log archive (LogArchive): one folder per game session under BepInEx/logs, named by its start.
internal static class LogArchiveRules
{
	internal const string NameFormat = "yyyy-MM-dd_HH-mm-ss";

	internal const int DefaultKeep = 30;

	internal static string SessionName(DateTime start)
	{
		return start.ToString(NameFormat, CultureInfo.InvariantCulture);
	}

	internal static bool TryParse(string name, out DateTime start)
	{
		return DateTime.TryParseExact(name, NameFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out start);
	}

	// The session folders to delete, oldest first: all but the newest 'keep' (0 or less keeps every one). Folders not
	// named like a session are never touched.
	internal static List<string> ToPrune(IEnumerable<string> names, int keep)
	{
		List<string> sessions = new List<string>();
		foreach (string name in names)
		{
			if (TryParse(name, out _))
			{
				sessions.Add(name);
			}
		}
		sessions.Sort(StringComparer.Ordinal);
		List<string> prune = new List<string>();
		if (keep <= 0)
		{
			return prune;
		}
		for (int i = 0; i < sessions.Count - keep; i++)
		{
			prune.Add(sessions[i]);
		}
		return prune;
	}

	// The newest session folder older than the current one (null: none).
	internal static string Previous(IEnumerable<string> names, string current)
	{
		string best = null;
		foreach (string name in names)
		{
			if (TryParse(name, out _) && string.CompareOrdinal(name, current) < 0 && (best == null || string.CompareOrdinal(name, best) > 0))
			{
				best = name;
			}
		}
		return best;
	}

	// Where to go on reading a followed file: from the start again when it is shorter than what was read (the game
	// started a new one).
	internal static long NextOffset(long offset, long length)
	{
		return length < offset ? 0 : offset;
	}

	// A log last written before this session started belongs to the previous session.
	internal static bool FromEarlierSession(DateTime lastWrite, DateTime sessionStart)
	{
		return lastWrite < sessionStart;
	}

	// The connection counts of an overflowing signal at which its connecting stack is logged: the first overflow,
	// then the growth (a leak adds one connection at a time, so it passes each of these).
	internal static bool TraceOverflowAt(int count)
	{
		return count == 101 || count == 500 || (count >= 1000 && count % 1000 == 0);
	}
}
