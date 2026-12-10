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
