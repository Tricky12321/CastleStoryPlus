using CastleStoryPlus.Core;
using CastleStoryPlus.LuaUi;

namespace CastleStoryPlus.Experience;

// The in-game help's page about Levels (work and combat XP): Lua/LUI/Article/Help/PlusLevels.lua, linked from the help's
// "Castle Story Plus" heading while the feature is on (ModHelp).
[Feature(Features.Experience, Features.ExperienceInfo)]
internal static class LevelsHelp
{
	private static void Enable()
	{
		ModHelp.AddPage(Features.Experience, "PlusLevels");
	}
}
