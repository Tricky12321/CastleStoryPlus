namespace CastleStoryPlus.Pathfinding;

// Who may use a player's wood ladder (Ladders), as pure functions (no Unity, no game). Unit tests:
// CastleStoryPlus.UnitTests/Pathfinding.
//   The ladder's branches sort between climbing and stepping down, so the game's branch test let every unit that may
//   climb use them, and every unit that breaks its way (corruptrons: their search accepts from the breaking type up)
//   as well: corruptrons routed up the players' ladders to the archers on the walls and climbed them. A ladder block
//   keeps no owner, so the rule goes by the unit: never a unit that breaks its way through blocks, never one of an AI
//   faction. A unit of no known faction is judged by its way breaking only.
internal static class LadderRules
{
	internal static bool MayUse(bool knownFaction, bool aiFaction, bool breaksWay)
	{
		if (breaksWay)
		{
			return false;
		}
		return !(knownFaction && aiFaction);
	}

	// Whether one step of a climb still has its ladder: a step up or down needs a ladder block at its lower end (the
	// upper end may be the exit above the top ladder), a step onto or off the ladder from the side halfway up one at
	// either end; the place stepped to must still be one a bricktron can stand in.
	internal static bool StepHolds(int fromY, int toY, bool fromIsLadder, bool toIsLadder, bool toStandable)
	{
		if (!toStandable)
		{
			return false;
		}
		if (fromY < toY)
		{
			return fromIsLadder;
		}
		if (fromY > toY)
		{
			return toIsLadder;
		}
		return fromIsLadder || toIsLadder;
	}
}
