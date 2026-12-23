namespace CastleStoryPlus.Metallurgy;

// The label and tooltip of a quarry's or tunnel's "Keep" button for a resource the mod adds (coal, blue crystal). The
// game has articles only for its own three (stone, iron, brimstone); these buttons used the brimstone one, so their
// tooltip read "Keep Brimstone".
internal static class KeepResourceText
{
	internal static string Label(string resource)
	{
		return "Keep " + resource;
	}

	// The text under the heading, worded as the game's own ("Bricktrons will bring back harvested brimstone").
	internal static string Info(string resource)
	{
		return "Bricktrons will bring back harvested " + resource;
	}

	internal static string Tooltip(string resource)
	{
		return GameUi.TooltipRules.Compose(Label(resource), Info(resource));
	}

	// The tooltip as a Lua string literal, for the Lua menu's handle.
	internal static string LuaTooltip(string resource)
	{
		return "\"" + Tooltip(resource).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
	}
}
