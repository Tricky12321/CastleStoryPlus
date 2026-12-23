using System.Collections;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Semantique;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.WorkerAI;
using Motus.Behavior;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// The "stockpiles are full" notice (StorageFullWarning) counts only a worker that could take a yield and finds no
// stockpile for it: not one whose hands hold another resource (it said "stockpiles are full for orange crystal" next to
// stockpiles with room), and not one that has a stockpile.
internal static class StorageFullWarningTests
{
	[GameTest("Stockpiles", "The stockpiles-full notice does not count a worker whose hands hold another resource, nor one that has a stockpile with room", TimeoutSeconds = 120f)]
	private static IEnumerator FullHandsAndRoomDoNotCount(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.StorageFullWarning))
		{
			t.Skip("StorageFullWarning is switched off");
		}
		if (!UnityEngine.Networking.NetworkServer.active)
		{
			t.Skip("Not the host: the notice is worked out on the host");
		}
		XYZ site = Scenario.Site(t, 10, 8);
		Recepteur stockpile = null;
		BuildProject build = Scenario.BuildProject(t, site);
		yield return Scenario.Building(t, TaskTests.Pallet, new XYZ(site.x, site.y, site.z + 3), build, made => stockpile = made.GetComponent<Recepteur>());
		t.NotNull(stockpile, "The stockpile's storage");
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x, site.y, site.z - 3));
		yield return Scenario.WaitForOrders(t, builder);
		GameObject stone = Scenario.Items(t, RawResources.RawStone, 1, new XYZ(site.x + 3, site.y, site.z).ToVector3())[0];
		yield return t.Seconds(1f);
		CleanUpGoal stoneGoal = stone.GetOrAddComponent<CleanUpGoal>();
		AIError error = SharedWorkException<Exceptions.NoCorrespondingStorage>.Get.Problem;
		t.True(StorageFullWarning.AnyStockpileWithRoom(builder.faction, Factory.Peek(RawResources.RawStone)), "The new pallet is not seen as a stockpile with room for stone");
		// The builder's own search finds the new pallet once its knowledge of the area has it (a moment after it is built).
		GameObject stonePeek = Factory.Peek(RawResources.RawStone);
		yield return t.Until(() => builder.BestRecepteurToStore(stonePeek) != null, 20f, "the builder to find the new pallet for stone");

		// Empty hands and a pallet with room: the error (as the game would give it) is not counted.
		int counted = StorageFullWarning.Counted;
		Report(stoneGoal, error, builder);
		t.Equal(counted, StorageFullWarning.Counted, "Failures counted for a worker with a stockpile with room");

		// An orange crystal in its hands: no room for stone there (one resource at a time), which is no stockpile problem.
		GameObject crystal = Scenario.Items(t, RawResources.RawOrangeCrystal, 1, builder.transform.position + Vector3.up * 2f)[0];
		builder.recepteur.AddObject(crystal);
		yield return t.Frames(2);
		t.False(builder.recepteur.HasRoomFor(RawResources.RawStone), "A worker holding an orange crystal has room for stone (the case this test is about is gone)");
		counted = StorageFullWarning.Counted;
		Report(stoneGoal, error, builder);
		t.Equal(counted, StorageFullWarning.Counted, "Failures counted for a worker whose hands hold an orange crystal");
		Object.Destroy(stoneGoal);
	}

	// The error reported while the goal is being weighed, as DigGoal / CleanUpGoal.IsMatchFor do.
	private static void Report(StorableGoal goal, AIError error, Labor labor)
	{
		StorableGoal before = StorageFullWarning.Evaluating;
		StorageFullWarning.Evaluating = goal;
		try
		{
			new AIErrorsStore().AddDecisionError(error, labor);
		}
		finally
		{
			StorageFullWarning.Evaluating = before;
		}
	}
}
