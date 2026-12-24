-- Castle Story Plus: the AutoRepair and AutoCleanup ranges round the home crystal (BaseRanges, BaseJobs).
-- A help page like the game's (Info/Lua/LUI/Article/Help), added by ModHelp. Plain texts (no Lua in them),
-- so the C# help (GameUi/GameArticles) can read them too. Pictures: "Mod:Help/x.png" is Assets/Help/x.png.
return {
	Title = ||"Auto repair and cleanup",

	{
		type = "Subtitle",
		alignment = Alignment.MiddleCenter,
		Text = ||"Auto repair and cleanup",
	},
	{
		type = "RawImage",
		path = "Mod:Help/ranges-rings.png",
	},
	{
		type = "Label",
		Text = ||"Two rings on the ground around your home crystal mark the base. Inside the green ring your builders repair damaged blocks. Inside the blue ring your workers pick up loose items (logs, stone, dropped loot...) and carry them to a stockpile. You do not have to draw a repair or cleanup zone for it.",
	},
	{
		type = "Subtitle",
		Text = ||"Two tasks of their own",
	},
	{
		type = "Splitter",
	},
	{
		type = "RawImage",
		path = "Mod:Help/ranges-tasks.png",
	},
	{
		type = "Label",
		Text = ||"The task list has an Auto repair and an Auto cleanup task. They work like any other task: give them a priority and drag bricktrons onto them to choose how many do the work. They cannot be deleted; they are always round the crystal. Selecting one of them shows its zone.",
	},
	{
		type = "Subtitle",
		Text = ||"Changing the size",
	},
	{
		type = "Splitter",
	},
	{
		type = "RawImage",
		path = "Mod:Help/ranges-menu.png",
	},
	{
		type = "Label",
		Text = ||"Select the home crystal. Its menu has an Auto repair range and an Auto cleanup range, in blocks. Click - or + to make a ring smaller or bigger by one block, or by 5 blocks with Shift held. A range goes from 5 to 60 blocks and starts at 15. The ring follows at once.",
	},
	{
		type = "Label",
		Text = ||"You can also drag the edge of the Auto repair or Auto cleanup zone while its task is selected: the range follows the zone.",
	},
	{
		type = "Subtitle",
		Text = ||"Showing and hiding the rings",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"The home crystal's context wheel has a Hide ranges button. With it the rings are not drawn; Show ranges brings them back. The work goes on either way.",
	},
	{
		type = "Subtitle",
		Text = ||"What they do and leave alone",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Repairing costs no materials: a damaged block gets its health back. A block hit in the last 20 seconds is left alone until the fighting stops, and so is a door under attack. Destroyed blocks are not built again and workshops are not repaired; damaged doors are.",
	},
	{
		type = "Label",
		Text = ||"Idle workers also clean up around your stockpiles, as far from them as the blue ring reaches. Items another player has felled or dropped are theirs and are left alone, and so are items with an enemy close by. An item on a roof or a stockpile is picked up from the ground beside it.",
	},
	{
		type = "Subtitle",
		Text = ||"Good to know",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"The ranges are kept in the mod's settings ([AutoRepair] Radius and [AutoCleanup] Radius), so they are the same in every game. In multiplayer the host's ranges count: only the host sees the - and + buttons and the rings, and the other players can drag the edge of their own zones.",
	},
	{
		type = "Spacer",
		height = 12,
	},
}
