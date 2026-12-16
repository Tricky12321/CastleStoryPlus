using Brix.Assets;
using Brix.Engine;
using Brix.Game;

namespace CastleStoryPlus.Horde;

// Where the mod's game settings apply in the game that is set up or loaded (SettingScopeRules has the table). The game
// mode comes from GameParam (the host's synced parameters first, so a client's lobby answers as the host's does), so this
// answers on every machine of a multiplayer game the same.
internal static class SettingScope
{
	internal static string Gamemode
	{
		get
		{
			GameParam param = GameParam.instance;
			if (param != null && !string.IsNullOrEmpty(param.Parameters.ModeCodeName))
			{
				return param.Parameters.ModeCodeName;
			}
			Asset_Gamemode mode = GameParam.Gamemode;
			return (mode != null) ? (mode.shortCodename ?? mode.codename ?? string.Empty) : string.Empty;
		}
	}

	// The lobby lets more than one player faction in (the preset's limit is not 1; -1 is "as many as there are").
	internal static bool SeveralFactions => GameParam.instance != null && GameParam.instance.Parameters.MaxFactions != 1;

	internal static bool Applies(SettingScopeRules.Setting setting)
	{
		return SettingScopeRules.Applies(setting, Gamemode, Neo.IsMultiplayer, SeveralFactions);
	}

	internal static bool GroupApplies(SettingScopeRules.Group group)
	{
		return SettingScopeRules.GroupApplies(group, Gamemode, Neo.IsMultiplayer, SeveralFactions);
	}
}
