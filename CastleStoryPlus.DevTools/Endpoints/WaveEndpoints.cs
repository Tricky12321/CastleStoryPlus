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
// failure; making the next wave now (the invasion script's own NextWave, its error returned); the horde strength
// (tools/run-wave-check.py starts Invasion worlds at x1 and x1.5 and makes a wave in each).
internal static class WaveEndpoints
{
	internal static void Add(List<Route> routes)
	{
		routes.Add(new Route("GET", "/api/wave", "The host's invasion waves: wave number, the timer (running, seconds left), the wave check (runs, last run), WaveGuard's failures and the update handler errors of this game", Get));
		routes.Add(new Route("POST", "/api/wave/next", "Makes the next wave now with the invasion script's own NextWave (host); answers the error it threw, if any", Next));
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
		Dictionary<string, object> result = Obj("invasion", script != null, "checks", WaveGuard.Checks, "lastCheckSecondsAgo", (WaveGuard.LastCheck >= 0f) ? UnityEngine.Time.unscaledTime - WaveGuard.LastCheck : -1f, "failures", WaveGuard.Failures, "lastFailure", WaveGuard.LastFailure, "updateHandlerErrors", Core.LuaUpdateGuard.Errors);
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
