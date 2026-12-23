-- Castle Story Plus: the Experience feature (work and combat XP, levels 1 to 10).
-- A help page like the game's (Info/Lua/LUI/Article/Help), added by ModHelp. Plain texts (no Lua in them),
-- so the C# help (GameUi/GameArticles) can read them too. Pictures: "Mod:Help/x.png" is Assets/Help/x.png.
return {
	Title = ||"Levels",

	{
		type = "Subtitle",
		alignment = Alignment.MiddleCenter,
		Text = ||"Levels",
	},
	{
		type = "RawImage",
		path = "Mod:Help/levels-nametag.png",
	},
	{
		type = "Label",
		Text = ||"Every bricktron gains experience (XP) and levels up from 1 to 10. It has two separate levels: work and combat. A bricktron can be a skilled worker and a green soldier, or the other way round.",
	},
	{
		type = "Subtitle",
		Text = ||"Where you see it",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"The name tag shows both levels after the name: Bob [Lv 3/2] is work level 3 and combat level 2. Under the name, two thin bars fill up towards the next level: blue for work (top) and red for combat (below). The call to arms window lists the levels too.",
	},
	{
		type = "RawImage",
		path = "Mod:Help/levels-levelup.png",
	},
	{
		type = "Label",
		Text = ||"When a bricktron reaches a new level, LEVEL UP! rises over its head with a sound and its name pulses.",
	},
	{
		type = "Subtitle",
		Text = ||"Work XP",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"A bricktron gets 1 work XP for every task it finishes. Each work level makes it work 5% faster (digging, chopping, building, crafting...): +45% at level 10. The Work Methods research adds to it.",
	},
	{
		type = "Subtitle",
		Text = ||"Combat XP",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"A bricktron gets 1 combat XP for every hit on an enemy and 5 for every kill. Hitting your own side or neutral things gives nothing. Each combat level adds 5% melee and ranged damage: +45% at level 10.",
	},
	{
		type = "Subtitle",
		Text = ||"Critical hits",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"From combat level 3 a strike or shot can be a critical hit for double damage: a 5% chance at level 3, 10% at level 5, 15% at level 8 and 20% at level 10. A red 2x damage rises over the bricktron and its weapon glows red.",
	},
	{
		type = "Subtitle",
		Text = ||"XP needed",
	},
	{
		type = "Splitter",
	},
	{
		type = "SquaredLabel",
		height = 190,
		Text = ||"Level 2: 20 XP\nLevel 3: 50 XP\nLevel 4: 90 XP\nLevel 5: 140 XP\nLevel 6: 200 XP\nLevel 7: 270 XP\nLevel 8: 350 XP\nLevel 9: 440 XP\nLevel 10: 540 XP",
	},
	{
		type = "Label",
		Text = ||"The XP is the total since the start, so level 10 takes 540 finished tasks, or 540 combat XP.",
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
		Text = ||"XP stays with the bricktron and is saved with the game. In multiplayer the host hands out the XP and everyone needs the mod.",
	},
	{
		type = "Spacer",
		height = 12,
	},
}
