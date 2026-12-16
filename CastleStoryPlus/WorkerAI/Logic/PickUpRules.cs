namespace CastleStoryPlus.WorkerAI;

// What a pick-up order for a weapon stand (a "GoPickUpFrom" from the pie menu on the stand itself) does, as plain
// functions with no call into the game, so they can be tested without it (CastleStoryPlus.UnitTests). RackPickUp holds
// the game side.
internal static class PickUpRules
{
	internal enum Way
	{
		// As the game does it (not a stand, or the worker carries the thing already).
		AsGiven,

		// Pick up one of the things on the stand instead of the stand itself.
		TakeItem,

		// Nothing on the stand fits the worker's bag: the task fails at once.
		Fail
	}

	// The game's pick-up node walks to the thing it is given and takes it. Given a weapon stand as a whole, the worker
	// waits for good next to it (a stand is no item: it has no place to stand on to take it, and the take-out would move
	// the stand itself), the way a stockpile given as a whole did (SmartTransferStockpilePatch). A stand with something
	// that fits the bag gives that, one without gives a failed task, as a stockpile does, so the worker takes other work.
	public static Way ForTarget(bool isRack, bool alreadyCarried, bool somethingFitsTheBag)
	{
		if (!isRack || alreadyCarried)
		{
			return Way.AsGiven;
		}
		return somethingFitsTheBag ? Way.TakeItem : Way.Fail;
	}
}
