using CastleStoryPlus.Core;
using CastleStoryPlus.Horde;
using Brix.Engine;
using MoonSharp.Interpreter;
using UnityEngine;

namespace CastleStoryPlus.Invasion;

// Invasion with several teams (co-op allies): with the host's "crystals together" setting on (HordeSettings), every
// team's starting crystal, and the bricktrons and gather point that go with it, are placed in a ring of a few voxels
// around the first team's, so the friends build one castle. The game puts every team's crystal on the map's first
// starting point; here the second team and on are moved a few voxels to the side, onto free ground at about the same height.
//
// Where it runs: the invasion script's _InitInvasion, which the game calls only on the host (serverside.lua, once, at
// the start of a new game; a save already holds the crystals). The crystals and bricktrons it makes are the host's
// objects, sent to the clients like any others, so no other peer works the spot out: the host's choice is what everyone
// gets, and the setting is read on the host only. Single player and the setting off: the script is untouched in effect
// (the spot given back is the starting point itself). A wave's target is a random standing player crystal
// (WaveWithoutCrystal), which are all within a few voxels now. With separate colours (SeparateColours) the ring is always on.
[Feature(Features.CrystalsTogether, Features.CrystalsTogetherInfo)]
internal static class CrystalsTogether
{
	// Whole voxels above and below the starting point searched for the ground to stand on.
	private const int Search = 4;

	// The most a spot's ground may be higher or lower than the first crystal's.
	private const int MaxStep = 2;

	// Voxels of free air a crystal needs above its ground.
	private const int Headroom = 3;

	private static void Enable()
	{
		// CastleStoryPlus.TogetherSpot(x, y, z, team, teams): the position (x, y, z) of team number team (0: the first)
		// among teams, given the first team's starting point.
		LuaInjection.AddFunction("TogetherSpot", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			float x = (float)args[0].Number;
			float y = (float)args[1].Number;
			float z = (float)args[2].Number;
			int team = (int)args[3].Number;
			int teams = (int)args[4].Number;
			// Separate colours (every faction's crystal is made on the first starting point) force the ring on.
			if (SeparateColoursRules.CrystalsTogether(HordeSettings.CurrentCrystalsTogether, SeparateColours.ActiveNow) && team > 0 && teams > 1)
			{
				if (Place(team, teams, ref x, ref y, ref z))
				{
					Plugin.Log.LogInfo("CrystalsTogether: team " + (team + 1) + " of " + teams + " starts at " + Mathf.RoundToInt(x) + "," + Mathf.RoundToInt(y) + "," + Mathf.RoundToInt(z));
				}
				else
				{
					Plugin.Log.LogError("CrystalsTogether: no free ground for team " + (team + 1) + " of " + teams + ", its crystal stands on the first one's point");
				}
			}
			return DynValue.NewTuple(DynValue.NewNumber(x), DynValue.NewNumber(y), DynValue.NewNumber(z));
		});
		LuaInjection.AddPatch(Features.CrystalsTogether, "Gamemodes/invasion/invasion.lua", "local spawnPoints = Markers.GetGroup(\"Player Starting Point\")\n", LuaInjection.Mode.InsertAfter,
			"  ---Castle Story Plus (CrystalsTogether): how many teams start here, to put their crystals around the first one\n"
			+ "  local cspTeam, cspTeams = 0, 0\n"
			+ "  for _, cspFaction in pairs(factions) do\n"
			+ "    if cspFaction:HasOwner() then\n"
			+ "      cspTeams = cspTeams + 1\n"
			+ "    end\n"
			+ "  end\n");
		LuaInjection.AddPatch(Features.CrystalsTogether, "Gamemodes/invasion/invasion.lua", "local spawnPoint = spawnPoints[1] --math.random(#spawnPoints)\n", LuaInjection.Mode.InsertAfter,
			"        ---Castle Story Plus (CrystalsTogether): the second team and on start beside the first (the crystal, the\n"
			+ "        ---gather point and the bricktrons all use spawnPoint.position)\n"
			+ "        if cspTeam > 0 and CastleStoryPlus.TogetherSpot ~= nil then\n"
			+ "          local cspX, cspY, cspZ = CastleStoryPlus.TogetherSpot(spawnPoint.position.x, spawnPoint.position.y, spawnPoint.position.z, cspTeam, cspTeams)\n"
			+ "          spawnPoint = { position = Vector3.New(cspX, cspY, cspZ) }\n"
			+ "        end\n"
			+ "        cspTeam = cspTeam + 1\n");
	}

	// Moves (x, y, z) to team's spot in the ring around it, when the ground there is usable (false: left as it was).
	private static bool Place(int team, int teams, ref float x, ref float y, ref float z)
	{
		try
		{
			int baseX = Mathf.FloorToInt(x);
			int baseY = Mathf.FloorToInt(y);
			int baseZ = Mathf.FloorToInt(z);
			// The ground the first crystal stands on; the others are put at about that height. Whatever convention the
			// starting point's height follows (the ground voxel or the one above it), only the difference is used.
			int? first = CrystalRingRules.PickLevel(Levels(baseX, baseY, baseZ), baseY, Search);
			if (first == null)
			{
				return false;
			}
			for (int extra = 0; extra <= CrystalRingRules.MaxExtraRadius; extra++)
			{
				CrystalRingRules.Offset(team, teams, CrystalRingRules.Radius + extra, out int dx, out int dz);
				int? level = CrystalRingRules.PickLevel(Levels(baseX + dx, baseY, baseZ + dz), first.Value, MaxStep);
				if (level != null)
				{
					x += dx;
					z += dz;
					y += level.Value - first.Value;
					return true;
				}
			}
		}
		catch (System.Exception ex)
		{
			// The terrain cannot be read this early: the team starts on the first one's point as the game does.
			Plugin.Log.LogWarning("CrystalsTogether: no spot for team " + (team + 1) + ": " + ex.Message);
		}
		return false;
	}

	// The levels (y) in a column, within Search of centreY, that can be stood on: free air for Headroom voxels with
	// something solid (ground or a block) under it.
	private static int[] Levels(int x, int centreY, int z)
	{
		System.Collections.Generic.List<int> levels = new System.Collections.Generic.List<int>();
		for (int y = centreY + Search; y >= centreY - Search; y--)
		{
			bool free = true;
			for (int up = 0; up < Headroom && free; up++)
			{
				free = Voxel.IsEmpty(new XYZ(x, y + up, z));
			}
			if (free && !Voxel.IsEmpty(new XYZ(x, y - 1, z)))
			{
				levels.Add(y);
			}
		}
		return levels.ToArray();
	}
}
