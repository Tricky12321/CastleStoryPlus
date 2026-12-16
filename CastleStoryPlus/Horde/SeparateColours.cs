using Brix.Engine;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine.Networking;

namespace CastleStoryPlus.Horde;

// Co-op Invasion with every player in a colour of their own (own bricktrons, own crystal), all in one team, so allied. The
// game's co-op Invasion presets limit the lobby to one team and one faction (MP_MaxTeams 1, MP_MaxFactions 1,
// MP_MinPlayersPerFaction 1), so everyone was forced into one colour. The host works the limits out in
// GameParam.UpdateParameters and sends them in the game's own NetworkParameters (clients read them from there, so only the
// host patches): after it, with the setting on, MaxFactions becomes "every colour there is" and MinPlayersPerFaction
// is dropped; MaxTeams stays 1, so the colours are allies (Invasion never sets the player relations, the default is
// allied). Alliance, shared storage and crystals together build on that.
// UpdateParameters and the faction lists are redone when the host changes the setting in the lobby (Refresh), as they
// otherwise change with the preset only.
// Four colours exist (Invasion's factions.lua), so a fifth to eighth player shares one.
[Feature(Features.SeparateColours, Features.SeparateColoursInfo)]
[HarmonyPatch(typeof(GameParam), nameof(GameParam.UpdateParameters))]
internal static class SeparateColours
{
	private static bool SavedGame => GameParam.Map != null && !GameParam.Map.IsNewGame();

	// The game that is being set up or played is a multiplayer Invasion with the setting on (a started game: the
	// settings the host sent; the crystals start where CrystalsTogether puts them).
	internal static bool ActiveNow
	{
		get
		{
			GameParam param = GameParam.instance;
			return param != null && SeparateColoursRules.Active(HordeSettings.CurrentSeparateColours, param.Parameters.ModeCodeName, Neo.IsMultiplayer, false);
		}
	}

	private static void Postfix()
	{
		GameParam param = GameParam.instance;
		if (param == null || !NetworkServer.active)
		{
			return;
		}
		GameParam.GameParameters parameters = param.Parameters;
		if (!SeparateColoursRules.Active(HordeSettings.CurrentSeparateColours, parameters.ModeCodeName, Neo.IsMultiplayer, SavedGame))
		{
			return;
		}
		int max = SeparateColoursRules.MaxFactions(true, parameters.MaxFactions);
		int min = SeparateColoursRules.MinPlayersPerFaction(true, parameters.MinPlayersPerFaction);
		if (max == parameters.MaxFactions && min == parameters.MinPlayersPerFaction)
		{
			return;
		}
		Plugin.Log.LogInfo("SeparateColours: faction limit " + parameters.MaxFactions + " -> " + max + ", players per colour at least " + parameters.MinPlayersPerFaction + " -> " + min + " (teams " + parameters.MaxTeams + ")");
		parameters.MaxFactions = max;
		parameters.MinPlayersPerFaction = min;
		param.NetworkParameters = parameters;
	}

	// The host changed the setting in the lobby: work the limits out again and rebuild the colour and team lists.
	internal static void Refresh()
	{
		if (!NetworkServer.active)
		{
			return;
		}
		try
		{
			GameParam.UpdateParameters();
			GameParam.RefreshFactionsAndTeams();
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("SeparateColours: could not refresh the lobby limits: " + ex.Message);
		}
	}
}
