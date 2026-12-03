using Brix.Engine;
using Brix.Network;
using Brix.UI.Builder.Menu;
using CastleStoryPlus.Core;
using CastleStoryPlus.Horde;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static CastleStoryPlus.UI.UiKit;

namespace CastleStoryPlus.UI;

// The lobby's game settings (HordeSync): crystals together, shared storage and weapon racks, and
// horde strength, in the left column above "Max bricktrons per task" and "Cheats". The host changes them (each write goes
// back to its [Horde] config), the other players see what the host chose. They show for every game mode: a lobby
// panel that follows the mode would need the mode's own settings, which a client does not have before the map loads.
[Feature(Features.HordeLobby, Features.HordeLobbyInfo)]
internal class HordeLobby : MonoBehaviour
{
	// Set by the lobby menu opening and closing (HordeLobbyOpenPatch).
	internal static bool LobbyOpen;

	private const float Bottom = 200f;

	private const float Gap = 8f;

	private GameObject _canvas;

	private RectTransform _panel;

	private Text _info;

	private Text _strength;

	private Button _strengthLess;

	private Button _strengthMore;

	private Button _crystals;

	private Button _storage;

	private Button _separate;

	private GameObject _separateRow;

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

		Transform crystalsRow = CreateRow(panel.transform, 28f);
		Flexible(CreateText(crystalsRow, "Crystals together", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_crystals = CreateButton(crystalsRow, string.Empty, 80f, ToggleCrystals);

		Transform separateRow = CreateRow(panel.transform, 28f);
		_separateRow = separateRow.gameObject;
		Flexible(CreateText(separateRow, "Separate colours", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_separate = CreateButton(separateRow, string.Empty, 80f, ToggleSeparate);

		Transform storageRow = CreateRow(panel.transform, 28f);
		Flexible(CreateText(storageRow, "Shared storage & racks", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_storage = CreateButton(storageRow, string.Empty, 80f, ToggleStorage);

		Transform strengthRow = CreateRow(panel.transform, 28f);
		Flexible(CreateText(strengthRow, "Horde strength", 17, TextColor, TextAnchor.MiddleLeft).gameObject);
		_strengthLess = CreateButton(strengthRow, "-", 28f, () => ChangeStrength(-1));
		_strength = CreateText(strengthRow, string.Empty, 18, Yellow, TextAnchor.MiddleCenter);
		Fixed(_strength.gameObject, 52f, 24f);
		_strengthMore = CreateButton(strengthRow, "+", 28f, () => ChangeStrength(1));

		_info = CreateText(panel.transform, string.Empty, 15, TextColor, TextAnchor.UpperLeft);
		_canvas.SetActive(false);
	}

	private static void ChangeStrength(int direction)
	{
		if (HordeSync.CanChoose)
		{
			HordeSettings.StrengthMultiplier.Value = HordeRules.StepStrength(HordeSettings.StrengthMultiplier.Value, direction);
			HordeSync.Changed();
		}
	}

	private static void ToggleCrystals()
	{
		if (HordeSync.CanChoose)
		{
			HordeSettings.CrystalsTogether.Value = !HordeSettings.CrystalsTogether.Value;
			HordeSync.Changed();
		}
	}

	private static void ToggleSeparate()
	{
		if (HordeSync.CanChoose)
		{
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
			HordeSettings.SharedStorage.Value = !HordeSettings.SharedStorage.Value;
			HordeSync.Changed();
		}
	}

	private void Update()
	{
		bool shown = LobbyOpen && Neo.IsMultiplayer && UNetManager.instance != null && UNetManager.instance.LocalLobbyPlayer != null && SceneManager.GetActiveScene().name == "SceneMenu";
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

	private void Refresh()
	{
		bool host = HordeSync.CanChoose;
		float strength = HordeSettings.CurrentStrengthMultiplier;
		SetText(_strength, strength.ToString("0.##") + "x");
		SetOnOff(_crystals, HordeSettings.CurrentCrystalsTogether, host);
		SetOnOff(_storage, HordeSettings.CurrentSharedStorage, host);
		// Only for the game modes it does something in (Invasion).
		string mode = (GameParam.instance != null) ? GameParam.instance.Parameters.ModeCodeName : null;
		bool separateApplies = SettingScopeRules.Applies(SettingScopeRules.Setting.SeparateColours, mode, true, true);
		if (_separateRow.activeSelf != separateApplies)
		{
			_separateRow.SetActive(separateApplies);
		}
		SetOnOff(_separate, HordeSettings.CurrentSeparateColours, host);
		_strengthLess.interactable = host && strength > HordeRules.LeastStrength + 0.001f;
		_strengthMore.interactable = host && strength < HordeRules.MostStrength - 0.001f;
		SetText(_info, "The horde's health, damage and size scale with its strength." + (host ? " Host only." : " The host decides."));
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
