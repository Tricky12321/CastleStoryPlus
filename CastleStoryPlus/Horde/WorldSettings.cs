using System;
using System.IO;
using Brix.Assets;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine.Networking;

namespace CastleStoryPlus.Horde;

// The game settings (HordeSettings) kept with the world. The host (or a single player) writes the values in force beside the
// save when the game is saved (castlestoryplus_settings.json, like the other data the mod keeps in a save), and when a
// save is picked, in the lobby or on the load screen, they are the settings of the game: they show in the lobby's rows and
// are what the game starts with, until the host changes one of them (HordeSettings.AdoptWorld). A save made before has no
// file, a new game picks no save: both take the host's own settings (the config). A client takes the host's, as ever.
[Feature(Features.WorldSettings, Features.WorldSettingsInfo)]
internal static class WorldSettings
{
	// Host or single player, when the game has written a save into its folder.
	internal static void Write(string folder)
	{
		try
		{
			WorldSettingsRules.Values values = HordeSettings.Now();
			// The world's own army size (its sv_Settings' mark), not the lobby's choice for new worlds.
			values.ArmySize = Plugin.IsEnabled(Features.ArmySize) ? ArmySize.WorldSize() : HordeRules.LeastArmySize;
			File.WriteAllText(Path.Combine(folder, WorldSettingsRules.FileName), WorldSettingsRules.ToJson(values));
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("WorldSettings: could not save the settings: " + ex.Message);
		}
	}

	// A map was picked (to set up or to load): a save with a settings file brings its settings, any other map takes them away.
	// Nothing picked (the game empties the pick as a game starts) changes nothing.
	internal static void Select(Asset_Map map)
	{
		if (map == null || !HordeSync.CanChoose)
		{
			return;
		}
		WorldSettingsRules.Values found = null;
		if (map.mapType == Asset_Map.MapType.Save && !map.IsNewGame() && !string.IsNullOrEmpty(map.path))
		{
			found = Read(map.path);
		}
		if (found == null && HordeSettings.WorldOverride == null)
		{
			return;
		}
		HordeSettings.WorldOverride = found;
		HordeSettings.ResetToLocal();
		Plugin.Log.LogInfo("WorldSettings: " + ((found != null) ? "the save's settings: crystals together " + found.CrystalsTogether + ", shared storage " + found.SharedStorage + ", separate colours " + found.SeparateColours + ", strength " + found.StrengthMultiplier + "x + " + found.PerPlayerStrength + " per player, army size x" + found.ArmySize : "no settings in the picked map, the host's own are used"));
	}

	private static WorldSettingsRules.Values Read(string folder)
	{
		string file = Path.Combine(folder, WorldSettingsRules.FileName);
		try
		{
			if (!File.Exists(file))
			{
				return null;
			}
			WorldSettingsRules.Values values = WorldSettingsRules.FromJson(File.ReadAllText(file), HordeSettings.FromConfig());
			if (values == null)
			{
				Plugin.Log.LogWarning("WorldSettings: " + file + " is not a settings file this version reads, the host's own settings are used");
			}
			return values;
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("WorldSettings: could not read " + file + ": " + ex.Message);
			return null;
		}
	}
}

// Saves the settings with the game.
[Feature(Features.WorldSettings, Features.WorldSettingsInfo)]
[HarmonyPatch(typeof(Asset_Map), "Disk_Save")]
internal static class WorldSettingsSavePatch
{
	private static void Postfix(Asset_Map __instance)
	{
		if (NetworkServer.active && __instance.mapType == Asset_Map.MapType.Save && !string.IsNullOrEmpty(__instance.path))
		{
			WorldSettings.Write(__instance.path);
		}
	}
}

// A map picked to be loaded (the host's lobby, a single player game) and one picked on the load screen.
[Feature(Features.WorldSettings, Features.WorldSettingsInfo)]
[HarmonyPatch(typeof(GameParam), nameof(GameParam.Map), MethodType.Setter)]
internal static class WorldSettingsMapPatch
{
	private static void Postfix()
	{
		WorldSettings.Select(GameParam.Map);
	}
}

[Feature(Features.WorldSettings, Features.WorldSettingsInfo)]
[HarmonyPatch(typeof(GameParam), nameof(GameParam.SelectedMap), MethodType.Setter)]
internal static class WorldSettingsSelectedMapPatch
{
	private static void Postfix()
	{
		WorldSettings.Select(GameParam.SelectedMap);
	}
}
