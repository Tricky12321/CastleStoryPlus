namespace CastleStoryPlus.Horde;

// Whether a player sees (and later works on) an allied player's blueprints, as a pure function (no Unity, no game):
// SharedBuildings reads the factions and calls this. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class SharedBuildingRules
{
	// enabled: the host's "shared buildings" setting. sameFaction: the blueprint is the viewer's own (the game shows it
	// anyway). bothPlayers: the viewer and the owner are players' factions, not the neutral or an AI one. allied: the
	// game's relation between the two is Allied.
	internal static bool Sees(bool enabled, bool sameFaction, bool bothPlayers, bool allied)
	{
		return enabled && !sameFaction && bothPlayers && allied;
	}

	// The game shows a blueprint while it holds material or its project shows its goals (BuildGoalProvider); an ally's the
	// same way when it is shared.
	internal static bool ShowBlueprint(bool shared, bool own, bool holdsMaterial, bool goalsVisible)
	{
		return (own || shared) && (holdsMaterial || goalsVisible);
	}
}
