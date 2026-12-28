namespace CastleStoryPlus.Core;

// Feature names and descriptions, shared by all patch classes of a feature.
internal static class Features
{
	public const string Economy = "Economy";

	public const string EconomyInfo = "New workers arrive faster (see [Economy] EnergyMultiplier).";

	public const string Pathfinding = "Pathfinding";

	public const string PathfindingInfo = "Shorter routes, nearby stairs found from walls, bigger search budgets, no pause after picking something up, stairs usable under walkways, route searches limited to a time budget per frame, long bricks and slabs update the route graph over their whole length, allies walk past rope bridge posts, a route node left inside ground that has become solid is rebuilt when a bricktron is pushed out of it, and, in the Unity 6 port, climbing a ledge or stepping down costs a route about what it takes, so steps the player built are used ([Pathfinding] ClimbCost, StepDownCost), bricktrons walk straight lines across flat open ground instead of a staircase ([Pathfinding] StraightPaths) and the player's own units get their routes from Unity's navigation mesh, the game's search staying for enemies and as the fallback ([Pathfinding] NavMeshExperiment, NavMeshRoutes).";

	public const string StockpileChoice = "StockpileChoice";

	public const string StockpileChoiceInfo = "Workers prefer the nearest stockpile instead of walking to fuller ones far away.";

	public const string BlueprintsVisible = "BlueprintsVisible";

	public const string BlueprintsVisibleInfo = "Pending blueprints are always visible, not only in build mode.";

	public const string DeconstructColour = "DeconstructColour";

	public const string DeconstructColourInfo = "Blueprints marked for deconstruction stay dark orange, also while their build task is not selected.";

	public const string WorkerAI = "WorkerAI";

	public const string WorkerAIInfo = "Workers start work on their own, help other task groups when theirs is done, react faster, only dig, harvest or clean up what they can store all of, and pick the log, tree or loose item to go for by the walk to it, not the straight line; a quarry keeps its stair steps while it is at work (a finished quarry keeps nothing, and another quarry or tunnel the player makes there digs them) and a step's task is no longer thrown away and remade while a worker walks to it.";

	public const string BuildJobs = "BuildJobs";

	public const string BuildJobsInfo = "No duplicate build jobs; a worker takes as much material as it can carry for a blueprint and the blueprints near it, and delivers to them on one trip; builders also build blueprints that cost nothing (saplings); a building of several floors is built floor by floor (no blueprint is taken two or more levels above an unfinished one nearby that the builder could do now).";

	public const string ArcherAccuracy = "ArcherAccuracy";

	public const string ArcherAccuracyInfo = "Bricktron archers always hit a target they can see, and arrows never hurt allies.";

	public const string RangedReposition = "RangedReposition";

	public const string RangedRepositionInfo = "A ranged fighter (archer, arbalist, slinger, alchemist, artificer) whose shots at an enemy in range would hit the castle or rock in between walks to a nearby place with a clear shot (the wall's edge) and shoots from there, instead of standing still or running out; holding its place, it does not climb or drop down to fight an enemy hand to hand.";

	public const string UnarmedWorkers = "UnarmedWorkers";

	public const string UnarmedWorkersInfo = "Workers without a soldier's gear no longer go to fight enemies that come close on their own; they leave them to the soldiers. An order to attack still sends them.";

	public const string EnemyTreeClearing = "EnemyTreeClearing";

	public const string EnemyTreeClearingInfo = "Enemy waves are no longer shut out by trees (planted rows of them included): enemies that break their way may route through trees and fell a tree only when it blocks their way (stuck on their route, the tree towards their next step); trees they walk past, fight or wait beside stay standing. Their routes take open ground round a forest rather than through it, and an enemy stuck in a forest searches its way out again.";

	public const string SaveAndLeave = "SaveAndLeave";

	public const string SaveAndLeaveInfo = "SAVE AND RETURN TO MAIN MENU and SAVE AND QUIT GAME (with a confirmation) buttons in the Quit Game dialog.";

	public const string FastQuit = "FastQuit";

	public const string FastQuitInfo = "Exit (main menu or in a game) closes the game at once, instead of destroying every object one by one and then shutting the engine down in full.";

	public const string ContinueButton = "ContinueButton";

	public const string ContinueButtonInfo = "CONTINUE button on the title screen that loads the latest save.";

	public const string Eyedropper = "Eyedropper";

	public const string EyedropperInfo = "Middle-click (without dragging) a block, structure or blueprint to select it for building a copy.";

	public const string FocusInputGuard = "FocusInputGuard";

	public const string FocusInputGuardInfo = "Ignores the build-mode key (Tab) for half a second after the game window regains focus, so alt+tab no longer opens the construction menu.";

	public const string CameraMouseGuard = "CameraMouseGuard";

	public const string CameraMouseGuardInfo = "The game's edge scrolling and the camera's mouse drag wait until the cursor has really moved inside the window after a level load or focus change and never run without window focus; huge per-frame mouse jumps are clamped. Stops the camera scrolling off by itself when a game starts.";

	public const string StockpileConsolidation = "StockpileConsolidation";

	public const string StockpileConsolidationInfo = "Idle workers empty the stockpile holding the least of a resource into the fullest one, over several trips; settings in [Storage.Consolidation].";

	public const string RespawnStatus = "RespawnStatus";

	public const string RespawnStatusInfo = "Under a dead worker's firefly: what is left before it respawns (travel time, absorption time, missing energy).";

	public const string RespawnCost = "RespawnCost";

	public const string RespawnCostInfo = "A dead worker's firefly respawns for a flat 100 energy instead of the price of a new bricktron; it carries no refund, so the respawn costs exactly that.";

	public const string Experience = "Experience";

	public const string ExperienceInfo = "Work and combat XP and levels (+5% per level), shown in the name tag with XP bars and a level-up effect.";

	public const string ResourceList = "ResourceList";

	public const string ResourceListInfo = "Resource list (icon, name, count) in the top-right corner instead of the icon grid under the minimap; a resource stays listed from the first time it is stocked (saved with the world), with storage used and free (also as a percentage); a \"Resources\" button on the right-hand bar shows and hides it.";

	public const string ResourcePriority = "ResourcePriority";

	public const string ResourcePriorityInfo = "A priority from 0 to 5 per resource (stone, bricks, wood, planks, raw iron, iron, orange and blue crystal, coal, plants; saved with the world, per team), set in a small table beside the resource list. Workers weigh it against distance where they choose between resources: which block a quarry digs, which tree, rock or loose item a harvest or clean-up area takes, which loose item an idle worker tidies, and which ingredient a workshop's worker fetches first. 0 means never, 3 is neutral.";

	public const string CallToArms = "CallToArms";

	public const string CallToArmsInfo = "Call to arms with soldiers per class, ranged/melee rally points and a role per worker (settings button next to the call to arms button).";

	public const string FasterLoading = "FasterLoading";

	public const string FasterLoadingInfo = "Faster map loading that keeps the window responsive (background file reading, time-budgeted loading loops, big Lua files compiled once and cached).";

	public const string CsMenus = "CsMenus";

	public const string CsMenusInfo = "Game menus drawn in C# instead of the game's Lua menus, which take long to build when a map loads. Each menu is switched on on its own in [LuaUi]; all are off by default except the gamemodes' dialogs (CsModals) and the title screen's buttons (CsMainMenu).";

	public const string PlusLogo = "PlusLogo";

	public const string PlusLogoInfo = "Castle Story Plus logo on the splash screen, main menu and loading screen, with the mod's version under it on the main menu and loading screen.";

	public const string FastStartup = "FastStartup";

	public const string FastStartupInfo = "Launch option -faststartup skips the logo screens at startup and goes straight to the main menu.";

	public const string MoveStructure = "MoveStructure";

	public const string MoveStructureInfo = "Move buildings (workshops, stockpiles, racks...): hold the move key and click a building, then place it. Workers demolish the old one (materials and contents are dropped for re-use) and build the new one.";

	public const string Demolish = "Demolish";

	public const string DemolishInfo = "Demolition as a task (#200): hold the demolish key (Delete) and click one of your buildings (workshop, stockpile, weapon stand, door...) to mark it; a builder of the build task takes it down, the materials it cost come back as items and are carried to storage, with what it held. The same click again (or the remove tool) cancels it. Host decides in multiplayer; saved with the game.";

	public const string CopyPaste = "CopyPaste";

	public const string CopyPasteInfo = "Ctrl+C, then drag an area to copy its blocks, buildings and blueprints. Ctrl+V pastes the copy as blueprints into the selected build project (right-click rotates).";

	public const string UpdateCheck = "UpdateCheck";

	public const string UpdateCheckInfo = "Check GitHub for a new Castle Story Plus release at startup and offer to update from the main menu.";

	public const string AutoSave = "AutoSave";

	public const string AutoSaveInfo = "Save the game automatically every few minutes of play (see [Saving] AutosaveMinutes, or Settings > Castle Story Plus settings in the game). One autosave per map.";

	public const string LauncherOptions = "LauncherOptions";

	public const string LauncherOptionsInfo = "The game's launcher remembers its resolution, monitor and \"Launch in fullscreen\" (its script is fixed when the game starts, from the next launch on).";

	public const string FastSave = "FastSave";

	public const string FastSaveInfo = "Saving no longer freezes the game: the quicksave and save menu write game objects over several frames like the autosave, the save files are written in the background and swapped in at once (the old save is kept if writing fails), and game objects are written compact.";

	public const string WildPlants = "WildPlants";

	public const string WildPlantsInfo = "Plants seed themselves in open grass: now and then a young plant (fibre) grows where a 5x5 square of grass is free of blocks, trees and paths, thinly, so meadows fill up slowly and stop ([WildPlants] Tries); plants below full size grow to full size in 10 minutes ([WildPlants] GrowMinutes).";

	public const string WornPaths = "WornPaths";

	public const string WornPathsInfo = "Paths wear into the grass: grass the players' units walk much turns to earth, and worn ground nobody walks any more grows its grass back over time; grass also spreads slowly onto bare earth beside it (steps, half life and spread time in [WornPaths]).";

	public const string Rain = "Rain";

	public const string RainInfo = "Weather: now and then (about every 3 game days, for a few game hours: [Rain] DaysBetween, Hours) it rains, decided by the host and told to the other players, saved with the world: drops fall round the camera, the light and sky darken, a rain noise plays and a message shows when it starts and stops. While it rains grass spreads and worn paths grow over faster ([Rain] GrassBoost) and plants seed and grow faster ([Rain] PlantBoost). No rain in a desert world (mostly sand); in a snow world it snows (only shown).";

	public const string Achievements = "Achievements";

	public const string AchievementsInfo = "The mod's own achievements (trading, research, waves survived, guardians and chests, kills, crafting, building, digging...), kept per player in BepInEx/config/castlestoryplus_achievements.json (not in the save, not on Steam, no rewards). A list with progress is opened from the crown button in the in-game menu's right bar, and a short message with a chime shows when one is unlocked. Nothing counts in a sandbox game or in a game where cheats were used (the debug menu's energy, units, resources, enemies, waves, time, fog of war, x-ray, critical hits and spawn points, the game's debug sidebar, instant build, the developer API's cheats); in multiplayer every player counts his own team's deeds.";

	public const string WiderVision = "WiderVision";

	public const string WiderVisionInfo = "Units see 10% further through the fog of war ([FogOfWar] VisionMultiplier).";

	public const string GiantBricktron = "GiantBricktron";

	public const string GiantBricktronInfo = "Giant bricktrons: select two workers and upgrade one (1.25x size, 2x speed for everything it does, 2x health, 2.5x carrying) for 50 dark crystals (with DarkCrystals; otherwise 1.5x the energy of a new bricktron); the other is sacrificed. One giant bricktron per 5 bricktrons. With Upgrades, Giant Bricktrons must first be researched at the research station.";

	public const string EnergyHint = "EnergyHint";

	public const string EnergyHintInfo = "When the firefly of a killed enemy or worker reaches your home crystal, the energy it brings rises above the crystal.";

	public const string TaskPrediction = "TaskPrediction";

	public const string TaskPredictionInfo = "A worker that finishes a task of a quarry, tunnel, dig, flatten, harvest, cleanup or build area, or a step at its workshop, or takes what it dug or felled there to storage, goes on to the area's next task at once, chosen by the game's own choice, instead of standing 1 to 1.5 seconds while the game searches every project.";

	public const string TaskReservation = "TaskReservation";

	public const string TaskReservationInfo = "A worker reserves the task it chooses, so idle workers no longer walk to the same task together.";

	public const string JobBoard = "JobBoard";

	public const string JobBoardInfo = "Idle workers remember which tasks just had nothing for them and skip asking those again until something there changes (a new goal, a worker leaving, storage or routes changing) or a few seconds have passed. [JobBoard] JobBoardMode: Off, Shadow (only counts what would be skipped, for the performance window) or On.";

	public const string ResourceReservation = "ResourceReservation";

	public const string ResourceReservationInfo = "A worker reserves the resources it sets out to fetch (a loose item, or as many items of a stockpile as it will take), so other workers fetch elsewhere instead of walking to the same ones.";

	public const string UnloadToWorkshops = "UnloadToWorkshops";

	public const string UnloadToWorkshopsInfo = "A worker emptying its bag first takes what a workshop of its own is still missing for its orders (ingredients or fuel) to that workshop, when the workshop is at most 8 blocks farther than the storage it would have used; only what the workshop is missing goes in, the rest goes to storage as before (#96). Markets are left out. Host only.";

	public const string DirectTask = "DirectTask";

	public const string DirectTaskInfo = "Select bricktrons and right-click a task (blueprint, tree or block of an area...): they start that task at once and join that task's crew, staying on it until its work is done.";

	public const string PlayerOrdersFirst = "PlayerOrdersFirst";

	public const string PlayerOrdersFirstInfo = "A player's order always wins: while it waits or runs, the bricktron's instinct does not send it to fight and its own or its task's orders do not replace it, and a stroke or shot that may not be interrupted is broken off so the order starts at once.";

	public const string AssignNow = "AssignNow";

	public const string AssignNowInfo = "Bricktrons put on a task (right-click the task with them selected) start on it at once instead of finishing what they do (storing what their bag holds from the old task first), also when they are in its crew already; one that has not started within 4 seconds is reported on screen with the reason (cannot reach it, no storage room, nothing to do, paused...).";

	public const string PickUpAround = "PickUpAround";

	public const string PickUpAroundInfo = "The pick up order on a loose item: each selected bricktron takes an item of that kind no other one is after, then goes on picking up that kind lying round it until its hands are full.";

	public const string StockpilePickup = "StockpilePickup";

	public const string StockpilePickupInfo = "A worker fetching from a stockpile takes any item of the kind there, instead of failing when the one item the game picked was taken by another worker first.";

	public const string PassThroughAllies = "PassThroughAllies";

	public const string PassThroughAlliesInfo = "Bricktrons walk through each other (allies never block a path; enemies still do), and a bricktron in a doorway no longer makes the area behind it unreachable.";

	public const string CrowdPathing = "CrowdPathing";

	public const string CrowdPathingInfo = "Unity 6 port: a unit that cannot walk through others (soldiers, corruptrons, biftrons) and finds an ally standing where it climbs up or steps down climbs beside it, instead of waiting below it until its order gives up (#102).";

	public const string SpeedKeys = "SpeedKeys";

	public const string SpeedKeysInfo = "Game speed keys in single player: 1 = normal, 2 = 2x, 3 = 3x (see [GameSpeed]). With the debug menu's fast speed keys on: 4 = 10x, 5 = 20x.";

	public const string MinimapTerrain = "MinimapTerrain";

	public const string MinimapTerrainInfo = "The minimap shows the island (terrain colours, height, slopes, walls and buildings) under the units; dug and filled ground shows within 2 s, walls and buildings within a minute.";

	public const string MinimapZoom = "MinimapZoom";

	public const string MinimapZoomInfo = "Mouse wheel over the minimap zooms it (1x to 6x, kept in [Minimap] Zoom); zoomed in, it follows the camera.";

	public const string CameraZoomOut = "CameraZoomOut";

	public const string CameraZoomOutInfo = "The camera zooms further out than the game allows ([Camera] MaxZoomOut, 250 blocks by default).";

	public const string EditorCameraSave = "EditorCameraSave";

	public const string EditorCameraSaveInfo = "The editor camera is saved with the game: a save made with it on loads with it on (single player and the host).";

	public const string WardRangeFade = "WardRangeFade";

	public const string WardRangeFadeInfo = "The ward range spheres (shown while a ward is hovered or placed) are drawn fainter, so the ground under them can be seen ([WardRange] Strength).";

	public const string WardAnimations = "WardAnimations";

	public const string WardAnimationsInfo = "Settings > Castle Story Plus settings > Wards, all off by default (the game's look): sentinel wards without their defense animation (no spin-up, glow or recoil when they shoot; shots, sounds and overheat smoke stay), healing wards with a quarter of their particles, and the lines between wards and pylons without their sway ([WardAnimations] NoDefenseAnimation, FewerHealParticles, StillLinks). Only this player's view changes.";

	public const string FasterTaskSearch = "FasterTaskSearch";

	public const string FasterTaskSearchInfo = "Workers find their next task faster in big task areas (mining, digging, many trees): the search uses a real-time budget per frame instead of pausing every few tasks.";

	public const string WaveWarning = "WaveWarning";

	public const string WaveWarningInfo = "Invasion: big warning before the next wave at 1 minute, 30 and 15 seconds, and a countdown for the last 5 seconds.";

	public const string WaveDirection = "WaveDirection";

	public const string WaveDirectionInfo = "Invasion: the next wave's spawn point is picked ahead, and from 30 seconds before the wave an arrow on the screen points where it will come from.";

	public const string WarlockSummons = "WarlockSummons";

	public const string WarlockSummonsInfo = "Invasion: the units a warlock summons join its wave (its raid), so the wave is not over while they live, and the scoreboard counts them among the enemies left (#161).";

	public const string AutoCleanup = "AutoCleanup";

	public const string AutoCleanupInfo = "Idle workers pick up loose items near the base or near themselves and store them, without a cleanup zone (see [AutoCleanup] Radius). Items on top of a building or stockpile are taken from its foot. The range is also set on the home crystal's task (+ and -, Shift 5 at a time), with a blue ring around the crystal, shown or hidden with \"Show ranges\" / \"Hide ranges\" on the crystal's context wheel ([BaseRanges] ShowRings).";

	public const string AutoRepair = "AutoRepair";

	public const string AutoRepairInfo = "Idle builders repair damaged blocks near the base (home crystal and stockpiles, see [AutoRepair] Radius), without a repair zone. No materials; blocks under attack are left alone. The range is also set on the home crystal's task (+ and -, Shift 5 at a time), with a green ring around the crystal, shown or hidden with \"Show ranges\" / \"Hide ranges\" on the crystal's context wheel ([BaseRanges] ShowRings).";

	public const string DoorRepair = "DoorRepair";

	public const string DoorRepairInfo = "Damaged doors are repaired like damaged blocks: a repair zone (and the base's repair task) repairs the doors inside it, and with AutoRepair idle builders repair the team's damaged doors near the base.";

	public const string DoorsKeepEnemiesOut = "DoorsKeepEnemiesOut";

	public const string DoorsKeepEnemiesOutInfo = "Doors never let corruptrons or enemy players' units through: a door does not open for them and, held open by a worker, does not let them pass; they stop in front of it and have to break it. Before, a corruptron opened a door the game took as neutral to it, and walked in behind a worker or through a door being repaired.";

	public const string Market = "Market";

	public const string MarketInfo = "Market building (build menu, crafting): trade any resource for any other. Prices rise with trading and recover over time (a trade then asks more for the same lot), with a fee, so trading never makes resources (see [Market]). Coal and steel can be traded too (steel only given). In the C# menu the market keeps goods in stock: up to 20 standing trades (as many as any workshop queues), each with how many to keep and what to pay with. The window lists the trades made before and favourites to choose again with one click. Up to 3 more workers help fetch for the current trade. Workers walk inside.";

	public const string Retreat = "Retreat";

	public const string RetreatInfo = "Melee fighters low on health run to a healing ward or the home crystal and heal before fighting again (see [Retreat]).";

	public const string WorkerFear = "WorkerFear";

	public const string WorkerFearInfo = "Workers without a soldier's gear are afraid of enemies: when they see one ([Fear] Trigger, and Distance: 20 blocks by default) they drop their work at once and run to safety (the home crystal, or a healing ward, [Fear] Shelter) and go back to work once no enemy has been near for [Fear] CalmSeconds. A worker with no way to safety fights back or holds still ([Fear] Fallback). A player's order wins; host only.";

	public const string MixedStockpiles = "MixedStockpiles";

	public const string MixedStockpilesInfo = "A stockpile holds several resources at once: each of its four columns holds one resource type.";

	public const string KitReservation = "KitReservation";

	public const string KitReservationInfo = "A bricktron reserves the kit (or the free place for its kit) on the weapon stand it sets out for, so others go to another stand instead of running to the same last kit or place.";

	public const string RangedGuard = "RangedGuard";

	public const string RangedGuardInfo = "\"Guard here\" in the action wheel of ranged soldiers: they stay on the place they stand on and shoot every enemy in range from there, never leaving it for an enemy or a better shot, and walk back to it when pushed off.";

	public const string SoldierPosts = "SoldierPosts";

	public const string SoldierPostsInfo = "A post of its own for each unit: \"Set post\" in the action wheel keeps the place each selected unit stands on, \"Back to post\" sends them there, and a call to arms sends units with a post there instead of to their class's rally point.";

	public const string DropKit = "DropKit";

	public const string DropKitInfo = "\"Drop kit\" in the action wheel of the player's soldiers: they drop their kit on the ground where they stand and become builders who go back to work, so builders can be had even when every weapon stand is destroyed. The kit stays an item (one bundle with KitBundles) that the workers store on a stand later.";

	public const string MixedRacks = "MixedRacks";

	public const string MixedRacksInfo = "A weapon stand holds the weapons and armour of all soldier classes at once (as many weapons, props and hats as before, any classes mixed); equipping takes one whole kit of a single class (see [MixedRacks]).";

	public const string RackFilter = "RackFilter";

	public const string RackFilterInfo = "A weapon stand can be limited to some soldier classes: select the stand and pick the classes whose gear may be put on it (knight, archer, arbalist, alchemist, artificer, halberdier). Gear of the other classes is no longer brought there; what is already on it stays. Saved with the stand and synced to the other players.";

	public const string StockpileFilter = "StockpileFilter";

	public const string StockpileFilterInfo = "A stockpile can be limited to some resources: select it and pick the resources it takes in a small window (stone, bricks, wood, planks, iron, coal, crystals, ...). A resource left out is no longer brought there; what is already on it stays. It is the game's own accept-only list, so it is saved with the stockpile and synced to the other players.";

	public const string StorageFullWarning = "StorageFullWarning";

	public const string StorageFullWarningInfo = "When workers keep finding no stockpile with room for what they dig or clean up, the game's chat says once that the stockpiles are full (naming the resource when it is a common one), or, when a stockpile that takes it still has room but cannot be walked to, that the workers cannot reach one; then it stays quiet for [Storage] FullWarningCooldown seconds (180). A worker whose own hands are full of something else does not count. Every player of the team is told in a multiplayer game.";

	public const string LobbyTeamCommands = "LobbyTeamCommands";

	public const string LobbyTeamCommandsInfo = "Lobby chat commands for the teams: the host's /teams puts every player into a team of his own (in the lobby's order), anyone's /team N moves himself into team N (0 up to the game's team count, less one). The command is not shown to the other players; the team goes through the game's own team call, so a loaded save's saved teams take it as the player's own choice.";

	public const string NetworkWatch = "NetworkWatch";

	public const string NetworkWatchInfo = "Heartbeat for multiplayer: every player and the host send a small message every [Multiplayer] BeatSeconds (2), on the real clock; a player (or the host) that is silent for [Multiplayer] SilentSeconds (8) is named in the chat, and named again when it answers. It only tells, it drops nobody. All players need the same release.";

	public const string MatchStats = "MatchStats";

	public const string MatchStatsInfo = "Match statistics for each team, counted on the host: enemies killed, bricktrons lost, trees and plants harvested, ground dug, blocks and buildings built, orders crafted, waves survived. A panel in the in-game menu and /stats in the chat show them; everyone gets the table when the game is won or lost. Waves survived need WaveWarning on. All players need the same release.";

	public const string HostKick = "HostKick";

	public const string HostKickInfo = "The host's chat command /kick NAME, in the lobby and in a game: it puts the player out (the name may be a start or part of it, any case; two that fit are refused). Only the host can use it.";

	public const string KitBundles = "KitBundles";

	public const string KitBundlesInfo = "Every soldier kit is one item (Knight kit, Archer kit, ...): the kit recipes make one bundle with the summed cost and work instead of separate pieces, a soldier that equips a bundle unpacks it, one that hands in a whole kit packs it again, and loose whole kits on a weapon stand are packed into a bundle. Saves with kit bundles need the mod (bundles already made are still unpacked with this switched off).";

	public const string Saplings = "Saplings";

	public const string SaplingsInfo = "Plant trees: a tree sapling in the build menu (structures), free, planted by a builder. It grows slowly from a tiny tree to a full tree over 30 minutes of game time (see [Saplings]) and can then be felled like any tree. A tree farm (new task menu, next to Landscape) is a box dragged out like a landscape task: builders plant saplings in it and a harvest task fells them when full grown, and replants.";

	public const string TreeStumps = "TreeStumps";

	public const string TreeStumpsInfo = "Tree harvest areas also remove the stumps of felled trees: more axe work than a tree, fewer logs (see [TreeStumps]).";

	public const string GameLeakFixes = "GameLeakFixes";

	public const string GameLeakFixesInfo = "Fixes memory leaks in the game itself, so memory no longer climbs during long games or after playing several games.";

	public const string LuaHeapShrink = "LuaHeapShrink";

	public const string LuaHeapShrinkInfo = "Shorter garbage collection pauses: the Lua value heap (10 million slots, 280 MB, read by every collection) starts at 1 million slots and grows only when needed.";

	public const string LuaStackShrink = "LuaStackShrink";

	public const string LuaStackShrinkInfo = "Shorter and fewer garbage collection pauses: each Lua script and coroutine gets stacks of 8,192 calls and 32,768 values (under 2 MB) instead of 131,072 of each (18 MB, made at once).";

	public const string ItemHint = "ItemHint";

	public const string ItemHintInfo = "The mouse over a resource lying on the ground shows a small label at the cursor with its icon and name.";

	public const string SidePlanks = "SidePlanks";

	public const string SidePlanksInfo = "A wooden slab is also held from the side, by a plank right next to it that the game's rule holds (one step out, no endless chains), so a slab laid beside a finished walkway can be built.";

	public const string BuildShortage = "BuildShortage";

	public const string BuildShortageInfo = "Building that waits for material says so: a table at the bottom right (foldable to a strip of icons with the missing counts) lists each resource the build tasks need more of than the stockpiles hold (with what it is made from, e.g. logs for planks), and every blueprint still waiting for material shows the resource on red (not enough in stock), green (enough in stock) or blue (a worker is bringing it).";

	public const string BuildNeeds = "BuildNeeds";

	public const string BuildNeedsInfo = "Hovering a blueprint shows the resources it still needs (icon and count); a block of a build task shows what the whole task still needs.";

	public const string BuildBlocked = "BuildBlocked";

	public const string BuildBlockedInfo = "Hovering a blueprint that is not being built says why: its task is not committed, paused or has no workers, something is in the way, it waits for support, or no bricktron can get to it.";

	public const string LargeStockpile = "LargeStockpile";

	public const string LargeStockpileInfo = "Large stockpile in the build menu: 3 x 3 blocks, holds three times as much as the 2 x 2 stockpile.";

	public const string CustomBlocks = "CustomBlocks";

	public const string CustomBlocksInfo = "New blocks in the brick wheel: stone bricks of 2 x 2, 2 x 4, 1 x 3 and 1 x 4 that stand on one supported block (the long ones can bridge a gap between two walls), a brick on end (1 x 1, 2 high), wooden slabs (half a block high) of 1 x 1, 2 x 1, 2 x 2, 2 x 4, 1 x 3, 1 x 5 and 2 x 3 that also hold on to the side of stone, and a wood ladder.";

	public const string Ladders = "Ladders";

	public const string LaddersInfo = "Wood ladder in the build menu (wood group): bricktrons climb it straight up and down, slower than stairs ([Ladders] ClimbSpeed, RouteCost) and only with free hands or a bag. Only the players' own units use ladders, never corruptrons.";

	public const string Roads = "Roads";

	public const string RoadsInfo = "Stone road in the build menu (stone group, needs CustomBlocks): a flat stone piece on the ground for one stone block, dragged out along a line; every unit, enemies too, walks and runs faster on it ([Roads] SpeedBonus, the host's value in multiplayer), and in the Unity 6 port route searches count road steps as cheaper so roads are often taken when quicker. Grass does not grow over a road and steps do not wear it.";

	public const string NoGoZones = "NoGoZones";

	public const string NoGoZonesInfo = "No-go zones for routes (#200): drag rectangles on the ground (the \"No-go zones\" button on the right-hand bar, or Ctrl+N; Shift+drag erases, right-click or Esc ends) that your own bricktrons route round (a detour; no wall is built). A zone only makes a route dear, it never closes it: a unit walks right beside it, and one whose goal or start is inside, or that has no other way, still goes in ([NoGoZones] Strength: about how many blocks longer a route may get to keep out). Each zone belongs to the faction of the player who drew it: only that faction sees it and only its units heed it (other players, allies and enemies do not). Shown on the terrain or blocks under it, saved with the world and synced in multiplayer (the host decides). Unity 6 port: the game's route search and the navigation mesh both weigh it.";

	public const string Sprint = "Sprint";

	public const string SprintInfo = "Research > Sprint (research station, needs Upgrades): bricktrons can sprint, +50% walking and running speed for 5 seconds, then a cooldown of 60 seconds (higher tiers: longer sprint, shorter cooldown; [Sprint] settings). Soldiers sprint by themselves when sent at an enemy from afar, fighters when they run to safety (Retreat), and the selected bricktrons on a key ([Sprint] Key, 7); in multiplayer the host decides. Multiplies with Light Boots and roads; enemies never sprint. A trail of dust shows it.";

	public const string GlobalBuildJob = "GlobalBuildJob";

	public const string GlobalBuildJobInfo = "Placing with the idle group or the repair task selected no longer fails, and a new build task no longer takes over the others. With [Building] CombineBuildTasks (in-game: Settings > Build tasks) every blueprint goes into one build task per team and other build tasks are merged into it.";

	public const string BlockAnchor = "BlockAnchor";

	public const string BlockAnchorInfo = "In build mode X picks which cell of the held block goes where the mouse points (Shift+X the other way round), through all of the block's cells; choosing another block starts again.";

	public const string WoodOverhang = "WoodOverhang";

	public const string WoodOverhangInfo = "Wood blocks and wooden slabs can be built out sideways from other wood (a slab in line with a slab walkway holds): up to 5 blocks may hang into the air from a supported wood block (see [WoodOverhang]).";

	public const string DragRelease = "DragRelease";

	public const string DragReleaseInfo = "A drag build (a row of blocks) stops when the mouse button is no longer held, also when it was let go over the interface or outside the window.";

	public const string Warehouse = "Warehouse";

	public const string WarehouseInfo = "Warehouse in the build menu: a 9 x 6 hall that holds 4500 resources of any kind, workers walk inside, and its brick works turns stored stone into bricks.";

	public const string TaskFlow = "TaskFlow";

	public const string TaskFlowInfo = "Workers start their next task right away, fetch materials from the stockpile that makes the shortest trip to where they are needed, and store a full bag straight after digging, felling or harvesting; a digger that finds nothing to dig right after a dig waits a moment for the next block instead of storing a part-full bag.";

	public const string SystemLog = "SystemLog";

	public const string SystemLogInfo = "With debug mode on (Castle Story Plus settings, or Options > Gameplay), F9 opens a system log window: what every bricktron is doing, problems (errors, warnings, failed bricktron tasks) and the mod's log.";

	public const string DebugMenu = "DebugMenu";

	public const string DebugMenuInfo = "With debug mode on (Castle Story Plus settings, or Options > Gameplay), F8 opens a debug menu (host only): instant build (what is placed is built at once), add energy, spawn builders, heal, drop resources, spawn or kill enemies, move, start or freeze the next invasion wave, change the time between waves, and draw the selected bricktrons' routes (coarse, straightened, walked), and make every hit of your bricktrons critical (100% critrate).";

	public const string Performance = "Performance";

	public const string PerformanceInfo = "With debug mode on (Castle Story Plus settings, or Options > Gameplay), F7 opens a performance window: frame rate, frame times (1% low, p95, p99), garbage collections, graphs of the last frames, what takes the time each frame, the last spikes and a switch for an FPS counter at the top of the screen; frames over 100 ms are logged with what took their time.";

	public const string RenderTuning = "RenderTuning";

	public const string RenderTuningInfo = "More frames per second: trees and terrain outside the screen only cast a shadow when it can land on the screen, and the shadow distance and cascades can be limited below the quality level's own (never raised above them).";

	public const string FrameSavers = "FrameSavers";

	public const string FrameSaversInfo = "Less CPU time per frame: hidden icons over bricktrons and things no longer have their canvas rebuilt every frame, stockpile shelf displays only update when what they hold changes, a worker's resource search that found nothing is not repeated for 2 seconds, bricktrons off the screen are not posed, a unit's animation states are checked against its animator once per update instead of once per state, the animators of decoration (stockpile planks, beacon handles, furnace fires) and the overhead icons' unused test scripts and idle animators no longer run off the screen or at all, a unit standing still does not look up the floor under it every frame, who sees whom is refreshed at most as often as at 60 frames a second, a tunnel task's look for work and the map's reach regions are spread over several ticks, sound objects tell Wwise their position with fewer calls, wards far from the camera (70 blocks) hide their aura, particles, light and shadow and only the 12 nearest lights show (Unity 6 port, [Performance] WardEffects), and when the frame rate drops below 25 the units' AI runs in at most 2 of a frame's catch-up fixed updates ([Performance] AiTicksPerFrame), so a slow frame no longer makes the next one slower. Icons sorted by distance set their sorting order only when it changed. A game signal that nothing has connected to yet no longer keeps two empty lists of its own, so each garbage collection has less to look at. Overhead icons read the camera's position once per frame, and how a unit holds what it carries is remembered instead of looked up every frame. A faction's vision pass puts its bricktrons and buildings in buckets by place, so most tracking groups are settled for a whole bucket at once (the worst frame of the pass was up to 9 ms), and reads their positions once per step. Storage fill animations wait while the storage is off the screen. Mouse picking casts each identical ray once per frame. A task's check whether a worker can store or fetch its things stops once the answer is decided (several ms in one frame per asking worker), and a harvest task counts its goals with a plain loop.";

	public const string QuarryLimit = "QuarryLimit";

	public const string QuarryLimitInfo = "Quarries can dig each resource (stone as bricks, iron, brimstone, coal, blue crystal) until the team has a set amount: small + and - over each resource button.";

	public const string StockpileSpill = "StockpileSpill";

	public const string StockpileSpillInfo = "A demolished or deconstructed stockpile (also the large one), warehouse, workshop or weapon stand drops what it holds on the ground instead of destroying it.";

	public const string RoofItems = "RoofItems";

	public const string RoofItemsInfo = "Logs and other loose items that come to rest on the roof of a mod building (market, research station, smithy, armoury, warehouse) are moved to open ground beside it, where workers can pick them up (#128).";

	public const string EmptyStockpile = "EmptyStockpile";

	public const string EmptyStockpileInfo = "\"Empty stockpile\" on the context wheel of a stockpile, large stockpile or warehouse: it takes nothing new and idle workers carry what it holds to other storages; it stays empty until switched off.";

	public const string QuarryDepth = "QuarryDepth";

	public const string QuarryDepthInfo = "A quarry's depth can be changed at any time, also while it is being dug, with + and - over a depth button in the quarry menu; quarries can go 3 times as deep as before.";

	public const string WorldSearch = "WorldSearch";

	public const string WorldSearchInfo = "Ctrl+F opens a search bar: everything in the world matching the text (bricktrons by name or job, enemies, buildings, blueprints, resources) gets a yellow ring under it; several searches separated by commas.";

	public const string WaveInterval = "WaveInterval";

	public const string WaveIntervalInfo = "A new Invasion world can have its enemy waves come every 5, 10 (default), 15, 20 or 30 minutes, chosen under the difficulty on the new game screen; saved with the world.";

	public const string WaveSettings = "WaveSettings";

	public const string WaveSettingsInfo = "New Invasion worlds: the preset's wave settings as rows on the new game screen and in the lobby (starting workers, knights and archers, the first wave's extra time, the time between waves, the first wave's size, the growth per wave, its multiplier and randomness), each starting at the picked preset's value and typed in a number box (kept in its range, a description on hover); \"Save as preset\" keeps them as a preset of your own. The host chooses, the other players see the host's values. Replaces the \"Waves every\" row of WaveInterval while on.";

	public const string CraftLoopLimit = "CraftLoopLimit";

	public const string CraftLoopLimitInfo = "A workshop's looping queue can loop until a stock limit per product (\"-  20  +\" on every recipe row; click the number to type it): a recipe waits while the stockpiles hold enough of what it makes and starts again when the stock drops.";

	public const string HordeStrength = "HordeStrength";

	public const string HordeStrengthInfo = "Invasion and Conquest: the host's horde strength (0.5x to 3x, 1x = the game's own) scales the enemy waves' (Conquest: the attacks on a player's crystal; not the crystals' defenders) size (up to [HordeStrength] MaxWaveUnits enemies), health and damage; it grows by [Horde] PerPlayerStrength (0 by default) for every player beyond the first; with a strength chosen above 1x a wave comes from two sides (second spawn point, [HordeStrength] Flanking). Host only; the lobby's choice is sent to every player.";

	public const string SpawnDistance = "SpawnDistance";

	public const string SpawnDistanceInfo = "Corruptron waves spawn at least 60 blocks from the nearest block a player has built, when the map has a spawn point that far, and the farther a spawn point is from the players' blocks the likelier it is picked; otherwise a random one as before ([SpawnDistance] MinBlocks).";

	public const string EnemyDigThrough = "EnemyDigThrough";

	public const string EnemyDigThroughInfo = "An enemy wave unit that breaks its way (corruptron, biftron, minitron, magitron) and has had no route to its raid's target for a while (a ramp broken, a cliff, a gap) digs its way there through the ground and breakable blocks, step by step, instead of standing at the cliff for good ([EnemyDigThrough] StuckSeconds).";

	public const string EnemyStuckReset = "EnemyStuckReset";

	public const string EnemyStuckResetInfo = "Failsafe for enemy waves: a wave unit that has not moved more than [EnemyStuckReset] Blocks (15) in [EnemyStuckReset] Minutes (20) outside its raid's target zone is put back at a random enemy spawn point of the map and goes on with its raid from there. One that fought or broke something in the last minute waits for at most 5 minutes more.";

	public const string CraftFinishFix = "CraftFinishFix";

	public const string CraftFinishFixInfo = "A finished order always leaves the workshop's queue: the game removed it by object, and an entry read again from the synced queue was another object, so a queue that did not loop made the same order again and again. It is now matched by recipe id.";

	public const string StuckReset = "StuckReset";

	public const string StuckResetInfo = "Failsafe for a hanging worker: one that has not moved for 10 seconds in a walking task (60 in any other) has its task cancelled and puts down what it carries, then starts afresh ([StuckReset] Seconds, LongSeconds). Also: a worker whose tasks fail four times in a row lets go of them (and is taken off its task when it happens again), a task whose target fell off the map ends, and the settings page has a button that resets all bricktrons. A task that ignores every cancel (a worker stood by a weapon stand for 15 minutes) is dropped by force and the worker's behaviour restarted: after [StuckReset] HardSeconds (30) on a cancelled task, 3 seconds after the reset, and when a player's order waits behind a task that can be interrupted. Free workers standing idle for 30 seconds while their team's tasks have goals nobody is on get what they decide from refreshed (what they can reach, tasks judged unreachable), and are reset if they still stand idle ([IdleWatchdog] Seconds).";

	public const string LoadRelief = "LoadRelief";

	public const string LoadReliefInfo = "Workers do not stand frozen with a load nothing can store: \"store or drop\" stores what has room kind by kind and puts the rest down near the gather point at once; a loaded worker that idles or fails tasks for 20 seconds is sent to do that; a workshop worker whose recipe makes no progress for 90 seconds starts afresh ([LoadRelief] Seconds, RecipeSeconds, DropWalk).";

	public const string QuickNextTask = "QuickNextTask";

	public const string QuickNextTaskInfo = "Workers go on to their next task sooner: the wait after a task is 2 AI ticks instead of 10, after a failed one 10 instead of 30 ([QuickNextTask] TicksAfterTask, TicksAfterFailure).";

	public const string PriorityLevels = "PriorityLevels";

	public const string PriorityLevelsInfo = "Tasks have six priority levels, 0 (locked) to 5 (high), instead of four: two new levels lie half way between low and medium and between medium and high; the task list shows the level as five pips.";

	public const string LargerTasks = "LargerTasks";

	public const string LargerTasksInfo = "Task areas can be dragged 50% larger than the game allows: harvest and base circles and quarries ([LargerTasks] AreaScale), and flatten tasks twice as large ([LargerTasks] FlattenScale).";

	public const string QuarrySpeed = "QuarrySpeed";

	public const string QuarrySpeedInfo = "Bricktrons dig out quarries 30% faster ([QuarrySpeed] Speed): every swing of the pick counts as 1.3 swings, so a block takes fewer swings; the swing itself is not quicker.";

	public const string WallLean = "WallLean";

	public const string WallLeanInfo = "Archers and other ranged fighters on the edge of a wall lean out over it, so they can shoot enemies at the foot of the wall and all along it ([WallLean] Distance).";

	public const string ArcherRetarget = "ArcherRetarget";

	public const string ArcherRetargetInfo = "An archer or other ranged fighter that cannot shoot its target from where it stands (often an enemy behind another one in a crowd) no longer stands aiming and lowering its bow until it is moved: it leaves that target be for a few seconds and shoots the enemy in the line of fire or the nearest one it can hit, and tries the first target again later from the same place. A target the player ordered is kept: the fighter walks towards it until it has a clear shot.";

	public const string IdleLog = "IdleLog";

	public const string IdleLogInfo = "Bricktrons with a job that stand without a task for 15 seconds or more are written to BepInEx/idle.log: how long, where, their job, their last task and why they turned tasks down ([Debug] IdleLogSeconds).";

	public const string LeanCoal = "LeanCoal";

	public const string LeanCoalInfo = "Mining gives 30% less coal on average: each coal from a coal vein dug out or a coal deposit mined is lost with a 30% chance ([LeanCoal] Reduction).";

	public const string RichIron = "RichIron";

	public const string RichIronInfo = "Iron in the ground gives 25% more raw iron on average: iron ore dug out and iron deposits mined ([RichIron] Bonus).";

	public const string CraftRoundRobin = "CraftRoundRobin";

	public const string CraftRoundRobinInfo = "A looping workshop queue with several recipes takes turns: a recipe that has waited 20 seconds for an ingredient no stockpile holds goes to the back, and a recipe whose ingredients are in stock starts instead.";

	public const string BuildPriority = "BuildPriority";

	public const string BuildPriorityInfo = "The context wheel over a blueprint (e.g. a warehouse being built) has a Top priority button: builders work on it before everything else; a yellow ring marks it; saved with the blueprint.";

	public const string BaseJobs = "BaseJobs";

	public const string BaseJobsInfo = "Cleaning up and repairing round the base are two fixed tasks in the task list (a cleanup and a repair zone on the home crystal, as wide as the AutoCleanup / AutoRepair range) with their own priority and crew, instead of chores every idle worker does. Each task follows its switch: the cleanup task is there only while AutoCleanup is on, the repair task only while AutoRepair is on (switched off, the task is taken away). While their switch is on they cannot be deleted; with BaseJobs off they are ordinary zones that can be.";

	public const string UnreachableTasks = "UnreachableTasks";

	public const string UnreachableTasksInfo = "Tasks and things no worker can walk to (blueprints, dig voxels, trees and plants to harvest, repairs, loose items) are marked unreachable: blueprints turn red, the rest get a red ring, and workers try them only when no task before them (10 places further up the list they pick from) can be done, instead of walking there again and again. A mark is only lifted when something is built, removed or dug within 3 blocks.";

	public const string UnreachableThought = "UnreachableThought";

	public const string UnreachableThoughtInfo = "A worker's \"Can't reach my destination\" says what it could not reach and how far it is (\"Can't reach my destination: Log, 12 blocks away\"). Host and single player; multiplayer clients see the plain text.";

	public const string WorkLimit = "WorkLimit";

	public const string WorkLimitInfo = "How many bricktrons work on a task at a time (e.g. a quarry with 4): a Workers at a time button among the task's actions with + and -; All when there is no limit; saved with the task.";

	public const string TaskCrewSize = "TaskCrewSize";

	public const string TaskCrewSizeInfo = "The most bricktrons a task's crew can hold, [Workers] MaxBricktronsPerTask (1 to 31, default 15; the game fixes 8): every task has it as its crew size, so free workers fill a task up to it by themselves; \"Workers at a time\" on a task can lower it. In a multiplayer game the host's choice applies (\"Max bricktrons per task\" in the lobby, shown to every player) (#88, #127).";

	public const string PauseTasks = "PauseTasks";

	public const string PauseTasksInfo = "A task can be paused instead of deleted (pause button next to delete): no bricktron works on it until it is resumed, and it keeps its blueprints and zones; its crew are released and put back when it is resumed; saved with the task.";

	public const string WorkshopPriority = "WorkshopPriority";

	public const string WorkshopPriorityInfo = "A workshop's priority (research station, smithy, furnace...) can be set like a task's in its menu: locked, low, medium or high, picked side by side under the recipes, and at the bottom of the market's, research station's, smithy's and armoury's windows (the game keeps every workshop at high).";

	public const string BaseArea = "BaseArea";

	public const string BaseAreaInfo = "Workers keep their own work to the base (#181): their own searches for material and for storage take nothing no player owns (treasure loot, a neutral chest, loose items) further than [BaseArea] Radius (40) blocks from the home crystal, the gather point and the team's stockpiles (task zones count as base too), and nothing with a living enemy within [BaseArea] EnemyDistance (20) blocks of it outside the base; the idle cleanup leaves items by enemies alone. A worker out of the base area with no player's order is written to BepInEx/idle.log with its task and target. Host only.";

	public const string WorkshopFetchRange = "WorkshopFetchRange";

	public const string WorkshopFetchRangeInfo = "A workshop's workers fetch its ingredients only from stockpiles and loose items within its range (counted from the workshop), instead of anywhere on the map; with nothing in range the workshop waits. Set per workshop under its recipes (\"Fetch within\", - and +, Shift 25 at a time, past 250 no limit); workshops not set use [WorkshopFetchRange] Default (40 blocks). While a workshop is selected, a ring on the ground around it shows its range. The range goes along with \"Copy setup\", with copied areas and blueprints (also the blueprint library), and a workshop built from such a blueprint starts with it.";

	public const string DropGearOnDeath = "DropGearOnDeath";

	public const string DropGearOnDeathInfo = "A dying bricktron drops its gear (weapons, shields, hats, bags) on the ground instead of losing it with the corpse.";

	public const string ArtificerHealing = "ArtificerHealing";

	public const string ArtificerHealingInfo = "Artificers heal the most wounded team mate in attack range with green healing bolts: 10% health per bolt, one at a time, before attacking.";

	public const string Healtron = "Healtron";

	public const string HealtronInfo = "Healtron: a green corruptron that heals its allies. Raids sometimes bring one (15% per corruptron, at most 2 per raid, in invasion from wave 3): every 4 seconds a pulse heals every ally within 6 voxels by 8% of their health, and a green beam heals the most wounded ally within 10 voxels by 5% per second. Its own attacks do only 40% damage ([Healtron]).";

	public const string CriticalHits = "CriticalHits";

	public const string CriticalHitsInfo = "From combat level 3 a sword strike or shot can be a critical hit for double damage (5% at level 3, 10% at 5, 15% at 8, 20% at 10): a red \"2x damage\" rises over the bricktron and its weapon glows red for that hit.";

	public const string BlueCrystalDeposits = "BlueCrystalDeposits";

	public const string BlueCrystalDepositsInfo = "Blue crystal veins in the deep rock of every map (the game leaves them out), so blue crystal can be mined, carried and stored.";

	public const string StockpileTooltip = "StockpileTooltip";

	public const string StockpileTooltipInfo = "Hovering a stockpile or weapon stand shows a list of what it holds next to the mouse: icon, name and count of each resource; a warehouse also shows how full it is in percent. The game's own line of icons and counts above the storage is hidden, as the list shows the same.";

	public const string DarkCrystals = "DarkCrystals";

	public const string DarkCrystalsInfo = "Slain enemies drop dark crystals (5 with a 1 in 3 chance, biftrons 15 with a 1 in 2 chance). The crystal tier of the upgrades costs dark crystals instead of blue crystal, and a giant bricktron costs 50 dark crystals instead of energy.";

	public const string MineShafts = "MineShafts";

	public const string MineShaftsInfo = "Mine shafts: 2 to 4 big lodes of ore in the deep rock of every map, showing on an island's cliff face. A lode holds about 1000 to 1500 blocks of orange crystal, iron, blue crystal (with BlueCrystalDeposits) and coal (with Metallurgy) and no stone, but its blocks take 3 times as long to dig.";

	public const string StrandedItems = "StrandedItems";

	public const string StrandedItemsInfo = "Loose items that come to rest on a workshop, stockpile or other placed building (thrown there when a stockpile is destroyed or a carrier killed, or popped up by the physics), where workers cannot walk to them, are moved to open ground beside it after a few seconds of lying still, also items stuck there in a saved game (host only, #259).";

	public const string StuckEscape = "StuckEscape";

	public const string StuckEscapeInfo = "A bricktron shut in a hole (a pit dug too deep, a closed-off pocket) digs its own way out to the nearest place on its team's routes, also while it keeps trying tasks it cannot reach from there: steps one block up or down at most, terrain only, without drops (needs UnreachableTasks for the route map).";

	public const string RouteOverlay = "RouteOverlay";

	public const string RouteOverlayInfo = "Route overlay: a line along the rest of the route of each selected bricktron, light blue where it walks, amber where it climbs (a ledge, a step down, a ladder) and red while it is stuck (has not moved for 3 s on its way, or digs its way out of a pit). Off until shown with the key ([RouteOverlay] Key, 8) or in the settings ([RouteOverlay] Shown). Only on this computer; the routes are known to the host and single player.";

	public const string Treasure = "Treasure";

	public const string TreasureInfo = "Treasure chests in every new world (3-4 small, 5-7 medium, 8-10 large map), away from the starting points, each in a small castle ruin (TreasureRuins) and guarded by a pack of 2 to 10 beasts (TreasureGuardians; the bigger the pack, the better the loot): Spirestalker (giraffe), Cindermane (lion), Boulderback (gorilla) and Ironhorn (rhino), voxel models over enemy units with their own health, damage and speed. The guards are peaceful until attacked, then the whole pack fights back. Kill them (or lure them away) and walk a bricktron up to the chest to open it (while the guards are near, workers take no work of their own in its ruin): iron ingots, crystals, cogs, purified brimstone, dark crystals, soldier kits, bombs and explosive barrels spill out. Off: new worlds get no chests, no ruins and no guardians, and in a saved world that has them the host takes the guardians away when it loads (the ruins stay, ordinary blocks you can dig). Applies from the next game you start or load; the host's switch decides in multiplayer.";

	public const string TreasureRuins = "TreasureRuins";

	public const string TreasureRuinsInfo = "With Treasure on: each treasure chest of a new world stands in a small castle ruin of stone blocks (worn walls, now and then a tower stump, rubble round it) with no trees near it. Off: the chests stand on open ground (with their guardians when TreasureGuardians is on). Ruins already in a saved world stay. Applies from the next new world; the host's switch decides in multiplayer.";

	public const string TreasureGuardians = "TreasureGuardians";

	public const string TreasureGuardiansInfo = "With Treasure on: each treasure chest of a new world is guarded by a pack of 2 to 10 beasts that must be killed or lured away before the chest opens. Off: no guardians (and no corruptrons) are put at the chests or ruins, the chests open as soon as a bricktron walks up to them, and in a saved world the host takes the guardians it has away when it loads. Applies from the next game you start or load; the host's switch decides in multiplayer.";

	public const string GuardianSounds = "GuardianSounds";

	public const string GuardianSoundsInfo = "The treasure guardians make sounds, positioned in the world and quieter with distance: an idle call now and then, a roar when a player's unit comes near or it is provoked, footsteps that fit its size and gait, attack and hit sounds and a death sound, played next to the game's own sound with the game's volume and mute ([Treasure.Sounds] Volume). The mod ships no sound files for now: put WAV files in BepInEx/plugins/CastleStoryPlus/Assets/Sounds/Guardians (<Guardian>_<event>_<n>.wav) and they are played; without them the guardians are silent.";

	public const string RandomWorld = "RandomWorld";

	public const string RandomWorldInfo = "A \"Random World\" map in the new game list, made from a seed with noise: choose archipelago, continent or highlands, small to large, forest, winter or desert, how many trees, boulders, surface and deep ore, and a seed (UUID) on the new game screen, and the map's picture shows the world. Floating islands joined by grass routes (land bridges over the sky), with forests, plants, boulders, iron and pyrite, starting points, neutral crystals and corruptron spawn points (all gamemodes).";

	public const string OreMine = "OreMine";

	public const string OreMineInfo = "Ore mine (new task menu, harvest tasks, after Brimstone): placed and sized like a harvest task (a sphere), its bricktrons dig only the ore they can get at in it (orange crystal, iron, blue crystal, coal touching a tunnel, quarry wall or cave), following a vein into the rock, no stone. Unmodded players see a harvest task that harvests nothing.";

	public const string WorkshopSetup = "WorkshopSetup";

	public const string WorkshopSetupInfo = "\"Copy setup\" and \"Paste setup\" in a workshop's menu: copies its queue, looping, stock limits and fetch range to another workshop of the same kind (only the recipes it can make).";

	public const string Metallurgy = "Metallurgy";

	public const string MetallurgyInfo = "Coal (mined from veins in the deep rock of every map, or burnt from logs in the furnace) and steel (iron and coal at the forge), used by the steel tier of the upgrades. The furnace burns coal as well as orange crystal, coal first.";

	public const string Upgrades = "Upgrades";

	public const string UpgradesInfo = "Smithy, armoury and research station buildings (build menu, crafting): research weapon and armour upgrades in three tiers (iron, steel, crystal), and colony upgrades for dark crystals (more bricktrons, work speed, storage room (+33% per tier, stockpiles stack up to 4 layers high), cheaper bricktrons, walking speed, firefly energy, giant bricktrons, time between waves, more yield from digging and mining), for the whole team. Researched tiers show on the soldiers' gear, and soldiers wear the researched chainmail, gambeson, plate, great helm and heater shield. Starting a research reserves its whole cost from the stockpiles at once and locks that upgrade at the team's other stations until it is finished or cancelled. Workers walk inside. A stockpile only piles as high as there is room over it, and nothing can be built where its goods stand.";

	public const string SteamRelay = "SteamRelay";

	public const string SteamRelayInfo = "Unity 6 port: multiplayer over the internet through Steam without opening a port. A hosted game is listed in the online list at once (the game waited for Castle Story's NAT server, which is gone), the list shows games from all regions, and joining one (from the list or a friend's invitation) connects over Steam's peer-to-peer networking through Valve's relays. LAN games and typed-in addresses connect directly.";

	public const string HiddenDeliveries = "HiddenDeliveries";

	public const string HiddenDeliveriesInfo = "Unity 6 port, multiplayer: material delivered to a blueprint the other player's game does not have (an ally's blueprint, which only its own faction is sent) is hidden there, as it is in the blueprint, instead of lying in a heap that cannot be picked up.";

	public const string AllyWorkerIcons = "AllyWorkerIcons";

	public const string AllyWorkerIconsInfo = "Multiplayer: an ally's bricktron on a task shows no task icon in your game instead of an error on every refresh (its task's beacon is only sent to its own faction). The error broke off the network update of what the bricktron carried, so material delivered to the ally's buildings lay on the ground in your game.";

	public const string AllyFogLight = "AllyFogLight";

	public const string AllyFogLightInfo = "Multiplayer: in the fog of war the ground around a teammate's lantern wards and bricktrons is lit for every player of the team, not only for the player who owns them. A client's game left out what the host spawned before its faction had arrived, and nothing looked again when a team changed.";

	public const string SavedTeams = "SavedTeams";

	public const string SavedTeamsInfo = "Multiplayer: a save remembers which players were on the same team; in the lobby of a loaded save every player is put in the team their faction had, so allies no longer start as enemies whose turrets and bricktrons fight (the game saves no teams and put each player in a new one). Host only.";

	public const string SharedPause = "SharedPause";

	public const string SharedPauseInfo = "A pause every player shares in multiplayer, which the game does not allow. The key [SharedPause] Key (Pause) or /pause in the chat toggles it; the host decides (its own request always counts, a client's only if the host sets [Multiplayer] ClientsCanPause) and tells everyone, and the chat says who paused. All players need the same release.";

	public const string MaxPlayers = "MaxPlayers";

	public const string MaxPlayersInfo = "Unity 6 port, multiplayer: up to 8 players in a hosted game (the game: 4, and at 4 its lobby left the online list); [Multiplayer] MaxPlayers, the host's setting applies. The map still decides how many factions there are; extra players share them.";

	public const string WorkSpotReserve = "WorkSpotReserve";

	public const string WorkSpotReserveInfo = "Workshop blueprints (forge, workbench, lab, smithy, armoury, market, research station) also claim the spot their worker stands on, which the finished building claims: a blueprint placed there before was blocked for good once the workshop was done.";

	public const string MenuTextFields = "MenuTextFields";

	public const string MenuTextFieldsInfo = "Unity 6 port: text boxes in the game's menus (the lobby's player name, ...) take what was typed on Enter or when left; the port's menus had lost that link, so the name could not be changed. What a player is typing in the lobby's name box is kept when the player list changes (another player's name, faction or team), so several players can rename themselves at once.";

	public const string LobbyStart = "LobbyStart";

	public const string LobbyStartInfo = "Unity 6 port, multiplayer: once the host has pressed start, a client's \"not ready\" (pressed as the loading screen came up) is kept ready, the lobby's \"everyone not ready\" waits, a player joining in that moment is turned away and one leaving no longer holds up the others; host and clients sat at 0 % loaded for good before.";

	public const string CheatGuard = "CheatGuard";

	public const string CheatGuardInfo = "Multiplayer: no debug cheats unless the host allows them (\"Cheats\" in the lobby, off by default; the choice is sent to every player). While they are off the host refuses other players' spawn commands and every instant build or demolition, and the debug menu and the developer API refuse their cheats (energy, bricktrons, resources, enemies, waves, time of day, instant build, fog of war, x-ray, critical hits) on every player. Single player is not affected.";

	public const string HordeLobby = "HordeLobby";

	public const string HordeLobbyInfo = "Game settings, chosen by the host in the lobby and sent to every player, in two groups shown only where they do something: Game (crystals together, separate colours, shared storage and weapon racks, army size) and Enemies (horde strength 0.5x to 3x, more per player 0% to 100%, typed in a number box); every row explains itself on hover; single player uses [Horde] in the config.";

	public const string ArmySize = "ArmySize";

	public const string ArmySizeInfo = "New Invasion and Conquest worlds can have double or triple armies (\"Army size\" in the game settings of the new game screen and the lobby): every player's starting bricktrons and the base bricktron limit times 2 or 3 (the Housing research adds its bonus on top, unchanged), and in Invasion every wave has that many times the enemies too, on top of the horde strength. The host chooses, the other players see it; a saved world keeps its sizes.";

	public const string WorldSettings = "WorldSettings";

	public const string WorldSettingsInfo = "The game settings (crystals together, separate colours, shared storage, horde strength and its growth per player) are kept with the save: the host's settings in force when the game is saved are written beside it (castlestoryplus_settings.json), and when the host or a single player picks that save they are the settings of the game, shown in the lobby or on the load screen, until a setting is changed (then the shown values are kept as the host's own and the change is made on them). A save made before has no file and loads with the host's settings as they are.";

	public const string GameChat = "GameChat";

	public const string GameChatInfo = "Multiplayer: chat messages in a game go away after [Multiplayer] ChatFadeSeconds (12; 0: they stay) and show again while the chat is open for typing; [Multiplayer] Chat = false switches the chat box in a game off (the lobby's chat stays).";

	public const string DesyncProtection = "DesyncProtection";

	public const string DesyncProtectionInfo = "Unity 6 port, multiplayer: the players' worlds (terrain and placed blocks) are compared every [Multiplayer] DesyncCheckSeconds. Where they differ twice in a row, the majority's world is taken (the host's when the vote is even) and the others are corrected; the chat says so. Each peer works out by itself what falls when a structure loses its support, so the worlds could drift apart and stay apart.";

	public const string CrystalsTogether = "CrystalsTogether";

	public const string CrystalsTogetherInfo = "Allied players with a colour each (co-op Invasion, Conquest COOP, 2 against 2): with \"crystals together\" on (the host's choice in the lobby, [Horde] CrystalsTogether), the starting crystals of a team's factions, their bricktrons and gather points are placed in a ring four voxels around the team's first, on free ground at about the same height, so the friends build one castle; different teams stay apart. A wave aims at a random crystal as before. Single player and the setting off: as the game does.";

	public const string SeparateColours = "SeparateColours";

	public const string SeparateColoursInfo = "Co-op Invasion: every player gets a colour of their own (own bricktrons and crystal) in one allied team, instead of the game's one colour for everyone (the host's choice in the lobby, [Horde] SeparateColours, off by default; four colours, so a fifth player shares one). The starting crystals then always stand together (a row, a triangle or a square). A saved game with several colours loads with them. Single player and other game modes: as the game does.";

	public const string LastCrystalStanding = "LastCrystalStanding";

	public const string LastCrystalStandingInfo = "Invasion with several players: the allies lose together when the last player's crystal falls, not when the first one does (the game ended it for a player as soon as their own or the first team's crystal exploded), and a wave targets a random standing crystal of any player, not the host's only. Single player: as the game does.";

	public const string SharedBuildings = "SharedBuildings";

	public const string SharedBuildingsInfo = "Co-op, allies that are separate factions: with the host's \"shared buildings\" setting on, every allied player sees the others' blueprints (build and deconstruction orders) and their progress, as their own; the game sends a blueprint to its own faction only. Pylons power the buildings of every allied player and a building takes power from any ally's pylon (the game linked a faction's own only). Crystals stay each player's own. Off: as the game.";

	public const string SharedStorage = "SharedStorage";

	public const string SharedStorageInfo = "Co-op, allies that are separate factions: with the host's \"shared storage\" setting on, bricktrons use an allied player's stockpiles and weapon racks as their own (take material, store goods, equip and store gear), and the stock counters, build menu and shortage lists add up the allies' stock; each player can switch \"Share my storage\" off in the in-game settings sidebar. Off: as the game. (The game's co-op presets put all players in one faction, which shares already.)";

	public const string HostSettings = "HostSettings";

	public const string HostSettingsInfo = "Multiplayer: every player plays by the host's game settings and feature switches, sent when a player joins and whenever the host changes one; a client's own config file is not changed and its values are back when it leaves. Graphics, sounds, keys, windows, camera, debug and performance settings stay each player's own.";

	public const string TeamBodies = "TeamBodies";

	public const string TeamBodiesInfo = "Whose bricktrons are whose, the bricktrons kept yellow: the scarf in the team colour, a cloth band round the head ([TeamBodies] Band; hidden under a helmet) in the same colour. Tinted bodies are optional ([TeamBodies] Bodies, off).";

	public const string OwnerTint = "OwnerTint";

	public const string OwnerTintInfo = "Stockpiles, warehouses, weapon racks and workshops carry a small banner in their owner's colour, so with several players everyone sees whose is whose ([OwnerTint] Banner); tinting their wood is optional ([OwnerTint] TintWood, Strength).";

	public const string SmartDistribution = "SmartDistribution";

	public const string SmartDistributionInfo = "Smart work sharing, off by default ([Workers] ScarcityBoost): a resource the team has none of goes up 2 priority steps, one it has little of (under [Workers] ScarceBelow, 10) 1 step, on top of the player's priority (0 stays never), so the workers start a bit of everything that is short instead of sticking to one resource. A resource with a target goes by its target instead.";

	public const string RackSorting = "RackSorting";

	public const string RackSortingInfo = "Gear goes to the weapon stand that already holds the same class, so one stand is filled with one class before the next is started ([Storage] RackSameClassFirst).";

	public const string NearConsumer = "NearConsumer";

	public const string NearConsumerInfo = "Experimental, off unless [Storage] NearConsumer is set: a stockpile near a workshop that uses a resource is preferred for storing that resource (iron and fuel by the furnace, planks by the workbenches; [Storage] NearConsumerRadius).";

	public const string LeaveGameGuard = "LeaveGameGuard";

	public const string LeaveGameGuardInfo = "Leaving a game (back to the menu, or quitting) no longer crashes after a long co-op game: from the leaving until the next level is ready, game logic that would run on destroyed objects (unhover and unselect of icons, task beacons, crew resets, bricktron recovery and their network transactions) is skipped.";

	public const string SessionLogs = "SessionLogs";

	public const string SessionLogsInfo = "Every session keeps its logs in a folder of its own, BepInEx/logs/<start date and time>/ (LogOutput.log, the game's brix.log, Unity's Player.log and crash reports, the worker trace), so the logs of a crash are still there after the game is started again; the newest [Logs] KeepSessions (30) are kept.";

	public const string SignalLeakLog = "SignalLeakLog";

	public const string SignalLeakLogInfo = "Diagnostics: a game signal that gets too many connections (the game's \"Signal.Connect: connection overflow\") has the place it is connected from written to the log, at its first overflow and as it grows, so a leak names its source.";

	public const string ResourceTargets = "ResourceTargets";

	public const string ResourceTargetsInfo = "Resource targets in the \"Priorities\" window: a minimum and a maximum stock per resource; the priority the workers go by follows from the stock against the target, a task is weighed by what it mostly yields, workshops queue what is short (\"Auto\" per resource, an \"Auto queue\" switch per workshop) and a small harvest task is set up near the base for a resource under its minimum. A team without targets is as in the game; a new game starts with none unless [ResourcePriority] StartTargets lists some.";
}
