using System;
using System.Collections.Generic;
using Brix.Assets;
using CastleStoryPlus.Core;
using HarmonyLib;
using MoonSharp.Interpreter;

namespace CastleStoryPlus.Presets;

// The game mode preset's values go into the script one by one (PresetValueRules, #283): a value the script cannot take
// is left out with a warning instead of throwing and leaving the rest of the preset unset, and a number or switch written
// as text becomes the number or switch. No preset at all (a player who does not have the host's own preset file) leaves
// the script's defaults, with a warning, where the game threw while loading the game mode.
[Feature]
[HarmonyPatch(typeof(Asset_Gamemode), "ApplyPresetSettingsToScript")]
internal static class PresetValues
{
	private static bool Prefix(Script script, Asset_GamemodePreset preset)
	{
		try
		{
			Apply(script, preset);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("PresetValues: the preset's values could not all be set: " + ex.Message);
		}
		return false;
	}

	internal static void Apply(Script script, Asset_GamemodePreset preset)
	{
		Table table = (script != null) ? script.Globals["sv_Settings"] as Table : null;
		if (table == null)
		{
			return;
		}
		Dictionary<string, object> settings = (preset != null) ? preset.settings : null;
		if (settings == null)
		{
			Plugin.Log.LogWarning("PresetValues: no preset to read (" + ((preset != null) ? preset.codename : "none found") + "), the game mode's own settings are used");
			return;
		}
		foreach (KeyValuePair<string, object> setting in settings)
		{
			PresetValueRules.Kind current = KindOf(table.Get(setting.Key));
			if (!PresetValueRules.ToScriptValue(setting.Value, current, out object value, out string problem))
			{
				Plugin.Log.LogWarning("PresetValues: preset " + preset.codename + ": \"" + setting.Key + "\" is left at the game mode's default, " + problem);
				continue;
			}
			try
			{
				table[setting.Key] = value;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("PresetValues: preset " + preset.codename + ": \"" + setting.Key + "\" could not be set: " + ex.Message);
			}
		}
	}

	private static PresetValueRules.Kind KindOf(DynValue value)
	{
		switch (value.Type)
		{
			case DataType.Number:
				return PresetValueRules.Kind.Number;
			case DataType.Boolean:
				return PresetValueRules.Kind.Switch;
			case DataType.String:
				return PresetValueRules.Kind.Text;
			default:
				return PresetValueRules.Kind.None;
		}
	}
}
