using Brix.Game;
using Brix.Legacy;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Building;

// An open door no longer lets corruptrons (and other AI enemies) through. A door opens for its own team and allies when
// one of them steps into it, and stays open while anyone stands in it; an open door let everyone pass
// (Porte.CanPassThrough), so corruptrons walked in behind a worker, or through a door a worker stood in (a repair
// stepped into the opening, DoorRepair). Now a door, open or closed, is never passable for an AI enemy of its team: the
// walk stops in front of it (LocomotionMovementState.IsBlockedByDynamicObstacle) and the corruptron breaks the door as
// it does a closed one (its route search still goes through doors, Porte.CanSearchThrough with the corruptron's way
// making). Enemy players (Conquest) keep the game's rule.
[Feature(Features.DoorsKeepEnemiesOut, Features.DoorsKeepEnemiesOutInfo)]
[HarmonyPatch(typeof(Porte), nameof(Porte.CanPassThrough))]
internal static class DoorsKeepEnemiesOut
{
	private static void Postfix(Porte __instance, GameObject who, ref bool __result)
	{
		if (!__result || __instance == null || who == null)
		{
			return;
		}
		if (IsAiEnemy(__instance.gameObject, who))
		{
			__result = false;
		}
	}

	// An AI faction's unit (corruptrons) that is an enemy of the door's faction.
	internal static bool IsAiEnemy(GameObject door, GameObject who)
	{
		Faction walker = Faction.GetFaction(who);
		return walker != null && walker.isAI && Affiliation.IsEnemy(door, who);
	}
}
