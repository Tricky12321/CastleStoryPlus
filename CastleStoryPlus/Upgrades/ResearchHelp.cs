using CastleStoryPlus.Core;
using CastleStoryPlus.LuaUi;

namespace CastleStoryPlus.Upgrades;

// The in-game help's page about Research (smithy, armoury and research station): Lua/LUI/Article/Help/PlusResearch.lua, linked from the help's
// "Castle Story Plus" heading while the feature is on (ModHelp).
[Feature(Features.Upgrades, Features.UpgradesInfo)]
internal static class ResearchHelp
{
	private static void Enable()
	{
		ModHelp.AddPage(Features.Upgrades, "PlusResearch");
	}
}
