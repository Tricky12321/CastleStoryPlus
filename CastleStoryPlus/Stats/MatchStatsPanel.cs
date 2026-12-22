using CastleStoryPlus.Core;
using CastleStoryPlus.GameUi;
using CastleStoryPlus.LuaUi;
using Brix.UI.Icons;
using UnityEngine;

namespace CastleStoryPlus.Stats;

// The match's numbers in the in-game menu: a sidebar opened from a "Match" button in the right bar, one block of text
// (the waves survived, and a line for each player's team). A client's copy is asked from the host every two seconds
// while the panel is open (MatchStatsDriver).
internal static class MatchStatsPanel
{
	internal static UiPanel Panel;

	internal static void Build(GameMenuModel menu)
	{
		UiPanel panel = new UiPanel
		{
			Id = "matchStats",
			Title = () => "Match",
			Group = menu.Right
		};
		panel.Section("matchStatsText", null).Add(new UiText
		{
			Id = "matchStatsTable",
			Text = MatchStats.Text,
			Color = () => Color.white,
			FontSize = LuiStyle.SmallFontSize
		});
		menu.ExtraPanels.Add(panel);
		Panel = panel;
		int at = menu.RightBar.FindIndex((UiItem item) => item == null);
		menu.RightBar.Insert((at < 0) ? menu.RightBar.Count : at, new UiButton
		{
			Id = "matchStatsButton",
			Label = () => "Match",
			Icon = () => GameUiState.Icon(IconKeys.UI_Stats),
			Selected = () => panel.IsOpen,
			Tooltip = () => "The match since this game started or was loaded (not kept in a save): waves survived, enemies killed, bricktrons lost, what was built, dug and harvested (/stats in the chat prints it)",
			OnClick = (bool shift, bool ctrl) => panel.Toggle()
		});
	}
}

// Every two seconds, while the game runs: a client's panel asks the host for the table when it is open, and an open
// panel is drawn again with the newest numbers.
internal sealed class MatchStatsDriver : MonoBehaviour
{
	private float _next;

	private void Update()
	{
		if (Time.unscaledTime < _next)
		{
			return;
		}
		_next = Time.unscaledTime + 2f;
		try
		{
			MatchStats.EnsureHandlers();
			if (MatchStatsPanel.Panel != null && MatchStatsPanel.Panel.IsOpen)
			{
				MatchStats.Ask(false);
				GameUiState.Announce();
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("MatchStats: " + ex.Message);
		}
	}
}
