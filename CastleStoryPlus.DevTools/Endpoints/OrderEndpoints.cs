using System;
using System.Collections.Generic;
using Brix.Engine.Nature;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Network;
using Brix.Input.ContextualOrders;
using Brix.UI;
using Brix.UI.GameSelector;
using CastleStoryPlus.DevTools.Api;
using UnityEngine;
using UnityEngine.Networking;
using static CastleStoryPlus.DevTools.Endpoints.Json;
using Object = UnityEngine.Object;

namespace CastleStoryPlus.DevTools.Endpoints;

// The player's orders to its bricktrons and tasks, sent the way the player's clicks send them (the game's commands
// to the host), so they work on a multiplayer client too: for measuring whether and how fast the host follows a
// client's orders. Things are named by their network id ("net" in /api/bricktrons and /api/projects), which is the
// same on every player.
internal static class OrderEndpoints
{
	internal static void Add(List<Route> routes)
	{
		routes.Add(new Route("POST", "/api/order/move", "Host or client: tells the player's bricktrons to go somewhere, as a right-click on the ground does", Move)
		{
			Parameters = "to (x,y,z, required), units (comma separated net ids; default: every bricktron of the player matching q), q (name/job filter), count (default all)"
		});
		routes.Add(new Route("POST", "/api/order/click", "Host or client: the player's right-click order with these bricktrons selected, on the ground or on a thing (the game's contextual order: move, cut the tree, attack the enemy, ...)", Click)
		{
			Parameters = "to (x,y,z) or target (net id of a unit or thing), action (primary, secondary or ternary; default primary), units (comma separated net ids; default: every bricktron of the player matching q), q (name/job filter), count (default all)"
		});
		routes.Add(new Route("POST", "/api/order/ui", "Host or client: selects the player's bricktrons and does what the task list does with a selection: freeagents (alt-click on the free workers' row) or assign (alt-click on a task's row)", Ui)
		{
			Parameters = "do (freeagents or assign, required), project (net id, for assign), units (comma separated net ids; default: every bricktron of the player matching q), q (name/job filter), count (default all)"
		});
		routes.Add(new Route("POST", "/api/order/assign", "Host or client: puts the player's bricktrons on a task, as dragging them onto it does (project 0: the free workers)", Assign)
		{
			Parameters = "project (net id, required; 0: the free workers), units (comma separated net ids; default: every bricktron of the player matching q), q (name/job filter), count (default all)"
		});
		routes.Add(new Route("POST", "/api/order/harvest", "Host or client: makes a harvest task, as marking trees does; answers at once (GET /api/projects shows it when the host made it)", Harvest)
		{
			Parameters = "at (x,y,z, required), what (tree, plant, boulder, iron, pyrite or everything; default tree)"
		});
		routes.Add(new Route("POST", "/api/order/priority", "Host or client: raises or lowers a task's priority by some steps, as its priority buttons do", Priority)
		{
			Parameters = "project (net id, required), steps (default 1; negative lowers)"
		});
	}

	// The network id (the same on every player), 0 for a thing that has none.
	internal static long NetId(GameObject go)
	{
		NetworkIdentity identity = (go != null) ? go.GetComponent<NetworkIdentity>() : null;
		return (identity != null) ? identity.netId.Value : 0L;
	}

	private static User Local()
	{
		if (User.LocalUser == null || User.LocalUser.faction == null)
		{
			throw new ApiException(409, "No game in progress");
		}
		return User.LocalUser;
	}

	private static List<Labor> Units(ApiRequest request)
	{
		Faction own = Local().faction;
		string units = request.String("units", string.Empty);
		string filter = request.String("q", string.Empty);
		int count = request.Int("count", int.MaxValue);
		HashSet<long> wanted = new HashSet<long>();
		foreach (string part in units.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
		{
			wanted.Add(long.Parse(part.Trim()));
		}
		List<Labor> result = new List<Labor>();
		foreach (Labor labor in Object.FindObjectsOfType<Labor>())
		{
			if (result.Count >= count)
			{
				break;
			}
			if (labor == null || !own.IsSame(labor.gameObject))
			{
				continue;
			}
			if (wanted.Count > 0 && !wanted.Contains(NetId(labor.gameObject)))
			{
				continue;
			}
			string job = (labor.Occupation != null) ? labor.Occupation.CurrentJob + " " + labor.Occupation.CurrentOccupation : string.Empty;
			if (filter.Length > 0 && (labor.name + " " + job).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			result.Add(labor);
		}
		return result;
	}

	private static List<object> Nets(List<Labor> labors)
	{
		List<object> nets = new List<object>();
		foreach (Labor labor in labors)
		{
			nets.Add(NetId(labor.gameObject));
		}
		return nets;
	}

	private static Project FindProject(long net)
	{
		foreach (Project project in Object.FindObjectsOfType<Project>())
		{
			if (project != null && NetId(project.gameObject) == net)
			{
				return project;
			}
		}
		throw new ApiException(404, "No project with net id " + net + " here (GET /api/projects lists them)");
	}

	private static object Move(ApiRequest request)
	{
		Vector3 to = request.Vector("to");
		List<Labor> labors = Units(request);
		foreach (Labor labor in labors)
		{
			DirectOrderProject.AddMoveToGoal(labor, to);
		}
		return Obj("ordered", labors.Count, "units", Nets(labors), "to", Vec(to), "time", Time.realtimeSinceStartup);
	}

	private static object Click(ApiRequest request)
	{
		List<Labor> labors = Units(request);
		GameObject[] units = new GameObject[labors.Count];
		for (int i = 0; i < units.Length; i++)
		{
			units[i] = labors[i].gameObject;
		}
		ActionType action = (ActionType)Enum.Parse(typeof(ActionType), request.String("action", "primary"), true);
		UNetContextualCmd command = Local().GetComponent<UNetContextualCmd>();
		long target = long.Parse(request.String("target", "0"));
		if (target != 0)
		{
			GameObject thing = null;
			foreach (NetworkIdentity identity in Object.FindObjectsOfType<NetworkIdentity>())
			{
				if (identity != null && identity.netId.Value == target)
				{
					thing = identity.gameObject;
					break;
				}
			}
			if (thing == null)
			{
				throw new ApiException(404, "Nothing with net id " + target + " here");
			}
			command.CallCmdBatchedContextualActionGameObject(units, thing, action);
			return Obj("ordered", units.Length, "units", Nets(labors), "target", target, "action", action.ToString());
		}
		Vector3 to = request.Vector("to");
		command.CallCmdBatchedContextualActionVector(units, to, action);
		return Obj("ordered", units.Length, "units", Nets(labors), "to", Vec(to), "action", action.ToString());
	}

	private static object Ui(ApiRequest request)
	{
		string what = request.Required("do");
		List<Labor> labors = Units(request);
		List<GameObject> units = new List<GameObject>();
		foreach (Labor labor in labors)
		{
			units.Add(labor.gameObject);
		}
		UIGameSelector.Select(units);
		int selected = UIGameObserver.bricktrons.CheckSelection().Count;
		if (what == "freeagents")
		{
			UIGameActor.MakeSelectionFreeAgents();
		}
		else if (what == "assign")
		{
			UIGameActor.AssignSelectionToProject(FindProject(long.Parse(request.Required("project"))));
		}
		else
		{
			throw new ApiException(400, "'do' must be freeagents or assign");
		}
		return Obj("done", what, "selected", selected, "units", Nets(labors));
	}

	private static object Assign(ApiRequest request)
	{
		long net = long.Parse(request.Required("project"));
		Project project = (net == 0) ? IdleProject.GetMatchingProject(Local().faction) : FindProject(net);
		List<Labor> labors = Units(request);
		foreach (Labor labor in labors)
		{
			DirectOrderProject.ChangeProject(labor, project);
		}
		return Obj("ordered", labors.Count, "units", Nets(labors), "project", net);
	}

	private static object Harvest(ApiRequest request)
	{
		Vector3 at = request.Vector("at");
		NatureType what = (NatureType)Enum.Parse(typeof(NatureType), request.String("what", "tree"), true);
		Local().GetComponent<UNetGroupe>().CallCmdSpawnHarvestProject(at, Quaternion.identity, false, (int)what);
		return Obj("ordered", true, "at", Vec(at), "what", what.ToString());
	}

	private static object Priority(ApiRequest request)
	{
		Project project = FindProject(long.Parse(request.Required("project")));
		int steps = request.Int("steps", 1);
		UNetGroupe groupe = Local().GetComponent<UNetGroupe>();
		for (int i = 0; i < Math.Abs(steps); i++)
		{
			if (steps > 0)
			{
				groupe.CallCmdRaisePriority(project.gameObject);
			}
			else
			{
				groupe.CallCmdLowerPriority(project.gameObject);
			}
		}
		return Obj("ordered", true, "project", NetId(project.gameObject), "steps", steps, "priorityHere", project.PriorityBias.ToString());
	}
}
