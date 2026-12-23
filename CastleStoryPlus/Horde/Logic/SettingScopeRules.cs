namespace CastleStoryPlus.Horde;

// Where each of the mod's game settings applies, as a pure function (no Unity): the lobby shows a setting only where
// it does something, and the features read the same answer. Unit tests: CastleStoryPlus.UnitTests/Horde.
//
// The settings are general, not Invasion's, and fall into two groups:
// - Game: how the players' own side plays (spawn together, shared storage and buildings, separate colours, army size).
//   They work in any mode where they make sense, with or without enemies.
// - Enemies: how strong the opponents are (strength, strength per player). They work only where enemies exist: the
//   waves of Invasion and the raids of Conquest.
internal static class SettingScopeRules
{
	internal enum Setting
	{
		CrystalsTogether,
		SharedStorage,
		SeparateColours,
		EnemyStrength,
		PerPlayerStrength,
		SharedBuildings,
		ArmySize
	}

	internal enum Group
	{
		Game,
		Enemies
	}

	internal static Group GroupOf(Setting setting)
	{
		return (setting == Setting.EnemyStrength || setting == Setting.PerPlayerStrength) ? Group.Enemies : Group.Game;
	}

	// A game mode a player plays on a map with a home crystal: not the tutorial, the credit island, the world editor or
	// an empty mode.
	internal static bool PlayableMode(string gamemode)
	{
		string mode = (gamemode ?? string.Empty).ToLowerInvariant();
		return mode.Length > 0 && mode != "tutorial" && mode != "creditisland" && mode != "world_editor" && mode != "worldeditor" && mode != "nothing";
	}

	// gamemode: the game mode's codename (invasion, conquest, sandbox, grabthegems, ...). multiplayer: a hosted game.
	// severalFactions: the lobby lets more than one player faction in (allies of different colours, or opposing teams).
	internal static bool Applies(Setting setting, string gamemode, bool multiplayer, bool severalFactions)
	{
		string mode = (gamemode ?? string.Empty).ToLowerInvariant();
		bool withEnemies = mode == "invasion" || mode == "conquest";
		switch (setting)
		{
			case Setting.SharedStorage:
			case Setting.SharedBuildings:
				return PlayableMode(mode) && multiplayer && severalFactions;
			case Setting.CrystalsTogether:
				// Only where the mod changes the start script that puts each faction's crystal (Invasion, Conquest).
				return withEnemies && multiplayer && severalFactions;
			case Setting.SeparateColours:
				// Only Invasion's presets force one colour; the other modes let every player pick.
				return mode == "invasion" && multiplayer;
			case Setting.EnemyStrength:
				return withEnemies;
			case Setting.PerPlayerStrength:
				// With one player the factor is 1: no row.
				return withEnemies && multiplayer;
			case Setting.ArmySize:
				// The modes whose start script spawns each player's bricktrons from sv_Settings (and Invasion's waves).
				return withEnemies;
			default:
				return false;
		}
	}

	// Whether any setting of the group applies: the lobby shows the group's heading only then.
	internal static bool GroupApplies(Group group, string gamemode, bool multiplayer, bool severalFactions)
	{
		foreach (Setting setting in (Setting[])System.Enum.GetValues(typeof(Setting)))
		{
			if (GroupOf(setting) == group && Applies(setting, gamemode, multiplayer, severalFactions))
			{
				return true;
			}
		}
		return false;
	}
}
