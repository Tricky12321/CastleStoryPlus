using System;
using Brix.Engine;
using Brix.Game.AI;
using Brix.Game.AI.KnowledgeSpace;
using Brix.Game.Components.Volumes;
using Brix.Legacy;
using CastleStoryPlus.Core;
using HarmonyLib;

namespace CastleStoryPlus.Pathfinding;

// Bricktrons walk through each other. A bricktron standing in a voxel blocked every other bricktron's path through
// it, unless the path search happened to allow passing through allies, so workers waited for, or walked around, each
// other in doorways, on stairs and on narrow walls, and a path failed when another worker stood in the way. Allies
// (own and allied factions) now never block each other; enemies still do.
[Feature(Features.PassThroughAllies, Features.PassThroughAlliesInfo)]
[HarmonyPatch(typeof(VoxelPresence), "PreventsMovement")]
internal static class PassThroughAllies
{
	private static bool Prefix(VoxelPresence __instance, VoxelPresence presence, ref bool __result)
	{
		if (presence == null || presence == __instance || presence.affiliation == null || !presence.affiliation.IsAllied(__instance))
		{
			return true;
		}
		__result = false;
		return false;
	}
}

// The workers' reachability map ("can this worker reach that?") counted a voxel with any bricktron in it as a wall,
// so a worker standing in a doorway could cut a whole area off and every task there was "out of reach". It now
// ignores bricktrons, as the game's other reachability map already does. Obstacles still count as that map has them
// (a door closed by hand is a wall, one that opens by itself is not), and a locked door that is not open is a wall
// too: nobody passes it (Porte.CanPassThrough), and the other map's test let the workers' map reach through it. The
// map is shared by every faction, so whose door it is cannot be asked here.
[Feature(Features.PassThroughAllies, Features.PassThroughAlliesInfo)]
[HarmonyPatch(typeof(KnowledgeConnectedAccessFinder.BranchEvaluator), nameof(KnowledgeConnectedAccessFinder.BranchEvaluator.PresenceTest))]
internal static class PassThroughAlliesReachPatch
{
	private static readonly Func<IVolume, bool> IsBlockerFunc = IsBlocker;

	private static bool Prefix(XYZ p, ref bool __result, bool __runOriginal)
	{
		if (!__runOriginal)
		{
			return false;
		}
		__result = !VolumeRegistry.HasVolumesWithPropertyAt(p, VPropertyMask.obstacle | VPropertyMask.character, IsBlockerFunc);
		return false;
	}

	// As KnowledgeDisjointRegionsFinder.BranchEvaluator's test (characters never, other volumes when not walkable), and
	// a locked door that is not open.
	private static bool IsBlocker(IVolume volume)
	{
		if (volume == null || volume is CharacterVolume)
		{
			return false;
		}
		IPassThrough pass = volume.PassThrough;
		if (pass == null)
		{
			return false;
		}
		if (pass is Porte door && door.locked && !door.IsOpen())
		{
			return true;
		}
		return !pass.IsWalkable();
	}
}
