using CastleStoryPlus.Core;

namespace CastleStoryPlus.Invasion;

// Co-op Invasion: the allies lose together, when the last player's crystal falls, not when the first one does. The game
// connects PlayerLost (invasion.lua) to the explosion of the local player's crystal and of fy_Crystal:GetFirst() (any
// team's, clientside.lua), so one destroyed crystal ended the game for a player while a friend still held out, and with
// "crystals together" the friends stand or fall by a few voxels. Here PlayerLost does nothing while some player's crystal
// is still standing, and the invasion's update starts the defeat once none is left (a player whose own crystal fell
// earlier gets it too: no explosion hook of the last crystal reaches them).
//
// Each peer judges by the crystals it sees (they are synced objects), as the game's own defeat is judged on every peer.
// Single player: one crystal, so as the game does.
[Feature(Features.LastCrystalStanding, Features.LastCrystalStandingInfo)]
internal static class LastCrystalStanding
{
	private const string File = "Gamemodes/invasion/invasion.lua";

	private static void Enable()
	{
		LuaInjection.AddPatch(Features.LastCrystalStanding, File, "function PlayerLost(...)\n", LuaInjection.Mode.InsertBefore,
			"---Castle Story Plus (LastCrystalStanding): whether a player's crystal other than the one exploding still stands\n"
			+ "function cspCrystalStanding(exploding)\n"
			+ "    for _, crystal in pairs(fy_Crystal:GetAll()) do\n"
			+ "        if crystal ~= exploding and not IsNilOrReleased(crystal) and crystal.faction ~= nil and crystal.faction:HasOwner() and (crystal.hp or 1) > 0 then\n"
			+ "            return true\n"
			+ "        end\n"
			+ "    end\n"
			+ "    return false\n"
			+ "end\n"
			+ "cspSawCrystal = false\n"
			+ "cspDefeatStarted = false\n\n");
		LuaInjection.AddPatch(Features.LastCrystalStanding, File, "function PlayerLost(...)\n", LuaInjection.Mode.InsertAfter,
			"    ---Castle Story Plus (LastCrystalStanding): an ally's crystal still stands, the game goes on\n"
			+ "    local cspArgs = {...}\n"
			+ "    if cspCrystalStanding(cspArgs[1]) then\n"
			+ "        return\n"
			+ "    end\n"
			+ "    if cspDefeatStarted then\n"
			+ "        return\n"
			+ "    end\n"
			+ "    cspDefeatStarted = true\n");
		LuaInjection.AddPatch(Features.LastCrystalStanding, File, "    -- Calls gameover, need to be coroutined\n    if (gameOverDelay.running and gameOverDelay:Check()) then\n", LuaInjection.Mode.InsertBefore,
			"    ---Castle Story Plus (LastCrystalStanding): the last player's crystal is gone (also for a player whose\n"
			+ "    ---own crystal fell earlier and who has no hook on the last one)\n"
			+ "    if not cspDefeatStarted then\n"
			+ "        if cspCrystalStanding(nil) then\n"
			+ "            cspSawCrystal = true\n"
			+ "        elseif cspSawCrystal and fy_User.localUser.alliedFaction ~= Faction.spectator then\n"
			+ "            cspDefeatStarted = true\n"
			+ "            gameOverDelay:Start()\n"
			+ "        end\n"
			+ "    end\n\n");
		Plugin.Log.LogInfo("LastCrystalStanding: the allies lose when the last player's crystal falls");
	}
}
