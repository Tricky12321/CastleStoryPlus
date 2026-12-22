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
// "WAVES" heading, a dropdown per setting (the game's own panels, as the difficulty's) and "Save as preset". Shown for a
// new Invasion world only (a saved world keeps its own settings). The host and a single player choose; a client sees the
// host's values (once the host sent them) and has no save button.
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
		double presetValue = WaveSettingsRules.PresetValue(setting, WaveSettings.SettingsOf(preset));
		double current = WaveSettings.Current(setting, preset);
		// Only the values that make a world that can start with the other rows as they are (and the value now).
		IDictionary<string, double> values = WaveSettings.IsClient ? WaveSettings.HostValues : WaveSettings.Values(preset);
		List<double> allowed = new List<double>();
		foreach (double option in WaveSettingsRules.Options(setting, presetValue, current))
		{
			if (Math.Abs(option - current) < 0.0001 || WaveSettingsRules.Allowed(setting, option, values))
			{
				allowed.Add(option);
			}
		}
		double[] options = allowed.ToArray();
		int index = WaveSettingsRules.IndexOf(options, current);
		panel._keyLabel.text = setting.Label;
		panel._keyLabel.color = BaseMenu.Colors.Black;
		panel._valueLabel.color = BaseMenu.Colors.Black;
		panel._arrowImage.color = BaseMenu.Colors.Black;
		panel._arrowImage.gameObject.SetActive(editable);
		panel._dropdown.interactable = editable;
		panel._dropdown.onValueChanged.RemoveAllListeners();
		List<Dropdown.OptionData> labels = new List<Dropdown.OptionData>();
		foreach (double option in options)
		{
			labels.Add(new Dropdown.OptionData(WaveSettingsRules.Label(setting, option)));
		}
		if (!SameOptions(panel._dropdown.options, labels))
		{
			panel._dropdown.options = labels;
		}
		panel._dropdown.value = index;
		panel._valueLabel.text = WaveSettingsRules.Label(setting, options[index]);
		panel._dropdown.onValueChanged.AddListener((int chosen) =>
		{
			if (!editable || chosen < 0 || chosen >= options.Length)
			{
				return;
			}
			WaveSettings.Choose(setting, menu.DisplayedPreset, options[chosen]);
			panel._valueLabel.text = WaveSettingsRules.Label(setting, options[chosen]);
			MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Select);
		});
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

	private static bool SameOptions(List<Dropdown.OptionData> have, List<Dropdown.OptionData> want)
	{
		if (have == null || have.Count != want.Count)
		{
			return false;
		}
		for (int i = 0; i < want.Count; i++)
		{
			if (have[i].text != want[i].text)
			{
				return false;
			}
		}
		return true;
	}
}
