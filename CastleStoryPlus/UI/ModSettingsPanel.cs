using Brix.UI.Icons;
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using CastleStoryPlus.Building;
using CastleStoryPlus.Combat;
using CastleStoryPlus.Core;
using CastleStoryPlus.Giant;
using CastleStoryPlus.Market;
using CastleStoryPlus.Menus;
using CastleStoryPlus.Multiplayer;
using CastleStoryPlus.Nature;
using CastleStoryPlus.Pathfinding;
using CastleStoryPlus.Rendering;
using CastleStoryPlus.Saving;
using CastleStoryPlus.WorkerAI;
using UnityEngine;
using UnityEngine.UI;
using static CastleStoryPlus.UI.UiKit;

namespace CastleStoryPlus.UI;

// "Castle Story Plus settings" window, opened from the in-game Settings menu. Every value is a BepInEx
// config entry, so a change here is written to BepInEx/config/com.tricky12321.castlestoryplus.cfg at once.
// Autosave, firefly energy, giant bricktron values, debug mode, keys and feature switches (FeatureToggle) apply immediately.
// On a client of a multiplayer game the game's settings and features are the host's (HostSettings): their rows say
// "set by the host" and cannot be changed; the player's own (graphics, sounds, keys, windows) stay editable.
[Feature]
internal class ModSettingsPanel : MonoBehaviour
{
	private class KeyRow
	{
		public ConfigEntry<KeyCode> Entry;

		public string Prefix;

		public Text Label;
	}

	private class FeatureRow
	{
		public ConfigEntry<bool> Entry;

		public Text Label;

		public Button Button;
	}

#if !ESSENTIALS
	private const float EnergyStep = 0.05f;

	private const float EnergyMin = 1f;

	private const float EnergyMax = 3f;
#endif

	private static readonly Color On = new Color(0.45f, 0.85f, 0.4f, 1f);

	private static readonly Color Off = new Color(0.9f, 0.3f, 0.22f, 1f);

	private static ModSettingsPanel _instance;

	private GameObject _window;

	private Transform _body;

#if !ESSENTIALS
	private Text _autosaveText;
#endif

#if !ESSENTIALS
	private Text _energyText;
#endif

	private Text _feedbackText;

	private readonly List<KeyRow> _keyRows = new List<KeyRow>();

	private readonly List<FeatureRow> _featureRows = new List<FeatureRow>();

	private readonly List<Action> _refreshers = new List<Action>();

	private KeyRow _capturing;

	private int _captureFrame;

	// The HostSettings.Revision the rows were last refreshed for.
	private int _hostRevision;

	private static void Enable()
	{
		LuaInjection.AddAction("ModSettings", Toggle);
		// The C# in-game menu: in the settings sidebar.
		GameUi.GameMenuItems.Extend((GameUi.GameMenuModel menu) => menu.Settings.Find("settings").Add(new GameUi.UiButton
		{
			Id = "modsettings",
			Label = () => "Castle Story Plus settings",
			Icon = () => GameUi.GameUiState.Icon(IconKeys.UI_Settings),
			OnClick = (bool shift, bool ctrl) => Toggle()
		}));
		// After the quicksave button (and the "if not multiplayer" block around it), so it is there in multiplayer too.
		LuaInjection.AddPatch("ModSettings", "LUI/Menus/GameMenu.lua", "h.OnAction = ||MenuCalls.QuickSave()\n\n\t_m.mg.settings:AddChild(h)\n\t_m.mh.settings.onLoad:AddListener(function(m) m.AddMenuHandleToggle(h, _m.sh.settings) end)\n\tend\nend\n", LuaInjection.Mode.InsertAfter, @"
---Castle Story Plus settings (autosave, firefly energy, keys, feature switches)
do
local h = ButtonHandle.New()
h.Icon = ||IconKeys.UI_Settings:Get64()
h.IconColor = ||CastleYellow
h.IconSize = ||32
h.Label = ||""Castle Story Plus settings""
h.hasFgLabel = true
h.OnAction = ||CastleStoryPlus.ModSettings()

_m.mg.settings:AddChild(h)
_m.mh.settings.onLoad:AddListener(function(m) m.AddMenuHandleToggle(h, _m.sh.settings) end)
end
");
	}

	public static void Toggle()
	{
		if (_instance == null)
		{
			GameObject go = new GameObject("ModSettingsPanel");
			_instance = go.AddComponent<ModSettingsPanel>();
			_instance.SetVisible(true);
			return;
		}
		_instance.SetVisible(!_instance._window.activeSelf);
	}

	private void Awake()
	{
		BuildWindow();
		SetVisible(false);
	}

	private void OnDestroy()
	{
		if (_instance == this)
		{
			_instance = null;
		}
	}

	private void SetVisible(bool visible)
	{
		_capturing = null;
		_window.SetActive(visible);
		if (visible)
		{
			_feedbackText.text = string.Empty;
			Refresh();
		}
	}

	private void Update()
	{
		if (!_window.activeSelf)
		{
			return;
		}
		// The host's settings came, changed or went while the window is open.
		if (_hostRevision != HostSettings.Revision)
		{
			Refresh();
		}
		if (_capturing != null)
		{
			UpdateCapture();
		}
		else if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
		{
			SetVisible(false);
		}
	}

	private void Refresh()
	{
		_hostRevision = HostSettings.Revision;
#if !ESSENTIALS
		if (_autosaveText != null)
		{
			_autosaveText.text = AutoSave.Describe(AutoSave.Minutes.Value);
		}
		_energyText.text = "x" + Plugin.EnergyMultiplier.Value.ToString("0.00");
#endif
		foreach (Action refresher in _refreshers)
		{
			refresher();
		}
		foreach (KeyRow row in _keyRows)
		{
			row.Label.text = (row == _capturing) ? "Press a key..." : (row.Prefix + row.Entry.Value);
		}
		bool restartNeeded = false;
		foreach (FeatureRow row in _featureRows)
		{
			bool value = row.Entry.Value;
			bool locked = HostSettings.Locked(row.Entry.Definition);
			row.Label.text = row.Entry.Definition.Key + ": " + (value ? "ON" : "OFF") + (locked ? " (host)" : string.Empty);
			row.Label.color = value ? On : Off;
			row.Button.interactable = !locked;
			if (Plugin.LoadedFeatures.TryGetValue(row.Entry.Definition.Key, out bool loaded) && loaded != value)
			{
				restartNeeded = true;
			}
		}
		if (restartNeeded)
		{
			_feedbackText.text = "Restart the game to apply the feature changes.";
		}
	}

	// ---- actions

#if !ESSENTIALS
	private void StepAutosave(int direction)
	{
		int current = Array.IndexOf(AutoSave.Choices, AutoSave.Minutes.Value);
		if (current < 0)
		{
			// A custom value from the config file: continue from the nearest choice.
			current = 0;
			while (current < AutoSave.Choices.Length - 1 && AutoSave.Choices[current] < AutoSave.Minutes.Value)
			{
				current++;
			}
			if (direction > 0 && AutoSave.Choices[current] > AutoSave.Minutes.Value)
			{
				current--;
			}
		}
		int next = Mathf.Clamp(current + direction, 0, AutoSave.Choices.Length - 1);
		AutoSave.Minutes.Value = AutoSave.Choices[next];
		Refresh();
	}

	private void StepEnergy(int direction)
	{
		float value = Mathf.Round(Plugin.EnergyMultiplier.Value / EnergyStep) * EnergyStep + direction * EnergyStep;
		Plugin.EnergyMultiplier.Value = Mathf.Clamp(value, EnergyMin, EnergyMax);
		Refresh();
	}
#endif

	private void StartCapture(KeyRow row)
	{
		_capturing = row;
		_captureFrame = Time.frameCount;
		Refresh();
	}

	private void UpdateCapture()
	{
		if (Time.frameCount == _captureFrame)
		{
			return;
		}
		if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
		{
			_capturing = null;
			Refresh();
			return;
		}
		if (!UnityEngine.Input.anyKeyDown)
		{
			return;
		}
		foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
		{
			if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6)
			{
				continue;
			}
			if (UnityEngine.Input.GetKeyDown(key))
			{
				_capturing.Entry.Value = key;
				_capturing = null;
				Refresh();
				return;
			}
		}
	}

	private void ToggleFeature(FeatureRow row)
	{
		row.Entry.Value = !row.Entry.Value;
		_feedbackText.text = string.Empty;
		Refresh();
	}

	// ---- window

	private void BuildWindow()
	{
		GameObject canvasGo = CreateCanvas("ModSettingsCanvas", transform, 910);
		_window = CreateWindow(canvasGo.transform, 500f);
		Draggable(_window);
		RectTransform windowRect = _window.GetComponent<RectTransform>();
		windowRect.anchorMin = new Vector2(0.5f, 0.5f);
		windowRect.anchorMax = new Vector2(0.5f, 0.5f);
		windowRect.pivot = new Vector2(0.5f, 0.5f);
		windowRect.anchoredPosition = Vector2.zero;

		Transform header = CreateRow(_window.transform, 30f);
		Text title = CreateText(header, Plugin.Name.ToUpper() + " " + Plugin.Version, 18, Yellow, TextAnchor.MiddleLeft);
		title.fontStyle = FontStyle.Bold;
		Flexible(title.gameObject);
		CreateButton(header, "X", 28f, () => SetVisible(false));

		// Every value of the config file, not only the ones below.
		Transform allRow = CreateRow(_window.transform, 28f);
		Button all = CreateButton(allRow, "All settings (every value in the config file)...", 0f, () =>
		{
			SetVisible(false);
			AllSettingsPanel.Toggle();
		});
		Flexible(all.gameObject);

		// A client of a multiplayer game: whose settings these are.
		Text hostNote = CreateText(_window.transform, "You are in another player's game: the game's settings and features are " + HostSettings.Note + " and cannot be changed here. Your own values are kept for your own games; graphics, sounds, keys and windows stay yours.", 12, Yellow, TextAnchor.UpperLeft);
		hostNote.horizontalOverflow = HorizontalWrapMode.Wrap;
		_refreshers.Add(() => hostNote.gameObject.SetActive(HostSettings.Active));

		// The window has more settings than fit on a screen: the body scrolls, the title stays put.
		_body = CreateScrollList(_window.transform, out LayoutElement bodySize);
		bodySize.minHeight = 720f;
		bodySize.preferredHeight = 720f;
		bodySize.flexibleHeight = 0f;

		AddUpdateRows();

#if !ESSENTIALS
		if (AutoSave.Minutes != null)
		{
			AddSection("SAVING");
			_autosaveText = AddStepperRow("Autosave every", StepAutosave);
		}

		AddSection("ECONOMY");
		_energyText = AddStepperRow("Energy per brewed firefly", StepEnergy, Plugin.EnergyMultiplier);
#endif

		if (HeuristicPatch.Weight != null)
		{
			AddSection("PATHFINDING");
			AddIntStepper("Route search (12 shortest, 45 game)", HeuristicPatch.Weight, 1, 12, 45);
			if (ImproveSearchLimit.Limit != null)
			{
				AddIntStepper("Route straightening nodes (game 100)", ImproveSearchLimit.Limit, 100, 100, 5000);
			}
			if (HeuristicPatch.EnemyWeight != null)
			{
				AddIntStepper("Enemy route search (12 shortest, 45 game)", HeuristicPatch.EnemyWeight, 1, 12, 45);
				AddIntStepper("Enemy search steps per update (game 20)", HeuristicPatch.EnemyBudget, 10, 20, 200);
			}
		}

#if !ESSENTIALS
		if (TaskCrewSize.Setting != null)
		{
			AddSection("TASKS");
			AddIntStepper("Max bricktrons per task (game 8; multiplayer: the host's)", TaskCrewSize.Setting, 1, 1, TaskCrewSize.Most);
		}

		if (AutoCleanup.Radius != null)
		{
			AddSection("AUTO CLEANUP");
			AddIntStepper("Pick up loose items within (blocks)", AutoCleanup.Radius, 5, BaseRanges.Min, BaseRanges.Max);
		}

		if (Economy.WorkshopFetchRange.Default != null)
		{
			AddSection("WORKSHOPS");
			AddIntStepper("Fetch ingredients within (blocks, 0 no limit)", Economy.WorkshopFetchRange.Default, 5, 0, 1000);
		}

		if (AutoRepair.Radius != null)
		{
			AddSection("AUTO REPAIR");
			AddIntStepper("Repair damaged blocks within (blocks)", AutoRepair.Radius, 5, BaseRanges.Min, BaseRanges.Max);
		}

		if (TreeStumps.WorkMultiplier != null)
		{
			AddSection("TREE STUMPS");
			AddFloatStepper("Work to remove, compared to a tree", TreeStumps.WorkMultiplier, 0.5f, 0.5f, 10f, "x0.0");
			AddIntStepper("Logs from a stump (a tree gives 3)", TreeStumps.Logs, 1, 0, 3);
		}

		if (Retreat.HealthThreshold != null)
		{
			AddSection("RETREAT (MELEE)");
			AddFloatStepper("Retreat below health", Retreat.HealthThreshold, 0.05f, 0.05f, 0.9f, "0%");
			AddFloatStepper("Fight again at health", Retreat.ResumeThreshold, 0.05f, 0.1f, 1f, "0%");
		}

		if (WorkerFear.Distance != null)
		{
			AddSection("FEAR (UNARMED WORKERS)");
			AddChoiceRow("Afraid when an enemy is", WorkerFear.Trigger);
			AddIntStepper("Sees enemies within (blocks)", WorkerFear.Distance, 1, 3, 40);
			AddChoiceRow("Run to", WorkerFear.Shelter);
			AddChoiceRow("With no way to safety", WorkerFear.Fallback);
			AddFloatStepper("Back to work after calm (seconds)", WorkerFear.CalmSeconds, 1f, 1f, 120f, "0");
		}

		if (MarketPrices.Fee != null)
		{
			AddSection("MARKET");
			AddFloatStepper("Fee per trade", MarketPrices.Fee, 0.05f, 0.05f, 0.9f, "0%");
			AddFloatStepper("Extra price halves every (minutes)", MarketPrices.RecoveryMinutes, 1f, 1f, 60f, "0");
		}

		if (GiantBricktron.Speed != null)
		{
			AddSection("GIANT BRICKTRON");
			AddFloatStepper("Speed of everything it does", GiantBricktron.Speed, 0.5f, 1f, 5f, "x0.0");
			AddFloatStepper("Health", GiantBricktron.Health, 0.5f, 1f, 5f, "x0.0");
			if (GiantBricktron.UsesDarkCrystals)
			{
				AddIntStepper("Cost (dark crystals)", GiantBricktron.DarkCrystalCost, 5, 0, 500);
			}
			else
			{
				AddFloatStepper("Cost (energy of new bricktrons)", GiantBricktron.CostMultiplier, 0.25f, 0f, 5f, "x0.00");
			}
			AddIntStepper("Bricktrons per giant bricktron", GiantBricktron.BricktronsPerGiant, 1, 1, 30);
		}

		if (SpeedKeys.Speed2 != null)
		{
			AddSection("GAME SPEED (SINGLE PLAYER)");
			AddFloatStepper("Speed of the second speed key", SpeedKeys.Speed2, 0.5f, 1f, 10f, "0.0x");
			AddFloatStepper("Speed of the third speed key", SpeedKeys.Speed3, 0.5f, 1f, 10f, "0.0x");
		}
#endif

		bool lanternRows = false;
#if UNITY6
		lanternRows = Performance.WardEffects.LanternsAlwaysLit != null;
#endif
		if (RendererChoice.Available || lanternRows)
		{
			// The rows shown only while WardEffects runs (the header too when nothing else is in the section).
			int firstWardRow = _body.childCount;
			AddSection("GRAPHICS");
			if (RendererChoice.Available)
			{
				AddRendererRows();
				firstWardRow = _body.childCount;
			}
#if UNITY6
			// The ward light limits of WardEffects (#212): lanterns light the base at night. They only matter while
			// WardEffects runs (FrameSavers on and [Performance] WardEffects on), which can change while the game runs.
			if (lanternRows)
			{
				AddToggleRow("Lanterns always lit at night (not limited by distance or count)", Performance.WardEffects.LanternsAlwaysLit);
				AddIntStepper("Ward lights shown at once, nearest first (0: all)", Performance.WardEffects.MaxLights, 1, 0, 200);
				List<GameObject> wardRows = new List<GameObject>();
				for (int i = firstWardRow; i < _body.childCount; i++)
				{
					wardRows.Add(_body.GetChild(i).gameObject);
				}
				_refreshers.Add(() =>
				{
					bool active = Plugin.IsEnabled(Features.FrameSavers) && Performance.WardEffects.Enabled.Value;
					foreach (GameObject wardRow in wardRows)
					{
						wardRow.SetActive(active);
					}
				});
			}
#endif
		}

		if (WardAnimations.NoDefenseAnimation != null)
		{
			AddSection("WARDS (YOUR VIEW ONLY, APPLY AT ONCE)");
			AddToggleRow("No sentinel defense animation (spin-up, glow, recoil)", WardAnimations.NoDefenseAnimation);
			AddToggleRow("Fewer healing ward particles (a quarter)", WardAnimations.FewerHealParticles);
			AddToggleRow("Ward and pylon lines do not sway", WardAnimations.StillLinks);
		}

#if !ESSENTIALS
		if (BuildShortage.Icons != null)
		{
			AddSection("MISSING MATERIAL ICONS");
			AddChoiceRow("Icons over blueprints (Alt)", BuildShortage.Icons);
		}
#endif

		if (RouteOverlay.Shown != null)
		{
			AddSection("ROUTES");
			AddToggleRow("Routes of the selected bricktrons (blue walk, amber climb, red stuck)", RouteOverlay.Shown);
		}

		AddSection("DEBUG");
		AddToggleRow("Debug mode (F7, F8 and F9 windows)", DebugMode.Entry);

		AddSection("KEYS");
		AddKeyRow("Move a building (hold + click)", "Building", "MoveStructureKey", string.Empty);
		AddKeyRow("Demolish a building (hold + click)", "Building", "DemolishKey", string.Empty);
		AddKeyRow("Copy an area", "Building", "CopyKey", "Ctrl+");
		AddKeyRow("Paste the copy", "Building", "PasteKey", "Ctrl+");
		AddKeyRow("Normal game speed", "GameSpeed", "NormalSpeedKey", string.Empty);
		AddKeyRow("Second game speed", "GameSpeed", "Speed2Key", string.Empty);
		AddKeyRow("Third game speed", "GameSpeed", "Speed3Key", string.Empty);
		AddKeyRow("Show or hide the routes of the selected bricktrons", "RouteOverlay", "Key", string.Empty);

		AddSection("FEATURES (APPLY AT ONCE; GAME MENUS AT THEIR NEXT LOAD)");
		List<ConfigEntry<bool>> switches = new List<ConfigEntry<bool>>(Plugin.FeatureSwitches);
		switches.Sort((ConfigEntry<bool> a, ConfigEntry<bool> b) => string.CompareOrdinal(a.Definition.Key, b.Definition.Key));
		Transform row = null;
		for (int i = 0; i < switches.Count; i++)
		{
			if (i % 2 == 0)
			{
				row = CreateRow(_body, 28f);
			}
			FeatureRow featureRow = new FeatureRow { Entry = switches[i] };
			Button button = CreateButton(row, string.Empty, 0f, () => ToggleFeature(featureRow));
			featureRow.Button = button;
			Flexible(button.gameObject);
			featureRow.Label = button.GetComponentInChildren<Text>();
			featureRow.Label.fontSize = 12;
			_featureRows.Add(featureRow);
		}
		if (switches.Count % 2 == 1)
		{
			Flexible(CreateRect("Spacer", row).gameObject);
		}

		_feedbackText = AddNote(string.Empty);
		_feedbackText.color = Yellow;
		AddNote("Saved to BepInEx/config/com.tricky12321.castlestoryplus.cfg.");
	}

	private void AddSection(string text)
	{
		Transform row = CreateRow(_body, 26f);
		Text label = CreateText(row, text, 12, Grey, TextAnchor.LowerLeft);
		Flexible(label.gameObject);
	}

	private Text AddNote(string text)
	{
		Text note = CreateText(_body, text, 12, Grey, TextAnchor.UpperLeft);
		note.horizontalOverflow = HorizontalWrapMode.Wrap;
		return note;
	}

	private Text AddStepperRow(string name, Action<int> step, ConfigEntryBase entry = null)
	{
		Transform row = CreateRow(_body, 26f);
		Text label = CreateText(row, name, 14, TextColor, TextAnchor.MiddleLeft);
		Flexible(label.gameObject);
		CreateButton(row, "-", 26f, () => step(-1));
		Text value = CreateText(row, string.Empty, 15, Yellow, TextAnchor.MiddleRight);
		Fixed(value.gameObject, 70f, 26f);
		CreateButton(row, "+", 26f, () => step(1));
		HostRow(entry, label, row);
		return value;
	}

	// A row of a setting that is the host's on a client (HostSettings): its name says so and its buttons are off.
	private void HostRow(ConfigEntryBase entry, Text label, Transform row)
	{
		if (entry == null)
		{
			return;
		}
		string name = label.text;
		Button[] buttons = row.GetComponentsInChildren<Button>(true);
		_refreshers.Add(() =>
		{
			bool locked = HostSettings.Locked(entry.Definition);
			label.text = locked ? name + " (" + HostSettings.Note + ")" : name;
			label.color = locked ? Grey : TextColor;
			foreach (Button button in buttons)
			{
				button.interactable = !locked;
			}
		});
	}

	// UPDATES: the installed and newest version, a check for a new release, the update itself (the game is saved, closed,
	// updated and started again) and the title screen's notice switched back on for a release it was hidden for.
	private void AddUpdateRows()
	{
		AddSection("UPDATES");
		Transform row = CreateRow(_body, 26f);
		Text status = CreateText(row, string.Empty, 14, TextColor, TextAnchor.MiddleLeft);
		Flexible(status.gameObject);
		Button check = CreateButton(row, "Check now", 110f, () =>
		{
			Updates.UpdateCheck.CheckNow();
			Refresh();
		});
		Transform actions = CreateRow(_body, 26f);
		Flexible(CreateRect("Spacer", actions).gameObject);
		Button notice = CreateButton(actions, "Show the update notice again", 230f, () =>
		{
			Updates.UpdateCheck.Skipped = string.Empty;
			Refresh();
		});
		Button install = CreateButton(actions, string.Empty, 190f, () =>
		{
			SetVisible(false);
			Updates.UpdateCheck.Install();
		});
		Text installLabel = install.GetComponentInChildren<Text>();
		_refreshers.Add(() =>
		{
			string latest = Updates.UpdateCheck.Latest;
			status.text = "Installed v" + Plugin.Version + ": " + Updates.UpdateCheck.Status;
			check.interactable = !Updates.UpdateCheck.Busy;
			install.gameObject.SetActive(latest != null);
			installLabel.text = "Update to " + latest;
			install.interactable = !Updates.UpdateCheck.Busy;
			notice.gameObject.SetActive(!string.IsNullOrEmpty(Updates.UpdateCheck.Skipped));
		});
	}

	// An ON/OFF button that applies at once (unlike the feature switches).
	private void AddToggleRow(string name, ConfigEntry<bool> entry)
	{
		Transform row = CreateRow(_body, 26f);
		Text label = CreateText(row, name, 14, TextColor, TextAnchor.MiddleLeft);
		Flexible(label.gameObject);
		Button button = CreateButton(row, string.Empty, 70f, () =>
		{
			entry.Value = !entry.Value;
			Refresh();
		});
		Text value = button.GetComponentInChildren<Text>();
		_refreshers.Add(() =>
		{
			value.text = entry.Value ? "ON" : "OFF";
			value.color = entry.Value ? On : Off;
		});
		HostRow(entry, label, row);
	}

	// The graphics API to start with (Default, OpenGL, Vulkan), and a button that saves and starts the game again with it
	// while it differs from the running one.
	private void AddRendererRows()
	{
		Transform row = CreateRow(_body, 26f);
		Text label = CreateText(row, string.Empty, 14, TextColor, TextAnchor.MiddleLeft);
		Flexible(label.gameObject);
		Button button = CreateButton(row, string.Empty, 90f, () =>
		{
			RendererChoice.Cycle();
			Refresh();
		});
		Text value = button.GetComponentInChildren<Text>();
		Transform restartRow = CreateRow(_body, 26f);
		Flexible(CreateRect("Spacer", restartRow).gameObject);
		Button restart = CreateButton(restartRow, "Save and restart now", 190f, () =>
		{
			if (!RendererChoice.Restart(true))
			{
				_feedbackText.text = "Could not restart (see the log); the choice applies at the next start.";
			}
		});
		_refreshers.Add(() =>
		{
			label.text = "Renderer (now " + RendererChoice.Current + ")";
			value.text = RendererChoice.Entry.Value;
			value.color = Yellow;
			restart.gameObject.SetActive(RendererChoice.NeedsRestart);
		});
	}

	private void AddFloatStepper(string name, ConfigEntry<float> entry, float step, float min, float max, string format)
	{
		Text value = AddStepperRow(name, (int direction) =>
		{
			entry.Value = Mathf.Clamp(Mathf.Round(entry.Value / step) * step + direction * step, min, max);
			Refresh();
		}, entry);
		_refreshers.Add(() => value.text = entry.Value.ToString(format));
	}

	private void AddIntStepper(string name, ConfigEntry<int> entry, int step, int min, int max)
	{
		Text value = AddStepperRow(name, (int direction) =>
		{
			entry.Value = Mathf.Clamp(entry.Value + direction * step, min, max);
			Refresh();
		}, entry);
		_refreshers.Add(() => value.text = entry.Value.ToString());
	}

	// A button that steps through the choices of an enum setting.
	private void AddChoiceRow<T>(string name, ConfigEntry<T> entry) where T : struct
	{
		Transform row = CreateRow(_body, 26f);
		Text label = CreateText(row, name, 14, TextColor, TextAnchor.MiddleLeft);
		Flexible(label.gameObject);
		T[] choices = (T[])Enum.GetValues(typeof(T));
		Button button = CreateButton(row, string.Empty, 90f, () =>
		{
			int index = Array.IndexOf(choices, entry.Value);
			entry.Value = choices[(index + 1) % choices.Length];
			Refresh();
		});
		Text value = button.GetComponentInChildren<Text>();
		_refreshers.Add(() =>
		{
			value.text = entry.Value.ToString().ToUpperInvariant();
			value.color = On;
		});
		HostRow(entry, label, row);
	}

	// Only shown when the feature that owns the key is on (its entry is bound at startup).
	private void AddKeyRow(string name, string section, string key, string prefix)
	{
		if (!Plugin.Cfg.TryGetEntry(new ConfigDefinition(section, key), out ConfigEntry<KeyCode> entry))
		{
			return;
		}
		Transform row = CreateRow(_body, 26f);
		Text label = CreateText(row, name, 14, TextColor, TextAnchor.MiddleLeft);
		Flexible(label.gameObject);
		KeyRow keyRow = new KeyRow { Entry = entry, Prefix = prefix };
		Button button = CreateButton(row, string.Empty, 130f, () => StartCapture(keyRow));
		keyRow.Label = button.GetComponentInChildren<Text>();
		_keyRows.Add(keyRow);
	}
}
