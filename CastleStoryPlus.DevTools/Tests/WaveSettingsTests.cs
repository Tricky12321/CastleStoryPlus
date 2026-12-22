using System.Collections;
using System.IO;
using Brix.Assets;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Presets;
using MoonSharp.Interpreter;

namespace CastleStoryPlus.DevTools.Tests;

// The lobby's wave settings (WaveSettings, #283): a choice goes into the game mode's settings over the preset's, only
// for the preset it was made for, and "Save as preset" writes a preset the game's own preset list reads back.
internal static class WaveSettingsTests
{
	[GameTest("Invasion", "Wave settings: a lobby choice goes into the game mode's settings over the preset's, only for the preset it was made for (#283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator ChoiceOverPreset(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.WaveSettings))
		{
			t.Skip("WaveSettings is off");
		}
		Asset_GamemodePreset preset = DefaultPreset(t);
		t.Cleanup(() => WaveSettings.Follow(null));
		WaveSettingsRules.Setting knights = WaveSettingsRules.Find("startingKnightCount");
		WaveSettingsRules.Setting duration = WaveSettingsRules.Find("waveDuration");
		double presetDuration = WaveSettingsRules.PresetValue(duration, WaveSettings.SettingsOf(preset));
		t.Equal(presetDuration, WaveSettings.Current(duration, preset), "A row before any choice (the preset's own value)");
		WaveSettings.Choose(knights, preset, 4);
		t.Equal(4.0, WaveSettings.Current(knights, preset), "The knights row after the choice");
		Script script = new Script();
		script.DoString("sv_Settings = { startingKnightCount = 2, waveDuration = 480 }");
		Table settings = script.Globals.Get("sv_Settings").Table;
		WaveSettings.ApplyTo(settings, preset);
		t.Equal(4.0, settings.Get("startingKnightCount").Number, "Starting knights in the game mode's settings");
		t.Equal(480.0, settings.Get("waveDuration").Number, "A setting nobody chose stays as the preset made it");
		// Choosing the preset's own value again takes the choice back.
		WaveSettings.Choose(knights, preset, WaveSettingsRules.PresetValue(knights, WaveSettings.SettingsOf(preset)));
		t.False(WaveSettings.HasChoices, "A choice back at the preset's value is still kept");
		yield break;
	}

	[GameTest("Invasion", "Wave settings: Save as preset writes a preset the game's preset list reads, with the chosen values over the base preset's (#283)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator SaveAsPreset(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.WaveSettings))
		{
			t.Skip("WaveSettings is off");
		}
		Asset_GamemodePreset preset = DefaultPreset(t);
		t.Cleanup(() => WaveSettings.Follow(null));
		WaveSettingsRules.Setting duration = WaveSettingsRules.Find("waveDuration");
		WaveSettingsRules.Setting multiplier = WaveSettingsRules.Find("waveBudgetMultiplier");
		WaveSettings.Choose(duration, preset, 300);
		WaveSettings.Choose(multiplier, preset, 1.75);
		Asset_GamemodePreset saved = WaveSettings.SaveAsPreset(preset);
		if (saved != null)
		{
			string path = saved.path;
			t.Cleanup(() =>
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				AssetDispensary.presets.RefreshCache();
			});
		}
		t.NotNull(saved, "The saved preset in the game's preset list");
		t.Equal("invasion", saved.targetGamemode, "The saved preset's game mode");
		t.True(saved.path.Replace('\\', '/').Contains("UGC/GMPresets"), "The preset is not in the players' preset folder: " + saved.path);
		t.Equal(300.0, WaveSettingsRules.PresetValue(duration, WaveSettings.SettingsOf(saved)), "Waves every in the saved preset");
		t.Equal(1.75, WaveSettingsRules.PresetValue(multiplier, WaveSettings.SettingsOf(saved)), "The growth multiplier in the saved preset");
		foreach (WaveSettingsRules.Setting setting in WaveSettingsRules.All)
		{
			if (setting != duration && setting != multiplier)
			{
				t.Equal(WaveSettingsRules.PresetValue(setting, WaveSettings.SettingsOf(preset)), WaveSettingsRules.PresetValue(setting, WaveSettings.SettingsOf(saved)), setting.Key + " in the saved preset (the base preset's)");
			}
		}
		t.Equal(preset.playableContext, saved.playableContext, "Where the saved preset can be played (the base preset's)");
		yield break;
	}

	private static Asset_GamemodePreset DefaultPreset(TestContext t)
	{
		foreach (Asset_Gamemode mode in AssetDispensary.gamemodes.SendQuery())
		{
			if (WaveSettings.IsInvasion(mode))
			{
				Asset_GamemodePreset preset = mode.GetDefaultPreset();
				t.NotNull(preset, "Invasion's default preset");
				return preset;
			}
		}
		t.Fail("The game's Invasion game mode was not found");
		return null;
	}
}
