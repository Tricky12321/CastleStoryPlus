using CastleStoryPlus.Core;
using CastleStoryPlus.LuaUi;

namespace CastleStoryPlus.Army;

// The in-game help's page about Call to arms (assigning workers to arms, kits): Lua/LUI/Article/Help/PlusCallToArms.lua, linked from the help's
// "Castle Story Plus" heading while the feature is on (ModHelp).
[Feature(Features.CallToArms, Features.CallToArmsInfo)]
internal static class CallToArmsHelp
{
	private static void Enable()
	{
		ModHelp.AddPage(Features.CallToArms, "PlusCallToArms");
	}
}
