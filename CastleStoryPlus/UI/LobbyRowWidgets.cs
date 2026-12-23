using System;
using Brix.UI.Builder.Menu;
using Brix.UI.Builder.Panel;
using CastleStoryPlus.LuaUi;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CastleStoryPlus.UI;

// What the mod's rows in the game's settings list (NativeLobbyRows, WaveSettingsRows) add to the game's dropdown panels
// (#292): a tooltip with the row's description, and for a row that holds a number a box to type it in instead of a long
// list of numbers. The box lies over the row's value text, in the same font, size and colour, so the row looks as the
// game's own; the value text itself stays (see-through) so the row keeps its height. The dropdown is switched off for
// such a row (not made non-interactable, which would tint it as a client's row). Only the host and a single player type;
// a client's box shows the host's value and takes no typing.
internal static class LobbyRowWidgets
{
	private const string BoxName = "CSP_NumberBox";

	private static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

	// The row's description on hover (LuiTooltip, the mod's tooltip layer above every menu).
	internal static void SetTip(Component panel, string text)
	{
		if (panel == null)
		{
			return;
		}
		LuiHoverTip.Add(panel.gameObject, text);
	}

	// The row as a dropdown: no number box (a panel shows one kind of row for good, this is for safety).
	internal static void ShowDropdown(DropdownPanelComponent panel)
	{
		LobbyNumberBox box = Find(panel);
		if (box != null && box.gameObject.activeSelf)
		{
			box.gameObject.SetActive(false);
		}
		if (!panel._dropdown.enabled)
		{
			panel._dropdown.enabled = true;
		}
	}

	// The row as a number box. shown: the value as the row shows it ("8 MIN"); edit: the number to type over ("8");
	// apply: what was typed, returning the value as shown afterwards, or null when it made no value (the old one stays).
	internal static void ShowNumber(DropdownPanelComponent panel, bool editable, string shown, string edit, Func<string, string> apply)
	{
		LobbyNumberBox box = Find(panel) ?? Build(panel);
		if (box == null)
		{
			return;
		}
		if (!box.gameObject.activeSelf)
		{
			box.gameObject.SetActive(true);
		}
		panel._dropdown.onValueChanged.RemoveAllListeners();
		if (panel._dropdown.enabled)
		{
			panel._dropdown.enabled = false;
		}
		panel._arrowImage.gameObject.SetActive(false);
		// The value text keeps the row's height; the box draws the value.
		panel._valueLabel.text = shown;
		panel._valueLabel.color = Clear;
		box.Style(panel._valueLabel);
		box.Set(editable, shown, edit, apply);
	}

	private static LobbyNumberBox Find(DropdownPanelComponent panel)
	{
		Transform found = (panel != null && panel._valueLabel != null) ? panel._valueLabel.transform.Find(BoxName) : null;
		return (found != null) ? found.GetComponent<LobbyNumberBox>() : null;
	}

	private static LobbyNumberBox Build(DropdownPanelComponent panel)
	{
		if (panel == null || panel._valueLabel == null)
		{
			return null;
		}
		RectTransform rect = UiKit.CreateRect(BoxName, panel._valueLabel.transform);
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
		rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
		Image shade = rect.gameObject.AddComponent<Image>();
		shade.color = Clear;
		shade.raycastTarget = true;
		RectTransform textRect = UiKit.CreateRect("Text", rect);
		textRect.anchorMin = Vector2.zero;
		textRect.anchorMax = Vector2.one;
		textRect.offsetMin = Vector2.zero;
		textRect.offsetMax = Vector2.zero;
		Text text = textRect.gameObject.AddComponent<Text>();
		text.supportRichText = false;
		text.raycastTarget = false;
		InputField field = rect.gameObject.AddComponent<InputField>();
		field.transition = Selectable.Transition.None;
		field.targetGraphic = shade;
		field.textComponent = text;
		field.lineType = InputField.LineType.SingleLine;
		field.contentType = InputField.ContentType.Standard;
		field.characterLimit = 12;
		field.caretColor = BaseMenu.Colors.Black;
		LobbyNumberBox box = rect.gameObject.AddComponent<LobbyNumberBox>();
		box.Init(field, shade, text);
		return box;
	}
}

// A row's number box: shows the value as the row does, the bare number while it is typed in, and hands what was typed
// to the row on Enter or when the box is left (InputField.onEndEdit). The bare number goes in as the box is selected,
// before the InputField takes its text to put back on Escape (it does so as it activates, a frame later), so Escape puts
// the number back; Escape, and a number left as it was, change nothing (the shown label, "8:30 MIN" or "+/- 2", is never
// read back as a value, and a loaded save's settings are not made the host's own for nothing).
internal sealed class LobbyNumberBox : MonoBehaviour, ISelectHandler
{
	private InputField _field;

	private Image _shade;

	private Text _text;

	private bool _editable;

	private string _shown = string.Empty;

	private string _edit = string.Empty;

	private Func<string, string> _apply;

	private bool _wasFocused;

	// A faint shade behind a box that can be typed in, so it shows it takes typing.
	private static readonly Color Shade = new Color(0f, 0f, 0f, 0.07f);

	internal void Init(InputField field, Image shade, Text text)
	{
		_field = field;
		_shade = shade;
		_text = text;
		_field.onEndEdit.AddListener(EndEdit);
	}

	// The box's text as the row's value text is (font, size, style, alignment, colour).
	internal void Style(Text value)
	{
		if (_text == null || value == null)
		{
			return;
		}
		_text.font = value.font;
		_text.fontSize = value.fontSize;
		_text.fontStyle = value.fontStyle;
		_text.alignment = value.alignment;
		_text.resizeTextForBestFit = value.resizeTextForBestFit;
		_text.resizeTextMinSize = value.resizeTextMinSize;
		_text.resizeTextMaxSize = value.resizeTextMaxSize;
		_text.horizontalOverflow = HorizontalWrapMode.Overflow;
		_text.verticalOverflow = VerticalWrapMode.Overflow;
		_text.color = BaseMenu.Colors.Black;
	}

	internal void Set(bool editable, string shown, string edit, Func<string, string> apply)
	{
		_editable = editable;
		_shown = shown ?? string.Empty;
		_edit = edit ?? string.Empty;
		_apply = apply;
		_field.interactable = editable;
		_shade.color = editable ? Shade : new Color(0f, 0f, 0f, 0f);
		// What is being typed stays while the menu refreshes the row.
		if (!_field.isFocused && _field.text != _shown)
		{
			_field.text = _shown;
		}
	}

	public void OnSelect(BaseEventData eventData)
	{
		if (_editable && _field != null && !_field.isFocused)
		{
			_field.text = _edit;
		}
	}

	private void LateUpdate()
	{
		bool focused = _field != null && _field.isFocused;
		if (focused && !_wasFocused)
		{
			// Typing starts on the bare number, all of it picked, so a new number replaces it.
			if (_field.text != _edit && _field.text == _shown)
			{
				_field.text = _edit;
			}
			_field.selectionAnchorPosition = 0;
			_field.selectionFocusPosition = _field.text.Length;
		}
		_wasFocused = focused;
	}

	private void EndEdit(string typed)
	{
		string after = null;
		if (_field.wasCanceled)
		{
			_field.text = _shown;
			return;
		}
		string trimmed = (typed ?? string.Empty).Trim();
		if (_editable && _apply != null && trimmed != _edit && trimmed != _shown)
		{
			try
			{
				after = _apply(typed);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("LobbyRows: could not take the number \"" + typed + "\": " + ex.Message);
			}
		}
		if (after != null)
		{
			_shown = after;
		}
		_field.text = _shown;
	}
}
