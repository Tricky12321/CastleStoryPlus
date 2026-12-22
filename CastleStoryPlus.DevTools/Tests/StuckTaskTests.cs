using System.Collections;
using System.Collections.Generic;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Legacy;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Building;
using CastleStoryPlus.DevTools.Endpoints;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Diagnostics;
using CastleStoryPlus.WorkerAI;
using Motus.Behavior;
using UnityEngine;
using FactoryBlocks = Brix.External.Factories.Blocks;

namespace CastleStoryPlus.DevTools.Tests;

// A worker on a task that nothing ends (a builder next to a weapon stand for 15 minutes on a pick-up order for the
// stand): the task's work is a wait that never ends, given as the worker's task the way a pick-up order is. Cancels,
// orders and the reset all have to free the worker (BricktronRecovery.ForceFree, StuckReset). Not parallel: the tests
// change StuckReset's limit.
internal static class StuckTaskTests
{
	private static Task StuckTask(Labor worker)
	{
		return new Task
		{
			Description = "GoPickUpFrom",
			Worker = worker,
			EndAction = worker.DefaultEndWork,
			WorkNode = Node.Forever
		};
	}

	private static IEnumerator StuckWorker(TestContext t, XYZ at, System.Action<Labor, Task> found)
	{
		if (!Plugin.IsEnabled(Features.StuckReset))
		{
			t.Skip("StuckReset is off");
		}
		t.Cleanup(() => StuckReset.HardSecondsOverride = -1f);
		StuckReset.HardSecondsOverride = 4f;
		Labor worker = Scenario.Bricktron(t, Occupation.Type.Builder, at);
		yield return t.Frames(5);
		worker.Autonomy = AutonomyStatus.WaitForOrders;
		worker.AssignToIdle();
		yield return t.UntilGame(() => worker.CurrentTask == null && worker.IsAvailable(), 20f, "the worker to be free", 5f, () => t.Log(worker.name + " task " + (worker.CurrentTask != null ? worker.CurrentTask.Description : "none")));
		Task task = StuckTask(worker);
		worker.Do(task);
		yield return t.UntilGame(() => worker.CurrentTask == task, 10f, "the worker to take the stuck task", 2f, () => t.Log(worker.name + " task " + (worker.CurrentTask != null ? worker.CurrentTask.Description : "none")));
		found(worker, task);
	}

	[GameTest("Tasks", "A worker on a task that never ends is freed by the failsafe (a builder stood by a weapon stand for 15 minutes)", TimeoutSeconds = 120f)]
	private static IEnumerator FailsafeFreesStuckTask(TestContext t)
	{
		XYZ site = Scenario.Site(t, 8, 6);
		Labor worker = null;
		Task task = null;
		yield return StuckWorker(t, site, (Labor w, Task k) => { worker = w; task = k; });
		int forced = BricktronRecovery.Forced;
		yield return t.UntilGame(() => worker.CurrentTask != task, 60f, "the failsafe to free the worker", 10f, () => t.Log(worker.name + " still on " + worker.CurrentTask.Description));
		t.Log("Dropped by force: " + (BricktronRecovery.Forced - forced) + " (0: the cancel was heard)");
		XYZ goal = new XYZ(site.x + 4, site.y, site.z);
		Order.Package.OfLocation(Order.Move.RunToward, Location.Of(goal), Labor.DecisionSource.User).Send(worker);
		yield return t.UntilGame(() => (worker.transform.position - goal.ToVector3()).sqrMagnitude <= 4f, 30f, "the freed worker to run to the ordered place", 5f, () => t.Log(worker.name + " at " + worker.transform.position));
	}

	[GameTest("Tasks", "A player's order replaces a task that never ends", TimeoutSeconds = 120f)]
	private static IEnumerator OrderReplacesStuckTask(TestContext t)
	{
		XYZ site = Scenario.Site(t, 8, 6);
		Labor worker = null;
		Task task = null;
		yield return StuckWorker(t, site, (Labor w, Task k) => { worker = w; task = k; });
		// The failsafe's own limits are out of the way: only the order may free the worker.
		StuckReset.HardSecondsOverride = 0f;
		XYZ goal = new XYZ(site.x + 4, site.y, site.z);
		Order.Package.OfLocation(Order.Move.RunToward, Location.Of(goal), Labor.DecisionSource.User).Send(worker);
		yield return t.UntilGame(() => (worker.transform.position - goal.ToVector3()).sqrMagnitude <= 4f, 30f, "the worker to run to the ordered place", 5f, () => t.Log(worker.name + " task " + (worker.CurrentTask != null ? worker.CurrentTask.Description : "none") + " at " + worker.transform.position));
		t.True(worker.CurrentTask != task, "The stuck task is still the worker's task");
	}

	[GameTest("Tasks", "Reset bricktrons frees a worker whose task never ends", TimeoutSeconds = 120f)]
	private static IEnumerator ResetFreesStuckTask(TestContext t)
	{
		XYZ site = Scenario.Site(t, 8, 6);
		Labor worker = null;
		Task task = null;
		yield return StuckWorker(t, site, (Labor w, Task k) => { worker = w; task = k; });
		StuckReset.HardSecondsOverride = 0f;
		int count = BricktronRecovery.ResetTeam(Scenario.Player);
		t.True(count >= 1, "The reset reached " + count + " bricktrons");
		yield return t.UntilGame(() => worker.CurrentTask != task, 15f, "the reset to free the worker", 3f, () => t.Log(worker.name + " still on " + worker.CurrentTask.Description));
	}

	private static readonly Factory.AssetKey StoneBlueprint = new Factory.AssetKey("Blueprints", FactoryBlocks.Stone_Brick.Name);

	private static string Describe(Labor worker)
	{
		return worker.name + " | " + FrozenUnitLog.Dump(worker);
	}

	private static Goal GoalOf(Task task)
	{
		return (task != null && task.Giver != null) ? task.Giver.GetComponent<Goal>() : null;
	}

	// A builder on a build task with committed stone blueprints and the stone blocks for them in a stockpile (as
	// TaskTests.WorkersBuildBlueprints): it starts a task of a blueprint's goal (a task the goal counts the builder as the
	// worker of). Blueprints placed but not committed give no work, and loose blocks are not fetched for a build.
	private static IEnumerator BuilderOnGoalTask(TestContext t, XYZ site, System.Action<Labor, Task> found)
	{
		if (!Plugin.IsEnabled(Features.StuckReset))
		{
			t.Skip("StuckReset is off");
		}
		BuildProject build = Scenario.BuildProject(t, site);
		Recepteur stockpile = null;
		yield return Scenario.Building(t, TaskTests.Pallet, new XYZ(site.x - 3, site.y, site.z), build, made => stockpile = made.GetComponent<Recepteur>());
		t.NotNull(stockpile, "The stockpile's storage");
		foreach (GameObject block in Scenario.Items(t, FactoryBlocks.Stone_DoubleBrick, 6, stockpile.transform.position + Vector3.up))
		{
			stockpile.AddObject(block);
		}
		Labor worker = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x, site.y, site.z - 2));
		yield return t.Frames(5);
		List<XYZ> wall = new List<XYZ>();
		for (int i = 0; i < 3; i++)
		{
			XYZ voxel = new XYZ(site.x + 3, site.y, site.z - 1 + i);
			BlueprintPlacer.Result placed = BlueprintPlacer.Place(StoneBlueprint, voxel, 0, build, force: false);
			t.True(placed.Placed, "The blueprint at " + voxel + ": " + placed.Outcome + " " + placed.Detail);
			wall.Add(voxel);
		}
		t.Cleanup(() =>
		{
			foreach (XYZ voxel in wall)
			{
				IBlockData block = Voxel.GetBlockData(voxel);
				if (block != null && !block.IsNull && Voxel.IsBlock(voxel))
				{
					block.RootOrSelf.DeBlock();
				}
			}
		});
		ProjectEndpoints.Commit(build);
		Scenario.Hire(build, worker);
		// Started, not only taken (a task taken starts on the next tick): only a started task's halt runs its ending.
		yield return t.UntilGame(() => GoalOf(worker.CurrentTask) != null && worker.CurrentTask.Worker == worker && worker.CurrentTask.TaskStartedTimestamp > 0f && worker.CurrentTask.Status == TaskProgression.Running, 60f, "the builder to start a task of a blueprint", 5f, () => t.Log(Describe(worker)));
		found(worker, worker.CurrentTask);
	}

	// The restart that drops a task by force (BricktronRecovery.ForceFree) halted the behaviour after the task's goal had
	// let go of it: the task's ending (Task.OnFinally) then failed on its worker that was gone, and its goal's EndWork,
	// its TaskEnded listeners and the mod's endings never ran.
	[GameTest("Tasks", "A task of a goal dropped by force ends as the game ends one: its ending runs once, its goal lets go of the worker, the worker works on", TimeoutSeconds = 120f)]
	private static IEnumerator ForceFreeEndsGoalTask(TestContext t)
	{
		XYZ site = Scenario.Site(t, 12, 6);
		Labor worker = null;
		Task task = null;
		yield return BuilderOnGoalTask(t, site, (Labor w, Task k) => { worker = w; task = k; });
		int ended = 0;
		task.TaskEnded.Connect((TaskResult result) => ended++);
		int forced = BricktronRecovery.Forced;
		t.True(BricktronRecovery.ForceFree(worker, "a test", false), "The task was not dropped: " + Describe(worker));
		t.Equal(forced + 1, BricktronRecovery.Forced, "Tasks dropped by force");
		t.Equal(1, ended, "Times the dropped task's ending ran (TaskEnded)");
		t.True(task.Worker == null, "The task's goal still counts the worker");
		t.True(worker.CurrentTask != task, "The dropped task is still the worker's task");
		t.True(worker.PendingTask == null, "The worker kept a next task: " + Describe(worker));
		t.True(StoppedBehaviour.Why(worker) == null, "The worker's behaviour does not run: " + Describe(worker));
		t.True(worker.enabled && !worker.ErrorHappened, "The worker's behaviour is off or marked with an error");
		yield return t.UntilGame(() => worker.CurrentTask != null && worker.CurrentTask != task, 20f, "the worker to take a task again", 5f, () => t.Log(Describe(worker)));
	}

	[GameTest("Tasks", "A task dropped by force for a player's order keeps the order as the next task, and the order is carried out", TimeoutSeconds = 120f)]
	private static IEnumerator ForceFreeKeepsOrder(TestContext t)
	{
		XYZ site = Scenario.Site(t, 12, 6);
		Labor worker = null;
		Task task = null;
		yield return BuilderOnGoalTask(t, site, (Labor w, Task k) => { worker = w; task = k; });
		int orderEnded = 0;
		Task order = new Task
		{
			Description = "a test's order",
			Worker = worker,
			EndAction = worker.DefaultEndWork,
			WorkNode = Node.WaitForTicks(5)
		};
		order.TaskEnded.Connect((TaskResult result) => orderEnded++);
		worker.PendingTask = order;
		t.True(BricktronRecovery.ForceFree(worker, "a test", true), "The task was not dropped: " + Describe(worker));
		t.True(task.Worker == null, "The dropped task's goal still counts the worker");
		t.True(worker.PendingTask == order, "The order is not the worker's next task: " + Describe(worker));
		yield return t.UntilGame(() => orderEnded > 0, 15f, "the kept order to be carried out", 5f, () => t.Log(Describe(worker)));
		t.True(order.TaskStartedTimestamp > 0f, "The order ended without starting");
	}

	// A worker whose behaviour an error switched off is StoppedBehaviour's to start again (with its wait between starts):
	// the drop by force leaves it alone.
	[GameTest("Tasks", "A task is not dropped by force while the worker's behaviour is stopped (StoppedBehaviour starts it again)", TimeoutSeconds = 120f)]
	private static IEnumerator ForceFreeLeavesStoppedBehaviour(TestContext t)
	{
		XYZ site = Scenario.Site(t, 12, 6);
		Labor worker = null;
		Task task = null;
		yield return BuilderOnGoalTask(t, site, (Labor w, Task k) => { worker = w; task = k; });
		worker.ErrorHappened = true;
		worker.enabled = false;
		StoppedBehaviour.ErrorStopped(worker, new System.InvalidOperationException("a test's error"));
		t.Cleanup(() =>
		{
			if (worker != null && StoppedBehaviour.Why(worker) != null)
			{
				StoppedBehaviour.Revive(worker, "the test's end");
			}
		});
		t.NotNull(StoppedBehaviour.Why(worker), "The worker's behaviour does not count as stopped: " + Describe(worker));
		t.False(BricktronRecovery.ForceFree(worker, "a test", true), "The task was dropped by force while the behaviour was stopped");
		t.True(worker.CurrentTask == task, "The task is gone");
		yield return t.UntilGame(() => StoppedBehaviour.Why(worker) == null, RecoveryRules.StoppedSeconds + 6f, "StoppedBehaviour to start the worker again", 5f, () => t.Log(Describe(worker)));
		t.True(task.Worker == null, "The task's goal still counts the worker after the start");
	}
}
