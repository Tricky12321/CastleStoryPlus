namespace CastleStoryPlus.Horde;

// Co-op Invasion with a colour (faction) for every player, as pure decisions (no Unity, no game): when the game's one-colour
// limits are replaced and by what. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class SeparateColoursRules
{
	// The game's own "no limit" for a faction count: GameParam.MaxFactionCount then reads it as "as many as the faction
	// infos there are" (a new game: the colours of the game mode's factions.lua, four in Invasion; a saved game: the
	// colours it was saved with) and the lobby's player-per-faction minimum is not checked. Conquest's COOP presets use it.
	internal const int Unlimited = -1;

	// Whether the limits are replaced. setting: the host's choice. A saved game that holds several colours must load with
	// them whatever the setting says today (the preset would put everyone back into one colour), so for a saved game
	// the setting does not matter; a one-colour save has one faction info, which keeps it one colour anyway.
	internal static bool Active(bool setting, string gamemode, bool multiplayer, bool savedGame)
	{
		return (setting || savedGame) && SettingScopeRules.Applies(SettingScopeRules.Setting.SeparateColours, gamemode, multiplayer, true);
	}

	// The most colours the lobby offers: the preset's own limit, or all the colours there are.
	internal static int MaxFactions(bool active, int presetMax)
	{
		return active ? Unlimited : presetMax;
	}

	// The preset's "at least this many players per colour" (Invasion co-op: 1) would make the lobby invalid until all
	// four colours are taken, and move players between colours to fix it.
	internal static int MinPlayersPerFaction(bool active, int presetMin)
	{
		return active ? Unlimited : presetMin;
	}

	// The starting crystals of separate colours are all made on the map's first starting point (the game's Invasion
	// script), so they are put in a ring around it whatever the setting for it says.
	internal static bool CrystalsTogether(bool setting, bool separateColoursActive)
	{
		return setting || separateColoursActive;
	}
}
