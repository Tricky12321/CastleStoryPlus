namespace CastleStoryPlus.Army;

// The decisions of Drop kit (DropKit, #257) as plain functions, with no call into the game or Unity, so they can be
// tested without the game (CastleStoryPlus.UnitTests). DropKit holds the game side.
internal static class DropKitRules
{
	// The game's own button (its order drops every tool where the bricktron stands), never shown by the game.
	public const string ButtonName = "UnequipTools";

	public const string Label = "Drop kit";

	public const string Icon = "_Drop_There";

	// No ':', '/' or '"' in it: the wheel files' reader cuts a line at them.
	public const string Tooltip = "Drop the kit on the ground where the bricktron stands. It becomes a builder and goes back to work, and the kit stays an item the workers can pick up and store on a weapon stand later. For when no weapon stand is left to put the kit away.";

	// The wheel's buttons file with the game's button relabelled as Drop kit (name, icon, tooltip); its condition and
	// action stay the game's. Any other text is returned as it is.
	public static string Relabel(string text)
	{
		if (text == null || !text.Contains("BUTTON " + ButtonName))
		{
			return text;
		}
		string[] lines = text.Replace("\r\n", "\n").Split('\n');
		bool inButton = false;
		bool changed = false;
		for (int i = 0; i < lines.Length; i++)
		{
			string trimmed = lines[i].Trim();
			if (trimmed.StartsWith("BUTTON "))
			{
				inButton = trimmed == "BUTTON " + ButtonName;
				continue;
			}
			if (!inButton)
			{
				continue;
			}
			string indent = lines[i].Substring(0, lines[i].Length - lines[i].TrimStart().Length);
			string value = null;
			switch (Key(trimmed))
			{
				case "Name":
					value = Label;
					break;
				case "Icon":
					value = Icon;
					break;
				case "Tooltip":
					value = Tooltip;
					break;
			}
			if (value != null)
			{
				lines[i] = indent + Key(trimmed) + " : " + value;
				changed = true;
			}
		}
		return changed ? string.Join("\n", lines) : text;
	}

	private static string Key(string line)
	{
		int colon = line.IndexOf(':');
		return (colon < 0) ? string.Empty : line.Substring(0, colon).Trim();
	}

	// Client: whether a selected bricktron can be told to drop its kit. mine: the player's own; builder: it has no kit.
	public static bool CanDrop(bool mine, bool builder)
	{
		return mine && !builder;
	}

	// Host: whether a bricktron whose class just changed takes up work at once. host: the decision runs on the host;
	// players: a player's bricktron (not an enemy); dropKitOrder: it is dropping its kit on the player's order; builder:
	// it is a builder now (its kit is on the ground).
	public static bool ResumeAtOnce(bool host, bool players, bool dropKitOrder, bool builder)
	{
		return host && players && dropKitOrder && builder;
	}
}
