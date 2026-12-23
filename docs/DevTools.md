# Developer tools

Three projects for testing Castle Story Plus and for letting Claude Code look into the running game. None of them is part of a release: `tools/package.sh` only packs the `CastleStoryPlus` plugin.

| Project | What | Runs |
|---|---|---|
| `CastleStoryPlus.UnitTests` | Unit tests of the mod's pure logic (NUnit), also in CI | `dotnet test CastleStoryPlus.UnitTests`, no game needed |
| `CastleStoryPlus.Tests` | Local tests that need the game's assemblies: the Harmony patch audit | `dotnet test CastleStoryPlus.Tests -p:UnityTarget=player -p:PlayerDir=<player>/` |
| `CastleStoryPlus.DevTools` | BepInEx plugin: HTTP API into the game, in-game test runner and tests | in the game, installed by the build into `BepInEx/plugins/CastleStoryPlus.DevTools/` |
| `CastleStoryPlus.Mcp` | MCP server (stdio) with the API as tools for Claude Code | started by Claude Code from `.mcp.json` |

## Unit tests (`CastleStoryPlus.UnitTests`, `CastleStoryPlus.Tests`)

Most of the mod's logic is tested by fast unit tests that need neither the game nor Unity: the logic lives in `Logic` folders of the mod project and is compiled into the test project from the source. How the code is split, how to write the tests and the local patch audit are in [Testing](Testing.md). The in-game tests below are the slow integration tests of what the unit tests cannot reach (the game's own objects, patches working together, multiplayer); run them rarely.

## In-game API (`CastleStoryPlus.DevTools`)

It listens on `http://127.0.0.1:27860` only, so other computers cannot reach it. The settings are in `BepInEx/config/com.tricky12321.castlestoryplus.devtools.cfg`:

```
[Api]
Enabled = true
Port = 27860
```

The environment variable `CSP_API_PORT` overrides the port, so two players of one install (a multiplayer host and a
client on one machine) each answer on a port of their own.

Answers are JSON. `GET /api` lists every endpoint with its parameters.

| Endpoint | What |
|---|---|
| `GET /api/status` | In a game, host or client, paused, speed, scene, fps |
| `GET /api/log?after=&count=&problems=` | BepInEx log lines, including the ones from before the plugin started. `after` gives only newer lines |
| `GET /api/features` | The mod's features and whether each is on |
| `GET /api/hostsettings?section=` | The mod's settings in use: whether this player plays by the host's (`fromHost`), the values that differ from its own (`differ`: value in use, own value), and with `section` every value of that section (value, own, personal, locked) |
| `POST /api/hostsettings?section=&key=&value=` | Sets one value of the mod's config as the settings page does (on a client a value set by the host is put back) |
| `GET /api/bricktrons?all=&q=` | Bricktrons: name, job, activity, task, position, what they carry (`healtron: true` marks a Healtron) |
| `GET /api/objects?q=&max=` | Things in the world by type name, with counts |
| `GET /api/storage?q=&empty=&max=` | Storages and what they hold: amounts per resource (type and the name the UI shows) and stored objects by type |
| `GET /api/storage/trackers?at=x,y,z&radius=&max=` | Items near a place (also the hidden ones a storage or blueprint holds) and what holds them as this player sees it: the holder its network tracker names, whether it took the item in, the item's network id; on the host also the players it is sent to (`observers`) and for which faction its fog of war shows it (`visibleFor`) |
| `GET /api/raids` | Raid projects as this player has them (faction, wave number, crew by kind, treasure guards); on a client also the scoreboard's wave rows the host sent (`hostWaveRows`) |
| `GET /api/wave/skipvote` | The vote to skip to the next wave as this player sees it (#295): whether it has the button (`shown`; a client: `heard`, the host's count is coming, and `counted`, the host counts it as a voter), `skippable`, `votes`, `needed`, `voters`, `round` and its own vote (`mine`) |
| `POST /api/wave/skipvote?on=` | Casts this player's vote to skip to the next wave (`on=true`, the default) or takes it back (`on=false`), as the scoreboard's button does; answers `cast` and the vote as `GET` does |
| `POST /api/select/army?ranged=` | Selects the player's ranged (or melee) units, as a click on the task list's ranged or melee row does |
| `POST /api/order/click?to=&target=&action=&units=&q=&count=` | Host or client: the player's right-click order with its bricktrons (all, or `units` by net id, or matching `q`) on the ground (`to`) or on a thing (`target`, net id), sent as the game's contextual order command (move, cut the tree, attack the enemy...); `action` primary, secondary or ternary |
| `POST /api/order/move?to=&units=&q=&count=` | Host or client: the game's plain move command for the player's bricktrons |
| `POST /api/order/assign?project=&units=&q=&count=` | Host or client: puts the player's bricktrons on a task by its net id (0: the free workers), as the game's assign command |
| `POST /api/order/ui?do=&project=&units=&q=&count=` | Host or client: selects the player's bricktrons and does what the task list does with a selection: `freeagents` (alt-click on the free workers' row) or `assign` (alt-click on a task's row) |
| `POST /api/order/harvest?at=&what=` | Host or client: makes a harvest task as marking trees does; answers at once, `GET /api/projects` shows it once the host made it |
| `POST /api/order/priority?project=&steps=` | Host or client: raises (or with negative steps lowers) a task's priority by its net id |
| `POST /api/bricktrons/weaponammo?value=&count=&q=` | Sets the ammunition of this player's own copies of some bricktrons' ranged weapons (sent to no one), the state a client's copies can be in, for testing what depends on it |
| `GET /api/selection` | What the player has selected, with ids, positions and whether it can be moved |
| `POST /api/move?id=&to=x,y,z&turn=&project=` | Moves a building like the mod's move key: a blueprint at the new place, the old one demolished |
| `GET /api/problems?count=&q=` | The system log's problems (F9): failed bricktron tasks with their reason, errors and warnings |
| `GET /api/cleanup?unit=&max=` | What a worker's automatic cleanup sees: loose items and why each is not picked up |
| `GET /api/reach?id=&unit=` | Whether a bricktron can get to a thing by the game's knowledge (regions, access cells with their route nodes, exclusions from failed walks) and by the mod's reachability map |
| `GET /api/workshops/why?unit=&id=&cells=` | Why a workshop has or has not work for a bricktron: every check of the game's HasWorkFor (room, reach, store, fetch, work) with its answer |
| `POST /api/screenshot?ui=&name=&maxWidth=&at=&yaw=&pitch=&distance=` | Saves a screenshot under `BepInEx/devtools/screenshots/` and answers its path. `ui=false`: the world only, without the menus, the build jobs' markers and the icons over things; with `at` the world's cameras are put there for the picture (and back after). `maxWidth`: also a copy at most that wide, `<name>_small.png` (`smallPath`), scaled on the graphics card |
| `GET /api/ui/rect?q=` | Where a shown menu part is on the screen, by its object's name (a station's window: `CS market`, `CS Research`, ...) |
| `POST /api/ui/click?text=&index=` | Clicks a shown button of the mod's windows by (part of) its label; `index` picks a match in reading order on the screen |
| `POST /api/ui/clickat?x=&y=` | Left-clicks the interface at a screen point (pixels from the top left, as screenshots count), as the mouse does: for the C# menus, whose buttons are not uGUI Buttons |
| `POST /api/ui/type?text=&end=` | Types `text` into the focused input field as key presses (the field's own validation applies), then ends the edit with `end=enter` (default) or `escape` as those keys do, or `none` to leave it open. Answers the field's text and whether the edit was cancelled. Click the field first (`/api/ui/clickat`) |
| `POST /api/ui/scrollat?x=&y=&delta=` | Turns the mouse wheel over a screen point (pixels from the top left): a scroll event to the first element there that takes it; a negative `delta` scrolls down |
| `POST /api/ui/hoverat?x=&y=` | Moves the pointer onto a screen point: pointer enter on every element there and its parents, as the mouse does (shows tooltips) |
| `GET /api/ui/menus?q=` | The game's menu components (LegacyBaseMenu) in the loaded scenes, shown or not: path, type, and an enum menu's row, list and action containers |
| `GET /api/ui/containers?q=&max=` | The game's menu containers whose path holds q, with their items: operation, title, group, instance, and the objects they open or close |
| `GET /api/ui/tree?q=&depth=&index=` | An object's children (shown or not) with their components, active state, texts and rectangles |
| `GET /api/net` | Multiplayer: server and client running, connections, the lobby's players (name, host, ready, faction, ping), the map, LAN games heard (`lanGames`) |
| `POST /api/net/host?port=&name=` | Hosts a multiplayer game from the title screen, as the host button does (the lobby opens and picks an official map) |
| `POST /api/net/relations?value=allied\|neutral\|enemy` | Host: how the players' factions stand to each other in a game in progress (the game mode's rule); rebuilds who is sent what |
| `POST /api/net/mode?gamemode=&preset=&map=` | Host, in the lobby: picks the game mode and preset (default the mode's default), and a map that has the mode, as the lobby's lists do |
| `GET`/`POST /api/net/rules?bricktronCap=` | The bricktron limit as this player has it (`baseCap` without the research's Housing); sets it as a game mode's script does: on the host for every player, on a client as its own script does (the host's limit wins) |
| `GET`/`POST /api/net/taskcrew?value=` | Max bricktrons per task (`TaskCrewSize`) as this player has it, with the tasks' crew sizes; sets it on the host or in single player (1 to 31), as the lobby's choice does |
| `POST /api/net/join?address=&port=&name=` | Joins by address, as the custom server window's join does |
| `POST /api/net/ready?value=`, `POST /api/net/start?button=`, `POST /api/net/leave` | The lobby's ready, the host's start (`button=true`: as the start button does, the loading screen on every player first, then the host's ready), leaving |
| `POST /api/net/name?value=`, `GET`/`POST /api/net/nameedit?text=` | Renames this player as Enter in the lobby's name box does; the name box (shown, focused, text), and typing into it without Enter |
| `GET`/`POST /api/net/chat?text=` | The chat box of a game (text, open, shown); sends a chat message |
| `POST /api/net/lan` | Looks for games hosted on the LAN, as the LAN list does |
| `POST /api/net/online`, `POST /api/net/joinlobby?lobby=&name=` | Asks Steam for the online list's games (`onlineGames` in `GET /api/net`, which also shows `steam`: running, user, lobby); joins one by its lobby id as a click and join do |
| `GET /api/lobby` | The lobby for the co-op smoke test: players (name, host, ready, `colour`, team), mode, preset, the preset's limits (`MaxFactions`, `MaxTeams`, `MinPlayersPerFaction`, ...), whether every player can have a colour of their own, why the host cannot start yet (`startProblems`), the mod's Invasion settings (config `value` and the one in use, `current`) |
| `POST /api/lobby/host?gamemode=&preset=&map=&port=&name=&cheats=` | Hosts from the title screen and picks mode, preset and map once the lobby is up (`hostPhase`: `opening`, `ready`, `failed: ...`) |
| `POST /api/lobby/join?address=&port=&name=` | Joins by address (default 127.0.0.1) |
| `POST /api/lobby/colour?value=&force=` | This player takes a colour as the lobby's colour buttons do, with the host's check: a preset that allows fewer colours than players answers 409 with the reason |
| `POST /api/lobby/settings?settings=Name=Value,...` | Host: sets the mod's Invasion settings by name (`CrystalsTogether`, `SharedStorage`, `SeparateColours`, `StrengthMultiplier`, ...; each as a parameter too) and sends them to the players |
| `POST /api/lobby/start?force=&button=` | Host: starts as the start button does; 409 with the reasons while the colours or teams break the preset or a player is not ready |
| `POST /api/net/cheats?value=` | Host: allows cheats for every player of the multiplayer game or not, as the lobby's "Cheats" does (off for every new lobby; `GET /api/net` shows `cheats`). While a multiplayer game has cheats off, the API's cheats answer 403: `/api/cheat/*`, `/api/blueprints/complete`, `instant=true` on `/api/blueprints/place` and `/api/demolish`, `/api/testworld`, `/api/studio`, `/api/benchmark/build`, `/api/tests/run`, `/api/treasure/beast`, `POST /api/components`, `/api/experiment` and `/api/xray`. Single player is not affected |
| `POST /api/net/cheatprobe?kind=&key=&at=` | Test of the cheat guard: sends the game's spawn command (`kind=spawn`, a builder by the home crystal) or a blueprint placed at once (`kind=instant`, `key=Blueprints/Stone_DoubleBrick`, `at=x,y,z`) to the host, as a changed game could. The host refuses both while cheats are off (its log: "CheatGuard: refused ..."); with cheats allowed the unit is spawned and the block built at once |
| `GET /api/vision?path=&max=` | Fog of war per object: visible for the local faction and why (always visible, owned, allied, `factionsSeeing`, `carrierVisible` for what something carries), `hostVisibility`, renderers on, `trackedBy` |
| `GET /api/desync`, `POST /api/desync/check`, `POST /api/desync/break?at=&radius=&blocks=` | Desync protection: chunks hashed, rounds, chunks out of sync and corrected, the last vote, hashing time a frame; compare at once (host); take terrain or blocks away on this peer only (a desync on purpose) |
| `POST /api/quit` | Closes the game (its own Quit), half a second after answering; `tools/start-game.sh --restart` uses it |
| `POST /api/testworld?width=` | Builds the test world round the home crystal: every research done, one of every building and block, an armour stand per soldier class, and a full 2 x 2 and 3 x 3 stockpile of every resource at every Stacking tier. `GET /api/testworld` follows it, `GET /api/testworld/pieces` lists the pieces with their place |
| `GET /api/studio/plan` | The photo studio's pieces (the test world's plan) by index |
| `POST /api/studio?index=` | Shows that one piece alone on the studio's spot west of the home crystal, built and filled; `GET /api/studio` follows it and gives its drawn bounds. `tools/make_gallery.py` photographs every piece this way for [the gallery](Gallery.md) |
| `POST /api/camera?at=x,y,z&distance=&pitch=&yaw=` | Points the camera at a place |
| `POST /api/select?id=&q=` | Selects a building as a click does (its menu opens), by id or type (`MarketStation`) |
| `GET /api/path?to=x,y,z&from=&unit=&enemy=&nodes=&lods=` | Runs the game's route search for a bricktron (over the navigation mesh for the player's units in the Unity 6 port, as the game does) and compares it with the shortest route; `lods` limits the graph levels the search may use; `exhausted` says the search ran out of places |
| `GET /api/path/node?at=x,y,z` | The navigation node at a voxel and its links (kind, weight) |
| `GET /api/path/ground?x=&z=` | The highest voxel a bricktron can stand on in a column |
| `GET /api/path/straight?from=x,y,z&to=x,y,z&unit=` | Whether a bricktron may walk straight from one voxel to another (the `StraightPaths` line test), and where and why not; with the kinds of the steps of the route search's own route between them |
| `GET /api/nogo` | The no-go zones (`NoGoZones`): every faction's rectangles this player has (the host all, a client only its own faction's), the local faction, the strength routes use, how many route searches paid for zones |
| `POST /api/nogo?op=&x0=&z0=&x1=&z1=` | Draws (`add`), erases (`erase`) or clears (`clear`) a no-go zone of the local player's faction as the tool does (a client sends it to the host) |
| `GET /api/path/stats?enemy=&top=&recent=` | Measurements of the route searches the game ran since the last reset |
| `POST /api/path/stats/reset` | Starts the route search measurements again from zero |
| `GET /api/navmesh`, `POST /api/navmesh/start`, `POST /api/navmesh/stop`, `GET /api/navmesh/path`, `GET /api/navmesh/bench` | Unity 6 port: the navigation mesh experiment, its build and update times, and routes over it against the game's A\* (see [NavMesh](NavMesh.md)) |
| `GET /api/speed?seconds=` | Game speed: chosen speed, `Time.timeScale`, paused, fixed timestep, `maximumDeltaTime`, and the speed actually reached over the last seconds (game seconds per real second), with fps and fixed steps per frame |
| `POST /api/speed?speed=&forSeconds=` | Sets the game speed for testing, 0.25 to 20 (single player or host only). `forSeconds`: back to 1x by itself after that many real seconds |
| `GET /api/worlds?q=` | The maps a new single-player game can start on (codename, name, size) with their modes and presets |
| `POST /api/world/new?map=&gamemode=&preset=&waves=` | Starts a new single-player world (leaves the current game without saving); answers at once, `GET /api/status` shows `worldStart` and `loading` |
| `GET /api/saves` | The single-player saves (name, map, last played mode, when), newest first |
| `POST /api/world/load?name=` | Loads a single-player save (by name or part of it) in its last played mode, as the title screen's Continue does; from a game it first leaves without saving. Answers at once; poll `GET /api/status` like for a new world |
| `GET /api/base` | The player's faction, home crystal (position, ground height, energy, bricktrons it can spawn), bricktrons by job, projects |
| `GET /api/ground?x=&z=&radius=&flat=` | Terrain heights round a point (default the home crystal), and flat squares to build on |
| `GET /api/blueprints/keys?all=` | The build menu's blueprints with their footprint |
| `POST /api/blueprints/place?key=&at=x,y,z&to=&turn=&project=&force=&commit=` | Places blueprints like the player, one or a box of them; answers per piece placed or refused (obstructed, unsupported, invalid) |
| `GET /api/projects?q=&all=` | The player's projects (`all=true`: every faction's): type, faction, priority, crew and crew size, goals |
| `POST /api/projects/create?type=build\|quarry\|harvest\|treefarm&at=&from=&to=` | Makes a build project, a quarry digging out a box, a harvest project, or a tree farm around `at` |
| `POST /api/projects/priority?id=&priority=` | Sets a project's priority (locked, low, medium, high) |
| `POST /api/projects/crew?id=&size=` | Sets a project's crew size (0 to the max bricktrons per task, 8 in the game) |
| `GET /api/tests?filter=` | The in-game tests |
| `POST /api/tests/run?filter=&speed=&parallel=&clearUnits=` | Starts a run (answers at once), at `speed` if given (back to 1x when it ends). `parallel`: tests at the same time (1-8). `clearUnits=true`: the world's own units are taken away first |
| `GET /api/tests/results` | Progress, and each test's outcome, message, log and recorded values |
| `POST /api/tests/stop` | Stops the run after the current test's clean-up |

The API takes calls on its own threads. Everything that touches the game runs on Unity's main thread, one frame at a time.

### Playing through the API

Cheats (host only): `instant=true` on `POST /api/blueprints/place` or `POST /api/blueprints/complete` builds blueprints at once; `POST /api/cheat/bricktrons?count=&job=` spawns bricktrons; `POST /api/cheat/bricktrons/remove?keep=` takes the player's own bricktrons away until `keep` are left, or `?id=` (the id `GET /api/bricktrons` gives) takes away exactly that one, of the player's own faction only (another faction's unit answers 403, an unknown id 404), as the way out of a bricktron nothing frees; `POST /api/cheat/items?key=&count=` spawns items; `POST /api/cheat/enemies?type=&count=&at=&level=&raid=&wave=` spawns enemies (corruptron, biftron, minitron, crawler, magitron or healtron), by default about 20 voxels from the home crystal as a new raid aimed at it (`wave`: the raid's wave number, so the scoreboard counts it as that wave). `POST /api/projects/hire?id=&count=` puts idle bricktrons on a project (a project's crew size alone does not hire anyone). Workshops: `GET /api/workshops`, `POST /api/workshops/worker?id=`, `POST /api/workshops/queue?id=&recipe=Planks&loop=true`. `POST /api/blueprints/remove?from=&to=` takes away unbuilt blueprints; `POST /api/demolish?from=&to=` takes down placed buildings (`instant=true` at once); `POST /api/demolish/mark?at=&mark=` marks a building for the mod's demolition task (or cancels it, `mark=false`) as the demolish key does, also on a client, and `GET /api/demolish/marks?own=` lists the buildings with a demolition blueprint over them (on the host with what each gives back and the leftovers still to carry). `POST /api/blueprints/complete?everyone=true` also finishes the other players' blueprints. Leave walkways between stockpiles: workers cannot reach a stockpile surrounded by others. Workers cannot dig a quarry under trees: `POST /api/projects/create?type=quarry` refuses it unless `clear=true` (a harvest project cuts them first); `GET /api/ground?flat=6&noTrees=true&heights=false` lists places without trees. Stone walls need interlocking bricks (joints shifted per layer), or the upper layers never get support. `game_start` (MCP) starts the game through the launcher: it leaves `BepInEx/devtools/autoplay`, and the launcher (patched by the mod) presses Play once when it finds it.

So Claude can play a game by itself: start a world without enemies, find flat ground and build.

- `POST /api/world/new` starts a world the way the new game screen does (`GameParam.StartGame` with the chosen map, mode and preset); from a game it first leaves without saving, like "leave game". Without `map` it takes the first official map that has the mode. The default mode is `sandbox`: no enemies, an invincible home crystal and 5 bricktrons. `waves` sets Invasion's minutes between waves (the "Waves every" choice); Invasion cannot be without waves, use Sandbox. Poll `GET /api/status` until `inGame` is true and `worldStart` is null; `worldStartResult` says how it went. `gamemode=world_editor` opens the map (default: the first official one) in the world editor instead.
- `GET /api/ground` gives the top solid voxel per column; a block goes in the empty voxel above (`y + 1`). `flat=6` lists 6 x 6 squares of the same height nearest the center, with the `from`/`to` corners to build on.
- `POST /api/blueprints/place` holds a copy of the blueprint at the voxel like the player's cursor (its own fitter turns and offsets it, workshops stand on the ground), validates it, and the host spawns the real blueprint into the build project, then commits the project so it gets built. `to` fills the box between `at` and `to`, stepping by the blueprint's footprint, bottom layer first. Refused pieces: `obstructed` (something in the way), `unsupported` (nothing holds it; `force=true` places it anyway and it waits for support, as the player may), `invalid`. Rope bridges are not placed.
- The build project: `project`, else the one the API used last, else the last selected build project, else a new one.
- Not yet: bricktron jobs (kits), spawning bricktrons, workshop recipes, research, harvest projects, saving.

### Game speed

`POST /api/speed` fast-forwards the game for testing, up to 20x, so walks, building, waves and tests play out much faster than real time.
- The speed goes through the game's own clock (`ClockConfig`) as a clock speed of its own, like the mod's speed keys. Pausing keeps it, and unpausing returns to it.
- Unity advances game time by at most `Time.maximumDeltaTime` per frame (1/3 s by default). At 20x and 30 fps a frame needs 0.66 s, so without a change the game would silently run at about 10x. While fast, `maximumDeltaTime` is raised to speed / 10 (the speed holds down to 10 fps) and put back at 1x. The fixed timestep is not changed, so a 20x game runs 20 times as many fixed steps per real second.
- `GET /api/speed` measures the speed actually reached. It is lower than asked when the computer cannot run that many fixed steps per second; `framesAtMaxDelta` is the share of frames that hit the cap.
- Back to 1x: when `forSeconds` runs out (kept in the game, so it also happens when nobody resets it), when a map loads, on leaving to the menu, and in multiplayer. If the player or the game picks another speed (speed keys, the game's speed buttons), DevTools lets go and keeps that speed. Every change is logged.
- Only in single player or as host without other players; the game keeps multiplayer at normal speed.
- While the game runs faster than 5x, frame spikes are still counted (F7, `/api/frames`) but not logged as "Performance: frame took X ms" warnings.

Things to keep in mind at 10-20x:
- Game logic that runs in `Update` with `Time.deltaTime` takes big steps: bricktron movement and animation (`Locomotion4`), projectiles flying (`KinematicProjectile`, which sweeps its collision over the step), the day/night cycle, boulder regrowth, drawbridges. Most AI runs in fixed steps and is not affected.
- The mod's per-frame budgets are real time per frame, not per game second: route searches (`[Pathfinding] SearchFrameBudgetMs`) and the task search (3 ms) get the same time per frame while a frame holds many more game seconds. Bricktrons may stand a bit longer waiting for a route or a task, in game time.
- The units' AI runs in at most `[Performance] AiTicksPerFrame` (2) fixed steps a frame, times the speed: at 10x up to 20.
- Timers of the mod that use real time (autosave, refresh intervals of panels, wave warnings) run at real-time pace.

### Route searches

`/api/path` runs the same A\* search a bricktron runs, including the mod's patches (heuristic weight, kept improved paths). It runs it in one go, not spread over frames. It then runs a Dijkstra over the same navigation graph: the game's level-0 nodes and their links, with the same rules for what that bricktron may cross. That gives the shortest route.

The cost of a route is the sum of its links' weights, counted the way the game counts them:
- a flat step is 10;
- a step up or down costs more;
- climbing costs 240 or more.

`costRatio` is the A\* cost divided by the shortest cost, so 1 means a shortest route.

`/api/path/stats` measures the searches the game itself runs while it plays (the API's own searches are not counted). The game first searches over coarse terrain blocks, then a fine search straightens the route near the start. The answer gives:
- searches per minute and how each ended (`improved`, `kept coarse` when the fine search ran out, `not precise`, `failed`, `abandoned`);
- CPU per search, per busy frame and the worst frame, and frames until a search is done;
- nodes visited by the coarse and the fine search, and whether the fine search needed a higher level;
- route length per straight distance;
- `repeats`: how many searches went to a target cell (4 voxels) an earlier search already went to, or came from and went to the same cells, which is what distance maps per target or a route cache could answer;
- the most common targets, target cells and origin/target pairs, and the most recent searches.

### Allocations

Every garbage collection stops the game for as long as it takes to scan the whole heap. `/api/frames` shows how much is allocated per second, but only for the Updates it measures. `/api/allocs` shows who allocates the rest. It reads Mono's own profiler interface (`AllocProfiler` in `CastleStoryPlus.Bootstrap`):
- bytes and objects per type, for every thread;
- the main thread's call stack, sampled every 32 KB allocated (`sampleKb`) and counted with the bytes it stands for;
- per site, the stacks summed by their first frame outside System, UnityEngine, Mono and MoonSharp: the game or mod method that allocates.

Start it with the game, in the doorstop entry point, so it sees every allocation: `CSP_ALLOC_PROFILER=1 tools/start-game.sh`. Started later (`POST /api/allocs/start`) it only sees arrays, strings and code compiled since, because Mono picks an allocator without the profiler call when it compiles a method. `POST /api/allocs/stop` and `/reset` stop and clear it. While it runs, every allocation costs a call into managed code, so the game runs a little slower. Linux x86-64 only.

### Benchmark

`POST /api/benchmark/build` makes a fixed benchmark save ("CSP Benchmark") from the original game's things only, and
`POST /api/benchmark/run` measures it (fps, 1% low, frame time percentiles, Unity's player loop steps, from four fixed
camera views) into `BepInEx/devtools/benchmarks/benchmark-<date>.json`. `CSP_AUTOLOAD="CSP Benchmark" CSP_BENCHMARK=quit`
loads it, measures it and closes the game. See [Performance](Performance.md#the-benchmark).

## In-game tests

A test is a static coroutine method with `[GameTest]` in `CastleStoryPlus.DevTools/Tests/`:

```csharp
[GameTest("Pathfinding", "What it checks", TimeoutSeconds = 60f)]
private static IEnumerator MyTest(TestContext t)
{
	t.True(condition, "message");          // a failed assertion ends the test
	yield return t.Seconds(2f);            // wait in game time
	yield return t.Until(() => done, 10f, "what it waits for");
	t.Cleanup(() => { /* always runs, also after a failure */ });
	t.Record("value", 42);                 // kept with the result
}
```

- Tests marked `NeedsHostGame` (the default) are skipped unless a game is in progress on the host. Single player counts as host.
- `TestWorld` builds scenery for a test:
  - `FindFlatArea` finds a flat open spot;
  - `PlaceBlocks` places stone bricks and removes them again in the clean-up;
  - `WaitForGraph` waits until the navigation graph has taken the change in.
- `t.Seconds` waits in game time; `t.Until` and the test's timeout count real seconds. A run with `speed` (e.g. 10) therefore finishes its waits sooner, while the timeouts stay as long: gameplay waits belong in game time (`t.UntilGame`), `t.Until` only for what the engine does in a few frames.
- `t.UntilGame` waits like `t.Until`, but its limit counts game seconds, for gameplay that takes game time (a tree to fall, a fight).
- `t.UntilGame(condition, seconds, what, noteSeconds, note)` also runs `note` every few game seconds, to log or record what the game was doing, so a failed run tells why.
- `Scenario` sets up a test's own scene and takes it away again in the clean-up:
  - `Site` finds flat open ground (from the terrain, without trees, boulders or ore) on the test's own plot (see below); `SiteNearHome` near the home crystal, for a test that needs the crystal close (a raid on it);
  - `PlantTrees` plants full-grown trees on the test's own ground (as a grown sapling becomes one), so tests that fell or harvest trees do not depend on the map's forests (`TaskTests.Grove`: one tree, or three close together for a harvest);
  - `EnsureBuilder` and `EnsureEnemy` give the test a builder (waiting for orders) and a corruptron of its own, always on the same spot near the home crystal;
  - `Bricktron`, `Corruptron` and `Spawn` make units (any faction and job, with their gear) on the nearest voxel of the route graph (a unit off it cannot walk), `Items` loose items;
  - `NewProject`, `BuildProject` and `Hire` make projects and put bricktrons on them;
  - `Building` places a stockpile or workshop and finishes it at once;
  - `Count` and `Stored` count items of a kind (everywhere, or in storages), `Hp` and `Alive` read a unit's health.
  - each test gets ground of its own while it runs; it is given back afterwards unless the test left something there (a unit that died leaves a corpse; `LeavesMess` for dug ground, stumps). After every test the runner waits a few physics steps, so blocks its clean-up took away are gone before the next test looks at the ground.
- Deterministic runs: the same build gives the same results run after run.
  - Every test has a plot of its own, 48 x 48 voxels, on a grid round the home crystal: the grid cells 90 to 360 voxels from it; which one follows from a hash of the test's name (the next free cell when it is taken), not from the tests that ran before or next to it, nor from a filter. `Site` searches outward from the plot's middle and keeps the area 5 voxels inside it, so a test's areas are the same ground at the same height in every run, and tests running at the same time are a plot apart or more. Only when the plot has no such area (a map that is not flat there) does `Site` fall back to searching round the home crystal (logged), as before.
  - The ground within 90 voxels of the home crystal belongs to no plot: the route search tests round their builder there and the raid on the crystal.
  - Each test starts the game's random numbers (`UnityEngine.Random`) from a seed of its name. Tests running at the same time draw from it too, so it repeats for the same schedule.
  - While tests run no wild plants seed themselves (`WildPlants` draws its columns at random), and Test Island gets no treasure chests (random places, ruins and guards).
- Before a run with `clearUnits` (the script's default) every unit the world has is taken away: the player's starting bricktrons and the map's roaming enemies and beasts, so the tests meet only their own units. The base's standing repair and cleanup tasks get no crew during the run (they would take the tests' workers and material). The runner then keeps one knight of its own on open ground about 70 voxels from the crystal, waiting for orders (spawned again before a test when it was killed; a knight, as a builder even waiting for orders takes workshop orders and chores), and starts the tests once the mod's route map (`ReachMap`, flooded from where the player's workers stand) has been made from it: without a worker on open ground that map would hold only the pockets other tests' workers stand in (a pit, a walled ring), and an escape from a pit (`StuckEscape`) or an item's reachability (`UnreachableTasks`) would depend on what ran before. During the run (every quarter second), units no running test brought are taken away (the home crystal makes a bricktron from the fireflies of killed enemies, a free worker that would take up chores on other tests' ground).
- Parallel runs: the tests of a class marked `[ParallelTests]` may run next to others, each on its own plot. Tests of one group never overlap: `[ParallelTests("Economy")]` (tasks and crafting: workers fetch from and store into any stockpile, so their counts would mix) and `[ParallelTests("Combat")]` (a fight draws in every enemy within sight). `[GameTest(..., Exclusive = true)]` and classes without the attribute run alone. A test that finds no free ground while others hold it (`TestNoRoom`) runs again once nothing else runs.
- A test that expects something not to happen first shows that it could (a route to the spot before the wall is built), so it cannot pass for the wrong reason.
- The tests change the game they run in. They walk bricktrons around and place blocks for a while, so run them in a test save, or with `tools/run-game-tests.py`:

```sh
tools/run-game-tests.py                    # every test, 2 players, 10x speed, new sandboxes on Test Island
tools/run-game-tests.py --filter Combat    # one category or test
tools/run-game-tests.py --workers 1        # one player
tools/run-game-tests.py --parallel 1       # one test after the other in each player
tools/run-game-tests.py --headless         # players without windows (-batchmode -nographics)
```

`--headless` starts the players with `-batchmode -nographics`: no window is opened and nothing is drawn, which also makes the run lighter. A test that needs rendering (drops, lights, screenshots) declares `[GameTest(..., NeedsGraphics = true)]` (for example `WeatherTests.RainIsShown`): the runner leaves it out of a headless run, and a player that runs headless skips it itself (`GET /api/tests` shows `needsGraphics`).

Options: `--workers` (players at once, default from the CPU cores and free memory: 2 on a 16-core, 32 GB machine), `--port` (API port of the first player, default 27870; the others count up; never 27860, the port of your own game), `--speed` (default 10), `--parallel` (tests at the same time in each player, default 4), `--keep-units` (leave the world's own units in it), `--map` (default `Test Island`, remade in each run's copy of the game root with `tools/make_test_island.py`, radius `--island-radius`, default 400, so every plot is on it; another map, e.g. `Tortuga`, runs too, but tests whose plot is not flat there search round the home crystal and the results can depend on the order), `--settle` (extra seconds before the tests; the runner waits for the route graph over the island anyway), `--hold` (keep the players running for a look into them), `--trace` (the worker trace on, `BepInEx/workertrace.log` in the player), `--lock FILE` (an exclusive lock on the file for the whole run, so runs from several places take turns).

It starts its players (default: the Unity 6 port's `CastleStoryPlus.Player/Build/Linux`), one after the other until each one's API answers (they share the player folder's BepInEx config, which each reads and writes back while the mod loads; a player that crashes while starting is started once more), each with `CSP_API_PORT` and `CSP_GAME_ROOT` on a copy of a game root without saves (`--root-src`, default `~/.cache/csp-bench/root-src`). Each starts its sandbox; the sorted tests are dealt out to the players in turn (the same share every run), each player runs its share (`POST /api/tests/run?names=...`), and the players save and close (`/api/quit?save=true`). The results are merged into `~/.cache/csp-tests/game-tests-<time>.json` (`--work`), with the players' logs, `workers`, `speed` and `wallSeconds`; the exit code is 0 when no test failed.

Speed: at 10x a frame advances the game by at most 0.25 s (the test runner sets `Time.maximumDeltaTime` to 0.25 s divided by the speed: Unity caps a frame's real time and then scales it, so a cap of 0.25 let a slow frame at 10x advance the game 2.5 s, and the work steps that wait 2 s for a tool's hit, chopping, digging and repairing, timed out), so the game's per-frame logic takes the same small steps as at 1x; a player whose frame rate cannot keep up runs slower than 10x instead. The tests wait in game time (`t.Seconds`, `t.UntilGame`); `t.Until` and the test timeouts count real seconds and are only longer than needed at speed. A test that is not stable at a high speed has `[GameTest(..., MaxSpeed = 4f)]`: in a faster run it runs alone, at that speed (now `StraightPathTests.PitDugOnLine`, `CombatTests.CorruptronAttacksBricktron` and `BuildRepairTests.BuildsFloorByFloor`, each of which failed now and then at 10x and passed every run at 4x). Before the first test the runner waits for the navigation mesh (`NavMeshExperiment`, from which the player's units get their routes), which a new world builds a while after it has loaded.

Units, stockpiles and workshops a test made are destroyed by its clean-up (`Scenario.Discard`), not put back into their pools: the game's pools hand out the same object again, and a unit taken away alive kept what the game and the mod remember of it (a soldier's post or guard order, its target): the next test's builder or corruptron behaved differently depending on which test ran before it.

| Test | Checks |
|---|---|
| `PathfindingTests.RandomRoutesNearShortest` | 40 random routes around a builder: every route that exists is found. No route costs over 1.3 times the shortest, and they average at most 1.1 |
| `PathfindingTests.DetourAroundWall` | Builds a wall 9 wide and 3 high on flat ground. The route goes round it, not through it, close to the shortest way |
| `PathfindingTests.BuilderWalksToSpot` | A builder ordered to a spot 10 voxels away gets there |
| `PathfindingTests.EnemyRoutesNearShortest` | The same check as the random routes, for an enemy unit, which uses its own heuristic weight and budget |
| `ModTests.FeaturesStarted` | Every feature that is switched on started without errors |
| `TaskTests.BuilderFellsTreeOnOrder` | A builder ordered to cut a tree (planted by the test) fells it: the tree leaves the tree registry and its logs lie there |
| `TaskTests.HarvestProjectFellsTrees` | A tree harvest project with two builders fells a tree in its circle (three planted by the test) |
| `TaskTests.LooseItemsAreHauled` | A builder told to clean up carries 4 loose stones into an empty stockpile |
| `ConsolidationTests.SmallStockpileIsEmptiedOverSeveralTrips` | An idle builder empties a stockpile holding more stone bricks than one load into a clearly fuller one, over several trips (#80) |
| `ConsolidationTests.EquallyFullStockpilesStayPut` | An idle builder leaves two stockpiles holding the same number of stone bricks alone for 40 game seconds (#80) |
| `TaskTests.QuarryIsDug` | A 3 x 3 quarry with two builders and a stockpile: at least 3 voxels of ground are dug out |
| `TaskTests.WorkersBuildBlueprints` | Two builders build 3 stone brick blueprints with stone blocks (`Blocks.Stone_DoubleBrick`, what a stone brick takes; raw stone does not do) from a stockpile |
| `CraftingTests.ChoppingBlockMakesPlanks` | A chopping block with a worker and logs in a stockpile: one Planks order makes 3 planks from one log |
| `CombatTests.KnightKillsCorruptron` | A knight attacks a corruptron 4 voxels away on its own and kills it, and survives |
| `CombatTests.ArcherShootsCorruptron` | An archer 9 voxels away shoots a corruptron |
| `CombatTests.OrderedAttack` | A knight ordered to attack a corruptron 14 voxels away walks to it and hits it |
| `CombatTests.CorruptronAttacksBricktron` | A corruptron attacks a builder next to it |
| `CombatTests.CorruptronDeath` | A killed corruptron is gone, the game's `UnitDied` signal names it and a firefly with its energy is made |
| `CombatTests.RaidDamagesHomeCrystal` | Three corruptrons in a raid march on the home crystal and damage it; in a sandbox, where the crystal is invincible, they have to reach it (its hit points are put back afterwards) |
| `CombatTests.RivalFactionsFight` | A Blue and a Red knight, the factions made enemies, fight until one dies. A faction without a player does not start a fight by instinct (recorded as `startedByInstinct`), so after 15 game seconds both are ordered to attack |
| `StructureTests.SupportedStructureStands` | A column of 6 stone bricks and a 5 x 3 wall on the ground stand, no block falls |
| `StructureTests.FloatingBlockFalls` | A stone brick 3 voxels above the ground falls (becomes a falling block) |
| `StructureTests.ColumnCollapsesWhenBaseDestroyed` | A column of 5 whose bottom block is destroyed as by an attack comes down: the 4 above fall |
| `StructureTests.OverhangFalls` | A block beside the top of a column, with nothing under it, falls; the column stands |
| `StructureTests.RemovedMiddleDropsTheTop` | A column with its middle block destroyed: the blocks above fall, those below stay |
| `StructureTests.BlueprintNeedsSupport` | A stone brick blueprint on the ground is buildable, one in the air is not |
| `StructureTests.TallTowerStands` | A tower of 15 stone bricks stands |
| `StructureTests.TenHighColumnCascades` | A column of 10 loses its base: all 9 above it come down |
| `StructureTests.NeighbourColumnStands` | Of two columns side by side, the one that loses its base falls, the other stands |
| `StructureTests.BlockFallsWhenGroundRemoved` | The ground under a stone brick is dug away (its damage receiver killed, as digging does): the brick falls |
| `BlockTests.BlueprintIntoBlockIsObstructed` | A blueprint where a stone brick already is: obstructed |
| `BlockTests.BlueprintOnBlueprintWaits` | A blueprint resting on another blueprint is valid but not buildable |
| `BlockTests.FinishedBlueprintBecomesBlock` | A finished stone brick blueprint becomes a stone brick |
| `BlockTests.DemolishedBlockIsGone` | A stone brick demolished at once with the remove tool's command is gone |
| `BlockTests.DamagedBlockStays` | A stone brick that loses a third of its hit points stays, damaged |
| `BlockTests.BlockDestroyedByDamage` | A stone brick out of hit points is destroyed |
| `RouteLimitTests.NoRouteIntoWalledSpot` | A spot inside a ring of stone 12 high: no route into it (the goal could be reached before the ring) |
| `RouteLimitTests.NoRouteOutOfWalledSpot` | From inside the ring no route leads out |
| `RouteLimitTests.LowWallIsNotClimbed` | A ring only 3 high already shuts the spot off: stone walls are not climbed |
| `RouteLimitTests.RouteThroughGapInTallWall` | The ring with a gap one column wide: the route goes in through the gap |
| `RouteLimitTests.BuilderWalksInThroughGap` | A builder ordered into the ring walks in through the gap |
| `RouteLimitTests.RouteOpensWhenWallRemoved` | No route into the closed ring; one column taken down, a route |
| `RouteLimitTests.RouteUpOneStep` | A platform one block high: the route goes up onto it |
| `RouteLimitTests.GoalInTheAirEndsOnGround` | A goal 3 voxels in the air: the search takes the nearest place to stand, the route ends on the ground |
| `RouteLimitTests.GoalInsideGroundEndsOnSurface` | A goal inside solid ground: the route ends on open ground |
| `RouteLimitTests.OrderIntoWalledSpotNeverArrives` | A builder ordered into the closed ring never gets in, nor up the wall |
| `CombatTests.HigherLevelHasMoreHp` | A level 5 corruptron has more hit points than a level 1 one |
| `CombatTests.KnightHasMoreHpThanBuilder` | A knight has more hit points than a builder |
| `CombatTests.ArchersKillCorruptron` | Three archers 8 voxels away shoot a corruptron dead |
| `CombatTests.KnightsBeatCorruptrons` | Two knights against two corruptrons: both corruptrons die |
| `CombatTests.SameFactionDoesNotFight` | Two knights of the same faction side by side do not hurt each other |
| `CombatTests.FactionsNotEnemiesDoNotFight` | A Blue and a Green knight (not enemies, as the game sets them) do not fight |
| `CombatTests.KilledCorruptronLeavesCorpse` | A corruptron killed by a knight leaves a corpse |
| `CombatTests.KnightKillsMinitron` | A knight kills a minitron and survives |
| `CraftingTests.TwoOrdersMakeSixPlanks` | Two Planks orders with two logs make 6 planks and use both logs |
| `CraftingTests.NoLogsNoPlanks` | A Planks order with no logs anywhere makes nothing and stays queued |
| `CraftingTests.NoWorkerNoPlanks` | A chopping block without a worker, and no other bricktron about, makes nothing (`Scenario.SidelineOthers` switches the bricktrons that are not the test's off for the test) |
| `CraftingTests.IdleBuilderTakesWorkshopOrder` | An idle builder takes a chopping block's order by itself, no worker assigned, and makes the planks (a builder with nothing to do, even one on a project without work, does so) |
| `CraftingTests.LoopUsesAllLogs` | A looping Planks order goes on while there are logs: 2 logs make 6 planks |
| `CraftingTests.UnloadBringsWorkshopItsLog` | A builder told to store a log in its bag, next to a stockpile, brings it to a chopping block 6 blocks away whose Planks order waits for a log (`UnloadToWorkshops`, #96) |
| `CraftingTests.UnloadSkipsFarWorkshop` | The same with the chopping block 22 blocks away: the log goes into the stockpile next to the builder |
| `TaskTests.FelledTreeDropsThreeLogs` | A felled tree drops its 3 logs next to its stump |
| `TaskTests.LooseIronIsHauled` | A builder told to clean up carries 3 lumps of iron ore into a stockpile |
| `TaskTests.DeletedProjectReleasesCrew` | A deleted project's bricktrons are on no project afterwards |
| `TaskTests.HiringGrowsFullCrew` | Hiring three onto a project with room for one grows its crew size to take them all |
| `TaskTests.PriorityRaisedAndLowered` | A project's priority goes up and back down with the task bar's buttons |
| `WorkerOrderTests.ReassignedWorkerStoresThenSwitches` | A quarry worker with a part-full bag moved to a tree harvest takes no more quarry work: everything in its bag goes into a storage, then it starts on the harvest |
| `WorkerOrderTests.ManualDigWaitsForNextOrder` | A worker told to dig a voxel takes no task for 6 game seconds afterwards (also with an empty bag), digs the next ordered voxel, and takes up something again once the wait is over |
| `WorkerOrderTests.AssignedWorkerStaysOnTask` | A worker put on a tree harvest fells two of its trees and never works in a quarry of higher priority next to it |
| `WorkerOrderTests.RightClickedWorkerStaysOnTask` | The same for a free worker right-clicked onto a tree of the harvest (`DirectTask`): it joins the harvest's crew and stays on it |
| `DirectTaskTests.HiddenBlueprintIsNoTarget` | A ray onto a shown blueprint finds it for the right-click order (`DirectTask`); onto the same blueprint hidden (renderers off) it passes through to the ground (#147) |
| `DirectTaskTests.SoldiersAreNotWorkers` | A selection of a builder, a knight and an archer splits into the builder (who takes a right-clicked blueprint) and the two soldiers (who get the move on the ground) (#147) |
| `WorkerOrderTests.FullCrewStaysOnBigQuarry` | Eight builders put on an 8 x 8 quarry that keeps stone, with no storage for it, stay in its crew and within 20 voxels of its middle for a game minute, with a quarry of higher priority that keeps nothing and has no crew next to it (#86) |
| `WorkerOrderTests.TwelveOnOneQuarry` | With at most 12 bricktrons per task a new quarry (keeping nothing) starts at 8 and grows to 12: twelve builders put on it join its crew, a thirteenth does not, more than 8 work on it at once, "Workers at a time" steps up to 12, and a limit of 5 cuts the crew to 5 (#88) |
| `WorkerOrderTests.AssignedWorkerLeavesLooseLogs` | Two builders put on a quarry leave loose logs by a stockpile next to it alone (no idle cleanup for workers on a task) (#81) |

### UI sweep

`tools/ui-sweep.py` presses every button of the in-game menu of a test player that has a game going and reports what
each press broke (stage A3 of the roadmap, "click through everything"). It reads the buttons from `GET /api/menu` (the
Lua menu's handles or the C# menu's items), notes the problems the game already has (`GET /api/problems`), then for every
shown button presses it (`POST /api/menu/press`), optionally takes a screenshot, reads the new problems and the dialog in
front, and presses it again to close what it opened. A dialog a press opened is reported and left alone, and the buttons
after it are skipped (a press would land in the dialog). Buttons that
leave, quit, save, load or end the game are never pressed. It never starts a player and refuses port 27860.

```
python tools/ui-sweep.py --port 27870 --dry-run        # the buttons it would press
python tools/ui-sweep.py --port 27870 --screenshots    # report in reports/ui-sweep-<date>/
python -m unittest tools/test_ui_sweep.py              # its tests, against a fake of the API
```

The MCP server runs it as the tool `ui_sweep` (`apiPort` is required and never 27860).

Exit code 0 when no press failed and no error or exception appeared, 1 otherwise, 2 when the run could not start (no
game going). New warnings are reported, not failed. Not covered yet: the mod's own windows opened from a selection
(stations, stockpiles), the title screen, and the resolutions and scales of A3 (1080p, 1440p, 125/150%).

### Co-op smoke test

`tools/coop-smoke.py` plays a two-player co-op game on one machine without a person: two headless players (API ports 27870 and 27871, never 27860) on the loopback address. The host picks a mode, preset and the mod's settings, the second player joins, every player takes a colour of its own, the host starts, and the script checks what the game made of it. It writes `reports/coop-smoke-<date>/report.md` (and `report.json`) with both players' logs and exits 0 when every check is as expected, 1 when a check failed, 2 when the run itself broke (a player did not start, the lobby did not open). The lobby steps are the `/api/lobby/*` endpoints above and `/api/net/ready`, so a person or Claude can take the same steps by hand with the MCP tools `lobby_host`, `lobby_join` and `lobby_state`, or run the whole thing with `coop_smoke`.

```sh
python tools/coop-smoke.py --dry-run                   # the plan; nothing is started or changed
python tools/coop-smoke.py --make-test-install         # once: the test install
python tools/coop-smoke.py --update-build              # after a build (dotnet build -c Release -p:UnityTarget=player -p:SkipInstall=true): this build into the test install
python tools/coop-smoke.py --gamemode invasion --preset invasion_coopnormal --setting SeparateColours=true
python tools/coop-smoke.py --players 3 --setting SharedStorage=true --setting SharedStorage=true
python tools/coop-smoke.py --matrix                    # invasion coop, conquest COOP, sandbox x SeparateColours x SharedStorage: 8 cells
```

Options: `--gamemode`, `--preset` (default `invasion_coopnormal`, conquest `COOPNormal`), `--map`, `--setting NAME=VALUE` (repeatable; the names are the `settings` of `GET /api/lobby`), `--players 2|3`, `--matrix`, `--dry-run`, `--game-dir`, `--work`, `--report-dir`, `--port` / `--game-port`, `--soak`, `--allow REGEX` (a log line that is not an error), `--keep`, `--raw`, `--attach`.

It runs in a test install of its own, never the one a person plays (`--game-dir` inside a Steam library is refused): `--make-test-install` copies the player folder once (about 2.3 GB, without logs) and the game's `Info` folder without saves, and puts this worktree's build into it. Every run gives each player a clone of it: files hard-linked, `BepInEx/config` and the other files the game writes copied, `Info` without saves. So the players share no config or saves with each other or with the real game, and a run costs little disk. A cell starts its own players (a fresh game every time).

| Check | Read from | Passes when |
|---|---|---|
| `colours` | `GET /api/lobby` of the host after the colour picks, `GET /api/status` (`faction`) of every player in the game | every player picked its colour (the lobby did not refuse it) and the colours and factions are all different |
| `alliance` | `GET /api/net/alliances` of every player | each faction with a player is allied to every other, as every player sees it |
| `crystals` | `GET /api/base` of every player | one home crystal per player, not on the same spot; with SeparateColours (Invasion) or CrystalsTogether on, within the crystal ring (at most 15 voxels apart) |
| `settings` | `GET /api/lobby` `settings[].current` of every player | the host runs what was asked, and every other player runs the host's values |
| `population` | `GET /api/net/rules` of every player | the same bricktron limit everywhere |
| `intro` | `GET /api/dialog` of every player after the soak | no dialog is open: the intro ("I'M READY!"), which shows some seconds after the level in multiplayer, was waited for (up to 60 s) and pressed on every player |
| `log` | `BepInEx/LogOutput.log` of every player | no `Exception`, no "Lua patch ... not applied" |
| `desync` | `GET /api/desync` and `GET /api/bricktrons?all=true` of every player after `--soak` seconds (default 60, at normal speed: the game keeps multiplayer at 1x) | no chunk out of sync, the same number of units everywhere |
| `wave` | | not automated (SKIP): a wave's target cannot be read through the API yet |

Expected on today's game: `invasion` with `invasion_coopnormal` and `SeparateColours=false` **fails** `colours` (the preset allows one colour, so the lobby refuses the second player's pick with 409; the script counts that as the expected result and prints "ok (expected fail)", and `crystals`, `alliance` and `population` are then not pinned); with `SeparateColours=true` **everything passes**; `conquest` `COOPNormal` **passes**. A check that passes where a failure is expected is "UNEXPECTED PASS" (exit 1): the table in `expected_results` is stale or the bug is fixed. `--raw` counts every failed check as a failure.

Tests of the script itself need no game: `python -m unittest tools/test_coop_smoke.py` (the checks on made-up answers, the clone, and a whole run against a small fake of the API that behaves as the lobby does).

### Multiplayer checks

`tools/run-multiplayer-tests.py` checks what a client gets from the host: it starts two test players of the player folder (a host on `--port`, default 27890, and a client on the next port), each on its own copy of a game root without saves, hosts a game on the loopback address, picks Invasion in the lobby (`POST /api/net/mode`), allows cheats (`POST /api/net/cheats`) and sets 12 bricktrons per task there (`POST /api/net/taskcrew`, put back afterwards), joins the client, starts and closes both introductions, then runs its checks through both APIs and saves and closes the players.

| Check | What the client must have |
|---|---|
| `BricktronCap` | The host's bricktron limit (27), also after its own game mode script sets its own (#87) |
| `ArmySelection` | The ranged row selects all of the host's 6 archers, also with 4 of them holding empty weapons in the client's copy (#84) |
| `BlueprintDeliveries` | The same bricks and planks in a warehouse blueprint as the host's, after the host's builders deliver them (#83) |
| `WaveRows` | The scoreboard's row of a wave (a cheat raid numbered 7) the host counts (#85) |
| `SkipVote` | The skip button is a vote (#295): the host's vote alone (1 of 2) does not start the next wave and the client sees the count; the client's vote and its withdrawal reach the host; with both votes the next wave comes on the host and the votes start again |
| `TaskCrew` | The host's max of 12 bricktrons per task, chosen in the lobby; twelve of the client's own builders put on its new task all join its crew, on the client and on the host (#88) |
| `Demolition` | The host refuses the client's demolition of the host's stockpile; the host's demolition blueprint (and its cancel) reaches the client; the client's demolition of its own stockpile (and its cancel) is done by the host (#200) |

```sh
tools/run-multiplayer-tests.py                       # all checks
tools/run-multiplayer-tests.py --filter Blueprint    # one check
tools/run-multiplayer-tests.py --headless            # both players without windows
```

Options: `--player`, `--root-src`, `--work` (results in `multiplayer-tests-<time>.json`, with both players' logs), `--keep`, `--hold`. The exit code is 0 when every check passed.

`tools/run-wave-check.py` checks that Invasion waves are made (#283): for each horde strength (`--strengths`, default `1,1.5`; above 1 the wave also has a second front) it starts a test player on its own copy of a game root (`--port`, default 27895), sets the strength (`POST /api/wave/strength`, set back afterwards), starts a new Invasion world (`--map`, default Helix; `--preset`), closes the intro and makes the first wave with the invasion script's own NextWave (`POST /api/wave/next`). A strength passes when NextWave raised no error, the wave's raid has enemies, the wave number moved on, the next wave's timer runs, the wave check runs (`GET /api/wave`), and WaveGuard and LuaUpdateGuard logged nothing. The exit code is 0 when every strength passed.

## Claude Code (`CastleStoryPlus.Mcp`)

`.mcp.json` at the repository root starts the built server:

```
dotnet build CastleStoryPlus.Mcp -c Release
```

Claude Code then has these tools:
- `game_status`
- `game_log`
- `game_features`
- `game_bricktrons`
- `game_objects`
- `game_storage`
- `game_selection`
- `game_move`
- `game_problems`
- `game_cleanup`
- `game_screenshot`, which shows the image at most 1280 pixels wide (`maxWidth`), so it fits in one MCP message; the full-size file stays at the path given
- `path_find`
- `path_node`
- `path_stats` and `path_stats_reset`
- `tests_list`
- `game_spawn_enemies`, which spawns enemies (also Healtrons) as a raid on the player's base
- `game_speed`, which reads or sets the game speed (up to 20x, with `forSeconds` to return to 1x by itself) and answers the speed reached
- `tests_run`, which waits for the results; `speed` runs the tests faster
- `tests_results`
- `tests_stop`
- `lobby_state`, `lobby_host`, `lobby_join` and `coop_smoke`: the lobby steps and the co-op smoke test above. `lobby_host` and `lobby_join` change a game and need `apiPort`, the API port of the player to act on (never 27860, the port of a person's own game); `lobby_state` reads the player of `CSP_API_PORT` unless given one. `coop_smoke` runs `tools/coop-smoke.py` (arguments: `gamemode`, `preset`, `settings` as `Name=Value` lines, `players`, `matrix`, `dryRun`, `gameDir`, `soak`, `raw`), waits for it and answers the exit code and the report; `CSP_PYTHON` names the Python, `CSP_REPO` the repository
- `game_overview`: the game and the base in one call (status, base, 20 storages, workshops, raids, 15 newest problems); a part the game cannot answer says why instead of failing the call
- for playing a game: `game_saves`, `game_load`, `game_save`, `game_pause`; `game_workshops`, `game_workshop_queue`, `game_workshop_worker`, `game_workshop_why`; `game_demolish`, `game_demolish_mark`; `game_project_hire`, `game_project_commit`, `game_project_delete`; `game_blueprints_remove`; `game_raids`, `game_reach`; `game_ui_click`, `game_ui_clickat`
- `api_call`, for any endpoint

The game must be running with the DevTools plugin for them to answer. Set the environment variable `CSP_API_PORT` in `.mcp.json` if the port is changed.
