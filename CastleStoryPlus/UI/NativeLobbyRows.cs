using System;
using System.Collections.Generic;
using Brix.Assets;
using Brix.Engine;
using Brix.UI.Builder.Menu;
using Brix.UI.Builder.Panel;
using CastleStoryPlus.Core;
using CastleStoryPlus.Horde;
using CastleStoryPlus.Invasion;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace CastleStoryPlus.UI;

// The game settings (HordeSettings) as rows of the game's own settings list: the list under the map, with the game mode
// and difficulty, on the new game screen of a single player game and in the lobby of a multiplayer one (the game builds
// both from BaseMapStarterMenu.Footer). The rows are the game's own dropdown panels, so they have its fonts, colours,
// spacing and sounds, and they move with the list at every resolution, instead of floating over the lobby (HordeLobby, the
// fallback). They come in two groups, "Game" and "Enemies", and a row shows only where it does something in the mode and
// preset picked (SettingScopeRules), a group without a row has no heading. The host (or a single player) changes them, each
// change goes back to its [Horde] config and to the other players (HordeSync); a client sees the host's values and cannot
// change them, as it cannot change the game's own rows. Every row has its description as a tooltip; a row that holds a
// number (the horde strength, its growth per player) is a box to type the number in instead of a list of numbers, kept in
// its range and on its step (LobbyRowWidgets, #292). The rows scroll with the other inserted rows (LobbyRowsScroll).
[Feature(Features.HordeLobby, Features.HordeLobbyInfo)]
[HarmonyPatch(typeof(BaseMapStarterMenu), "Footer", MethodType.Getter)]
internal static class NativeLobbyRows
{
	private sealed class Row
	{
		internal SettingScopeRules.Setting Setting;

		internal string Key;

		// The row's tooltip (#292).
		internal string Tip;

		// The file of the row's icon (ModIcons), or null.
		internal string Icon;

		// A dropdown's choices.
		internal Func<string[]> Options;

		internal Func<int> Current;

		internal Action<int> Choose;

		// A number box instead (#292): what can be typed, the value now (stored unit), setting it, and how it reads.
		internal NumberBoxRules.Range Range;

		internal string Unit;

		internal Func<double> Value;

		internal Action<double> Set;

		internal Func<double, string> Show;

		// Shown only where this is true (a feature of its own that can be off), or always when null.
		internal Func<bool> Enabled;

		// Only a new world takes it: a saved world shows the row as it is, not to be changed.
		internal bool NewWorldOnly;
	}

	private const string MaxFactionsSetting = "MP_MaxFactions";

	private static readonly Row[] Rows = new Row[]
	{
		new Row
		{
			Setting = SettingScopeRules.Setting.CrystalsTogether,
			Icon = "crystals-together",
			Key = "Crystals together",
			Tip = "Every team's crystal starts next to the others, so the castle is built together.",
			Options = OnOff,
			Current = () => HordeSettings.CurrentCrystalsTogether ? 1 : 0,
			Choose = (int i) => HordeSettings.CrystalsTogether.Value = i == 1
		},
		new Row
		{
			Setting = SettingScopeRules.Setting.SeparateColours,
			Icon = "separate-colours",
			Key = "Separate colours",
			Tip = "Co-op Invasion: every player picks their own colour (own bricktrons and crystal), all in one team. Off: everyone plays one colour, as the game's presets do.",
			Options = OnOff,
			Current = () => HordeSettings.CurrentSeparateColours ? 1 : 0,
			Choose = (int i) => HordeSettings.SeparateColours.Value = i == 1
		},
		new Row
		{
			Setting = SettingScopeRules.Setting.SharedStorage,
			Icon = "shared-storage",
			Key = "Shared storage & racks",
			Tip = "Allies use each other's stockpiles and weapon racks as their own.",
			Options = OnOff,
			Current = () => HordeSettings.CurrentSharedStorage ? 1 : 0,
			Choose = (int i) => HordeSettings.SharedStorage.Value = i == 1
		},
		new Row
		{
			Setting = SettingScopeRules.Setting.SharedBuildings,
			Icon = "shared-storage",
			Key = "Shared buildings",
			Tip = "Allied players see each other's blueprints (build orders) as their own; each player keeps their own crystal.",
			Options = OnOff,
			Current = () => HordeSettings.CurrentSharedBuildings ? 1 : 0,
			Choose = (int i) => HordeSettings.SharedBuildings.Value = i == 1
		},
		new Row
		{
			Setting = SettingScopeRules.Setting.ArmySize,
			Key = "Army size",
			Tip = "New worlds: every player's starting bricktrons and the base bricktron limit times this (Housing research adds its bonus on top), and in Invasion every wave has this many times the enemies too (on top of the horde strength). Bigger games, as fair as before.",
			Options = () => new string[] { ArmySizeRules.Label(1), ArmySizeRules.Label(2), ArmySizeRules.Label(3) },
			Current = () => HordeSettings.CurrentArmySize - 1,
			Choose = (int i) =>
			{
				if (HordeSettings.ArmySize != null)
				{
					HordeSettings.ArmySize.Value = HordeRules.ClampArmySize(i + 1);
				}
			},
			Enabled = () => Plugin.IsEnabled(Features.ArmySize) && HordeSettings.ArmySize != null,
			NewWorldOnly = true
		},
		new Row
		{
			Setting = SettingScopeRules.Setting.EnemyStrength,
			Icon = "enemy-strength",
			Key = "Horde strength",
			Tip = "The enemies' health, damage and wave size relative to the game's own (1 = as the game).",
			Range = new NumberBoxRules.Range { Min = HordeRules.LeastStrength, Max = HordeRules.MostStrength, Step = 0.05, Scale = 1 },
			Unit = string.Empty,
			Value = () => HordeSettings.CurrentStrengthMultiplier,
			Set = (double v) => HordeSettings.StrengthMultiplier.Value = HordeRules.ClampStrength((float)v),
			Show = (double v) => LobbyRowRules.StrengthLabel((float)v)
		},
		new Row
		{
			Setting = SettingScopeRules.Setting.PerPlayerStrength,
			Icon = "enemy-strength",
			Key = "More per player",
			Tip = "The enemies get this much stronger for every player beyond the first (0 = the same for any number of players).",
			Range = new NumberBoxRules.Range { Min = HordeRules.LeastPerPlayer * 100, Max = HordeRules.MostPerPlayer * 100, Step = 1, Scale = 0.01 },
			Unit = "%",
			Value = () => HordeSettings.CurrentPerPlayerStrength,
			Set = (double v) => HordeSettings.PerPlayerStrength.Value = HordeRules.ClampPerPlayer((float)v),
			Show = (double v) => LobbyRowRules.PerPlayerLabel((float)v)
		}
	};

	// When a row of this list was last refreshed: HordeLobby shows its old panel only if no row ever is (no list found).
	internal static float LastRefresh = -100f;

	// The game-setup screens the rows were made for (single player's new game, the lobby, a loaded game, ...: each builds
	// its own list). Their rows are drawn again only when the game refreshes the screen (a player joins, the map or preset
	// changes), so a value changed from elsewhere (the host's values reaching a client, DevTools) would stay shown with its
	// old text: RefreshOpen asks for that refresh.
	private static readonly List<BaseMapStarterMenu> Menus = new List<BaseMapStarterMenu>();

	// Draws the rows again on the screen that is open (BaseMenu.Refresh does nothing on a closed one).
	internal static void RefreshOpen()
	{
		Menus.RemoveAll(m => m == null);
		foreach (BaseMapStarterMenu menu in Menus.ToArray())
		{
			menu.Refresh();
		}
	}

	private static string[] OnOff()
	{
		return new string[] { LobbyRowRules.OnOffLabel(false), LobbyRowRules.OnOffLabel(true) };
	}

	// After the difficulty (map, mode, difficulty, ...), before the list's spacer. Runs before WaveSettingsRows and
	// WaveInterval, which insert at the same place: their rows come above these.
	[HarmonyPriority(Priority.High)]
	private static void Postfix(BaseMapStarterMenu __instance, ref PanelList __result)
	{
		if (__result == null)
		{
			return;
		}
		BaseMapStarterMenu menu = __instance;
		if (!Menus.Contains(menu))
		{
			Menus.Add(menu);
		}
		List<BasePanel> entries = new List<BasePanel>();
		bool reskin = menu.IsReskin;
		foreach (SettingScopeRules.Group group in new SettingScopeRules.Group[] { SettingScopeRules.Group.Game, SettingScopeRules.Group.Enemies })
		{
			SettingScopeRules.Group current = group;
			entries.Add(Label((LabelPanelComponent panel) => RefreshHeading(menu, current, panel)));
			foreach (Row row in Rows)
			{
				if (SettingScopeRules.GroupOf(row.Setting) != group)
				{
					continue;
				}
				Row captured = row;
				Action<DropdownPanelComponent> refresh = (DropdownPanelComponent panel) => RefreshRow(menu, captured, panel);
				entries.Add(DropdownPanel.New(refresh, refresh).As(reskin ? DropdownPanel.Variant.StandardBigReskin : DropdownPanel.Variant.StandardBig));
			}
			if (group == SettingScopeRules.Group.Enemies)
			{
				entries.Add(Label((LabelPanelComponent panel) => RefreshStrengthNow(menu, panel)));
			}
		}
		int at = Math.Min(3, __result.Count);
		foreach (BasePanel entry in entries)
		{
			__result.Insert(at++, entry);
		}
	}

	// A label of the list (a group's heading, the strength line) that shows only when refresh says so. The game's label
	// panel has a layout widget that shows the panel again on every refresh, after the panel's own refresh hid it, so a
	// hidden heading came back with the label's placeholder text ("Next wave starts in:", #283). The panel's widgets are
	// left out: the refresh sets the text, colour and alignment itself.
	private static BasePanel Label(Action<LabelPanelComponent> refresh)
	{
		return (BasePanel)LabelPanel.New(refresh, refresh).IgnoreWidgets();
	}

	// The picked game mode, whether the game is a hosted one and whether the lobby lets several factions in, for the scope
	// rules. False where no game is set up on the screen (no map, the world editor, the credit island, the map library).
	private static bool Context(BaseMapStarterMenu menu, out string mode, out bool multiplayer, out bool severalFactions)
	{
		mode = string.Empty;
		multiplayer = false;
		severalFactions = false;
		Asset_Gamemode gamemode = menu.DisplayedMode;
		if (menu.DisplayedMap == null || gamemode == null || menu.IsWorldEditorMenu || menu.IsCreditIslandMenu || LobbyMenu.IsMapLibrary)
		{
			return false;
		}
		mode = !string.IsNullOrEmpty(gamemode.codename) ? gamemode.codename : (gamemode.shortCodename ?? string.Empty);
		multiplayer = menu.IsMultiplayer;
		Asset_GamemodePreset preset = menu.DisplayedPreset;
		object max = (preset != null && preset.settings != null && preset.settings.ContainsKey(MaxFactionsSetting)) ? preset.settings[MaxFactionsSetting] : null;
		bool colours = SeparateColoursRules.Active(HordeSettings.CurrentSeparateColours, mode, multiplayer, false);
		severalFactions = LobbyRowRules.SeveralFactions(LobbyRowRules.PresetMaxFactions(max), colours);
		return true;
	}

	private static bool Applies(BaseMapStarterMenu menu, SettingScopeRules.Setting setting)
	{
		return Context(menu, out string mode, out bool multiplayer, out bool several) && SettingScopeRules.Applies(setting, mode, multiplayer, several);
	}

	// A group's heading shows over at least one row shown (a row may also be hidden by its own feature or a saved world).
	private static bool GroupApplies(BaseMapStarterMenu menu, SettingScopeRules.Group group)
	{
		if (!Context(menu, out string mode, out bool multiplayer, out bool several) || !SettingScopeRules.GroupApplies(group, mode, multiplayer, several))
		{
			return false;
		}
		foreach (Row row in Rows)
		{
			if (SettingScopeRules.GroupOf(row.Setting) == group && RowShown(menu, row))
			{
				return true;
			}
		}
		return false;
	}

	private static bool RowShown(BaseMapStarterMenu menu, Row row)
	{
		return Applies(menu, row.Setting) && (row.Enabled == null || row.Enabled()) && (!row.NewWorldOnly || NewWorld(menu));
	}

	private static void RefreshRow(BaseMapStarterMenu menu, Row row, DropdownPanelComponent panel)
	{
		LastRefresh = Time.unscaledTime;
		bool shown = RowShown(menu, row);
		if (panel.gameObject.activeSelf != shown)
		{
			panel.gameObject.SetActive(shown);
		}
		if (!shown)
		{
			return;
		}
		// The host and a single player choose, a client sees the host's values.
		bool editable = HordeSync.CanChoose && menu.IsNotMultiplayerOrIsHost;
		panel._keyLabel.text = row.Key;
		ShowIcon(panel, row.Icon);
		panel._keyLabel.color = BaseMenu.Colors.Black;
		panel._valueLabel.color = BaseMenu.Colors.Black;
		panel._arrowImage.color = BaseMenu.Colors.Black;
		if (row.Range != null)
		{
			LobbyRowWidgets.SetTip(panel, row.Tip + " " + NumberBoxRules.Hint(row.Range, row.Unit));
			RefreshNumber(menu, row, panel, editable);
			return;
		}
		LobbyRowWidgets.SetTip(panel, row.Tip);
		LobbyRowWidgets.ShowDropdown(panel);
		string[] options = row.Options();
		int index = Mathf.Clamp(row.Current(), 0, options.Length - 1);
		panel._arrowImage.gameObject.SetActive(editable);
		panel._dropdown.interactable = editable;
		panel._dropdown.onValueChanged.RemoveAllListeners();
		if (!SameOptions(panel._dropdown.options, options))
		{
			panel._dropdown.options = new List<Dropdown.OptionData>();
			foreach (string label in options)
			{
				panel._dropdown.options.Add(new Dropdown.OptionData(label));
			}
		}
		panel._dropdown.value = index;
		panel._valueLabel.text = options[index];
		panel._dropdown.onValueChanged.AddListener((int chosen) =>
		{
			if (!editable || chosen < 0 || chosen >= options.Length)
			{
				return;
			}
			Apply(row, () => row.Choose(chosen));
			panel._valueLabel.text = options[chosen];
			MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Select);
		});
	}

	// A row that holds a number: a box to type it in (#292).
	private static void RefreshNumber(BaseMapStarterMenu menu, Row row, DropdownPanelComponent panel, bool editable)
	{
		double value = row.Value();
		LobbyRowWidgets.ShowNumber(panel, editable, row.Show(value), NumberBoxRules.EditText(row.Range, value), (string typed) =>
		{
			if (!editable || !NumberBoxRules.TryFit(row.Range, typed, out double fitted))
			{
				MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Wrong);
				return null;
			}
			if (Math.Abs(fitted - row.Value()) < 1e-6)
			{
				// The same value: nothing to save or send (a loaded save's settings stay its own).
				return row.Show(row.Value());
			}
			Apply(row, () => row.Set(fitted));
			MenuSound.PlaySound(menu.SoundPrefix, MenuSound.Suffix.Select);
			return row.Show(row.Value());
		});
	}

	// A change of the host (or a single player): saved in the config and sent to the other players.
	private static void Apply(Row row, Action change)
	{
		// A world's own settings (a loaded save) become the host's before one of them is changed, so the others stay.
		HordeSettings.AdoptWorld();
		change();
		HordeSync.Changed();
		if (row.Setting == SettingScopeRules.Setting.SeparateColours)
		{
			// The lobby's colour limits are worked out again, as they otherwise change with the preset only.
			SeparateColours.Refresh();
		}
	}

	// A new world is set up on this screen (not a saved one).
	private static bool NewWorld(BaseMapStarterMenu menu)
	{
		return menu.IsNewGame && !menu.IsExistingAsset;
	}

	private const string IconName = "CSP_Icon";

	private static readonly Vector3[] Corners = new Vector3[4];

	// The row's icon just left of the dropdown arrow, where the row is empty: the left end holds the value and the key,
	// and the game's layout puts them back where they were when they are moved. Made once per panel (the panels are made
	// again each time the screen opens) and placed again on every refresh, since the row is laid out after it is made.
	// No icon file: the row stays as the game's own.
	private static void ShowIcon(DropdownPanelComponent panel, string icon)
	{
		Transform host = panel._keyLabel.transform.parent;
		if (string.IsNullOrEmpty(icon) || host == null)
		{
			return;
		}
		int size = ModIcons.SizeFor(Screen.height);
		Transform existing = host.Find(IconName);
		RectTransform rect;
		if (existing != null)
		{
			rect = (RectTransform)existing;
		}
		else
		{
			Sprite sprite = ModIcons.Get(icon, size);
			if (sprite == null)
			{
				return;
			}
			GameObject go = new GameObject(IconName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
			go.transform.SetParent(host, false);
			go.GetComponent<LayoutElement>().ignoreLayout = true;
			Image image = go.GetComponent<Image>();
			image.sprite = sprite;
			image.raycastTarget = false;
			rect = go.GetComponent<RectTransform>();
			rect.pivot = new Vector2(1f, 0.5f);
			rect.sizeDelta = new Vector2(size, size);
		}
		// Kept beside the arrow every frame: a row refreshed before the game laid it out has its arrow at the left end.
		LobbyIconPlace place = rect.GetComponent<LobbyIconPlace>() ?? rect.gameObject.AddComponent<LobbyIconPlace>();
		place.Arrow = panel._arrowImage.rectTransform;
		place.Gap = size * 0.5f;
		place.Place();
	}

	// Puts the icon's right edge a little left of the left middle of the row's dropdown arrow.
	internal sealed class LobbyIconPlace : MonoBehaviour
	{
		internal RectTransform Arrow;

		internal float Gap;

		private void LateUpdate()
		{
			Place();
		}

		internal void Place()
		{
			Transform host = transform.parent;
			if (Arrow == null || host == null)
			{
				return;
			}
			Arrow.GetWorldCorners(Corners);
			Vector3 arrowLeft = host.InverseTransformPoint((Corners[0] + Corners[1]) * 0.5f);
			transform.localPosition = new Vector3(arrowLeft.x - Gap, arrowLeft.y, 0f);
		}
	}

	private static bool SameOptions(List<Dropdown.OptionData> have, string[] want)
	{
		if (have == null || have.Count != want.Length)
		{
			return false;
		}
		for (int i = 0; i < want.Length; i++)
		{
			if (have[i].text != want[i])
			{
				return false;
			}
		}
		return true;
	}

	private static Text TextOf(LabelPanelComponent panel)
	{
		return panel.GetComponentInChildren<Text>(true);
	}

	private static void RefreshHeading(BaseMapStarterMenu menu, SettingScopeRules.Group group, LabelPanelComponent panel)
	{
		bool shown = GroupApplies(menu, group);
		if (panel.gameObject.activeSelf != shown)
		{
			panel.gameObject.SetActive(shown);
		}
		Text text = TextOf(panel);
		if (!shown || text == null)
		{
			return;
		}
		text.text = (group == SettingScopeRules.Group.Game) ? "GAME" : "ENEMIES";
		text.color = BaseMenu.Colors.Black;
		text.fontStyle = FontStyle.Bold;
		text.alignment = TextAnchor.MiddleLeft;
		Indent(text);
	}

	// One line under the enemy rows: what the strength comes to with the players there are now.
	private static void RefreshStrengthNow(BaseMapStarterMenu menu, LabelPanelComponent panel)
	{
		bool shown = Applies(menu, SettingScopeRules.Setting.PerPlayerStrength);
		if (panel.gameObject.activeSelf != shown)
		{
			panel.gameObject.SetActive(shown);
		}
		Text text = TextOf(panel);
		if (!shown || text == null)
		{
			return;
		}
		string line = "Strength now: " + HordeStrengthRules.Describe(HordeSettings.CurrentStrengthMultiplier, HordeSettings.CurrentPerPlayerStrength, HordeStrength.PlayerCount());
		if (text.text != line)
		{
			text.text = line;
		}
		text.color = BaseMenu.Colors.Black;
		text.alignment = TextAnchor.MiddleLeft;
		Indent(text);
	}

	// The heading and the strength line start where the rows' text does, not at the panel's edge.
	private static void Indent(Text text)
	{
		RectTransform rect = text.rectTransform;
		if (rect.offsetMin.x < TextIndent)
		{
			rect.offsetMin = new Vector2(TextIndent, rect.offsetMin.y);
			rect.offsetMax = new Vector2(Mathf.Min(rect.offsetMax.x, -TextIndent * 0.5f), rect.offsetMax.y);
		}
	}

	private const float TextIndent = 20f;
}
