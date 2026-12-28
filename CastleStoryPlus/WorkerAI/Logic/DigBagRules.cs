namespace CastleStoryPlus.WorkerAI;

// The decisions of TaskFlow's dig hold (issue #305) as plain functions, with no call into the game or Unity, so they
// can be tested without the game (CastleStoryPlus.UnitTests). TaskFlow holds the game side.
// A quarry only has a task for a block that touches open air, and the game looks for newly opened blocks once every
// 15 seconds. A digger that had just finished the last open block of a layer (or of its corner of it) found no task,
// and a worker that finds no task while it carries something is sent to store it at once: back to the stockpile with
// 3 or 15 pieces in a bag that holds 20. Now such a worker waits a moment for the next block instead.
internal static class DigBagRules
{
	// What a digger's bag holds, as the game counts it (DigGoal.SpaceRemainingInInventory: 20 less the stone,
	// crystals and ore carried).
	public const int BagPieces = 20;

	// How long after its last dig a loaded digger without a task waits for the next block before it stores.
	public const float HoldSeconds = 10f;

	// How often a dig area is asked to look for newly opened blocks while a digger waits for one.
	public const float RefreshSeconds = 2f;

	// How often the hold is weighed again (the look through the area's blocks and the storage check).
	public const float CheckSeconds = 1f;

	// The room left in a digger's bag, as the game counts it.
	public static int Space(int stones, int blueCrystal, int orangeCrystal, int rawIron)
	{
		return BagPieces - (stones + blueCrystal + orangeCrystal + rawIron);
	}

	// Whether a digger that found no task waits for its dig area's next block instead of going to store now.
	// sinceDig: seconds since its last dig ended (negative: it did not come from a dig). It waits only with a bag
	// that is not full, holds nothing but what digging gives (foreign: pieces of anything else), and that a storage
	// takes (else storing or putting the load down is what helps), and while the area does not show that none of its
	// blocks fits in the bag any more (then the game's own rule, dig only what fits, sends it to store).
	public static bool Holds(float sinceDig, bool bagFull, int foreign, bool canStore, bool noBlockFits)
	{
		if (sinceDig < 0f || sinceDig > HoldSeconds)
		{
			return false;
		}
		return !bagFull && foreign == 0 && canStore && !noBlockFits;
	}

	// Whether a dig area may be asked to look for newly opened blocks again (sinceRefresh: seconds since it was asked
	// last, negative: never).
	public static bool MayRefresh(float sinceRefresh)
	{
		return sinceRefresh < 0f || sinceRefresh >= RefreshSeconds;
	}
}
