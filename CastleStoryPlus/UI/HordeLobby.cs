using System.Collections.Generic;
using Brix.Engine;
using Brix.Network;
using Brix.UI.Builder.Menu;
using CastleStoryPlus.Core;
using CastleStoryPlus.Horde;
using CastleStoryPlus.Invasion;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static CastleStoryPlus.UI.UiKit;

namespace CastleStoryPlus.UI;

// The old, floating panel of the lobby's game settings: the settings are now rows of the game's own settings list
// (NativeLobbyRows), and this panel shows only when the lobby has been open for a few seconds and none of those rows was
// ever refreshed, i.e. the game's list was not found (the log says so once). It is the same settings in the left column
// above "Max bricktrons per task" and "Cheats", in two groups:
// "Game" (crystals together, separate colours, shared storage and weapon racks) and "Enemies" (horde
// strength). The host changes them (each write goes back to its [Horde] config), the other players see what the host
// chose. A row shows only where it does something in the game mode and preset the host picked (SettingScopeRules, read
// from the host's synced parameters, so a client's lobby shows the same rows); a group with no row has no heading.
[Feature(Features.HordeLobby, Features.HordeLobbyInfo)]
internal class HordeLobby : MonoBehaviour
{
	// Set by the lobby menu opening and closing (HordeLobbyOpenPatch).
	internal static bool LobbyOpen;

	// When the lobby opened (HordeLobbyOpenPatch).
	internal static float OpenedAt;

	// How long the lobby may be open without a native row refreshing before the old panel takes over.
	private const float NativeGraceSeconds = 4f;

	private static bool _loggedFallback;

	private const float Bottom = 200f;

	private const float Gap = 8f;

	private GameObject _canvas;

	private RectTransform _panel;

	private Text _info;

	private Text _strength;

	private Button _strengthLess;

	private Button _strengthMore;

	private int _players = 1;

	private float _playersAt = -10f;

	private Text _perPlayer;

	private Text _effective;

	private Button _perPlayerLess;

	private Button _perPlayerMore;

	private Button _crystals;

	private Button _storage;

	private Button _separate;

	private readonly List<KeyValuePair<GameObject, SettingScopeRules.Setting>> _rows = new List<KeyValuePair<GameObject, SettingScopeRules.Setting>>();

	private GameObject _gameHeading;

	private GameObject _enemiesHeading;

	private static void Enable()
	{
		Plugin.Root.AddComponent<HordeLobby>();
	}

	private void Awake()
	{
		_canvas = CreateCanvas("HordeLobbyCanvas", transform, 905);
		GameObject panel = CreatePanel("InvasionPanel", _canvas.transform);
		panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
		_panel = panel.GetComponent<RectTransform>();
		_panel.anchorMin = _panel.anchorMax = Vector2.zero;
		_panel.pivot = Vector2.zero;
		_panel.anchoredPosition = new Vector2(0f, Bottom);
		_panel.sizeDelta = new Vector2(364f, 0f);
		VerticalLayoutGroup layout = panel.AddComponent<VerticalLayoutGroup>();
		layout.padding = new RectOffset(14, 14, 10, 12);
		layout.spacing = 6f;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		panel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		Transform header = CreateRow(panel.transform, 28f);
		Text title = CreateText(header, "GAME SETTINGS", 22, Yellow, TextAnchor.MiddleLeft);
		title.fontStyle = FontStyle.Bold;
		Flexible(title.gameObject);

		_gameHeading = CreateHeading(panel.transform, "Game");
		Transform crystalsRow = Row(panel.transform, SettingScopeRules.Setting.CrystalsTogether);
		Flexible(CreateText(crystalsRow, "Crystals together", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_crystals = CreateButton(crystalsRow, string.Empty, 80f, ToggleCrystals);

		Transform separateRow = Row(panel.transform, SettingScopeRules.Setting.SeparateColours);
		Flexible(CreateText(separateRow, "Separate colours", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_separate = CreateButton(separateRow, string.Empty, 80f, ToggleSeparate);

		Transform storageRow = Row(panel.transform, SettingScopeRules.Setting.SharedStorage);
		Flexible(CreateText(storageRow, "Shared storage & racks", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_storage = CreateButton(storageRow, string.Empty, 80f, ToggleStorage);

		_enemiesHeading = CreateHeading(panel.transform, "Enemies");
		Transform strengthRow = Row(panel.transform, SettingScopeRules.Setting.EnemyStrength);
		Flexible(CreateText(strengthRow, "Horde strength", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_strengthLess = CreateButton(strengthRow, "-", 28f, () => ChangeStrength(-1));
		_strength = CreateText(strengthRow, string.Empty, 18, Yellow, TextAnchor.MiddleCenter);
		Fixed(_strength.gameObject, 52f, 24f);
		_strengthMore = CreateButton(strengthRow, "+", 28f, () => ChangeStrength(1));

		Transform perPlayerRow = Row(panel.transform, SettingScopeRules.Setting.PerPlayerStrength);
		Flexible(CreateText(perPlayerRow, "More per player", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_perPlayerLess = CreateButton(perPlayerRow, "-", 28f, () => ChangePerPlayer(-1));
		_perPlayer = CreateText(perPlayerRow, string.Empty, 18, Yellow, TextAnchor.MiddleCenter);
		Fixed(_perPlayer.gameObject, 52f, 24f);
		_perPlayerMore = CreateButton(perPlayerRow, "+", 28f, () => ChangePerPlayer(1));
		Transform effectiveRow = Row(panel.transform, SettingScopeRules.Setting.PerPlayerStrength);
		_effective = CreateText(effectiveRow, string.Empty, 15, TextColor, TextAnchor.MiddleLeft);
		Flexible(_effective.gameObject);

		_info = CreateText(panel.transform, string.Empty, 15, TextColor, TextAnchor.UpperLeft);
		_canvas.SetActive(false);
	}

	// The lobby has been open past the grace time and no native row has refreshed since it opened.
	private static bool NativeRowsMissing()
	{
		bool missing = Time.unscaledTime - OpenedAt > NativeGraceSeconds && NativeLobbyRows.LastRefresh < OpenedAt;
		if (missing && !_loggedFallback)
		{
			_loggedFallback = true;
			Plugin.Log.LogWarning("HordeLobby: the game's settings list was not found in this lobby, showing the old settings panel instead");
		}
		return missing;
	}

	private Transform Row(Transform parent, SettingScopeRules.Setting setting)
	{
		Transform row = CreateRow(parent, 28f);
		_rows.Add(new KeyValuePair<GameObject, SettingScopeRules.Setting>(row.gameObject, setting));
		return row;
	}

	private static GameObject CreateHeading(Transform parent, string title)
	{
		Transform row = CreateRow(parent, 24f);
		Text text = CreateText(row, title.ToUpperInvariant(), 16, Yellow, TextAnchor.MiddleLeft);
		text.fontStyle = FontStyle.Bold;
		Flexible(text.gameObject);
		return row.gameObject;
	}

	private static void ChangeStrength(int direction)
	{
		if (HordeSync.CanChoose)
		{
			// A loaded save's own settings become the host's before one of them changes, so the others stay.
			HordeSettings.AdoptWorld();
			HordeSettings.StrengthMultiplier.Value = HordeRules.StepStrength(HordeSettings.StrengthMultiplier.Value, direction);
			HordeSync.Changed();
		}
	}

	private static void ChangePerPlayer(int direction)
	{
		if (HordeSync.CanChoose)
		{
			// A loaded save's own settings become the host's before one of them changes, so the others stay.
			HordeSettings.AdoptWorld();
			HordeSettings.PerPlayerStrength.Value = HordeRules.StepPerPlayer(HordeSettings.PerPlayerStrength.Value, direction);
			HordeSync.Changed();
		}
	}

	private static void ToggleCrystals()
	{
		if (HordeSync.CanChoose)
		{
			// A loaded save's own settings become the host's before one of them changes, so the others stay.
			HordeSettings.AdoptWorld();
			HordeSettings.CrystalsTogether.Value = !HordeSettings.CrystalsTogether.Value;
			HordeSync.Changed();
		}
	}

	private static void ToggleSeparate()
	{
		if (HordeSync.CanChoose)
		{
			// A loaded save's own settings become the host's before one of them changes, so the others stay.
			HordeSettings.AdoptWorld();
			HordeSettings.SeparateColours.Value = !HordeSettings.SeparateColours.Value;
			HordeSync.Changed();
			// The lobby's colour limits are worked out again, as they otherwise change with the preset only.
			SeparateColours.Refresh();
		}
	}

	private static void ToggleStorage()
	{
		if (HordeSync.CanChoose)
		{
			// A loaded save's own settings become the host's before one of them changes, so the others stay.
			HordeSettings.AdoptWorld();
			HordeSettings.SharedStorage.Value = !HordeSettings.SharedStorage.Value;
			HordeSync.Changed();
		}
	}

	private void Update()
	{
		bool shown = LobbyOpen && Neo.IsMultiplayer && UNetManager.instance != null && UNetManager.instance.LocalLobbyPlayer != null && SceneManager.GetActiveScene().name == "SceneMenu" && NativeRowsMissing();
		if (_canvas.activeSelf != shown)
		{
			_canvas.SetActive(shown);
		}
		if (!shown)
		{
			return;
		}
		// Above the panels that show under it ("Max bricktrons per task", else "Cheats").
		RectTransform below = TaskCrewSizeLobby.ShownPanel ?? CheatGuardLobby.ShownPanel;
		float y = (below != null) ? below.anchoredPosition.y + below.rect.height + Gap : Bottom;
		if (!Mathf.Approximately(_panel.anchoredPosition.y, y))
		{
			_panel.anchoredPosition = new Vector2(0f, y);
		}
		Refresh();
	}

	private bool AnyRowShown(SettingScopeRules.Group group)
	{
		foreach (KeyValuePair<GameObject, SettingScopeRules.Setting> row in _rows)
		{
			if (SettingScopeRules.GroupOf(row.Value) == group && SettingScope.Applies(row.Value))
			{
				return true;
			}
		}
		return false;
	}

	private void Refresh()
	{
		bool host = HordeSync.CanChoose;
		float strength = HordeSettings.CurrentStrengthMultiplier;
		SetText(_strength, strength.ToString("0.##") + "x");
		SetOnOff(_crystals, HordeSettings.CurrentCrystalsTogether, host);
		SetOnOff(_storage, HordeSettings.CurrentSharedStorage, host);
		// Only the rows that do something in this game mode and preset, under the heading of their group.
		foreach (KeyValuePair<GameObject, SettingScopeRules.Setting> row in _rows)
		{
			SetActive(row.Key, SettingScope.Applies(row.Value));
		}
		// A heading only over rows this panel has (it has no army size row: the native rows have it).
		SetActive(_gameHeading, AnyRowShown(SettingScopeRules.Group.Game));
		SetActive(_enemiesHeading, AnyRowShown(SettingScopeRules.Group.Enemies));
		SetOnOff(_separate, HordeSettings.CurrentSeparateColours, host);
		float perPlayer = HordeSettings.CurrentPerPlayerStrength;
		SetText(_perPlayer, "+" + Mathf.RoundToInt(perPlayer * 100f) + "%");
		if (Time.unscaledTime - _playersAt >= 0.5f)
		{
			_playersAt = Time.unscaledTime;
			_players = HordeStrength.PlayerCount();
		}
		SetText(_effective, "Strength now: " + HordeStrengthRules.Describe(strength, perPlayer, _players));
		_perPlayerLess.interactable = host && perPlayer > HordeRules.LeastPerPlayer + 0.001f;
		_perPlayerMore.interactable = host && perPlayer < HordeRules.MostPerPlayer - 0.001f;
		_strengthLess.interactable = host && strength > HordeRules.LeastStrength + 0.001f;
		_strengthMore.interactable = host && strength < HordeRules.MostStrength - 0.001f;
		SetText(_info, "The horde's health, damage and size scale with its strength, and grow with every extra player." + (host ? " Host only." : " The host decides."));
	}

	private static void SetActive(GameObject go, bool active)
	{
		if (go.activeSelf != active)
		{
			go.SetActive(active);
		}
	}

	private static void SetText(Text text, string value)
	{
		if (text.text != value)
		{
			text.text = value;
		}
	}

	private static void SetOnOff(Button button, bool on, bool host)
	{
		Text text = button.GetComponentInChildren<Text>();
		SetText(text, on ? "ON" : "OFF");
		text.color = on ? Yellow : TextColor;
		button.interactable = host;
	}
}

[Feature(Features.HordeLobby, Features.HordeLobbyInfo)]
[HarmonyPatch(typeof(LobbyMenu), "OpenSelf")]
internal static class HordeLobbyOpenPatch
{
	private static void Postfix()
	{
		HordeLobby.LobbyOpen = true;
		HordeLobby.OpenedAt = Time.unscaledTime;
	}
}

[Feature(Features.HordeLobby, Features.HordeLobbyInfo)]
[HarmonyPatch(typeof(LobbyMenu), "CloseSelf")]
internal static class HordeLobbyClosePatch
{
	private static void Postfix()
	{
		HordeLobby.LobbyOpen = false;
	}
}
