using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CastleStoryPlus.Mcp.Protocol;
using CastleStoryPlus.Mcp.Services;

namespace CastleStoryPlus.Mcp.Tools;

// The lobby and the co-op smoke test: the /api/lobby endpoints (see docs/DevTools.md) as tools, and the script that plays a
// two-player game by itself.
public static partial class GameTools
{
	private const int LobbyPollMs = 1000;

	private const int HostWaitSeconds = 180;

	private const int JoinWaitSeconds = 60;

	private const int SmokeDefaultSeconds = 1800;

	private const int SmokeMatrixSeconds = 7200;

	// The player to act on: the apiPort argument, else (only where allowed) the tool's own port.
	private static GameApi Target(GameApi api, JsonObject arguments, bool required)
	{
		JsonNode node = arguments["apiPort"];
		if (node == null)
		{
			if (required)
			{
				throw new ArgumentException("apiPort is required: the API port of the player to act on (27870, 27871, ...)");
			}
			return api;
		}
		return new GameApi(CoopSmokeArgs.Port(node.ToString()));
	}

	private static McpTool LobbyState(GameApi api)
	{
		return new McpTool
		{
			Name = "lobby_state",
			Description = "The multiplayer lobby of a player: players (name, host, ready, colour, team), mode and preset, the preset's limits (MaxFactions, MaxTeams, MinPlayersPerFaction, ...), the colours in use, whether every player can have a colour of their own, why the host cannot start yet, and the mod's Invasion settings (config value and the value in use). Also works in a game (the settings in use).",
			InputSchema = Schema(new[] { Prop("apiPort", "integer", "API port of the player (default: this server's CSP_API_PORT)") }),
			Handler = async (JsonObject arguments) => McpTool.Text(await Target(api, arguments, false).CallAsync("GET", "/api/lobby"))
		};
	}

	private static McpTool LobbyHost(GameApi api)
	{
		return new McpTool
		{
			Name = "lobby_host",
			Description = "Hosts a LAN game on a player that is at the title screen: picks the mode, preset and map once the lobby is up, then sets the mod's settings, and answers the lobby. Changes a running game: needs apiPort (never 27860, a person's own game).",
			InputSchema = Schema(new[]
			{
				Prop("apiPort", "integer", "API port of the player that hosts (27870 and up)", required: true),
				Prop("gamemode", "string", "invasion, conquest, sandbox, ...", required: true),
				Prop("preset", "string", "Preset codename, with or without its id (invasion_coopnormal, COOPNormal); default the mode's default"),
				Prop("map", "string", "Map codename or name; default the first official map with the mode"),
				Prop("port", "integer", "The hosted game's port (default the game's)"),
				Prop("name", "string", "Player name"),
				Prop("cheats", "boolean", "Allow cheats for the game's players (default false)"),
				Prop("settings", "string", "Game settings, Name=Value,Name2=Value2 (e.g. SeparateColours=false,SharedStorage=true)")
			}),
			Handler = async (JsonObject arguments) =>
			{
				GameApi target = Target(api, arguments, true);
				await target.CallAsync("POST", "/api/lobby/host", Query(arguments, "gamemode", "preset", "map", "port", "name", "cheats"));
				DateTime end = DateTime.Now.AddSeconds(HostWaitSeconds);
				while (true)
				{
					JsonObject lobby = await target.CallJsonAsync("GET", "/api/lobby");
					string phase = (string)lobby["hostPhase"];
					if (phase == "ready")
					{
						break;
					}
					if ((phase != null && phase.StartsWith("failed")) || DateTime.Now > end)
					{
						return McpTool.Text("The lobby did not come up: " + (phase ?? "no answer in " + HostWaitSeconds + " s"), isError: true);
					}
					await Task.Delay(LobbyPollMs);
				}
				List<string> settings = CoopSmokeArgs.Settings(arguments["settings"]);
				if (settings.Count > 0)
				{
					await target.CallAsync("POST", "/api/lobby/settings", new Dictionary<string, string> { ["settings"] = string.Join(",", settings) });
				}
				return McpTool.Text(await target.CallAsync("GET", "/api/lobby"));
			}
		};
	}

	private static McpTool LobbyJoin(GameApi api)
	{
		return new McpTool
		{
			Name = "lobby_join",
			Description = "Joins a hosted game by address from a player at the title screen, waits until it is in the lobby and answers the lobby. Changes a running game: needs apiPort (never 27860, a person's own game).",
			InputSchema = Schema(new[]
			{
				Prop("apiPort", "integer", "API port of the player that joins (27870 and up)", required: true),
				Prop("port", "integer", "The hosted game's port", required: true),
				Prop("address", "string", "Address of the host (default 127.0.0.1)"),
				Prop("name", "string", "Player name")
			}),
			Handler = async (JsonObject arguments) =>
			{
				GameApi target = Target(api, arguments, true);
				await target.CallAsync("POST", "/api/lobby/join", Query(arguments, "address", "port", "name"));
				DateTime end = DateTime.Now.AddSeconds(JoinWaitSeconds);
				while (DateTime.Now < end)
				{
					await Task.Delay(LobbyPollMs);
					JsonObject lobby = await target.CallJsonAsync("GET", "/api/lobby");
					if ((bool)lobby["inLobby"])
					{
						return McpTool.Text(lobby.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
					}
				}
				return McpTool.Text("The player is not in the lobby after " + JoinWaitSeconds + " s", isError: true);
			}
		};
	}

	private static McpTool CoopSmoke(GameApi api)
	{
		return new McpTool
		{
			Name = "coop_smoke",
			Description = "Runs the co-op smoke test (tools/coop-smoke.py): two or three headless players of a test install host, join, pick colours and start, and the colours, alliance, crystals, settings sync, bricktron limit, log and desync are checked; answers the exit code (0 as expected, 1 a check failed, 2 the run broke) and the report. It STARTS game processes on this computer (API ports 27870 and up, never 27860): run it only when the person at the computer has allowed it. A run takes minutes, a matrix much longer. dryRun only prints the plan.",
			InputSchema = Schema(new[]
			{
				Prop("gamemode", "string", "invasion (default), conquest or sandbox"),
				Prop("preset", "string", "Preset codename (default invasion_coopnormal, conquest COOPNormal)"),
				Prop("map", "string", "Map codename or name"),
				Prop("settings", "string", "Game settings for the host, Name=Value,Name2=Value2"),
				Prop("players", "integer", "2 (default) or 3"),
				Prop("matrix", "boolean", "Every cell of invasion coop, conquest COOP, sandbox x SeparateColours x SharedStorage"),
				Prop("dryRun", "boolean", "Only print the plan; nothing is started"),
				Prop("raw", "boolean", "Count every failed check as a failure, also the known ones"),
				Prop("gameDir", "string", "The test install (default the script's own)"),
				Prop("soak", "integer", "Seconds the game runs before the desync check (default 60)"),
				Prop("timeoutSeconds", "integer", "Longest wait (default 1800, matrix 7200); the script and its players are stopped after it")
			}),
			Handler = async (JsonObject arguments) => await RunSmoke(arguments)
		};
	}

	private static async Task<JsonObject> RunSmoke(JsonObject arguments)
	{
		string script = FindScript();
		List<string> list = CoopSmokeArgs.Build(arguments);
		bool matrix = list.Contains("--matrix");
		int timeout = SmokeDefaultSeconds;
		if (arguments["timeoutSeconds"] != null)
		{
			timeout = (int)double.Parse(arguments["timeoutSeconds"].ToString(), System.Globalization.CultureInfo.InvariantCulture);
		}
		else if (matrix)
		{
			timeout = SmokeMatrixSeconds;
		}
		ProcessStartInfo info = new ProcessStartInfo(Environment.GetEnvironmentVariable("CSP_PYTHON") ?? (OperatingSystem.IsWindows() ? "python" : "python3"))
		{
			WorkingDirectory = Path.GetDirectoryName(Path.GetDirectoryName(script)),
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false
		};
		info.ArgumentList.Add("-u");
		info.ArgumentList.Add(script);
		foreach (string item in list)
		{
			info.ArgumentList.Add(item);
		}
		StringBuilder output = new StringBuilder();
		using Process process = new Process { StartInfo = info };
		process.OutputDataReceived += (sender, e) => { lock (output) { output.AppendLine(e.Data); } };
		process.ErrorDataReceived += (sender, e) => { lock (output) { output.AppendLine(e.Data); } };
		process.Start();
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
		using System.Threading.CancellationTokenSource cancel = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(timeout));
		try
		{
			await process.WaitForExitAsync(cancel.Token);
		}
		catch (OperationCanceledException)
		{
			// The players are the script's children: they go with it.
			process.Kill(true);
			return McpTool.Text("The smoke test did not finish in " + timeout + " s and was stopped (with its players; their copies stay in the work folder). Last output:\n" + Tail(output.ToString(), 40), isError: true);
		}
		string text;
		lock (output)
		{
			text = output.ToString();
		}
		StringBuilder answer = new StringBuilder("coop-smoke exit code " + process.ExitCode + " (0 as expected, 1 a check failed, 2 the run broke)\n");
		string report = CoopSmokeArgs.ReportPath(text);
		if (report != null && File.Exists(report))
		{
			answer.AppendLine("Report " + report + ":").AppendLine().Append(await File.ReadAllTextAsync(report));
		}
		else
		{
			answer.Append(Tail(text, 60));
		}
		return McpTool.Text(answer.ToString(), isError: process.ExitCode > 1);
	}

	private static string Tail(string text, int lines)
	{
		string[] all = text.Split('\n');
		return string.Join("\n", all, Math.Max(0, all.Length - lines), Math.Min(lines, all.Length));
	}

	// tools/coop-smoke.py of the repository: CSP_REPO, else the folders above the running server.
	private static string FindScript()
	{
		string repo = Environment.GetEnvironmentVariable("CSP_REPO");
		List<string> starts = new List<string>();
		if (!string.IsNullOrEmpty(repo))
		{
			starts.Add(repo);
		}
		starts.Add(AppContext.BaseDirectory);
		starts.Add(Directory.GetCurrentDirectory());
		foreach (string start in starts)
		{
			for (DirectoryInfo dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
			{
				string candidate = Path.Combine(dir.FullName, "tools", "coop-smoke.py");
				if (File.Exists(candidate))
				{
					return candidate;
				}
			}
		}
		throw new InvalidOperationException("tools/coop-smoke.py not found (set CSP_REPO to the repository)");
	}
}
