-- Castle Story Plus: the DarkCrystals feature (the resource enemies drop).
-- A help page like the game's (Info/Lua/LUI/Article/Help), added by ModHelp. Plain texts (no Lua in them),
-- so the C# help (GameUi/GameArticles) can read them too. Pictures: "Mod:Help/x.png" is Assets/Help/x.png.
return {
	Title = ||"Dark crystals",

	{
		type = "Subtitle",
		alignment = Alignment.MiddleCenter,
		Text = ||"Dark crystals",
	},
	{
		type = "RawImage",
		path = "Mod:Help/resources-dark-crystal.png",
	},
	{
		type = "Label",
		Text = ||"Dark crystals are a deep violet resource that only enemies give. A corruptron, minitron or magitron drops 5 when it dies (one time in three), a biftron 15 (one time in two). Your workers carry them to storage like other loose resources.",
	},
	{
		type = "Subtitle",
		Text = ||"What they are for",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"- The Crystal tier of the smithy and armoury upgrades.\n- The colony upgrades at the Research Station.\n- Making a giant bricktron (50 dark crystals).",
	},
	{
		type = "Subtitle",
		Text = ||"Storage",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"They are carried in the bag like blue crystal, and everything that holds orange crystal holds as much dark crystal. The stockpile wheel has a Dark crystal button. The market does not trade them.",
	},
	{
		type = "Spacer",
		height = 12,
	},
}
