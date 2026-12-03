using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CastleStoryPlus.Stats;

// The counters of one match (MatchStats), per team: kept on the host, sent to the other players as one short text. Cheap
// by design: an array of numbers per team. Pure.
internal static class StatKind
{
	internal const int Kills = 0;

	internal const int Lost = 1;

	internal const int Harvested = 2;

	internal const int Dug = 3;

	internal const int Built = 4;

	internal const int Crafted = 5;

	internal const int Count = 6;

	internal static readonly string[] Names = { "killed", "lost", "harvested", "dug", "built", "crafted" };
}

internal sealed class MatchTally
{
	internal const int MaxTeams = 16;

	private const int MaxName = 24;

	private const int Limit = 1000000000;

	private const string Version = "s1";

	private readonly SortedDictionary<int, int[]> _values = new SortedDictionary<int, int[]>();

	private readonly Dictionary<int, string> _names = new Dictionary<int, string>();

	// The waves survived: the best value seen (the game's own count, the same on every player).
	internal int Waves { get; private set; }

	internal int TeamCount
	{
		get { return _values.Count; }
	}

	internal IEnumerable<int> Teams
	{
		get { return _values.Keys; }
	}

	internal void Clear()
	{
		_values.Clear();
		_names.Clear();
		Waves = 0;
	}

	internal void Add(int team, int kind, int amount)
	{
		if (kind < 0 || kind >= StatKind.Count || amount <= 0 || team < 0)
		{
			return;
		}
		int[] row = Row(team);
		if (row != null)
		{
			row[kind] = (int)Math.Min((long)Limit, (long)row[kind] + amount);
		}
	}

	internal int Get(int team, int kind)
	{
		return (_values.TryGetValue(team, out int[] row) && kind >= 0 && kind < StatKind.Count) ? row[kind] : 0;
	}

	internal void SetName(int team, string name)
	{
		if (_values.ContainsKey(team) || _values.Count < MaxTeams)
		{
			_names[team] = Clean(name);
			Row(team);
		}
	}

	internal string NameOf(int team)
	{
		return _names.TryGetValue(team, out string name) && name.Length > 0 ? name : "Team " + (team + 1);
	}

	internal void NoteWaves(int waves)
	{
		if (waves > Waves)
		{
			Waves = Math.Min(waves, Limit);
		}
	}

	private int[] Row(int team)
	{
		if (!_values.TryGetValue(team, out int[] row))
		{
			if (_values.Count >= MaxTeams)
			{
				return null;
			}
			row = new int[StatKind.Count];
			_values[team] = row;
		}
		return row;
	}

	private static string Clean(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return string.Empty;
		}
		StringBuilder builder = new StringBuilder();
		foreach (char c in name)
		{
			builder.Append((c == '|' || c == '#' || c == ',' || c == '\n' || c == '\r') ? ' ' : c);
		}
		string clean = builder.ToString().Trim();
		return clean.Length > MaxName ? clean.Substring(0, MaxName) : clean;
	}

	// One line: s1|waves|team#name#v0,v1,...|team#name#...
	internal string Serialize()
	{
		StringBuilder builder = new StringBuilder(Version);
		builder.Append('|').Append(Waves.ToString(CultureInfo.InvariantCulture));
		foreach (KeyValuePair<int, int[]> row in _values)
		{
			builder.Append('|').Append(row.Key.ToString(CultureInfo.InvariantCulture)).Append('#').Append(_names.TryGetValue(row.Key, out string name) ? name : string.Empty).Append('#');
			for (int i = 0; i < StatKind.Count; i++)
			{
				builder.Append(i == 0 ? string.Empty : ",").Append(row.Value[i].ToString(CultureInfo.InvariantCulture));
			}
		}
		return builder.ToString();
	}

	// What another player sent. False for anything that is not a well-formed text (nothing is changed then).
	internal static bool TryParse(string text, out MatchTally tally)
	{
		tally = null;
		if (string.IsNullOrEmpty(text) || text.Length > 4000)
		{
			return false;
		}
		string[] parts = text.Split('|');
		if (parts.Length < 2 || parts.Length > 2 + MaxTeams || parts[0] != Version || !TryNumber(parts[1], out int waves))
		{
			return false;
		}
		MatchTally result = new MatchTally();
		result.Waves = waves;
		for (int i = 2; i < parts.Length; i++)
		{
			string[] fields = parts[i].Split('#');
			string[] numbers = (fields.Length == 3) ? fields[2].Split(',') : null;
			if (numbers == null || numbers.Length != StatKind.Count || !TryNumber(fields[0], out int team))
			{
				return false;
			}
			int[] row = result.Row(team);
			if (row == null)
			{
				return false;
			}
			for (int k = 0; k < StatKind.Count; k++)
			{
				if (!TryNumber(numbers[k], out row[k]))
				{
					return false;
				}
			}
			result._names[team] = Clean(fields[1]);
		}
		tally = result;
		return true;
	}

	private static bool TryNumber(string text, out int value)
	{
		return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= Limit;
	}

	// The lines the chat and the panel show.
	internal string Format()
	{
		StringBuilder builder = new StringBuilder();
		builder.Append("Waves survived: ").Append(Waves);
		foreach (KeyValuePair<int, int[]> row in _values)
		{
			builder.Append('\n').Append(NameOf(row.Key)).Append(':');
			for (int i = 0; i < StatKind.Count; i++)
			{
				builder.Append(i == 0 ? " " : ", ").Append(StatKind.Names[i]).Append(' ').Append(row.Value[i]);
			}
		}
		return builder.ToString();
	}
}
