using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;

namespace CastleStoryPlus.Mcp.Tools;

// The command line of tools/coop-smoke.py for the arguments of the coop_smoke tool, and what to read back from its output. No
// game and no process here, so it is unit tested (CastleStoryPlus.UnitTests/Mcp).
public static class CoopSmokeArgs
{
	// The API port a player's own game answers on: no tool of the smoke test goes near it.
	public const int UserGamePort = 27860;

	public static List<string> Build(JsonObject arguments)
	{
		List<string> args = new List<string>();
		Add(args, arguments, "gamemode", "--gamemode");
		Add(args, arguments, "preset", "--preset");
		Add(args, arguments, "map", "--map");
		Add(args, arguments, "players", "--players");
		Add(args, arguments, "gameDir", "--game-dir");
		Add(args, arguments, "soak", "--soak");
		foreach (string setting in Settings(arguments["settings"]))
		{
			args.Add("--setting");
			args.Add(setting);
		}
		AddFlag(args, arguments, "matrix", "--matrix");
		AddFlag(args, arguments, "dryRun", "--dry-run");
		AddFlag(args, arguments, "raw", "--raw");
		return args;
	}

	// "Name=Value" lines: an array of them, or one text with commas or semicolons between them.
	public static List<string> Settings(JsonNode node)
	{
		List<string> settings = new List<string>();
		if (node is JsonArray array)
		{
			foreach (JsonNode item in array)
			{
				AddSetting(settings, item == null ? null : item.ToString());
			}
		}
		else if (node != null)
		{
			foreach (string piece in node.ToString().Split(',', ';'))
			{
				AddSetting(settings, piece);
			}
		}
		return settings;
	}

	private static void AddSetting(List<string> settings, string text)
	{
		string trimmed = (text ?? string.Empty).Trim();
		if (trimmed.Length == 0)
		{
			return;
		}
		if (trimmed.IndexOf('=') < 1)
		{
			throw new ArgumentException("'" + trimmed + "' is not Name=Value");
		}
		settings.Add(trimmed);
	}

	// The report's path from the script's last line ("... report <path> exit <code>"), or null.
	public static string ReportPath(string output)
	{
		string[] lines = (output ?? string.Empty).Split('\n');
		for (int i = lines.Length - 1; i >= 0; i--)
		{
			string line = lines[i].TrimEnd('\r');
			int at = line.IndexOf(" report ", StringComparison.Ordinal);
			int exit = line.LastIndexOf(" exit ", StringComparison.Ordinal);
			if (at >= 0 && exit > at)
			{
				return line.Substring(at + " report ".Length, exit - at - " report ".Length).Trim();
			}
		}
		return null;
	}

	// A player's API port from a tool argument; never the player's own game.
	public static int Port(string text)
	{
		if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value < 1 || value > 65535 || value != Math.Floor(value))
		{
			throw new ArgumentException("apiPort must be a port number (27870, 27871, ...), was '" + text + "'");
		}
		if ((int)value == UserGamePort)
		{
			throw new ArgumentException("apiPort " + UserGamePort + " is the API of a person's own game: the smoke test's players answer on 27870 and up");
		}
		return (int)value;
	}

	private static void Add(List<string> args, JsonObject arguments, string name, string flag)
	{
		JsonNode node = arguments[name];
		if (node != null)
		{
			string text = node.ToString();
			if (text.Length > 0)
			{
				args.Add(flag);
				args.Add(text);
			}
		}
	}

	private static void AddFlag(List<string> args, JsonObject arguments, string name, string flag)
	{
		JsonNode node = arguments[name];
		if (node != null && node.ToString().Equals("true", StringComparison.OrdinalIgnoreCase))
		{
			args.Add(flag);
		}
	}
}
