using System.Collections;
using Brix.Game.AI;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.WorkerAI;

namespace CastleStoryPlus.DevTools.Tests;

// The fixed "Auto cleanup" and "Auto repair" tasks on the home crystal (BaseJobs) follow the AutoCleanup and AutoRepair
// switches, and are ordinary zones that can be deleted with BaseJobs off (#222).
internal static class BaseJobsTests
{
	// The host looks every 2 game seconds.
	private const float WaitGameSeconds = 12f;

	[GameTest("Tasks", "Switching AutoCleanup off takes the fixed cleanup task away and leaves the repair task; switched on again it is made again (#222)", TimeoutSeconds = 90f)]
	private static IEnumerator CleanupTaskFollowsItsSwitch(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.BaseJobs))
		{
			t.Skip("BaseJobs is off");
		}
		Restore(t, Features.AutoCleanup);
		Restore(t, Features.AutoRepair);
		FeatureToggle.Set(Features.AutoCleanup, true);
		FeatureToggle.Set(Features.AutoRepair, true);
		yield return t.UntilGame(() => BaseJobs.Find(Scenario.Player, cleanup: true) != null && BaseJobs.Find(Scenario.Player, cleanup: false) != null, WaitGameSeconds, "both fixed tasks");
		Project cleanup = BaseJobs.Find(Scenario.Player, cleanup: true);
		FeatureToggle.Set(Features.AutoCleanup, false);
		yield return t.UntilGame(() => BaseJobs.Find(Scenario.Player, cleanup: true) == null, WaitGameSeconds, "the cleanup task to be taken away");
		t.True(!cleanup.IsStillAlive, "The cleanup task is not in the task list but still alive");
		t.False(BaseJobs.IsFixed(cleanup), "The cleanup task taken away still has the fixed flag");
		t.NotNull(BaseJobs.Find(Scenario.Player, cleanup: false), "The repair task (AutoRepair still on)");
		t.False(BaseJobs.Replaces(Scenario.Player, cleanup: true), "Cleanup is still left to a task that is gone");
		FeatureToggle.Set(Features.AutoCleanup, true);
		yield return t.UntilGame(() => BaseJobs.Find(Scenario.Player, cleanup: true) != null, WaitGameSeconds, "the cleanup task to be made again");
	}

	[GameTest("Tasks", "Switching AutoRepair off takes the fixed repair task away (#222)", TimeoutSeconds = 90f)]
	private static IEnumerator RepairTaskFollowsItsSwitch(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.BaseJobs))
		{
			t.Skip("BaseJobs is off");
		}
		Restore(t, Features.AutoRepair);
		FeatureToggle.Set(Features.AutoRepair, true);
		yield return t.UntilGame(() => BaseJobs.Find(Scenario.Player, cleanup: false) != null, WaitGameSeconds, "the fixed repair task");
		FeatureToggle.Set(Features.AutoRepair, false);
		yield return t.UntilGame(() => BaseJobs.Find(Scenario.Player, cleanup: false) == null, WaitGameSeconds, "the repair task to be taken away");
		t.False(BaseJobs.Replaces(Scenario.Player, cleanup: false), "Repairs are still left to a task that is gone");
	}

	[GameTest("Tasks", "With BaseJobs off the fixed tasks are ordinary zones: they can be deleted and hold no chore back (#222)", TimeoutSeconds = 90f)]
	private static IEnumerator BaseJobsOffLeavesOrdinaryZones(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.BaseJobs))
		{
			t.Skip("BaseJobs is off");
		}
		Restore(t, Features.AutoCleanup);
		Restore(t, Features.BaseJobs);
		FeatureToggle.Set(Features.AutoCleanup, true);
		yield return t.UntilGame(() => BaseJobs.Find(Scenario.Player, cleanup: true) != null, WaitGameSeconds, "the fixed cleanup task");
		Project cleanup = BaseJobs.Find(Scenario.Player, cleanup: true);
		FeatureToggle.Set(Features.BaseJobs, false);
		yield return t.Frames(3);
		t.False(BaseJobs.Replaces(Scenario.Player, cleanup: true), "The idle workers' cleanup is still left to the task with BaseJobs off");
		t.True(BaseJobs.NameOf(cleanup) == null, "The task still has the fixed task's name with BaseJobs off");
		Scenario.Groupe.CmdDelete(cleanup.gameObject);
		yield return t.Frames(2);
		t.True(!cleanup.IsStillAlive, "The task could not be deleted with BaseJobs off");
		FeatureToggle.Set(Features.BaseJobs, true);
		yield return t.UntilGame(() => BaseJobs.Find(Scenario.Player, cleanup: true) != null, WaitGameSeconds, "the cleanup task to be made again with BaseJobs on");
	}

	// Back to how it was after the test.
	private static void Restore(TestContext t, string feature)
	{
		bool was = Plugin.IsEnabled(feature);
		t.Cleanup(() => FeatureToggle.Set(feature, was));
	}
}
