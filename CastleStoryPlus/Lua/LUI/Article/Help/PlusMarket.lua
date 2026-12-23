-- Castle Story Plus: the Market feature (trading one resource for another).
-- A help page like the game's (Info/Lua/LUI/Article/Help), added by ModHelp. Plain texts (no Lua in them),
-- so the C# help (GameUi/GameArticles) can read them too. Pictures: "Mod:Help/x.png" is Assets/Help/x.png.
return {
	Title = ||"Market",

	{
		type = "Subtitle",
		alignment = Alignment.MiddleCenter,
		Text = ||"Market",
	},
	{
		type = "RawImage",
		path = "Mod:Help/market-window.png",
	},
	{
		type = "Label",
		Text = ||"The market trades one resource for another. Build it from the build menu's crafting group: 8 planks, 6 bricks, 2 fabric. A worker walks inside and makes the trades.",
	},
	{
		type = "Subtitle",
		Text = ||"Trading",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Select the market. Pick what to Give and what to Get (Swap turns them round); the price shows above, for example 3 Orange crystal -> 2 Rope. Set how many trades and press Trade. The queue below lists them; x removes them. Your last trades and favourites (Fav) sit on top for one click. Other workers help fetch the goods.",
	},
	{
		type = "Subtitle",
		Text = ||"Prices",
	},
	{
		type = "Splitter",
	},
	{
		type = "Label",
		Text = ||"Every good has a value and the market keeps a 15% fee. Trading a lot of one good makes it dearer (about 300 in value doubles its price); prices settle back over a few minutes. Steel can be given but not bought; dark crystals and brimstone are not traded.",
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
		Text = ||"In multiplayer the host works out the prices. The fee is the [Market] Fee setting (0.15).",
	},
	{
		type = "Spacer",
		height = 12,
	},
}
