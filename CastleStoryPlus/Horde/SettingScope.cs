using Brix.Assets;
using Brix.Engine;
using Brix.Game;

namespace CastleStoryPlus.Horde;

// Where the mod's game settings apply in the game that is loaded (SettingScopeRules has the table). The game mode comes
// from GameParam, so this answers on every machine of a multiplayer game the same.
internal static class SettingScope
{
	internal static string Gamemode
	{
		get
		{
			Asset_Gamemode mode = GameParam.Gamemode;
			return (mode != null) ? (mode.shortCodename ?? mode.codename ?? string.Empty) : string.Empty;
		}
	}

	internal static bool Applies(SettingScopeRules.Setting setting)
	{
		bool several = GameParam.instance != null && GameParam.instance.Parameters.MaxFactions != 1;
		return SettingScopeRules.Applies(setting, Gamemode, Neo.IsMultiplayer, several);
	}
}
