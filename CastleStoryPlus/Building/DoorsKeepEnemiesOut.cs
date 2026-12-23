using Brix.Game;
using Brix.Game.Components;
using Brix.Legacy;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Building;

// A door never lets corruptrons or enemy players' units through. The game's door opens for anyone allied with or
// neutral to its faction (Porte.OnDoorUseRequest) and, open, lets everyone pass (Porte.CanPassThrough), so:
// - a corruptron walking up to a door it counted as neutral opened it and walked in (a player's video: the closed door
//   opened in front of the corruptron, no worker near; a door whose faction is the neutral one, or no relation set
//   between the two factions, does that);
// - corruptrons walked in behind a worker, or through a door a worker stood in (a repair, DoorRepair).
// Now a unit of an AI faction (corruptrons) is refused unless it is allied with the door's faction, and so is any enemy:
// the door does not open for it, and it cannot pass while the door is open. Its walk stops in front of the door
// (LocomotionMovementState.IsBlockedByDynamicObstacle) and a corruptron breaks the door as it does a closed one (its
// route search still goes through doors, Porte.CanSearchThrough with the corruptron's way making). The game's own
// repath asks the door to open even when it is blocked, so the opening is refused too, not only the passing.
[Feature(Features.DoorsKeepEnemiesOut, Features.DoorsKeepEnemiesOutInfo)]
[HarmonyPatch(typeof(Porte), nameof(Porte.CanPassThrough))]
internal static class DoorsKeepEnemiesOut
{
	private static bool _logged;

	private static void Postfix(Porte __instance, GameObject who, ref bool __result)
	{
		if (!__result || __instance == null || who == null)
		{
			return;
		}
		if (Refused(Faction.GetFaction(__instance.gameObject), Faction.GetFaction(who)))
		{
			__result = false;
		}
	}

	// Whether a unit of the walker's faction is kept out of a door of the door's faction.
	internal static bool Refused(Faction door, Faction walker)
	{
		if (walker == null)
		{
			return false;
		}
		Affiliation.Relation relation = Affiliation.GetRelation(door, walker);
		bool refused = relation == Affiliation.Relation.Enemy || (walker.isAI && relation != Affiliation.Relation.Allied);
		if (refused && relation != Affiliation.Relation.Enemy && !_logged)
		{
			// The game would have let it in: say why, once (the faction of the door, the walker's and their relation).
			_logged = true;
			Plugin.Log.LogInfo("DoorsKeepEnemiesOut: kept a unit of " + walker.name + " out of a door of " + ((door != null) ? door.name : "no faction") + ", whose relation the game takes as " + relation + " (the game would have opened it)");
		}
		return refused;
	}
}

// The door does not open for a unit it keeps out (see DoorsKeepEnemiesOut).
[Feature(Features.DoorsKeepEnemiesOut, Features.DoorsKeepEnemiesOutInfo)]
[HarmonyPatch(typeof(Porte), "OnDoorUseRequest")]
internal static class DoorsKeepEnemiesOutOpenPatch
{
	private static bool Prefix(Porte __instance, IGameComponent b, bool __runOriginal)
	{
		if (!__runOriginal)
		{
			return false;
		}
		if (__instance == null || b == null || !__instance.IsClosed())
		{
			return true;
		}
		return !DoorsKeepEnemiesOut.Refused(Faction.GetFaction(__instance.gameObject), b.faction);
	}
}
