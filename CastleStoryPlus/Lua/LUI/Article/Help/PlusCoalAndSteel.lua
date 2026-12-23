-- Castle Story Plus: the Metallurgy feature (coal, steel and the new ore deposits).
-- A help page like the game's (Info/Lua/LUI/Article/Help), added by ModHelp. Plain texts (no Lua in them),
-- so the C# help (GameUi/GameArticles) can read them too. Pictures: "Mod:Help/x.png" is Assets/Help/x.png.
return {
	Title = ||"Coal and steel",

	{
		type = "Subtitle",
		alignment = Alignment.MiddleCenter,
		Text = ||"Coal and steel",
	},
	{
		type = "RawImage",
		path = "Mod:Help/resources-coal-vein.png",
	},
	{
		type = "Label",
		Text = ||"Two new resources: coal, dug from the rock or burnt from logs, and steel, forged from iron and coal.",
	},
	{
		type = "Subtitle",
		Text = ||"Finding coal",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Coal veins lie in the deep rock of every map, about as common as iron but never in the same spot. They look like iron ore with black specks. Random worlds also place black coal rocks near the starting points: a harvest task with its Coal switch on picks them up. Quarries and tunnels have a coal button for what they keep, and the Ore mine task (harvest tasks) follows veins of ore and coal into the rock without digging stone.\n\nSome coal crumbles away when it is dug (30% by default).",
	},
	{
		type = "Subtitle",
		Text = ||"Charcoal",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"No coal nearby? The furnace burns 1 log into 4 coal.",
	},
	{
		type = "Subtitle",
		Text = ||"Fuel",
	},
	{
		type = "Splitter",
	},
	{
		type = "RawImage",
		path = "Mod:Help/resources-furnace-fuel.png",
	},
	{
		type = "Label",
		Text = ||"Coal heats the furnace exactly like orange crystal, one piece per heat, and the furnace burns coal first. The Fuel row at the bottom of the furnace menu chooses Auto (coal first), Coal only or Crystal only.",
	},
	{
		type = "Subtitle",
		Text = ||"Steel",
	},
	{
		type = "Splitter",
	},
	{
		type = "RawImage",
		path = "Mod:Help/resources-steel.png",
	},
	{
		type = "Label",
		Text = ||"At the forge, 1 iron ingot and 4 coal make 1 steel ingot. Steel pays for the Steel tier of the smithy and armoury upgrades (see Research).\n\nCoal is stored with the raw resources and steel with the ingots; the stockpile wheel has a Coal button.",
	},
	{
		type = "Subtitle",
		Text = ||"Deep lodes",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Each map has 2 to 4 big lodes in the deep rock, showing on a cliff face. One holds about 1000 to 1500 blocks of orange crystal, iron, blue crystal and coal, but takes 3 times as long to dig. Blue crystal veins appear in the deep rock and can be mined, and iron ore gives 25% more raw iron.",
	},
	{
		type = "Spacer",
		height = 12,
	},
}
