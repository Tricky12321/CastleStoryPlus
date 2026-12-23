namespace CastleStoryPlus.WorkerAI;

// The pure rules of the "stockpiles are full" notice (StorageFullWarning) besides the counting (StorageFullWatch).
//
// The game reports "could not find storage" (NoCorrespondingStorage) while a worker weighs a dig or clean-up goal, for
// every goal it weighs, and for two different reasons: no stockpile it can reach has room for what the goal yields, or
// the worker's own hands have no room for it (StorableGoal.CanTakeAndStore asks both; a worker holding an orange
// crystal cannot take stones too). Only the first is about the stockpiles, and only for the resource the goal yields,
// not for what the worker happens to carry.
internal static class StorageFullRules
{
	internal enum Failure
	{
		// The worker could take it and has a stockpile for it: nothing to count.
		None,

		// The worker's hands or bag have no room for it: not a stockpile problem.
		NoRoomInHands,

		// The worker could take it but finds no stockpile with room it can reach.
		NoStorage
	}

	internal static Failure Classify(bool roomInHands, bool storageFound)
	{
		if (!roomInHands)
		{
			return Failure.NoRoomInHands;
		}
		return storageFound ? Failure.None : Failure.NoStorage;
	}

	// The notice. roomElsewhere: some stockpile of the team (one that accepts the resource) still has room, the workers
	// just cannot reach it, so "full" would be wrong.
	internal static string Message(string what, bool roomElsewhere)
	{
		string resource = string.IsNullOrEmpty(what) ? null : what.ToLowerInvariant();
		if (roomElsewhere)
		{
			return "workers cannot reach a stockpile with room" + ((resource != null) ? " for " + resource : string.Empty) + ". The stockpiles that have room cannot be walked to from where they work: make a way there or build a stockpile nearer.";
		}
		return "stockpiles are full" + ((resource != null) ? " for " + resource : string.Empty) + ", workers cannot store what they collect. Build more stockpiles or empty some.";
	}
}
