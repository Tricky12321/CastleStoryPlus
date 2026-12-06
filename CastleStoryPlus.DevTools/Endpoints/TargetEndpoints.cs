using System.Collections.Generic;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Api;
using CastleStoryPlus.WorkerAI;
using UnityEngine;
using static CastleStoryPlus.DevTools.Endpoints.Json;

namespace CastleStoryPlus.DevTools.Endpoints;

// The resource targets of the local player's team (ResourceTargets, the "Priorities" window), and setting them as the
// window does (on a client it goes to the host).
internal static class TargetEndpoints
{
	internal static void Add(List<Route> routes)
	{
		routes.Add(new Route("GET", "/api/targets", "The local team's resource targets: the workshops' mode, per resource the stock, minimum, maximum, the player's priority, the priority the workers go by and the target's steps (host), the steps each task and workshop gets from the targets (host), and the orders the workshops queued on their own (host)", Get));
		routes.Add(new Route("POST", "/api/targets", "Sets a target, the workshops' mode or clears the targets, as the \"Priorities\" window does", Set)
		{
			Parameters = "kind (a resource's id: stone, wood, rawIron, rope, ...) with min and max (0 = none); mode (auto or priority); reset=true; shown (true or false: opens or closes the window)"
		});
	}

	private static object Get(ApiRequest request)
	{
		Faction team = (User.LocalUser != null) ? User.LocalUser.faction : null;
		if (team == null)
		{
			throw new ApiException(409, "No game is running");
		}
		List<object> kinds = new List<object>();
		for (int kind = 0; kind < ResourcePriority.Kinds.Length; kind++)
		{
			kinds.Add(Obj("id", ResourcePriority.Kinds[kind].Id, "stock", ResourceTargets.Stock(team, kind), "min", ResourceTargets.Min(team, kind), "max", ResourceTargets.Max(team, kind), "priority", ResourcePriority.Get(team, kind), "effective", ResourcePriority.Effective(team, kind), "adjust", ResourceTargets.Adjust(team, kind)));
		}
		Labor worker = null;
		foreach (Labor labor in Live<Labor>.Active())
		{
			if (labor.faction == team)
			{
				worker = labor;
				break;
			}
		}
		List<object> tasks = new List<object>();
		if (worker != null)
		{
			foreach (Project project in Object.FindObjectsOfType<Project>())
			{
				if (project is MineProject || project is HarvestProject)
				{
					tasks.Add(Obj("id", project.GetInstanceID(), "type", project.GetType().Name, "bias", (int)project.PriorityBias, "adjust", ResourceTargets.TaskAdjust(worker, project), "crew", project.CrewCount()));
				}
			}
			foreach (CraftingStation station in Object.FindObjectsOfType<CraftingStation>())
			{
				List<int> queue = new List<int>();
				if (station.craftingLabor != null)
				{
					foreach (RecipeInfo recipe in station.QueuedRecipes)
					{
						queue.Add(recipe.id);
					}
				}
				tasks.Add(Obj("id", station.GetInstanceID(), "type", station.name, "bias", (int)station.PriorityBias, "adjust", ResourceTargets.TaskAdjust(worker, station), "queue", queue));
			}
		}
		return Obj("faction", team.name, "enabled", ResourcePriority.Enabled, "shown", ResourcePriority.Shown, "mode", ResourceTargets.Auto(team) ? "auto" : "priority", "saved", ResourceTargets.Encode(team), "kinds", kinds, "tasks", tasks, "queuedByTargets", WorkshopTargets.Describe());
	}

	private static object Set(ApiRequest request)
	{
		if (!ResourcePriority.Enabled)
		{
			throw new ApiException(409, "The ResourcePriority feature is off");
		}
		if (User.LocalUser == null || User.LocalUser.faction == null)
		{
			throw new ApiException(409, "No game is running");
		}
		string mode = request.String("mode", null);
		if (mode != null)
		{
			ResourceTargets.ChangeAuto(mode.ToLowerInvariant() == "auto");
		}
		if (request.String("reset", "false").ToLowerInvariant() == "true")
		{
			ResourceTargets.ChangeReset();
		}
		string id = request.String("kind", null);
		if (id != null)
		{
			int kind = System.Array.FindIndex(ResourcePriority.Kinds, (ResourcePriority.Kind k) => k.Id == id);
			if (kind < 0)
			{
				throw new ApiException(400, "No resource " + id);
			}
			ResourceTargets.Change(kind, request.Int("min", 0), request.Int("max", 0));
		}
		string shown = request.String("shown", null);
		if (shown != null && (shown.ToLowerInvariant() == "true") != ResourcePriority.Shown)
		{
			ResourcePriority.ToggleShown();
		}
		return Get(request);
	}
}
