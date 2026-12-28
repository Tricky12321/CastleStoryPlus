using System.Collections;
using Brix.Engine;
using Brix.Game.AI;
using Brix.Game.AI.Damage;
using Brix.Game.Components;
using CastleStoryPlus.Combat;
using CastleStoryPlus.DevTools.Endpoints;
using CastleStoryPlus.DevTools.Testing;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// Fear of unarmed workers (WorkerFear, #211): a worker without a soldier's gear that an enemy comes near runs to the
// home crystal instead of fighting, and goes back to what it did once no enemy has been near for [Fear] CalmSeconds;
// with the Attacked trigger an enemy that only stands near does not scare it. The tests change the [Fear] settings,
// so they run alone.
internal static class WorkerFearTests
{
	// The [Fear] settings for a test; they go back afterwards.
	private static void Settings(TestContext t, FearTrigger trigger, int distance, float calmSeconds)
	{
		if (WorkerFear.Distance == null)
		{
			t.Skip("WorkerFear is switched off");
		}
		FearTrigger oldTrigger = WorkerFear.Trigger.Value;
		int oldDistance = WorkerFear.Distance.Value;
		FearShelter oldShelter = WorkerFear.Shelter.Value;
		FearFallback oldFallback = WorkerFear.Fallback.Value;
		float oldCalm = WorkerFear.CalmSeconds.Value;
		WorkerFear.Trigger.Value = trigger;
		WorkerFear.Distance.Value = distance;
		WorkerFear.Shelter.Value = FearShelter.Crystal;
		WorkerFear.Fallback.Value = FearFallback.Fight;
		WorkerFear.CalmSeconds.Value = calmSeconds;
		t.Cleanup(() =>
		{
			WorkerFear.Trigger.Value = oldTrigger;
			WorkerFear.Distance.Value = oldDistance;
			WorkerFear.Shelter.Value = oldShelter;
			WorkerFear.Fallback.Value = oldFallback;
			WorkerFear.CalmSeconds.Value = oldCalm;
		});
	}

	private static float Across(Vector3 a, Vector3 b)
	{
		Vector3 d = a - b;
		d.y = 0f;
		return d.magnitude;
	}

	[GameTest("WorkerFear", "A builder 6 voxels from a corruptron runs towards the home crystal instead of fighting, and is calm again a few seconds after the corruptron is gone", TimeoutSeconds = 180f, MaxSpeed = 4f)]
	private static IEnumerator BuilderFleesToTheCrystal(TestContext t)
	{
		Settings(t, FearTrigger.Near, 10, 3f);
		FireflyNest home = WorldEndpoints.HomeNest(Scenario.Player);
		t.NotNull(home, "The home crystal");
		XYZ site = Scenario.Site(t, 14, 6);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 3, site.y, site.z));
		yield return t.Frames(5);
		AutonomyStatus before = builder.Autonomy;
		float startFromHome = Across(builder.transform.position, home.transform.position);
		t.Record("startFromHome", Mathf.Round(startFromHome));
		if (startFromHome < 16f)
		{
			t.Skip("The test's ground is too near the home crystal to see the builder run to it");
		}
		Labor corruptron = Scenario.Corruptron(t, new XYZ(site.x + 3, site.y, site.z));
		yield return t.UntilGame(() => WorkerFear.IsAfraid(builder), 10f, "the builder to be afraid of the corruptron");
		t.True(WorkerFear.IsFleeing(builder), "The afraid builder does not run to safety (cornered, though the crystal is free of enemies)");
		yield return t.UntilGame(() => Across(builder.transform.position, home.transform.position) <= startFromHome - 6f, 40f, "the builder to run 6 voxels towards the home crystal");
		t.Record("fromHomeAfterRun", Mathf.Round(Across(builder.transform.position, home.transform.position)));
		t.True(builder.Activity != Activity.Fighting, "The fleeing builder fights");
		IDamageReceiver health = Scenario.Health(corruptron);
		t.NotNull(health, "The corruptron's damage receiver");
		health.Kill();
		yield return t.UntilGame(() => !Scenario.Alive(corruptron), 20f, "the corruptron to die");
		float calmFrom = Time.time;
		yield return t.UntilGame(() => !WorkerFear.IsAfraid(builder), 20f, "the builder to be calm again");
		t.Record("calmAfter", Mathf.Round((Time.time - calmFrom) * 10f) / 10f);
		t.AtLeast(2.5f, Time.time - calmFrom, "Seconds from the corruptron's death until the builder was calm (CalmSeconds 3)");
		yield return t.Frames(10);
		t.True(builder.Autonomy == before, "The builder's autonomy after the fear is " + builder.Autonomy.Description + ", before it was " + before.Description);
	}

	[GameTest("WorkerFear", "A builder sees a corruptron 16 voxels away with the default distance and its run to safety has taken over within a second and a half (#312)", TimeoutSeconds = 60f, MaxSpeed = 4f)]
	private static IEnumerator BuilderRunsFromAFarEnemyAtOnce(TestContext t)
	{
		Settings(t, FearTrigger.Near, FearRules.DefaultDistance, 3f);
		XYZ site = Scenario.Site(t, 24, 6);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 8, site.y, site.z));
		yield return t.Frames(5);
		t.False(WorkerFear.IsAfraid(builder), "The builder is afraid before any enemy is there");
		Scenario.Corruptron(t, new XYZ(site.x + 8, site.y, site.z));
		float spawnedAt = Time.time;
		// The old 10 blocks would not see it at 16; the check runs four times a second, and the run interrupts
		// whatever the builder did at once.
		yield return t.UntilGame(() => WorkerFear.IsAfraid(builder), 1.5f, "the builder to see the corruptron 16 voxels away");
		t.Record("afraidAfter", Mathf.Round((Time.time - spawnedAt) * 100f) / 100f);
		if (!WorkerFear.IsFleeing(builder))
		{
			t.Skip("The builder found no shelter free of enemies (cornered): its run cannot be timed");
		}
		yield return t.UntilGame(() => WorkerFear.IsFearTask(builder.CurrentTask), 1.5f, "the builder's run to safety to be its current task");
		t.Record("runningAfter", Mathf.Round((Time.time - spawnedAt) * 100f) / 100f);
		t.AtMost(1.5f, Time.time - spawnedAt, "Seconds from the corruptron's arrival until the builder ran");
	}

	[GameTest("WorkerFear", "With the Attacked trigger a builder 7 voxels from a corruptron that does not hit it stays calm", TimeoutSeconds = 60f, MaxSpeed = 4f)]
	private static IEnumerator AttackedTriggerIgnoresAnEnemyThatOnlyStandsNear(TestContext t)
	{
		Settings(t, FearTrigger.Attacked, 10, 3f);
		XYZ site = Scenario.Site(t, 14, 6);
		Labor builder = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 4, site.y, site.z));
		yield return t.Frames(5);
		float hp = Scenario.Hp(builder);
		Scenario.Corruptron(t, new XYZ(site.x + 3, site.y, site.z));
		yield return t.Seconds(4f);
		if (Scenario.Hp(builder) < hp)
		{
			t.Skip("The corruptron hit the builder: the trigger cannot be judged");
		}
		t.False(WorkerFear.IsAfraid(builder), "The builder is afraid of a corruptron that did not hit it (Trigger Attacked)");
	}
}
