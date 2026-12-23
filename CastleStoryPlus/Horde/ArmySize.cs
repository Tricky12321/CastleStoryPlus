using System;
using System.Collections.Generic;
using Brix.Assets;
using Brix.Engine;
using CastleStoryPlus.Core;
using HarmonyLib;
using MoonSharp.Interpreter;
using UnityEngine.Networking;

namespace CastleStoryPlus.Horde;

// Army size (#294): a new Invasion or Conquest world with double or triple the armies on both sides. The host (or a
// single player) picks it in the lobby (NativeLobbyRows, "Army size", HordeSettings.ArmySize, sent to the other players
// with the other game settings so their lobby shows it, HordeSync); as the game mode's script is loaded for a new world,
// its settings (sv_Settings) are scaled after the preset's and the lobby's wave settings (ArmySizeRules): the starting
// workers, knights and archers and the bricktron limit, and in Invasion the waves' budget, so every wave has that many
// times the enemies (the horde strength multiplies on top, as before). The host's game spawns the bricktrons and the
// waves, and the limit reaches the other players with the game's rules (BricktronCapSync), so the clients need nothing
// else. The game saves sv_Settings with the world, so a loaded save keeps its sizes; a saved world is never scaled again.
[Feature(Features.ArmySize, Features.ArmySizeInfo)]
[HarmonyPatch(typeof(Asset_Gamemode), "ApplyPresetSettingsToScript")]
internal static class ArmySize
{
	// The game mode script of the game the host loaded last (new or saved world): its sv_Settings, as the game has them
	// when the world is saved (a saved world's own replace the preset's as it loads), hold the world's real army size.
	private static Script _script;

	// The army size of the loaded world (the mark its sv_Settings carry, 1 for a world never scaled), for the save's
	// settings file (WorldSettings): a loaded save is written with its own size, not the host's choice for new worlds.
	internal static int WorldSize()
	{
		try
		{
			Table settings = (_script != null) ? _script.Globals["sv_Settings"] as Table : null;
			DynValue mark = (settings != null) ? settings.Get(ArmySizeRules.MarkKey) : DynValue.Nil;
			return (mark.Type == DataType.Number) ? HordeRules.ClampArmySize((int)Math.Round(mark.Number)) : HordeRules.LeastArmySize;
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("ArmySize: could not read the world's army size: " + ex.Message);
			return HordeRules.LeastArmySize;
		}
	}

	// After the preset's settings and the lobby's wave settings (WaveSettingsApplyPatch, normal priority).
	[HarmonyPriority(Priority.Low)]
	private static void Postfix(Asset_Gamemode __instance, Script script)
	{
		try
		{
			if (!NetworkServer.active || script == null || __instance == null)
			{
				return;
			}
			_script = script;
			string mode = ArmySizeRules.AppliesTo(__instance.codename) ? __instance.codename : __instance.shortCodename;
			int size = HordeSettings.CurrentArmySize;
			if (size <= 1 || !ArmySizeRules.AppliesTo(mode))
			{
				return;
			}
			Asset_Map map = GameParam.Map;
			if (map != null && !map.IsNewGame())
			{
				return;
			}
			Table settings = script.Globals["sv_Settings"] as Table;
			if (settings == null)
			{
				return;
			}
			Dictionary<string, double> values = new Dictionary<string, double>();
			foreach (string key in Keys())
			{
				DynValue value = settings.Get(key);
				if (value.Type == DataType.Number)
				{
					values[key] = value.Number;
				}
			}
			Dictionary<string, double> changed = ArmySizeRules.Scaled(mode, size, values);
			if (changed.Count == 0)
			{
				return;
			}
			foreach (KeyValuePair<string, double> value in changed)
			{
				settings[value.Key] = value.Value;
			}
			Plugin.Log.LogInfo("ArmySize: the new " + mode + " world is x" + size + ": " + ArmySizeRules.Describe(values, changed));
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("ArmySize: could not scale the new world's armies: " + ex.Message);
		}
	}

	private static IEnumerable<string> Keys()
	{
		yield return ArmySizeRules.MarkKey;
		foreach (string key in ArmySizeRules.UnitKeys)
		{
			yield return key;
		}
		foreach (string key in ArmySizeRules.WaveKeys)
		{
			yield return key;
		}
	}
}
