using System.Collections;
using CastleStoryPlus.Building;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
#if UNITY6_PLAYER
using CastleStoryPlus.Pathfinding;
#endif

namespace CastleStoryPlus.DevTools.Tests;

// A feature switched off and on again in one session (FeatureToggle): its Disable() runs when it goes off, and its
// Resume() when it comes back, as Enable() runs only once a session (#222 review).
internal static class FeatureToggleTests
{
	[GameTest("Settings", "DoorRepair switched off and on again works again: its own switch is back on (#222)", NeedsHostGame = false, TimeoutSeconds = 30f)]
	private static IEnumerator DoorRepairComesBack(TestContext t)
	{
		Restore(t, Features.DoorRepair);
		FeatureToggle.Set(Features.DoorRepair, true);
		yield return t.Frames(1);
		t.True(DoorRepair.On, "DoorRepair is not on with its switch on");
		FeatureToggle.Set(Features.DoorRepair, false);
		yield return t.Frames(1);
		t.False(DoorRepair.On, "DoorRepair is still on with its switch off");
		FeatureToggle.Set(Features.DoorRepair, true);
		yield return t.Frames(1);
		t.True(DoorRepair.On, "DoorRepair stayed off after it was switched on again");
	}

#if UNITY6_PLAYER
	[GameTest("Settings", "Pathfinding switched off and on again builds the navigation mesh again (NavMeshExperiment, #222)", TimeoutSeconds = 30f)]
	private static IEnumerator NavMeshComesBack(TestContext t)
	{
		Restore(t, Features.Pathfinding);
		FeatureToggle.Set(Features.Pathfinding, true);
		if (!NavMeshExperiment.Enabled.Value)
		{
			t.Skip("[Pathfinding] NavMeshExperiment is off");
		}
		FeatureToggle.Set(Features.Pathfinding, false);
		yield return t.Frames(1);
		t.False(NavMeshExperiment.Active, "The mesh is still active with the feature off");
		FeatureToggle.Set(Features.Pathfinding, true);
		yield return t.Frames(1);
		t.True(NavMeshExperiment.Active, "The mesh is not built again after the feature was switched on again");
	}
#endif

	// Back to how it was after the test.
	private static void Restore(TestContext t, string feature)
	{
		bool was = Plugin.IsEnabled(feature);
		t.Cleanup(() => FeatureToggle.Set(feature, was));
	}
}
