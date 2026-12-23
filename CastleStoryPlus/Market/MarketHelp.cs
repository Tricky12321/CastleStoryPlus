using CastleStoryPlus.Core;
using CastleStoryPlus.LuaUi;

namespace CastleStoryPlus.Market;

// The in-game help's page about Market: Lua/LUI/Article/Help/PlusMarket.lua, linked from the help's
// "Castle Story Plus" heading while the feature is on (ModHelp).
[Feature(Features.Market, Features.MarketInfo)]
internal static class MarketHelp
{
	private static void Enable()
	{
		ModHelp.AddPage(Features.Market, "PlusMarket");
	}
}
