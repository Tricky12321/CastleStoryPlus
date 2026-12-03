using CastleStoryPlus.Core;

namespace CastleStoryPlus.Memory;

// Invasion: a wave aims its raid at a random crystal of the players' faction. With none left (the base overrun, the
// game lost but left running) the gamemode's DoWaveSpawns made the raid, then threw on the missing crystal before the
// next wave's timer was started, so it ran again on every slow update: about one empty enemy raid (with its beacon,
// timers and overhead) a second, kept in the save. A save left like that for a while held some 900 raids, and the
// game ran at a tenth of its frame rate. Without a crystal no wave is spawned; the timer goes on as usual.
//
// "The players' faction" is Faction.defaultAllied, which is the local player's faction: on the host, the host's. With
// several players in colours of their own that was the host's crystals only, so waves marched on the host alone and, once
// the host's crystal fell, no wave was spawned at all while the allies played on. The target is now a random standing
// crystal of any player (a faction with an owner and hit points left, as Conquest's raids pick theirs), and "no crystal"
// means none of them is standing. Single player: the one crystal, as before.
[Feature(Features.GameLeakFixes, Features.GameLeakFixesInfo)]
internal static class WaveWithoutCrystal
{
	private static void Enable()
	{
		LuaInjection.AddPatch(Features.GameLeakFixes, "Gamemodes/invasion/invasion.lua", "        local crystals = fy_Crystal:GetAllOfFaction(Faction.defaultAllied)\n", LuaInjection.Mode.Replace,
			"        ---Castle Story Plus (GameLeakFixes): any player's standing crystal is a target, not only the local (host's) faction's\n"
			+ "        local crystals = {}\n"
			+ "        for _, cspCrystal in pairs(fy_Crystal:GetAll()) do\n"
			+ "            if not IsNilOrReleased(cspCrystal) and cspCrystal.faction ~= nil and cspCrystal.faction:HasOwner() and cspCrystal.hp > 0 then\n"
			+ "                table.insert(crystals, cspCrystal)\n"
			+ "            end\n"
			+ "        end\n");
		LuaInjection.AddPatch(Features.GameLeakFixes, "Gamemodes/invasion/invasion.lua", "        local crystal = crystals[ math.random(#crystals)]\n", LuaInjection.Mode.InsertAfter,
			"        ---Castle Story Plus (GameLeakFixes): none of the players' crystals stands, no wave (it made a raid and threw, every slow update)\n"
			+ "        if crystal == nil then\n"
			+ "            return\n"
			+ "        end\n");
	}
}
