# Configuration

The first start creates `BepInEx/config/com.tricky12321.castlestoryplus.cfg`. Edit it while the game is closed, or use the in-game settings window: **Settings > Castle Story Plus settings**. Changes there are written to the config file at once; `[Features]` switches apply after a restart.

| Setting | Default | Meaning |
|---|---|---|
| `[Features]` | | one `true`/`false` switch per feature (see [Features](Features.md)) |
| `[Economy] EnergyMultiplier` | `1.3` | energy per brewed firefly, relative to the blue crystal it costs |
| `[Saving] AutosaveMinutes` | `2` | minutes of play between autosaves, `0` = off |
| `[Building] MoveStructureKey`, `CopyKey`, `PasteKey` | M, Ctrl+C, Ctrl+V | keys for moving buildings and copy/paste |
| `[RouteOverlay] Shown`, `Key` | off, 8 | the route overlay of the selected bricktrons, and the key that shows and hides it |
| `[Building] DemolishKey` | Delete | hold it and click one of your buildings to have it demolished (again to cancel) |
| `[EnemyStuckReset] Blocks`, `Minutes` | `15`, `20` | an enemy wave unit that has not moved more than Blocks in Minutes (outside its raid's target zone) is put back at a random enemy spawn point; Minutes `0` = never (host's settings in multiplayer) |
| `[EnemyDigThrough] StuckSeconds` | `15` | seconds an enemy wave unit with no route to its raid's target may come no closer before it digs its way there |
| `[Fear] Trigger`, `Distance`, `Shelter`, `Fallback`, `CalmSeconds` | Near, 10, Crystal, Fight, 8 | fear of unarmed workers (`WorkerFear`): what scares them, where they run to, what they do with no way to safety and how long until they go back to work |
| `[Debug] DebugMode` | off | opens the debug windows (F7, F8, F9) |
| `[Debug] XRayKey` | F6 | turns the semi x-ray on and off, also without debug mode |

**Debug mode** can be switched in the settings window or with the **Enable debug mode** checkbox in the game's Options > Gameplay (title screen and in game); it applies at once. The X-ray key does not work while placing blocks (X places a block by its next cell there), in a menu or while typing.

Call to arms settings (soldiers per class) are stored in the game's own player preferences. Rally points are set in-game and last for the current map.

The full list of `[Features]` switches, and the settings that belong to each feature, are in [Features](Features.md).

## Multiplayer: the host's settings

In a multiplayer game the game's settings are the host's for every player. A client asks the host for them when it joins (a host that answers says so in its edition message; the answer is network message 221, cut into pieces of a packet each), and the host sends them again whenever one changes while the game runs. The client uses them in memory only:

- its config file is never written with the host's values (a personal setting changed meanwhile is still saved);
- its own values are back as soon as it leaves, for single player and the games it hosts;
- a feature the host has off is switched off for the game, one the host has on is switched on;
- the settings pages show such a value as "set by the host", not editable; a value changed by other means is put back to the host's.

A host of an older version of the mod sends nothing: the client then plays by its own file, as before.

**Which settings are the game's.** Everything, except what is listed as the player's own (`CastleStoryPlus/Multiplayer/Logic/SettingScope.cs`); a new section or feature nobody listed follows the host.

| The player's own | What |
|---|---|
| Whole sections | graphics and rendering: `Display`, `Graphics`, `RenderTuning`, `OwnerTint`, `TeamBodies`, `WardAnimations`, `WardRange`; this machine's frame rate, loading and start: `Performance`, `Loading`, `Startup`, `LuaUi`; camera, keys and selections: `Camera`, `GameSpeed`; windows, lists and overlays: `Menus`, `Minimap`, `BaseRanges`, `BuildShortage`, `ResourceList`, `ResourcePriority`, `RouteOverlay`, `UnreachableTasks`, `Crafting`; debug and logs: `Debug`, `Logs`; `Saving`, `Updates`, `RandomWorld`, `Crystal` (each player's own "Auto spawn bricktrons"); every section ending in `.Sounds` |
| By name, in any section | keys (a value of a key's type, or named `...Key`, `...Keys`, `Modifier`) and sounds (`...Volume`, `Sound`, `...Sounds`) |
| Single values | `[Multiplayer] Chat`, `ChatFadeSeconds`; `[Market] FavouriteTrades`, `RecentTrades`; `[NoGoZones] AlwaysShow`; `[RangedReposition] MovedTo5`; `[Horde] DefaultsMovedToGame`, `[Workers] ScarcityBoostMovedToOff`, `[ResourcePriority] StartTargetsMovedToNone` |
| `[Features]` switches | menus, start, saving and updates (`SaveAndLeave`, `FastQuit`, `ContinueButton`, `CsMenus`, `PlusLogo`, `FastStartup`, `UpdateCheck`, `AutoSave`, `FastSave`, `LauncherOptions`, `MenuTextFields`, `LobbyStart`, `Achievements`); loading, memory and frame rate (`FasterLoading`, `GameLeakFixes`, `LuaHeapShrink`, `LuaStackShrink`, `RenderTuning`, `FrameSavers`); input, camera and selections (`FocusInputGuard`, `CameraMouseGuard`, `Eyedropper`, `SpeedKeys`, `CameraZoomOut`, `DragRelease`, `EditorCameraSave`); what the player sees and hears (`RespawnStatus`, `ResourceList`, `EnergyHint`, `MinimapTerrain`, `MinimapZoom`, `WardRangeFade`, `WardAnimations`, `WaveWarning`, `ItemHint`, `BuildShortage`, `BuildNeeds`, `BuildBlocked`, `WorldSearch`, `StockpileTooltip`, `RouteOverlay`, `GuardianSounds`, `GameChat`, `OwnerTint`, `TeamBodies`, `BlueprintsVisible`, `DeconstructColour`); debug (`SystemLog`, `DebugMenu`, `Performance`, `IdleLog`, `SessionLogs`, `SignalLeakLog`); leaving a game (`LeaveGameGuard`); `SteamRelay` |

Everything else is the game's: `[Economy]`, `[Progression]`, `[GiantBricktron]`, `[Horde]`, `[Market]`, `[Pathfinding]`, `[Workers]`, `[Storage]`, the worker, combat, weather and world rules, and every other `[Features]` switch.

A value a feature reads only once when the game starts follows the host from the next start of that feature, not in the running session.
