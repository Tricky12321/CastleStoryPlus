using BepInEx.Configuration;

namespace CastleStoryPlus.Horde;

// The co-op Invasion ("horde") settings, chosen by the host in the lobby and sent to every player.
// Each value starts from the host's config ([Horde] in the mod's .cfg); in a multiplayer game the values the host
// sent replace them (HordeSettingsSync), so every machine simulates the same rules.
// Features read the Current* values only; nothing else writes them.
internal static class HordeSettings
{
	internal static ConfigEntry<bool> CrystalsTogether;

	internal static ConfigEntry<bool> SharedStorage;

	internal static ConfigEntry<bool> SeparateColours;

	internal static ConfigEntry<float> StrengthMultiplier;

	internal static ConfigEntry<float> PerPlayerStrength;

	private static ConfigEntry<float> _sharedStorageRange;

	// How far (straight line, blocks) a worker goes for an ally's stockpile or rack. The workers' decisions run on the host,
	// so the host's value is the one that counts; it is not sent to the clients.
	internal static float SharedStorageRange => (_sharedStorageRange != null) ? _sharedStorageRange.Value : 48f;

	internal static bool CurrentCrystalsTogether { get; set; }

	internal static bool CurrentSharedStorage { get; set; }

	internal static bool CurrentSeparateColours { get; set; } = true;

	internal static float CurrentStrengthMultiplier { get; set; } = 1f;

	internal static float CurrentPerPlayerStrength { get; set; } = HordeRules.DefaultPerPlayer;

	// The player factions (Faction.ID) that turned "Share my storage" off in the game (StorageSharing). The host decides it
	// from the players' choices and sends it with the other settings (HordeSync); a client holds the host's list. Not in
	// the config: it is a choice of one game.
	internal static readonly System.Collections.Generic.HashSet<int> OptedOutFactions = new System.Collections.Generic.HashSet<int>();

	internal static void Bind(ConfigFile config)
	{
		CrystalsTogether = config.Bind("Horde", "CrystalsTogether", false, "Invasion with several players: every team's crystal spawns next to the others, so the castle is built together.");
		SharedStorage = config.Bind("Horde", "SharedStorage", false, "Allies use each other's stockpiles and weapon racks as their own.");
		SeparateColours = config.Bind("Horde", "SeparateColours", true, "Co-op Invasion: every player picks their own colour (own bricktrons and crystal), all in one team; the game's presets put everyone in one colour. Applies to multiplayer Invasion; a saved game with several colours always loads with them.");
		StrengthMultiplier = config.Bind("Horde", "StrengthMultiplier", 1f, new ConfigDescription("Corruptron health, damage and wave size relative to the game's own.", new AcceptableValueRange<float>(0.5f, 3f)));
		PerPlayerStrength = config.Bind("Horde", "PerPlayerStrength", HordeRules.DefaultPerPlayer, new ConfigDescription("Enemies get this much stronger for every player beyond the first: strength x (1 + this x (players - 1)); 0.5 = +50 % per extra player, 0 = off. Applies to the enemy settings only (Invasion waves, Conquest raids).", new AcceptableValueRange<float>(HordeRules.LeastPerPlayer, HordeRules.MostPerPlayer)));
		_sharedStorageRange = config.Bind("Horde", "SharedStorageRange", 48f, new ConfigDescription("Shared storage: the farthest (straight line, in blocks) a worker goes for an ally's stockpile or weapon rack; 0 = any distance.", new AcceptableValueRange<float>(0f, 500f)));
		ResetToLocal();
	}

	// The host's own config values (a single player game, or before the host's values arrive).
	internal static void ResetToLocal()
	{
		CurrentCrystalsTogether = CrystalsTogether.Value;
		CurrentSharedStorage = SharedStorage.Value;
		CurrentSeparateColours = SeparateColours.Value;
		CurrentStrengthMultiplier = StrengthMultiplier.Value;
		CurrentPerPlayerStrength = PerPlayerStrength.Value;
	}
}
