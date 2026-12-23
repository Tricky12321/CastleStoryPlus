using System.Collections.Generic;
using Brix.UI.Builder.Menu;
using Brix.UI.Builder.Panel;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace CastleStoryPlus.UI;

// The mod's rows in the game's settings list (wave settings, game and enemy settings, "Waves every", ...) in a list of
// their own that scrolls (#292). The settings list of the new game screen and the lobby is a column of fixed height (the
// menu's root vertical layout, its size fitter off) holding the map's picture, the map, mode and preset rows, a flexible
// spacer and the start buttons. Its layout group sizes the children's heights, and every row of the game's dropdown
// panel has a layout element with a minimum height of 0: once the rows want more height than the column has, the group
// shrinks all of them alike, towards 0, and their texts (which do not clip) are drawn over each other. With the wave
// settings rows (0.12.1) the column no longer had room at 1080p, so every row was squeezed and the captions overlapped.
// Here the rows the mod inserted (after the preset row, before the game's flexible spacer) go into the game's own
// scrollable panel, which takes the spacer's place: it wants no height but takes whatever height is left, and inside it
// every row has its full height, so the rows stay as they are and the list scrolls instead (mouse wheel, or the
// scrollbar, shown only when there is more than fits). Runs after every patch that adds rows (lowest priority).
[Feature]
[HarmonyPatch(typeof(BaseMapStarterMenu), "Footer", MethodType.Getter)]
internal static class LobbyRowsScroll
{
	// The footer's own rows before the inserted ones: map, mode, preset.
	private const int FirstInserted = 3;

	// The scroll list keeps at least this height (about one and a half rows), so a short screen still shows a row.
	private const float MinHeight = 96f;

	// Height the mouse wheel scrolls per notch.
	private const float WheelStep = 30f;

	// The gap between rows, as the game's column has.
	private const float Spacing = 2f;

	[HarmonyPriority(Priority.Last)]
	private static void Postfix(ref PanelList __result)
	{
		if (__result == null || __result.Count <= FirstInserted)
		{
			return;
		}
		int spacer = -1;
		for (int i = FirstInserted; i < __result.Count; i++)
		{
			if (__result[i] is SpacerPanelComponent.BasePanel)
			{
				spacer = i;
				break;
			}
		}
		if (spacer <= FirstInserted)
		{
			// No rows inserted (or not the layout this knows): the column stays as the game made it.
			return;
		}
		List<IPanel> rows = new List<IPanel>();
		for (int i = FirstInserted; i < spacer; i++)
		{
			rows.Add(__result[i]);
		}
		ScrollableLayoutPanel scroll = ScrollableLayoutPanel.New(Reset);
		foreach (IPanel row in rows)
		{
			scroll.AddPanel(row);
		}
		// The rows and the spacer out, the scroll list in the spacer's place.
		for (int i = spacer; i >= FirstInserted; i--)
		{
			__result.RemoveAt(i);
		}
		__result.Insert(FirstInserted, scroll);
	}

	private static void Reset(ScrollableLayoutPanelComponent panel)
	{
		if (panel == null)
		{
			return;
		}
		// As the game's flexible spacer: no height of its own, all that is left of the column.
		if (panel._layoutElement != null)
		{
			panel._layoutElement.enabled = true;
			panel._layoutElement.minHeight = MinHeight;
			panel._layoutElement.preferredHeight = -1f;
			panel._layoutElement.flexibleHeight = 1f;
			panel._layoutElement.flexibleWidth = 1f;
		}
		ScrollRect scrollRect = panel._scrollRect;
		if (scrollRect != null)
		{
			// The game's scroll panel has a margin of 24 around its list (the server list's frame); the rows line up with
			// the map, mode and preset rows above instead.
			RectTransform area = scrollRect.transform.parent as RectTransform;
			if (area != null && area != panel.transform)
			{
				area.offsetMin = Vector2.zero;
				area.offsetMax = Vector2.zero;
			}
			scrollRect.horizontal = false;
			scrollRect.vertical = true;
			scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
			scrollRect.scrollSensitivity = Mathf.Max(scrollRect.scrollSensitivity, WheelStep);
		}
		// The rows are the content's children: laid out at their full height, one under the other, and the content is as
		// tall as they are (the game's own fitter of the content is left out, Unity's sizes it).
		RectTransform content = panel._bin;
		if (content == null)
		{
			return;
		}
		if (panel._fitterPlus != null)
		{
			panel._fitterPlus.enabled = false;
		}
		VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
		if (layout == null)
		{
			layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
		}
		layout.spacing = Spacing;
		layout.padding = new RectOffset(0, 0, 0, 0);
		layout.childAlignment = TextAnchor.UpperLeft;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
		if (fitter == null)
		{
			fitter = content.gameObject.AddComponent<ContentSizeFitter>();
		}
		fitter.enabled = true;
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
	}
}
