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

	internal static ConfigEntry<float> StrengthMultiplier;

	internal static bool CurrentCrystalsTogether { get; set; }

	internal static bool CurrentSharedStorage { get; set; }

	internal static float CurrentStrengthMultiplier { get; set; } = 1f;

	internal static void Bind(ConfigFile config)
	{
		CrystalsTogether = config.Bind("Horde", "CrystalsTogether", false, "Invasion with several players: every team's crystal spawns next to the others, so the castle is built together.");
		SharedStorage = config.Bind("Horde", "SharedStorage", false, "Allies use each other's stockpiles and weapon racks as their own.");
		StrengthMultiplier = config.Bind("Horde", "StrengthMultiplier", 1f, new ConfigDescription("Corruptron health, damage and wave size relative to the game's own.", new AcceptableValueRange<float>(0.5f, 3f)));
		ResetToLocal();
	}

	// The host's own config values (a single player game, or before the host's values arrive).
	internal static void ResetToLocal()
	{
		CurrentCrystalsTogether = CrystalsTogether.Value;
		CurrentSharedStorage = SharedStorage.Value;
		CurrentStrengthMultiplier = StrengthMultiplier.Value;
	}
}
