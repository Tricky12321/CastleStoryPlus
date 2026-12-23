-- Castle Story Plus: the Upgrades feature (smithy, armoury and research station).
-- A help page like the game's (Info/Lua/LUI/Article/Help), added by ModHelp. Plain texts (no Lua in them),
-- so the C# help (GameUi/GameArticles) can read them too. Pictures: "Mod:Help/x.png" is Assets/Help/x.png.
return {
	Title = ||"Research",

	{
		type = "Subtitle",
		alignment = Alignment.MiddleCenter,
		Text = ||"Research",
	},
	{
		type = "RawImage",
		path = "Mod:Help/research-station.png",
	},
	{
		type = "Label",
		Text = ||"Research makes your whole team stronger. Three buildings in the build menu's crafting group do it: the Smithy (weapons), the Armoury (armour) and the Research Station (the colony). A worker walks inside and works on the research.",
	},
	{
		type = "Subtitle",
		Text = ||"The buildings",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Smithy: 10 bricks, 6 planks, 2 iron. Sharpened Blades, Heavy Blades, Fletching, Steady Aim and Winch.\n\nArmoury: 10 planks, 4 bricks, 2 fabric. Chainmail, Padded Gambeson, Reinforced Helmet, Shield Rims and Warded Plate.\n\nResearch Station: 10 planks, 6 bricks, 2 glass. The colony upgrades, paid in dark crystals.",
	},
	{
		type = "Subtitle",
		Text = ||"Starting a research",
	},
	{
		type = "Splitter",
	},
	{
		type = "RawImage",
		path = "Mod:Help/research-panel.png",
	},
	{
		type = "Label",
		Text = ||"Select the building to open its window. Pick a tab and an upgrade card: its tiers are shown below the cards. Click a tier's price to queue it. Each tier needs the one before. A building queues up to 5 researches; click one in the queue to cancel it.",
	},
	{
		type = "Subtitle",
		Text = ||"Cost and time",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Queueing a research takes its whole cost from your stockpiles at once (reserved), so workshops and blueprints cannot use it. The same upgrade is locked at your other buildings while it is queued. Cancelling gives the reservation back; the materials are used up when the research is done.\n\nSmithy and armoury tiers take 20, 35 and 50 hammer strokes, so faster workers finish sooner. A Research Station tier takes 5 minutes of work, however fast the worker is.",
	},
	{
		type = "RawImage",
		path = "Mod:Help/research-progress.png",
	},
	{
		type = "Label",
		Text = ||"A yellow bar over the worker's head shows how far a Research Station research has come (on the host's screen in multiplayer).",
	},
	{
		type = "Subtitle",
		Text = ||"Weapons and armour",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Each line has three tiers: Iron, Steel and Crystal. The Steel tier costs steel (see Coal and steel), the Crystal tier dark crystals. Weapon lines raise damage, aim or reload speed; armour lines lower the damage soldiers take or give them more health. Soldiers show the researched tiers on their gear: dark grey iron, bright silver steel, glowing blue crystal.",
	},
	{
		type = "Subtitle",
		Text = ||"Colony upgrades",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Three tiers each: Novice, Adept and Master.\n- Housing: +5, 10, 15 bricktrons.\n- Work Methods: +10, 20, 30% work speed.\n- Stacking: +33, 67, 100% storage room; stockpiles stack up to 4 layers high.\n- Crystal Attunement: a new bricktron costs 15, 30, 45% less energy.\n- Light Boots: +5, 10, 15% walking speed.\n- Firefly Lore: +10, 20, 30% energy per firefly.\n- Scouting: +15, 30, 50% time between waves.\n- Efficient Mining: 10, 20, 30% more stone, ore and crystal from digging and mining.\n- Sprint: bricktrons can sprint for a few seconds (key 7); higher tiers sprint longer and rest less.\n- Giant Bricktrons (one tier): two workers can merge into a giant.",
	},
	{
		type = "Label",
		Text = ||"A tier costs 20, 40 and 80 dark crystals; Housing and Sprint 30, 60 and 120; Giant Bricktrons 60.",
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
		Text = ||"Upgrades count for the whole team, also for bricktrons made later, and are saved with the game. In multiplayer the host decides and everyone needs the mod. In sandbox every research is free but still takes its time.",
	},
	{
		type = "Spacer",
		height = 12,
	},
}
