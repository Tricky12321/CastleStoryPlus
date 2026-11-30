namespace CastleStoryPlus.Nature;

// When a tree farm is being placed, as pure functions (no Unity, no game). Unit tests: CastleStoryPlus.UnitTests/Nature.
//   A farm is placed with the game's landscape tool, marked by a flag set when the "Tree farm" button starts the tool
//   (TreeFarm.PlacingFarm). The flag outlived the placement (#228): the C# menu's Landscape button and its hotkey start
//   the tool without the game's Lua button that cleared it, so after one farm every new landscape task became a farm.
//   Any other tool now clears the flag, and it only counts while the landscape tool is out. The game switches its tool
//   a frame or more after it is asked for, so the flag is only stale (and cleared) once the landscape tool has been out
//   and is put away (a task placed, right-click, Esc), never while the asked-for tool is still to come.
internal static class TreeFarmPlacementRules
{
	// Whether a farm is being placed: the farm flag is set and the landscape tool is still out.
	internal static bool IsPlacingFarm(bool farmFlag, bool placingLandscape)
	{
		return farmFlag && placingLandscape;
	}

	// After the game has switched its tool: toolSeen notes that the farm's landscape tool came out; a farm flag whose
	// tool was out and no longer is gets dropped. Before the tool first comes out the flag is kept.
	internal static void Track(bool placingLandscape, ref bool farmFlag, ref bool toolSeen)
	{
		if (!farmFlag)
		{
			toolSeen = false;
			return;
		}
		if (placingLandscape)
		{
			toolSeen = true;
		}
		else if (toolSeen)
		{
			farmFlag = false;
			toolSeen = false;
		}
	}

	// Whether the Landscape button is lit: the landscape tool is out, and not for a farm (the "Tree farm" button is lit then).
	internal static bool LandscapeHighlight(bool placingLandscape, bool placingFarm)
	{
		return placingLandscape && !placingFarm;
	}

	// Whether the selected task's popup shows the landscape task's "raise all" and "dig all": a farm never digs or fills.
	internal static bool ShowsLevelActions(bool isLandscape, bool isFarm)
	{
		return isLandscape && !isFarm;
	}
}
