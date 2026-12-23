using System;
using BepInEx.Configuration;
using CastleStoryPlus.Core;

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

	internal static ConfigEntry<bool> SharedBuildings;

	internal static ConfigEntry<float> StrengthMultiplier;

	internal static ConfigEntry<float> PerPlayerStrength;

	// Army size (#294, ArmySize): Full edition only; null in Essentials, where it is always x1.
	internal static ConfigEntry<int> ArmySize;

	// x1 while the feature is off, so a host without it never shows the other players another size.
	private static int ConfigArmySize => (ArmySize != null && Plugin.IsEnabled(Features.ArmySize)) ? HordeRules.ClampArmySize(ArmySize.Value) : HordeRules.LeastArmySize;

	private static ConfigEntry<float> _sharedStorageRange;

	// How far (straight line, blocks) a worker goes for an ally's stockpile or rack. The workers' decisions run on the host,
	// so the host's value is the one that counts; it is not sent to the clients.
	internal static float SharedStorageRange => (_sharedStorageRange != null) ? _sharedStorageRange.Value : 300f;

	internal static bool CurrentCrystalsTogether { get; set; }

	internal static bool CurrentSharedStorage { get; set; }

	internal static bool CurrentSeparateColours { get; set; }

	internal static bool CurrentSharedBuildings { get; set; }

	internal static float CurrentStrengthMultiplier { get; set; } = 1f;

	internal static float CurrentPerPlayerStrength { get; set; } = HordeRules.DefaultPerPlayer;

	internal static int CurrentArmySize { get; set; } = HordeRules.LeastArmySize;

	// The player factions (Faction.ID) that turned "Share my storage" off in the game (StorageSharing). The host decides it
	// from the players' choices and sends it with the other settings (HordeSync); a client holds the host's list. Not in
	// the config: it is a choice of one game.
	internal static readonly System.Collections.Generic.HashSet<int> OptedOutFactions = new System.Collections.Generic.HashSet<int>();

	internal static void Bind(ConfigFile config)
	{
		CrystalsTogether = config.Bind("Horde", "CrystalsTogether", false, "Invasion with several players: every team's crystal spawns next to the others, so the castle is built together.");
		SharedStorage = config.Bind("Horde", "SharedStorage", false, "Allies use each other's stockpiles and weapon racks as their own.");
		SeparateColours = config.Bind("Horde", "SeparateColours", false, "Co-op Invasion: every player picks their own colour (own bricktrons and crystal), all in one team; the game's presets put everyone in one colour (off, the default: as the game). Applies to multiplayer Invasion; a saved game with several colours always loads with them, and may not load cleanly without the mod.");
		SharedBuildings = config.Bind("Horde", "SharedBuildings", false, "Allied players see each other's blueprints (build orders) as their own; each player keeps their own crystal.");
		StrengthMultiplier = config.Bind("Horde", "StrengthMultiplier", 1f, new ConfigDescription("Corruptron health, damage and wave size relative to the game's own.", new AcceptableValueRange<float>(0.5f, 3f)));
		PerPlayerStrength = config.Bind("Horde", "PerPlayerStrength", HordeRules.DefaultPerPlayer, new ConfigDescription("Enemies get this much stronger for every player beyond the first: strength x (1 + this x (players - 1)); 0.5 = +50 % per extra player, 0 = off. Applies to the enemy settings only (Invasion waves, Conquest raids).", new AcceptableValueRange<float>(HordeRules.LeastPerPlayer, HordeRules.MostPerPlayer)));
#if !ESSENTIALS
		ArmySize = config.Bind("Horde", "ArmySize", HordeRules.LeastArmySize, new ConfigDescription("New Invasion and Conquest worlds: every player's starting bricktrons and the base bricktron limit times this (the Housing research adds its bonus on top) (1 = the game's own, 2 = double, 3 = triple); in Invasion every wave has this many times the enemies as well, on top of the horde strength.", new AcceptableValueRange<int>(HordeRules.LeastArmySize, HordeRules.MostArmySize)));
#endif
		_sharedStorageRange = config.Bind("Horde", "SharedStorageRange", 300f, new ConfigDescription("Shared storage: the farthest (straight line, in blocks) a worker goes for an ally's stockpile or weapon rack; 0 = any distance.", new AcceptableValueRange<float>(0f, 500f)));
		// The first defaults of these were 0.5 and on; a config still holding them gets the game's own, once (a player who
		// sets them again afterwards keeps them).
		ConfigEntry<bool> moved = config.Bind("Horde", "DefaultsMovedToGame", false, "Set when PerPlayerStrength and SeparateColours were moved from their first defaults (0.5, on) to the game's own (0, off).");
		if (!moved.Value)
		{
			if (Math.Abs(PerPlayerStrength.Value - 0.5f) < 0.0001f)
			{
				PerPlayerStrength.Value = HordeRules.DefaultPerPlayer;
			}
			if (SeparateColours.Value)
			{
				SeparateColours.Value = false;
			}
			moved.Value = true;
		}
		ResetToLocal();
	}

	// The settings a loaded save was made with (WorldSettings), or null: they stand in for the config while that save is the
	// game that is set up or played. A change in the lobby makes them the host's own first (AdoptWorld).
	internal static WorldSettingsRules.Values WorldOverride { get; set; }

	// The host's own config values.
	internal static WorldSettingsRules.Values FromConfig()
	{
		return new WorldSettingsRules.Values
		{
			CrystalsTogether = CrystalsTogether.Value,
			SharedStorage = SharedStorage.Value,
			SeparateColours = SeparateColours.Value,
			SharedBuildings = SharedBuildings.Value,
			StrengthMultiplier = StrengthMultiplier.Value,
			PerPlayerStrength = PerPlayerStrength.Value,
			ArmySize = ConfigArmySize
		};
	}

	// The values of the game now: the loaded save's own (when it kept some) or the host's config values.
	internal static WorldSettingsRules.Values Now()
	{
		return new WorldSettingsRules.Values
		{
			CrystalsTogether = CurrentCrystalsTogether,
			SharedStorage = CurrentSharedStorage,
			SeparateColours = CurrentSeparateColours,
			SharedBuildings = CurrentSharedBuildings,
			StrengthMultiplier = CurrentStrengthMultiplier,
			PerPlayerStrength = CurrentPerPlayerStrength,
			ArmySize = CurrentArmySize
		};
	}

	// The host's own values (a single player game, or before the host's values arrive), or the loaded save's.
	internal static void ResetToLocal()
	{
		WorldSettingsRules.Values values = WorldOverride ?? FromConfig();
		CurrentCrystalsTogether = values.CrystalsTogether;
		CurrentSharedStorage = values.SharedStorage;
		CurrentSeparateColours = values.SeparateColours;
		CurrentSharedBuildings = values.SharedBuildings;
		CurrentStrengthMultiplier = values.StrengthMultiplier;
		CurrentPerPlayerStrength = values.PerPlayerStrength;
		CurrentArmySize = HordeRules.ClampArmySize(values.ArmySize);
	}

	// A client before its host's values arrive: the defaults (the game's own rules), never its own config, which is not
	// the host's and would make it simulate other rules for the first seconds.
	internal static void ResetToDefaults()
	{
		CurrentCrystalsTogether = (bool)CrystalsTogether.DefaultValue;
		CurrentSharedStorage = (bool)SharedStorage.DefaultValue;
		CurrentSeparateColours = (bool)SeparateColours.DefaultValue;
		CurrentSharedBuildings = (bool)SharedBuildings.DefaultValue;
		CurrentStrengthMultiplier = (float)StrengthMultiplier.DefaultValue;
		CurrentPerPlayerStrength = (float)PerPlayerStrength.DefaultValue;
		CurrentArmySize = HordeRules.LeastArmySize;
	}

	// The loaded save's settings become the host's own (the config), before the host changes one of them: the others keep the
	// values they were shown with, whatever the config said.
	internal static void AdoptWorld()
	{
		WorldSettingsRules.Values world = WorldOverride;
		if (world == null)
		{
			return;
		}
		WorldOverride = null;
		CrystalsTogether.Value = world.CrystalsTogether;
		SharedStorage.Value = world.SharedStorage;
		SeparateColours.Value = world.SeparateColours;
		SharedBuildings.Value = world.SharedBuildings;
		StrengthMultiplier.Value = world.StrengthMultiplier;
		PerPlayerStrength.Value = world.PerPlayerStrength;
		// The army size is not taken over: it is a choice for a new world, and a save keeps its own (in its sv_Settings).
	}
}
