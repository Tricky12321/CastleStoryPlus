using System.Collections.Generic;
using Brix.Game;
using Brix.Game.Network;
using Brix.Lua;
using CastleStoryPlus.LuaUi;
using CastleStoryPlus.UI;
using CastleStoryPlus.WorkerAI;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace CastleStoryPlus.GameUi;

// The "Priorities" window (the "Priorities" button on the right-hand bar; ResourcePriority, ResourceTargets): one row
// per resource with its icon, name and stock, "-" and "+" round its minimum and maximum (the targets), a bar of the
// stock against the target (red under the minimum, green in range, grey over the maximum), "-" and "+" round its
// priority (0 = never, 1 to 5, 3 neutral) and the priority the workers go by now. On top: whether the workshops queue
// recipes on their own or are only weighed, and a button that clears the targets. Read four times a second while
// shown, nothing while closed; a change is set at once and sent to the host. Placed in the middle of the screen and
// dragged like the "My people" window.
internal class CsPrioritiesWindow : MonoBehaviour
{
	private sealed class Row
	{
		public Image Icon;

		public Text Name;

		public Text Stock;

		public Text Min;

		public Text Max;

		public GameObject Root;

		// The "auto" box: whether the workshops queue this resource on their own.
		public Text Auto;

		public LuiProgressBar Bar;

		public Text Effective;
	}

	private const float Width = 716f;

	private const float RowHeight = 24f;

	private const float ReadSeconds = 0.25f;

	private const float IconSize = 22f;

	private const float StockWidth = 52f;

	private const float ButtonWidth = 24f;

	private const float AutoWidth = 40f;

	private const float ValueWidth = 38f;

	private const float BarWidth = 130f;

	private const float EffectiveWidth = 40f;

	private const int FontSize = 13;

	private static readonly Color Chosen = new Color(1f, 197f / 255f, 10f / 255f, 0.22f);

	private readonly List<Row> _rows = new List<Row>();

	private RectTransform _rect;

	private RectTransform _body;

	private Image _background;

	private CsWindowDrag _drag;

	private Button _auto;

	private Button _priorityOnly;

	private float _readAt;

	private bool _shown;

	public static CsPrioritiesWindow Create(Transform parent)
	{
		CsPrioritiesWindow window = new GameObject("CS priorities", typeof(RectTransform)).AddComponent<CsPrioritiesWindow>();
		window.Setup(parent);
		return window;
	}

	private void Setup(Transform parent)
	{
		_rect = (RectTransform)transform;
		_rect.SetParent(parent, false);
		_rect.anchorMin = _rect.anchorMax = new Vector2(0f, 0f);
		_rect.pivot = new Vector2(0f, 0f);
		_rect.sizeDelta = new Vector2(Width, 0f);
		_drag = CsWindowDrag.Add(_rect, "CS priorities");
		// Over the game's own right-hand panels (the resource list, on its persistent canvas, order 50) it is centred onto.
		Canvas canvas = gameObject.AddComponent<Canvas>();
		canvas.overrideSorting = true;
		canvas.sortingOrder = 60;
		gameObject.AddComponent<GraphicRaycaster>();
		_background = gameObject.AddComponent<Image>();
		// Opaque: it lies over the game's resource list.
		UiTheme.Round(_background, new Color(UiTheme.BgPopup.r, UiTheme.BgPopup.g, UiTheme.BgPopup.b, 1f), UiTheme.PanelRadius);
		VerticalLayoutGroup layout = gameObject.AddComponent<VerticalLayoutGroup>();
		layout.padding = new RectOffset(12, 12, 10, 12);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		ContentSizeFitter fitter = gameObject.AddComponent<ContentSizeFitter>();
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_body = LuiWidgets.Vertical(_rect, 4f, 0);
		DestroyImmediate(_body.GetComponent<ContentSizeFitter>());
		_body.GetComponent<VerticalLayoutGroup>().childForceExpandWidth = true;

		Transform header = UiKit.CreateRow(_body, 26f);
		Text title = LuiWidgets.Label(header, TargetTexts.Title, LuiStyle.TitleFontSize, LuiStyle.CastleYellow, TextAnchor.MiddleLeft, LuiStyle.Title);
		UiKit.Flexible(title.gameObject);
		Look(UiKit.CreateButton(header, "X", 26f, ResourcePriority.Close));
		LuiWidgets.Label(_body, TargetTexts.Hint, FontSize, UiTheme.TextMuted, TextAnchor.UpperLeft, LuiStyle.Regular);

		Transform mode = UiKit.CreateRow(_body, RowHeight);
		Caption(mode, TargetTexts.Workshops, 76f, TextAnchor.MiddleLeft);
		_auto = ModeButton(mode, TargetTexts.ModeAuto, TargetTexts.ModeAutoTip, true);
		_priorityOnly = ModeButton(mode, TargetTexts.ModePriority, TargetTexts.ModePriorityTip, false);
		UiKit.Flexible(UiKit.CreateRect("Space", mode).gameObject);
		Look(UiKit.CreateButton(mode, TargetTexts.Reset, 120f, () =>
		{
			if (MayChange())
			{
				ResourceTargets.ChangeReset();
				_readAt = 0f;
			}
		}));

		// The captions stand over the rows' columns.
		Transform captions = UiKit.CreateRow(_body, 18f);
		Caption(captions, TargetTexts.Resource, 0f, TextAnchor.MiddleLeft);
		Caption(captions, TargetTexts.Stock, StockWidth, TextAnchor.MiddleRight);
		Caption(captions, TargetTexts.Min, 2f * ButtonWidth + ValueWidth + 8f, TextAnchor.MiddleCenter);
		Caption(captions, TargetTexts.Max, 2f * ButtonWidth + ValueWidth + 8f, TextAnchor.MiddleCenter);
		LuiHoverTip.Add(Caption(captions, TargetTexts.AutoColumn, AutoWidth + 8f, TextAnchor.MiddleCenter).gameObject, TargetTexts.AutoColumnTip);
		Caption(captions, TargetTexts.Level, BarWidth, TextAnchor.MiddleCenter);
		LuiHoverTip.Add(Caption(captions, TargetTexts.Effective, EffectiveWidth, TextAnchor.MiddleCenter).gameObject, TargetTexts.EffectiveTip);
		for (int kind = 0; kind < ResourcePriority.Kinds.Length; kind++)
		{
			_rows.Add(AddRow(kind));
			// No bricks row: bricks are not dug, the stockpiles make them of the stones the workers bring.
			if (ResourcePriority.Kinds[kind].Id == "bricks")
			{
				_rows[kind].Root.SetActive(false);
			}
		}

		_body.gameObject.SetActive(false);
		_background.enabled = false;
	}

	// A small grey caption; width 0: it takes the room that is left.
	private static Text Caption(Transform row, string text, float width, TextAnchor anchor)
	{
		Text caption = LuiWidgets.Label(row, text, LuiStyle.SmallFontSize, UiTheme.TextDim, anchor, LuiStyle.Regular);
		Size(caption, width);
		return caption;
	}

	private static void Size(Text text, float width)
	{
		text.horizontalOverflow = HorizontalWrapMode.Wrap;
		text.verticalOverflow = VerticalWrapMode.Truncate;
		if (width > 0f)
		{
			UiKit.Fixed(text.gameObject, width, RowHeight - 4f);
		}
		else
		{
			UiKit.Flexible(text.gameObject);
			text.GetComponent<LayoutElement>().preferredHeight = RowHeight - 4f;
		}
	}

	private Button ModeButton(Transform row, string label, string tip, bool auto)
	{
		Button button = UiKit.CreateButton(row, label, 190f, () =>
		{
			if (MayChange())
			{
				ResourceTargets.ChangeAuto(auto);
				_readAt = 0f;
			}
		});
		Look(button);
		LuiHoverTip.Add(button.gameObject, tip);
		return button;
	}

	private static void Look(Button button)
	{
		Image image = button.GetComponent<Image>();
		image.sprite = UiTheme.Fill(UiTheme.SlotRadius);
		image.type = Image.Type.Sliced;
		ColorBlock colors = button.colors;
		colors.normalColor = UiTheme.BgSlot;
		colors.highlightedColor = new Color(1f, 1f, 1f, 0.16f);
		colors.pressedColor = new Color(1f, 197f / 255f, 10f / 255f, 0.35f);
		button.colors = colors;
	}

	private Row AddRow(int kind)
	{
		Row row = new Row();
		Transform root = UiKit.CreateRow(_body, RowHeight);
		row.Root = root.gameObject;
		RectTransform icon = UiKit.CreateRect("Icon", root);
		UiKit.Fixed(icon.gameObject, IconSize, IconSize);
		row.Icon = icon.gameObject.AddComponent<Image>();
		row.Icon.preserveAspect = true;
		row.Icon.raycastTarget = false;
		row.Name = Cell(root, 0f, LuiStyle.White, TextAnchor.MiddleLeft);
		row.Stock = Cell(root, StockWidth, LuiStyle.CastleYellow, TextAnchor.MiddleRight);
		row.Min = Stepper(root, (int direction) => StepTarget(kind, direction, maximum: false));
		row.Max = Stepper(root, (int direction) => StepTarget(kind, direction, maximum: true));
		UiKit.Fixed(UiKit.CreateRect("Space", root).gameObject, 8f, RowHeight);
		Button box = UiKit.CreateButton(root, string.Empty, AutoWidth, () =>
		{
			if (MayChange())
			{
				ResourceTargets.ChangeManual(kind, !ResourceTargets.Manual(Team(), kind));
				_readAt = 0f;
			}
		});
		Look(box);
		LuiHoverTip.Add(box.gameObject, TargetTexts.AutoColumnTip);
		row.Auto = box.GetComponentInChildren<Text>();
		row.Bar = LuiWidgets.ProgressBar(root, BarWidth, 10f);
		row.Effective = Cell(root, EffectiveWidth, LuiStyle.White, TextAnchor.MiddleCenter);
		return row;
	}

	// "-  value  +"; answers the value's text.
	private Text Stepper(Transform row, System.Action<int> step)
	{
		UiKit.Fixed(UiKit.CreateRect("Space", row).gameObject, 8f, RowHeight);
		UiKit.CreateButton(row, "-", ButtonWidth, () => step(-1));
		Text value = Cell(row, ValueWidth, LuiStyle.CastleYellow, TextAnchor.MiddleCenter);
		UiKit.CreateButton(row, "+", ButtonWidth, () => step(1));
		return value;
	}

	private static Text Cell(Transform row, float width, Color color, TextAnchor anchor)
	{
		Text text = LuiWidgets.Label(row, string.Empty, FontSize + 1, color, anchor, LuiStyle.Regular);
		Size(text, width);
		return text;
	}

	private static Faction Team()
	{
		return (User.LocalUser != null) ? User.LocalUser.faction : null;
	}

	private static bool MayChange()
	{
		return !GameUiState.Paused && ResourcePriority.Enabled && Team() != null;
	}

	private void StepTarget(int kind, int direction, bool maximum)
	{
		if (!MayChange())
		{
			return;
		}
		Faction team = Team();
		int min = ResourceTargets.Min(team, kind);
		int max = ResourceTargets.Max(team, kind);
		if (maximum)
		{
			max = TargetRules.NextMax(max, min, direction);
		}
		else
		{
			min = TargetRules.Next(min, direction);
		}
		ResourceTargets.Change(kind, min, max);
		_readAt = 0f;
	}

	private void Update()
	{
		bool shown = ResourcePriority.Enabled && ResourcePriority.Shown;
		if (shown != _shown)
		{
			_shown = shown;
			_body.gameObject.SetActive(shown);
			_background.enabled = shown;
			_readAt = 0f;
			if (shown)
			{
				Read();
				// Laid out at once, so the window is placed by its size this frame.
				LayoutRebuilder.ForceRebuildLayoutImmediate(_rect);
			}
		}
		if (!shown)
		{
			return;
		}
		if (Time.unscaledTime - _readAt > ReadSeconds)
		{
			_readAt = Time.unscaledTime;
			Read();
		}
		RectTransform parent = (RectTransform)_rect.parent;
		_rect.anchoredPosition = _drag.TryPlace(out Vector2 moved) ? moved : new Vector2(Mathf.Max(0f, (parent.rect.width - _rect.rect.width) / 2f), Mathf.Max(0f, (parent.rect.height - _rect.rect.height) / 2f));
	}

	private void Read()
	{
		Faction team = Team();
		bool auto = ResourceTargets.Auto(team);
		Choose(_auto, auto);
		Choose(_priorityOnly, !auto);
		// The host counts as the workers do (an ally's shared storage too); a client has the resource list's count.
		Dictionary<LuaCrafting.LuaResource, int> stored = NetworkServer.active ? null : CraftingCatalog.Stored();
		ResourcePriority.Kind[] kinds = ResourcePriority.Kinds;
		for (int kind = 0; kind < _rows.Count; kind++)
		{
			Row row = _rows[kind];
			LuaCrafting.LuaResource resource = kinds[kind].Lua;
			int stock = 0;
			if (stored == null)
			{
				stock = ResourceTargets.Stock(team, kind);
			}
			else
			{
				stored.TryGetValue(resource, out stock);
			}
			int min = ResourceTargets.Min(team, kind);
			int max = ResourceTargets.Max(team, kind);
			int manual = ResourcePriority.Get(team, kind);
			bool target = TargetRules.HasTarget(min, max);
			int adjust = TargetRules.Adjust(stock, min, max);
			int effective = target ? TargetRules.Effective(manual, adjust) : ResourcePriority.Effective(team, kind);

			Sprite sprite = CraftingCatalog.StockpiledIcon(resource);
			if (row.Icon.sprite != sprite)
			{
				row.Icon.sprite = sprite;
			}
			row.Icon.enabled = sprite != null;
			Set(row.Name, CraftingCatalog.ResourceOrder.Contains(resource) ? CraftingCatalog.ResourceName(resource) : kinds[kind].Name);
			Set(row.Stock, stock.ToString());
			Set(row.Min, (min > 0) ? min.ToString() : TargetTexts.None);
			Set(row.Max, (max > 0) ? max.ToString() : TargetTexts.None);
			bool ownQueue = ResourceTargets.Manual(team, kind);
			Set(row.Auto, ownQueue ? TargetTexts.None : "✓");
			row.Auto.color = (!auto || ownQueue) ? UiTheme.TextDim : UiTheme.Good;
			row.Bar.Set(target ? TargetRules.Fill(stock, min, max) : 0f, null);
			row.Bar.SetColor((adjust > 0) ? LuiStyle.CastleRed : ((adjust < 0) ? UiTheme.TextDim : UiTheme.Good));
			Set(row.Effective, effective.ToString());
			// 6 and 7 wanted (red), 4 and 5 as usual, 1 and 2 waiting (grey).
			row.Effective.color = (effective == ResourcePriority.Never) ? LuiStyle.CastleRed : ((effective >= TargetRules.Top - 1) ? LuiStyle.CastleRed : ((effective <= TargetRules.Lowest + 1) ? UiTheme.TextDim : LuiStyle.White));
		}
	}

	private static void Choose(Button button, bool chosen)
	{
		button.GetComponentInChildren<Text>().color = chosen ? LuiStyle.CastleYellow : UiTheme.TextMuted;
		ColorBlock colors = button.colors;
		colors.normalColor = chosen ? Chosen : UiTheme.BgSlot;
		button.colors = colors;
	}

	// Set only when it changed: a text that is set is laid out and drawn again.
	private static void Set(Text text, string value)
	{
		value = value ?? string.Empty;
		if (text.text != value)
		{
			text.text = value;
		}
	}
}
