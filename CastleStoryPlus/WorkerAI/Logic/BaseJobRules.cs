namespace CastleStoryPlus.WorkerAI;

// The decisions of BaseJobs (the fixed "Auto cleanup" and "Auto repair" tasks on the home crystal) as plain functions,
// with no call into the game or Unity, so they can be tested without the game (CastleStoryPlus.UnitTests).
internal static class BaseJobRules
{
	// What the host does with one faction's fixed task at a check.
	internal enum Step
	{
		// Nothing to do: the task is off and there is none.
		None,

		// The task is on and there: keep its zone on the crystal at the setting's range.
		Keep,

		// The task is on and missing (a new world, an old save, deleted): make it.
		Create,

		// The task's switch (AutoCleanup / AutoRepair) is off and the task is still there: take it away.
		Remove
	}

	// switchOn: the task's own switch (AutoCleanup for the cleanup task, AutoRepair for the repair task); exists: the
	// faction has its fixed task of that kind; hasHome: the faction has a home crystal to put a task on.
	internal static Step Decide(bool switchOn, bool exists, bool hasHome)
	{
		if (!switchOn)
		{
			return exists ? Step.Remove : Step.None;
		}
		if (!hasHome)
		{
			return Step.None;
		}
		return exists ? Step.Keep : Step.Create;
	}
}
