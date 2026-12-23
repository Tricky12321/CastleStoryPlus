using System;
using System.Collections.Generic;
using Brix.Assets;
using Brix.Engine;
using Brix.UI.Builder.Menu;
using Brix.UI.Builder.Panel;
using Brix.UI.Icons;
using CastleStoryPlus.Core;
using CastleStoryPlus.Presets;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace CastleStoryPlus.UI;

// The wave settings (WaveSettings) as rows of the game's own settings list on the new game screen and in the lobby: a
// "WAVES" heading, a row per setting (the game's own panels, as the difficulty's, each a box to type its number in, with
// its description as a tooltip: LobbyRowWidgets, #292) and "Save as preset". Shown for a new Invasion world only (a saved
// world keeps its own settings). The host and a single player choose; a client sees the host's values (once the host sent
// them) and has no save button.
[Feature(Features.WaveSettings, Features.WaveSettingsInfo)]
[HarmonyPatch(typeof(BaseMapStarterMenu), "Footer", MethodType.Getter)]
internal static class WaveSettingsRows
{
	// The footer's own rows (map, mode, preset) first, then WaveInterval's "Waves every", this group, then the game and
	// enemy settings (NativeLobbyRows): each inserts at the same place, so the one that runs last is on top (the random
	// world's rows, at normal priority, come between "Waves every" and this group).
	[HarmonyPriority(Priority.HigherThanNormal)]
	private static void Postfix(BaseMapStarterMenu __instance, ref PanelList __result)
	{
		if (__result == null)
		{
			return;
		}
		BaseMapStarterMenu menu = __instance;
		bool reskin = menu.IsReskin;
		List<BasePanel> entries = new List<BasePanel>();
		Action<LabelPanelComponent> heading = (LabelPanelComponent panel) => RefreshHeading(menu, panel);
		// The label panel's layout widget would show a hidden heading again (with its placeholder text): no widgets.
		entries.Add((BasePanel)LabelPanel.New(heading, heading).IgnoreWidgets());
		foreach (WaveSettingsRules.Setting setting in WaveSettingsRules.All)
		{
			WaveSettingsRules.Setting captured = setting;
			Action<DropdownPanelComponent> refresh = (DropdownPanelComponent panel) => RefreshRow(menu, captured, panel);
			entries.Add(DropdownPanel.New(refresh, refresh).As(reskin ? DropdownPanel.Variant.StandardBigReskin : DropdownPanel.Variant.StandardBig));
		}
		Action<LegacyButtonPanelComponent> save = (LegacyButtonPanelComponent panel) => RefreshSave(menu, panel);
		entries.Add(LegacyButtonPanelComponent.Build(save, save).As(LegacyButtonPanelComponent.BasePanel.Variant.LegacyReskin_DblTxt_RightIcon));
		int at = Math.Min(3, __result.Count);
		foreach (BasePanel entry in entries)
		{
			__result.Insert(at++, entry);
		}
	}

	// A new Invasion world is set up on this screen (not a saved one, the world editor, the credit island or the map list),
	// and on a client the host's values are there.
	internal static bool Shown(BaseMapStarterMenu menu)
	{
		if (menu.DisplayedMap == null || !WaveSettings.IsInvasion(menu.DisplayedMode) || !menu.IsNewGame || menu.IsExistingAsset || menu.IsWorldEditorMenu || menu.IsCreditIslandMenu || LobbyMenu.IsMapLibrary)
		{
			return false;
		}
		return !WaveSettings.IsClient || WaveSettings.HostValues != null;
	}

	private static bool Editable(BaseMapStarterMenu menu)
	{
		return !WaveSettings.IsClient && menu.IsNotMultiplayerOrIsHost;
	}

	private static void SetShown(Component panel, bool shown)
	{
		if (panel.gameObject.activeSelf != shown)
		{
			panel.gameObject.SetActive(shown);
		}
	}

	private static void RefreshHeading(BaseMapStarterMenu menu, LabelPanelComponent panel)
	{
		bool shown = Shown(menu);
		SetShown(panel, shown);
		Text text = panel.GetComponentInChildren<Text>(true);
		if (!shown || text == null)
		{
			return;
		}
		text.text = "WAVES";
		text.color = BaseMenu.Colors.Black;
		text.fontStyle = FontStyle.Bold;
		text.alignment = TextAnchor.MiddleLeft;
	}

	// A box to type the setting's number in (#292): what is typed is kept in the row's range and on its step, and made one
	// a world can start with given the other rows (WaveSettingsRules.Fit).
	private static void RefreshRow(BaseMapStarterMenu menu, WaveSettingsRules.Setting setting, DropdownPanelComponent panel)
	{
		bool shown = Shown(menu);
		SetShown(panel, shown);
		if (!shown)
		{
			return;
		}
		Asset_GamemodePreset preset = menu.DisplayedPreset;
		bool editable = Editable(menu);
		double current = WaveSettings.Current(setting, preset);
		panel._keyLabel.text = setting.Label;
		panel._keyLabel.color = BaseMenu.Colors.Black;
		panel._arrowImage.color = BaseMenu.Colors.Black;
		LobbyRowWidgets.SetTip(panel, setting.Description + " " + NumberBoxRules.Hint(setting.Range, Unit(setting)));
		LobbyRowWidgets.ShowNumber(panel, editable, WaveSettingsRules.Label(setting, current), NumberBoxRules.EditText(setting.Range, current), (string typed) =>
		{
			Asset_GamemodePreset now = menu.DisplayedPreset;
			IDictionary<string, double> values = WaveSettings.Values(now);
			if (!editable || !WaveSettingsRules.Fit(setting, typed, values, out double value))
			{
				MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Wrong);
				return null;
			}
			if (Math.Abs(value - WaveSettings.Current(setting, now)) < 1e-6)
			{
				return WaveSettingsRules.Label(setting, value);
			}
			WaveSettings.Choose(setting, now, value);
			MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Select);
			return WaveSettingsRules.Label(setting, value);
		});
	}

	private static string Unit(WaveSettingsRules.Setting setting)
	{
		return (setting.Format == WaveSettingsRules.Format.Minutes || setting.Format == WaveSettingsRules.Format.HeadStart) ? " minutes" : string.Empty;
	}

	private static void RefreshSave(BaseMapStarterMenu menu, LegacyButtonPanelComponent panel)
	{
		bool shown = Shown(menu) && Editable(menu) && menu.DisplayedPreset != null;
		SetShown(panel, shown);
		if (!shown)
		{
			return;
		}
		panel._label.text = "SAVE AS PRESET";
		panel._label.color = BaseMenu.Colors.Black;
		panel._keyLabel.text = "These wave settings as a new preset";
		panel._keyLabel.color = BaseMenu.Colors.Black;
		LobbyRowWidgets.SetTip(panel, "Writes these wave settings as a preset of your own (in the game's folder for players' presets); it shows in the preset list from then on.");
		if (panel._selectionImage != null)
		{
			panel._selectionImage.color = BaseMenu.Colors.Black;
			panel._selectionImage.sprite = IconKeys._UI_Big_Arrow_Right.Get64();
		}
		panel._button.interactable = true;
		panel._button.onClick.RemoveAllListeners();
		panel._button.onClick.AddListener(() =>
		{
			Asset_GamemodePreset saved = WaveSettings.SaveAsPreset(menu.DisplayedPreset);
			if (saved == null)
			{
				MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Wrong);
				return;
			}
			// Single player: the new preset is picked; its values are the ones shown, so the rows stay as they are. A host
			// keeps the preset picked: the other players do not have the new file, and the game cannot load a preset a
			// player does not have (the lobby's values reach them anyway).
			if (!menu.IsMultiplayer)
			{
				menu.DisplayedPreset = saved;
			}
			MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Submit);
			menu.Refresh();
		});
	}
}
