using System;
using System.Collections.Generic;
using Brix.Lua;
using CastleStoryPlus.DevTools.Api;
using CastleStoryPlus.Invasion;
using MoonSharp.Interpreter;
using UnityEngine.Networking;
using static CastleStoryPlus.DevTools.Endpoints.Json;

namespace CastleStoryPlus.DevTools.Endpoints;

// The invasion's waves on the host (WaveGuard, #283): the wave timer and number, whether the wave check runs, the last
// failure; making the next wave now (the invasion script's own NextWave, its error returned); the vote to skip to the
// next wave (SkipVote, #295: this player's view of it and its vote, tools/run-multiplayer-tests.py SkipVote); the horde strength
// (tools/run-wave-check.py starts Invasion worlds at x1 and x1.5 and makes a wave in each).
internal static class WaveEndpoints
{
	internal static void Add(List<Route> routes)
	{
		routes.Add(new Route("GET", "/api/wave", "The host's invasion waves: wave number, the timer (running, seconds left), the wave check (runs, last run), WaveGuard's failures and the update handler errors of this game", Get));
		routes.Add(new Route("POST", "/api/wave/next", "Makes the next wave now with the invasion script's own NextWave (host); answers the error it threw, if any", Next));
		routes.Add(new Route("GET", "/api/wave/skipvote", "The vote to skip to the next wave as this player sees it (#295): shown, skippable, votes, needed, voters, round, this player's own vote; a client: whether it hears the host's count and whether the host counts it as a voter", SkipVoteGet));
		routes.Add(new Route("POST", "/api/wave/skipvote", "Casts this player's vote to skip to the next wave (on=true) or takes it back (on=false), as the scoreboard's button does; answers whether it was cast and the vote as this player then sees it", SkipVotePost)
		{
			Parameters = "on (true/false, default true)"
		});
#if !ESSENTIALS
		routes.Add(new Route("POST", "/api/wave/strength", "Sets the horde strength ([Horde] StrengthMultiplier, written to the config) and answers the value before", Strength)
		{
			Parameters = "value (0.5 to 3)"
		});
#endif
	}

	private static Script InvasionScript()
	{
		Script script = WaveGuard.InvasionScript;
		if (script == null || !NetworkServer.active)
		{
			throw new ApiException(409, "No invasion game on this player as host");
		}
		return script;
	}

	private static object Get(ApiRequest request)
	{
		Script script = WaveGuard.InvasionScript;
		Dictionary<string, object> result = Obj("invasion", script != null, "checks", WaveGuard.Checks, "lastCheckGameSecondsAgo", (WaveGuard.LastCheck >= 0f) ? UnityEngine.Time.time - WaveGuard.LastCheck : -1f, "failures", WaveGuard.Failures, "lastFailure", WaveGuard.LastFailure, "updateHandlerErrors", Core.LuaUpdateGuard.Errors);
		if (script == null)
		{
			return result;
		}
		DynValue registry = script.Globals.Get("Registry");
		if (registry.Type == DataType.Table)
		{
			DynValue wave = registry.Table.Get("waveNumber");
			result["waveNumber"] = (wave.Type == DataType.Number) ? wave.Number : -1;
			DynValue budget = registry.Table.Get("waveBudget");
			result["waveBudget"] = (budget.Type == DataType.Number) ? budget.Number : -1;
		}
		LuaTimer timer = WaveGuard.WaveTimer(script);
		result["timer"] = (timer == null) ? null : Obj("running", timer._running, "started", timer._initialized, "secondsLeft", LuaTimer.clr_RemainingSeconds(timer));
		return result;
	}

	private static object Next(ApiRequest request)
	{
		Script script = InvasionScript();
		DynValue next = script.Globals.Get("NextWave");
		if (next.Type != DataType.Function)
		{
			throw new ApiException(409, "The invasion script has no NextWave");
		}
		string error = null;
		try
		{
			script.Call(next);
		}
		catch (InterpreterException ex)
		{
			error = ex.DecoratedMessage ?? ex.Message;
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name + ": " + ex.Message;
		}
		Dictionary<string, object> result = (Dictionary<string, object>)Get(request);
		result["ok"] = error == null;
		result["error"] = error;
		return result;
	}

	private static object SkipVoteGet(ApiRequest request)
	{
		bool host = NetworkServer.active;
		return Obj("host", host, "invasion", WaveGuard.InvasionScript != null, "shown", SkipVote.Shown(host), "heard", SkipVote.Heard, "counted", SkipVote.Counted, "skippable", SkipVote.Skippable, "votes", SkipVote.Votes, "needed", SkipVote.Needed, "voters", SkipVote.VoterCount, "round", SkipVote.Round, "mine", SkipVote.Mine);
	}

	private static object SkipVotePost(ApiRequest request)
	{
		bool cast = SkipVote.Cast(request.Bool("on", true));
		Dictionary<string, object> result = (Dictionary<string, object>)SkipVoteGet(request);
		result["cast"] = cast;
		return result;
	}

#if !ESSENTIALS
	private static object Strength(ApiRequest request)
	{
		float value = request.Float("value", 1f);
		if (value < 0.5f || value > 3f)
		{
			throw new ApiException(400, "'value' must be from 0.5 to 3, was " + value);
		}
		float before = Horde.HordeSettings.StrengthMultiplier.Value;
		Horde.HordeSettings.StrengthMultiplier.Value = value;
		Horde.HordeSettings.ResetToLocal();
		return Obj("before", before, "strength", value);
	}
#endif
}
