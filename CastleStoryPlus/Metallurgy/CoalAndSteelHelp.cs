using CastleStoryPlus.Core;
using CastleStoryPlus.LuaUi;

namespace CastleStoryPlus.Metallurgy;

// The in-game help's page about Coal and steel (and the new ore deposits): Lua/LUI/Article/Help/PlusCoalAndSteel.lua, linked from the help's
// "Castle Story Plus" heading while the feature is on (ModHelp).
[Feature(Features.Metallurgy, Features.MetallurgyInfo)]
internal static class CoalAndSteelHelp
{
	private static void Enable()
	{
		ModHelp.AddPage(Features.Metallurgy, "PlusCoalAndSteel");
	}
}
