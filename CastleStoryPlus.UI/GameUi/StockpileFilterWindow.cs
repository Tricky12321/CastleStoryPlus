using Brix.Game.Semantique;
using CastleStoryPlus.Building;
using CastleStoryPlus.LuaUi;
using CastleStoryPlus.UI;
using UnityEngine;
using UnityEngine.UI;

namespace CastleStoryPlus.GameUi;

// While a stockpile is selected: which resources may be stored on it (StockpileFilter), one button per resource, lit
// when the resource is let in. Placed and dragged like the station windows.
internal class CsStockpileFilterWindow : MonoBehaviour
{
	private const float Width = 330f;

	private const float ReadSeconds = 0.25f;

	private RectTransform _rect;

	private RectTransform _body;

	private Image _background;

	private CsWindowDrag _drag;

	private Button[] _kinds;

	private Recepteur _stockpile;

	private float _readAt;

	private bool _shown;

	public static CsStockpileFilterWindow Create(Transform parent)
	{
		CsStockpileFilterWindow window = new GameObject("CS stockpile filter", typeof(RectTransform)).AddComponent<CsStockpileFilterWindow>();
		window.Setup(parent);
		return window;
	}

	private void Setup(Transform parent)
	{
		_rect = (RectTransform)transform;
		_rect.SetParent(parent, false);
		_rect.anchorMin = _rect.anchorMax = new Vector2(0f, 0f);
		_rect.pivot = new Vector2(0f, 0f);
		_rect.anchoredPosition = new Vector2(CsPanelView.BarWidth, GameTaskList.Height + 4f);
		_rect.sizeDelta = new Vector2(Width, 0f);
		_drag = CsWindowDrag.Add(_rect, "CS stockpile filter");
		_background = gameObject.AddComponent<Image>();
		UiTheme.Round(_background, UiTheme.BgPopup, UiTheme.PanelRadius);
		VerticalLayoutGroup layout = gameObject.AddComponent<VerticalLayoutGroup>();
		layout.padding = new RectOffset(12, 12, 10, 12);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		ContentSizeFitter fitter = gameObject.AddComponent<ContentSizeFitter>();
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_body = LuiWidgets.Vertical(_rect, 8f, 0);
		DestroyImmediate(_body.GetComponent<ContentSizeFitter>());
		_body.GetComponent<VerticalLayoutGroup>().childForceExpandWidth = true;

		LuiWidgets.Label(_body, "Stockpile", LuiStyle.TitleFontSize, LuiStyle.CastleYellow, TextAnchor.MiddleLeft, LuiStyle.Title);
		Text note = LuiWidgets.Label(_body, "Resources the stockpile takes (click one to let it in or leave it out; what is on it stays):", LuiStyle.SmallFontSize, UiTheme.TextDim, TextAnchor.UpperLeft, LuiStyle.Regular);
		note.horizontalOverflow = HorizontalWrapMode.Wrap;
		RectTransform grid = LuiWidgets.Grid(_body, new Vector2((Width - 24f - 8f) / 3f, 28f), 4f, 3);
		DestroyImmediate(grid.GetComponent<ContentSizeFitter>());
		_kinds = new Button[StockpileFilter.Kinds.Length];
		for (int i = 0; i < _kinds.Length; i++)
		{
			int index = i;
			Button button = UiKit.CreateButton(grid, StockpileFilter.Kinds[i].Name, 0f, () =>
			{
				if (_stockpile != null && !GameUiState.Paused)
				{
					StockpileFilter.Toggle(_stockpile, index);
					Read();
				}
			});
			Image image = button.GetComponent<Image>();
			image.sprite = UiTheme.Fill(UiTheme.SlotRadius);
			image.type = Image.Type.Sliced;
			_kinds[i] = button;
		}
		_body.gameObject.SetActive(false);
		_background.enabled = false;
	}

	private void Update()
	{
		Recepteur stockpile = Plugin.IsEnabled(Core.Features.StockpileFilter) ? StockpileFilter.Selected() : null;
		if (!ReferenceEquals(stockpile, _stockpile))
		{
			_stockpile = stockpile;
			_readAt = 0f;
		}
		Show(stockpile != null);
		if (stockpile == null)
		{
			return;
		}
		if (Time.unscaledTime - _readAt > ReadSeconds)
		{
			_readAt = Time.unscaledTime;
			Read();
		}
		if (_drag.TryPlace(out Vector2 moved))
		{
			_rect.anchoredPosition = moved;
		}
	}

	private void Show(bool shown)
	{
		if (shown == _shown)
		{
			return;
		}
		_shown = shown;
		_body.gameObject.SetActive(shown);
		_background.enabled = shown;
		if (shown)
		{
			LayoutRebuilder.ForceRebuildLayoutImmediate(_rect);
		}
	}

	private void Read()
	{
		if (_stockpile == null)
		{
			return;
		}
		for (int i = 0; i < _kinds.Length; i++)
		{
			bool takes = StockpileFilter.Takes(_stockpile, i);
			Text label = _kinds[i].GetComponentInChildren<Text>();
			if (label != null)
			{
				label.color = takes ? LuiStyle.CastleYellow : UiTheme.TextDim;
			}
			ColorBlock colors = _kinds[i].colors;
			colors.normalColor = takes ? new Color(1f, 197f / 255f, 10f / 255f, 0.22f) : UiTheme.BgSlot;
			_kinds[i].colors = colors;
		}
	}
}
