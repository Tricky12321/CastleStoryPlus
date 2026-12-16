using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;

namespace CastleStoryPlus.Mcp.Tools;

// The command line of tools/ui-sweep.py for the arguments of the ui_sweep tool. No game and no process here, so it is
// unit tested (CastleStoryPlus.UnitTests/Mcp).
public static class UiSweepArgs
{
	public static List<string> Build(JsonObject arguments)
	{
		JsonNode port = arguments["apiPort"];
		if (port == null || port.ToString().Length == 0)
		{
			throw new ArgumentException("apiPort is required: the API port of a test player with a game going (27870 and up; the sweep never touches 27860, a person's own game)");
		}
		List<string> args = new List<string> { "--port", CoopSmokeArgs.Port(port.ToString()).ToString(CultureInfo.InvariantCulture) };
		foreach (string skip in Skips(arguments["skip"]))
		{
			args.Add("--skip");
			args.Add(skip);
		}
		JsonNode settle = arguments["settleSeconds"];
		if (settle != null)
		{
			if (!double.TryParse(settle.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || seconds < 0 || seconds > 30)
			{
				throw new ArgumentException("settleSeconds must be 0 to 30, was '" + settle + "'");
			}
			args.Add("--settle");
			args.Add(seconds.ToString(CultureInfo.InvariantCulture));
		}
		if (IsTrue(arguments["screenshots"]))
		{
			args.Add("--screenshots");
		}
		if (IsTrue(arguments["dryRun"]))
		{
			args.Add("--dry-run");
		}
		return args;
	}

	// Parts of button names or labels to leave out: an array, or one text with commas between them.
	public static List<string> Skips(JsonNode node)
	{
		List<string> skips = new List<string>();
		IEnumerable<string> pieces = node is JsonArray array ? Items(array) : (node == null ? Array.Empty<string>() : node.ToString().Split(','));
		foreach (string piece in pieces)
		{
			string trimmed = (piece ?? string.Empty).Trim();
			if (trimmed.Length > 0)
			{
				skips.Add(trimmed);
			}
		}
		return skips;
	}

	private static IEnumerable<string> Items(JsonArray array)
	{
		foreach (JsonNode item in array)
		{
			yield return item == null ? null : item.ToString();
		}
	}

	private static bool IsTrue(JsonNode node)
	{
		return node != null && node.ToString().Equals("true", StringComparison.OrdinalIgnoreCase);
	}
}
