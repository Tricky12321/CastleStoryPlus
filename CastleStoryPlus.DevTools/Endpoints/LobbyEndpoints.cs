using System.Collections.Generic;
using System.Reflection;
using Brix.Game;
using Brix.Network;
using Brix.UI.Builder.Menu;
using CastleStoryPlus.DevTools.Api;
using UnityEngine;
using UnityEngine.Networking;
using LobbyRules = CastleStoryPlus.Multiplayer.LobbyRules;
using static CastleStoryPlus.DevTools.Endpoints.Json;
#if !ESSENTIALS
using BepInEx.Configuration;
using CastleStoryPlus.Horde;
#endif

namespace CastleStoryPlus.DevTools.Endpoints;

// The multiplayer lobby as one step per thing a player does there, for the co-op smoke test (tools/coop-smoke.py, two
// headless players on one machine): host a game with a mode and preset, join it, pick a colour, set the mod's Invasion
// settings, start, and read the lobby's players, colours, teams and the preset's limits. It builds on /api/net/* (the same
// button signals); what is new is that a colour is picked as the lobby's colour buttons do (with the host's check, so a
// preset that allows one colour refuses the second player's choice, as in the game), and that the host's mode, preset
// and cheats are applied once the lobby is up, so one call is enough.
internal static class LobbyEndpoints
{
	internal static void Add(List<Route> routes)
	{
		routes.Add(new Route("GET", "/api/lobby", "The multiplayer lobby: players (name, host, ready, colour, team), the mode, preset and the preset's limits (colours, teams, players per colour), the colours in use, whether every player can have a colour of their own, why the host cannot start yet, and the mod's Invasion settings (config value and the value in use)", State));
		routes.Add(new Route("POST", "/api/lobby/host", "Hosts a multiplayer game from the title screen and picks the mode, preset and map once the lobby is up (GET /api/lobby: hostPhase 'ready' or 'failed: ...'); in a lobby already hosted it only picks them", Host)
		{
			Parameters = "gamemode (required, e.g. invasion, conquest, sandbox), preset (codename or name; default the mode's default), map (default the first official one with the mode), port (game port), name (player name), cheats (true: allow cheats for the game's players, default false)"
		});
		routes.Add(new Route("POST", "/api/lobby/join", "Joins a hosted game by address from the title screen (GET /api/lobby: inLobby when it is in)", Join)
		{
			Parameters = "address (default 127.0.0.1), port (required), name (player name)"
		});
		routes.Add(new Route("POST", "/api/lobby/colour", "This player takes a colour (the faction number, from 0) as the lobby's colour buttons do; the host's check applies: a preset that allows fewer colours than players refuses it (409 with the reason). The change reaches a client a moment later: poll GET /api/lobby", Colour)
		{
			Parameters = "value (the colour, from 0; required), force (true: send it even when the check says no, to see the host's own refusal)"
		});
		routes.Add(new Route("POST", "/api/lobby/settings", "Host or single player: sets the mod's Invasion settings (HordeSettings) by name and sends them to the players as the lobby's panel does; answers each setting's value as it is now", Settings)
		{
			Parameters = "settings (Name=Value,Name2=Value2) or each setting as a parameter of its own, e.g. SeparateColours=false&SharedStorage=true; GET /api/lobby lists the names"
		});
		routes.Add(new Route("POST", "/api/lobby/start", "The host starts the game from the lobby as its start button does, unless the lobby breaks the preset's limits or a player is not ready (409 with the reasons)", Start)
		{
			Parameters = "force (true: start anyway), button (default true, see POST /api/net/start)"
		});
	}

	private static LobbyPlayer Me()
	{
		LobbyPlayer me = LobbyMenu.Player;
		if (me == null)
		{
			throw new ApiException(409, "Not in a multiplayer lobby");
		}
		return me;
	}

	private static object Host(ApiRequest request)
	{
		string gamemode = request.Required("gamemode");
		bool hosting = LobbyMenu.Player != null && NetworkServer.active;
		object hosted = null;
		if (!hosting)
		{
			hosted = NetEndpoints.Host(request);
		}
		LobbyHost.Begin(gamemode, request.String("preset", null), request.String("map", null), request.Bool("cheats", false));
		if (hosting)
		{
			// The lobby is up already: no waiting for it.
			LobbyHost.Instance.Apply();
		}
		return Obj("hosting", true, "hostPhase", LobbyHost.Instance.Phase, "hostResult", LobbyHost.Instance.Result, "net", hosted);
	}

	private static object Join(ApiRequest request)
	{
		if (!request.Query.ContainsKey("address"))
		{
			request.Query["address"] = "127.0.0.1";
		}
		return NetEndpoints.Join(request);
	}

	private static object Colour(ApiRequest request)
	{
		LobbyPlayer me = Me();
		int colour = request.Int("value", -1);
		if (colour < 0)
		{
			throw new ApiException(400, "Give the colour: value=0 is the first");
		}
		int slots = GameParam.CurrentFactionInfos.Length;
		bool newGame = GameParam.Map != null && GameParam.Map.IsNewGame();
		bool accepted = !newGame || LobbyRules.ColourAccepted(UNetManager.instance.Lobby_AssignedFaction(), GameParam.MaxFactionCount, slots, colour, Faction.LobbyPlayerCountForFaction(me.factionNumber));
		if (!accepted && !request.Bool("force", false))
		{
			throw new ApiException(409, "The lobby does not let this player take colour " + colour + ": the preset allows " + LobbyRules.EffectiveMax(GameParam.MaxFactionCount, slots) + " colour(s) of " + slots + ", in use now: " + string.Join(",", UNetManager.instance.Lobby_AssignedFaction().ConvertAll(c => c.ToString()).ToArray()));
		}
		me.CallCmdSetFaction(colour);
		return Obj("requested", colour, "colour", me.NetworkfactionNumber, "accepted", accepted);
	}

	private static object Start(ApiRequest request)
	{
		LobbyPlayer me = Me();
		if (!me.isHost)
		{
			throw new ApiException(409, "Only the host starts the game");
		}
		List<string> problems = Problems();
		if (!LobbyMenu.CanHostPressStart())
		{
			problems.Add("not every player is ready");
		}
		if (problems.Count > 0 && !request.Bool("force", false))
		{
			throw new ApiException(409, "The game cannot start yet: " + string.Join("; ", problems.ToArray()));
		}
		if (!request.Query.ContainsKey("button"))
		{
			request.Query["button"] = "true";
		}
		return NetEndpoints.Start(request);
	}

	// What stops the preset's limits being met (not readiness: the host's own ready comes with the start).
	private static List<string> Problems()
	{
		GameParam param = GameParam.instance;
		List<string> none = new List<string>();
		if (param == null || LobbyMenu.Players == null)
		{
			return none;
		}
		List<int> colours = new List<int>();
		List<int> teams = new List<int>();
		foreach (LobbyPlayer player in LobbyMenu.Players)
		{
			if (player != null)
			{
				colours.Add(player.factionNumber);
				teams.Add(player.TeamNumber);
			}
		}
		GameParam.GameParameters p = param.Parameters;
		return LobbyRules.StartProblems(colours, teams, true, GameParam.CurrentFactionInfos.Length, GameParam.CurrentTeamInfos.Length, GameParam.MinFactionCount, GameParam.MaxFactionCount, p.MinPlayersPerFaction, p.MaxPlayersPerFactions, GameParam.MinTeamCount, GameParam.MaxTeamCount, p.MinPlayersPerTeam, p.MaxPlayersPerTeam);
	}

	private static object State(ApiRequest request)
	{
		List<object> players = new List<object>();
		List<int> colours = new List<int>();
		if (LobbyMenu.Players != null)
		{
			foreach (LobbyPlayer player in LobbyMenu.Players)
			{
				if (player == null)
				{
					continue;
				}
				colours.Add(player.factionNumber);
				players.Add(Obj("name", player.NetworkplayerName, "host", player.NetworkisHost, "local", player.isLocalPlayer, "ready", LobbyMenu.GetIsReady(player), "colour", player.NetworkfactionNumber, "team", player.NetworkTeamNumber, "ping", player.Networkping));
			}
		}
		GameParam param = GameParam.instance;
		object limits = null;
		bool distinct = false;
		if (param != null)
		{
			GameParam.GameParameters p = param.Parameters;
			int slots = GameParam.CurrentFactionInfos.Length;
			distinct = LobbyRules.DistinctColoursPossible(players.Count, GameParam.MaxFactionCount, slots);
			limits = Obj(
				"colours", slots,
				"teams", GameParam.CurrentTeamInfos.Length,
				"MinFactions", GameParam.MinFactionCount,
				"MaxFactions", GameParam.MaxFactionCount,
				"MinPlayersPerFaction", p.MinPlayersPerFaction,
				"MaxPlayersPerFaction", p.MaxPlayersPerFactions,
				"MinTeams", GameParam.MinTeamCount,
				"MaxTeams", GameParam.MaxTeamCount,
				"MinPlayersPerTeam", p.MinPlayersPerTeam,
				"MaxPlayersPerTeam", p.MaxPlayersPerTeam,
				"AllowSharingTeam", p.AllowSharingTeam,
				"AllowSharingFaction", p.AllowSharingFaction);
		}
		bool inLobby = LobbyMenu.Player != null;
		return Obj(
			"inLobby", inLobby,
			"host", NetworkServer.active,
			"hostPhase", (LobbyHost.Instance != null) ? LobbyHost.Instance.Phase : null,
			"hostResult", (LobbyHost.Instance != null) ? LobbyHost.Instance.Result : null,
			"map", (GameParam.Map != null) ? GameParam.Map.codename : null,
			"gamemode", (GameParam.Gamemode != null) ? GameParam.Gamemode.codename : null,
			"preset", (GameParam.Preset != null) ? GameParam.Preset.codename : null,
			"players", players,
			"limits", limits,
			"distinctColoursPossible", distinct,
			"startProblems", inLobby && NetworkServer.active ? Problems() : null,
			"settings", SettingsState());
	}

	private static List<object> SettingsState()
	{
		List<object> settings = new List<object>();
#if !ESSENTIALS
		foreach (ConfigEntryBase entry in HordeEntries())
		{
			settings.Add(Obj("name", entry.Definition.Key, "type", entry.SettingType.Name, "value", entry.BoxedValue, "current", CurrentOf(entry)));
		}
#endif
		return settings;
	}

#if !ESSENTIALS
	// The static config entries of HordeSettings, so a setting added there is settable here without a change.
	private static IEnumerable<ConfigEntryBase> HordeEntries()
	{
		foreach (FieldInfo field in typeof(HordeSettings).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
		{
			if (typeof(ConfigEntryBase).IsAssignableFrom(field.FieldType) && field.GetValue(null) is ConfigEntryBase entry)
			{
				yield return entry;
			}
		}
	}

	// The value the game uses (Current<Name>: the host's, as sent to a client), null when the setting has none.
	private static object CurrentOf(ConfigEntryBase entry)
	{
		PropertyInfo property = typeof(HordeSettings).GetProperty("Current" + entry.Definition.Key, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		return (property != null) ? property.GetValue(null, null) : null;
	}

	private static object Settings(ApiRequest request)
	{
		if (!HordeSync.CanChoose)
		{
			throw new ApiException(409, "Only the host, or a single player, chooses the settings (a client has the host's)");
		}
		List<ConfigEntryBase> entries = new List<ConfigEntryBase>(HordeEntries());
		List<KeyValuePair<string, string>> wanted = LobbyRules.ParseSettings(request.Get("settings"), out string error);
		if (error != null)
		{
			throw new ApiException(400, error);
		}
		foreach (ConfigEntryBase entry in entries)
		{
			string value = request.Query.TryGetValue(entry.Definition.Key, out string own) ? own : null;
			if (value != null && wanted.FindIndex(w => w.Key.Equals(entry.Definition.Key, System.StringComparison.OrdinalIgnoreCase)) < 0)
			{
				wanted.Add(new KeyValuePair<string, string>(entry.Definition.Key, value));
			}
		}
		if (wanted.Count == 0)
		{
			throw new ApiException(400, "No setting given; the names: " + Names(entries));
		}
		// All of them are checked before one is set.
		List<KeyValuePair<ConfigEntryBase, object>> parsed = new List<KeyValuePair<ConfigEntryBase, object>>();
		foreach (KeyValuePair<string, string> pair in wanted)
		{
			ConfigEntryBase entry = entries.Find(e => e.Definition.Key.Equals(pair.Key, System.StringComparison.OrdinalIgnoreCase));
			if (entry == null)
			{
				throw new ApiException(404, "No setting '" + pair.Key + "'; the names: " + Names(entries));
			}
			parsed.Add(new KeyValuePair<ConfigEntryBase, object>(entry, Parse(entry, pair.Value)));
		}
		bool colours = false;
		foreach (KeyValuePair<ConfigEntryBase, object> pair in parsed)
		{
			pair.Key.BoxedValue = pair.Value;
			colours |= pair.Key.Definition.Key == "SeparateColours";
		}
		HordeSync.Changed();
		if (colours)
		{
			// The lobby's colour limits are worked out again, as the lobby's panel does.
			SeparateColours.Refresh();
		}
		return Obj("settings", SettingsState());
	}

	private static string Names(List<ConfigEntryBase> entries)
	{
		List<string> names = entries.ConvertAll(e => e.Definition.Key);
		return string.Join(", ", names.ToArray());
	}

	private static object Parse(ConfigEntryBase entry, string text)
	{
		System.Type type = entry.SettingType;
		if (type == typeof(bool) && LobbyRules.TryParseBool(text, out bool b))
		{
			return b;
		}
		if (type == typeof(int) && LobbyRules.TryParseInt(text, out int i))
		{
			return i;
		}
		if (type == typeof(float) && LobbyRules.TryParseFloat(text, out float f))
		{
			return f;
		}
		if (type == typeof(string))
		{
			return text;
		}
		throw new ApiException(400, "'" + text + "' is not a " + type.Name + " for " + entry.Definition.Key);
	}
#else
	private static object Settings(ApiRequest request)
	{
		throw new ApiException(404, "The Essentials edition has no Invasion settings");
	}
#endif
}

// What /api/lobby/host does once the lobby is up: the mode, preset and map, and cheats. The lobby opens a few seconds after
// the host button (the waiting screen starts the server first), so this waits for it a frame at a time.
internal class LobbyHost : MonoBehaviour
{
	private const float LobbySeconds = 120f;

	internal static LobbyHost Instance;

	// null: nothing asked; opening; ready; failed: <why>.
	internal string Phase;

	internal object Result;

	private string _gamemode;

	private string _preset;

	private string _map;

	private bool _cheats;

	private float _since;

	private void Awake()
	{
		Instance = this;
	}

	internal static void Begin(string gamemode, string preset, string map, bool cheats)
	{
		Instance._gamemode = gamemode;
		Instance._preset = preset;
		Instance._map = map;
		Instance._cheats = cheats;
		Instance._since = Time.unscaledTime;
		Instance.Phase = "opening";
		Instance.Result = null;
	}

	internal void Apply()
	{
		try
		{
			ApiRequest request = new ApiRequest { Method = "POST", Path = "/api/net/mode" };
			request.Query["gamemode"] = _gamemode;
			if (_preset != null)
			{
				request.Query["preset"] = _preset;
			}
			if (_map != null)
			{
				request.Query["map"] = _map;
			}
			Result = NetEndpoints.Mode(request);
			if (_cheats)
			{
				CastleStoryPlus.Multiplayer.CheatGuard.SetAllowed(true);
			}
			Phase = "ready";
		}
		catch (System.Exception ex)
		{
			Phase = "failed: " + ex.Message;
		}
	}

	private void Update()
	{
		if (Phase != "opening")
		{
			return;
		}
		if (LobbyMenu.Player != null && NetworkServer.active && GameParam.instance != null)
		{
			Apply();
		}
		else if (Time.unscaledTime - _since > LobbySeconds)
		{
			Phase = "failed: the lobby did not open in " + (int)LobbySeconds + " s";
		}
	}
}
