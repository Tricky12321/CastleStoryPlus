using CastleStoryPlus.Core;

namespace CastleStoryPlus.Invasion;

// "The players' faction" is Faction.defaultAllied, which is the local player's faction: on the host, the host's. With
// several players in colours of their own that was the host's crystals only, so waves marched on the host alone and, once
// the host's crystal fell, no wave was spawned at all while the allies played on. The target is now a random standing
// crystal of any player (a faction with an owner and hit points left, as Conquest's raids pick theirs), and "no crystal"
// means none of them is standing. Single player: the one crystal, as before. A crystal is never left out for lack of an
// owner (the owners of a loaded game may not be known yet): with no owned crystal standing, the local faction's standing
// crystals are the targets, as the game had them.
[Feature(Features.LastCrystalStanding, Features.LastCrystalStandingInfo)]
internal static class WaveTargets
{
	private static void Enable()
	{
		LuaInjection.AddPatch(Features.LastCrystalStanding, "Gamemodes/invasion/invasion.lua", "        local crystals = fy_Crystal:GetAllOfFaction(Faction.defaultAllied)\n", LuaInjection.Mode.Replace,
			"        ---Castle Story Plus (LastCrystalStanding): any player's standing crystal is a target, not only the local (host's) faction's\n"
			+ "        local crystals = {}\n"
			+ "        for _, cspCrystal in pairs(fy_Crystal:GetAll()) do\n"
			+ "            if not IsNilOrReleased(cspCrystal) and cspCrystal.faction ~= nil and cspCrystal.faction:HasOwner() and (cspCrystal.hp or 1) > 0 then\n"
			+ "                table.insert(crystals, cspCrystal)\n"
			+ "            end\n"
			+ "        end\n"
			+ "        ---No player's crystal found that way (owners not known yet after a load): the game's own choice, the local faction's\n"
			+ "        if #crystals == 0 then\n"
			+ "            for _, cspCrystal in pairs(fy_Crystal:GetAllOfFaction(Faction.defaultAllied) or {}) do\n"
			+ "                if not IsNilOrReleased(cspCrystal) and (cspCrystal.hp or 1) > 0 then\n"
			+ "                    table.insert(crystals, cspCrystal)\n"
			+ "                end\n"
			+ "            end\n"
			+ "        end\n");
	}
}
