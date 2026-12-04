namespace CastleStoryPlus.Army;

// The decisions of Back to Work (BackToWork, #246) as plain functions, with no call into the game or Unity, so they can
// be tested without the game (CastleStoryPlus.UnitTests). BackToWork holds the game side.
internal static class BackToWorkRules
{
	// How many times a soldier that found no weapon stand with room looks again before it puts its kit down by a stand.
	public const int StoreRetries = 2;

	// Seconds between those looks (others' reservations may end, a stand may be built or emptied meanwhile).
	public const float StoreRetrySeconds = 2f;

	// What a soldier sent back to work does when no weapon stand has room for its kit.
	public enum NoRoom
	{
		// Stays a soldier (the game's way): there is no weapon stand of its own at all.
		GiveUp,

		// Waits a moment and looks for a stand with room again.
		Retry,

		// Walks to the nearest stand, puts its kit down on the ground by it (a whole kit lands as one bundle) and goes
		// back to work; the idle workers store the kit once a stand has room.
		DropAtStand,
	}

	// Client: whether the player's Back to Work sends the order to this bricktron. Every soldier gets it (it puts its kit
	// away); a builder only while it is in the idle group, where a call to arms puts the builders it sends for a kit or to
	// the crystal. A builder at work is left alone (the order would break off its work).
	public static bool SendOrder(bool builder, bool inIdleGroup)
	{
		return !builder || inIdleGroup;
	}

	// Host: whether the order is carried out. A soldier always; a builder only while it is still on its way to a kit or
	// to the crystal after a call to arms (the order stops that run and it goes back to work). Any other builder keeps
	// what it is doing.
	public static bool Accept(bool builder, bool onCallToArmsRun)
	{
		return !builder || onCallToArmsRun;
	}

	// Host: whether a bricktron whose class just changed takes up work at once. host: the decision runs on the host;
	// players: a player's bricktron (not an enemy); backToWorkOrder: it is putting its kit away on the player's Back to
	// Work; builder: it is a builder now (its kit is stowed). The game made such a builder InstinctOnly for 3 seconds
	// before it looked for work.
	public static bool ResumeAtOnce(bool host, bool players, bool backToWorkOrder, bool builder)
	{
		return host && players && backToWorkOrder && builder;
	}

	// What a soldier does that found no stand with room for its kit on its attempt-th look (0: the first). anyStand: the
	// faction has a weapon stand at all.
	public static NoRoom WhenNoRoom(int attempt, bool anyStand)
	{
		if (!anyStand)
		{
			return NoRoom.GiveUp;
		}
		return (attempt < StoreRetries) ? NoRoom.Retry : NoRoom.DropAtStand;
	}
}
