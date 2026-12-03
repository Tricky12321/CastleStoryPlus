namespace CastleStoryPlus.Horde;

// Where each of the mod's game settings applies, as a pure function (no Unity): the lobby shows a setting only where
// it does something, and the features read the same answer. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class SettingScopeRules
{
	internal enum Setting
	{
		EnemyStrength,
		CrystalsTogether,
		SharedStorage,
		SeparateColours
	}

	// gamemode: the game mode's codename (invasion, conquest, sandbox, grabthegems, ...). multiplayer: a hosted game.
	// severalFactions: the preset lets more than one player faction into one team (allies of different colours).
	internal static bool Applies(Setting setting, string gamemode, bool multiplayer, bool severalFactions)
	{
		string mode = (gamemode ?? string.Empty).ToLowerInvariant();
		bool invasion = mode == "invasion";
		bool conquest = mode == "conquest";
		switch (setting)
		{
		case Setting.EnemyStrength:
			return invasion || conquest;
		case Setting.CrystalsTogether:
			return multiplayer && severalFactions && (invasion || conquest);
		case Setting.SharedStorage:
			return multiplayer && severalFactions;
		case Setting.SeparateColours:
			return multiplayer && invasion;
		default:
			return false;
		}
	}
}
