using CastleStoryPlus.Core;
using CastleStoryPlus.LuaUi;

namespace CastleStoryPlus.Economy;

// The in-game help's page about Dark crystals: Lua/LUI/Article/Help/PlusDarkCrystals.lua, linked from the help's
// "Castle Story Plus" heading while the feature is on (ModHelp).
[Feature(Features.DarkCrystals, Features.DarkCrystalsInfo)]
internal static class DarkCrystalsHelp
{
	private static void Enable()
	{
		ModHelp.AddPage(Features.DarkCrystals, "PlusDarkCrystals");
	}
}
