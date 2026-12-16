using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CastleStoryPlus.Mcp.Protocol;
using CastleStoryPlus.Mcp.Services;

namespace CastleStoryPlus.Mcp.Tools;

// The tools for playing a game through the API: saves, workshops, demolition, the rest of the project and blueprint
// actions, raids, reach and clicks on the interface, plus game_overview, one call for the state of the base.
public static partial class GameTools
{
	// What game_overview reads, in this order; each part answers on its own, so one failing part does not hide the others.
	private static readonly (string Name, string Path, Dictionary<string, string> Query)[] OverviewParts =
	{
		("status", "/api/status", null),
		("base", "/api/base", null),
		("storage", "/api/storage", new Dictionary<string, string> { ["max"] = "20" }),
		("workshops", "/api/workshops", null),
		("raids", "/api/raids", null),
		("problems", "/api/problems", new Dictionary<string, string> { ["count"] = "15" })
	};

	private static IEnumerable<McpTool> PlayTools(GameApi api)
	{
		return new List<McpTool>
		{
			Overview(api),
			Get(api, "game_saves", "/api/saves", "The single-player saves (name, map, last played mode, when), newest first."),
			Post(api, "game_load", "/api/world/load", "Loads a single-player save in its last played mode, as the title screen's Continue does (a game in progress is left without saving). Answers at once; poll game_status until the world is in.",
				Prop("name", "string", "The save's name or part of it (game_saves lists them)", required: true)),
			Post(api, "game_save", "/api/net/save", "Host or single player, in a game: saves it as the pause menu's save does (a loaded manual save is overwritten, else a new one is made) and stays in the game. Answers the save's name."),
			Post(api, "game_pause", "/api/pause", "Pauses or unpauses the game as the P key does (single player or host).",
				Prop("paused", "boolean", "true: pause, false: run", required: true)),
			Get(api, "game_workshops", "/api/workshops", "The player's workshops: id, type, position, worker, queued recipes, loop; and every recipe by name.",
				Prop("q", "string", "Part of the workshop's type name")),
			Post(api, "game_workshop_queue", "/api/workshops/queue", "Queues a recipe at a workshop, as its menu does (e.g. Planks at the chopping block).",
				Prop("id", "integer", "Workshop id (game_workshops)", required: true),
				Prop("recipe", "string", "Recipe name from game_workshops", required: true),
				Prop("count", "integer", "How many (default 1, at most 20)"),
				Prop("loop", "boolean", "Repeat the queue")),
			Post(api, "game_workshop_worker", "/api/workshops/worker", "Gives a workshop its worker, as dragging a bricktron onto it does. Without unit an idle bricktron is taken (else one from a project).",
				Prop("id", "integer", "Workshop id", required: true),
				Prop("unit", "integer", "Bricktron id (game_bricktrons)")),
			Get(api, "game_workshop_why", "/api/workshops/why", "Why a workshop has or has not work for a bricktron: every check of the game's HasWorkFor (room, reach, store, fetch, work) with its answer, the priority and whether free workers see it.",
				Prop("id", "integer", "Workshop id (default: every workshop of the player)"),
				Prop("unit", "integer", "Bricktron id (default: the workshop's operator, else the first builder)"),
				Prop("cells", "boolean", "Also each workshop's access cells")),
			Post(api, "game_demolish", "/api/demolish", "Takes down the player's placed buildings (stockpiles, workshops, doors...) in a box or by id, as the remove tool does: the workers of a build project demolish them. instant is a cheat (host, cheats allowed).",
				Prop("from", "string", "One corner of the box, 'x,y,z'"),
				Prop("to", "string", "The opposite corner, 'x,y,z'"),
				Prop("ids", "string", "Comma-separated object ids instead of a box"),
				Prop("project", "integer", "Build project id (default as for placing)"),
				Prop("instant", "boolean", "Cheat: gone at once")),
			Post(api, "game_demolish_mark", "/api/demolish/mark", "Marks a building for demolition as the demolish key and a click do (a builder takes it down and carries its materials to storage), or cancels the mark.",
				Prop("at", "string", "'x,y,z': the building nearest to it within 2 blocks", required: true),
				Prop("mark", "boolean", "false: cancel the mark (default true)")),
			Post(api, "game_project_hire", "/api/projects/hire", "Puts bricktrons on a project, as dragging them onto its task does (the crew size grows when full). Without units idle bricktrons are taken.",
				Prop("id", "integer", "Project id (game_projects)", required: true),
				Prop("count", "integer", "Idle bricktrons to take (default 1)"),
				Prop("units", "string", "Comma-separated bricktron ids instead")),
			Post(api, "game_project_commit", "/api/projects/commit", "Commits a project, as clicking away from it does: its new blueprints or area get worked on.",
				Prop("id", "integer", "Project id", required: true)),
			Post(api, "game_project_delete", "/api/projects/delete", "Deletes a project, as its task's delete button does; its bricktrons go idle.",
				Prop("id", "integer", "Project id", required: true)),
			Post(api, "game_blueprints_remove", "/api/blueprints/remove", "Takes away the player's unbuilt blueprints in a box or by id, as the player's delete does; material already delivered is dropped.",
				Prop("from", "string", "One corner of the box, 'x,y,z'"),
				Prop("to", "string", "The opposite corner, 'x,y,z'"),
				Prop("ids", "string", "Comma-separated blueprint ids instead of a box")),
			Get(api, "game_raids", "/api/raids", "Raids as this player has them (invasion waves, cheat raids, treasure guards): faction, wave number, crew and the enemies of each kind."),
			Get(api, "game_reach", "/api/reach", "Whether a bricktron can get to a thing, by the game's knowledge (regions, access cells, exclusions from failed walks) and by the mod's reachability map.",
				Prop("id", "integer", "Object id: workshop, blueprint, stockpile, item...", required: true),
				Prop("unit", "integer", "Bricktron id (default: the first builder)")),
			Post(api, "game_ui_click", "/api/ui/click", "Clicks a shown button of the mod's windows by (part of) its label, as a mouse click does.",
				Prop("text", "string", "Part of the button's label, case ignored", required: true),
				Prop("index", "integer", "Which match in reading order on the screen (default 0)")),
			Post(api, "game_ui_clickat", "/api/ui/clickat", "Left-clicks the interface at a screen point, as the mouse does; for the code-built menus whose buttons are not uGUI buttons. Coordinates as game_screenshot counts them.",
				Prop("x", "integer", "Pixels from the left", required: true),
				Prop("y", "integer", "Pixels from the top", required: true))
		};
	}

	// One call for the state of the base: game state, home crystal and bricktrons by job, storages, workshops, raids
	// and the newest problems.
	private static McpTool Overview(GameApi api)
	{
		return new McpTool
		{
			Name = "game_overview",
			Description = "The state of the game and the player's base in one call: game status, base (home crystal, energy, bricktrons by job, projects), up to 20 storages with what they hold, workshops with their queues, raids, and the 15 newest problems. A part the game cannot answer says why instead of failing the call.",
			InputSchema = Schema(Array.Empty<(string, JsonObject, bool)>()),
			Handler = async (JsonObject arguments) =>
			{
				JsonObject result = new JsonObject();
				int answered = 0;
				string firstError = null;
				foreach ((string name, string path, Dictionary<string, string> query) in OverviewParts)
				{
					try
					{
						result[name] = JsonNode.Parse(await api.CallAsync("GET", path, query));
						answered++;
					}
					catch (Exception ex) when (ex is InvalidOperationException || ex is System.Text.Json.JsonException)
					{
						result[name] = new JsonObject { ["error"] = ex.Message };
						firstError ??= ex.Message;
					}
				}
				if (answered == 0)
				{
					return McpTool.Text(firstError, isError: true);
				}
				return McpTool.Text(result.ToJsonString());
			}
		};
	}
}
