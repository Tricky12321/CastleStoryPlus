using System.Collections;
using Brix.Engine;
using Brix.Game;
using Brix.External.Factories;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Building;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Diagnostics;
using CastleStoryPlus.WorkerAI;
using Motus.Behavior;
using UnityEngine;
using FactoryBlocks = Brix.External.Factories.Blocks;

namespace CastleStoryPlus.DevTools.Tests;

// A builder put on a build task with nothing to build with froze for good (#274): its behaviour tree had stopped, so it
// took no move order (it only showed the hourglass of waiting for one), no task and no "Reset bricktrons". The tests
// put a builder on a build task whose blueprint has no material anywhere, and stop its behaviour as the game does (a
// failure nothing caught ends the tree; an error switches it off). Not parallel: the reset resets every bricktron of
// the team.
internal static class StoppedBehaviourTests
{
	private static readonly Factory.AssetKey StoneBlueprint = new Factory.AssetKey("Blueprints", FactoryBlocks.Stone_Brick.Name);

	private static string Describe(Labor worker)
	{
		return worker.name + " | " + FrozenUnitLog.Dump(worker);
	}

	private static float Flat(Vector3 a, Vector3 b)
	{
		Vector3 d = a - b;
		d.y = 0f;
		return d.magnitude;
	}

	// A builder on a build task with one stone blueprint and no stone bricks in the world: the task has work, the builder
	// can do none of it.
	private static IEnumerator BuilderWithoutMaterial(TestContext t, XYZ site, System.Action<Labor> found)
	{
		if (!Plugin.IsEnabled(Features.StuckReset))
		{
			t.Skip("StuckReset is off");
		}
		// A stone brick blueprint is built of loose stone bricks (Adjectif.stoneBlock = Blocks.Stone_DoubleBrick): every
		// one in the world (stored, carried, loose) is taken out.
		int removed = Scenario.RemoveAll(FactoryBlocks.Stone_DoubleBrick);
		t.Log("Stone bricks taken out of the world: " + removed);
		t.Equal(0, Scenario.Count(FactoryBlocks.Stone_DoubleBrick), "Stone bricks left in the world");
		BuildProject build = Scenario.BuildProject(t, site);
		BlueprintPlacer.Result placed = BlueprintPlacer.Place(StoneBlueprint, new XYZ(site.x + 3, site.y, site.z), 0, build, force: false);
		t.True(placed.Placed, "The blueprint: " + placed.Outcome + " " + placed.Detail);
		Blueprint blueprint = placed.Blueprint;
		t.Cleanup(() =>
		{
			if (blueprint != null && !blueprint.Released)
			{
				User.LocalUser.GetComponent<UNetBlueprint>().CmdDestroyBluePrint(blueprint.gameObject);
			}
		});
		Labor worker = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 3, site.y, site.z));
		yield return t.Frames(5);
		Scenario.Hire(build, worker);
		t.True(worker.Project == build, worker.name + " is not on the build task: " + Describe(worker));
		t.Cleanup(() => t.Log("Stone bricks in the world at the end: " + Scenario.Count(FactoryBlocks.Stone_DoubleBrick)));
		found(worker);
	}

	// The player's move order (a right-click on the ground), and the wait for the worker to get there.
	private static IEnumerator MovesWhenOrdered(TestContext t, Labor worker, XYZ to)
	{
		Vector3 destination = Scenario.Walkable(to).ToVector3();
		Scenario.ProjectCommands.CallCmdAddMoveToGoal(worker.gameObject, destination, drop: false, queued: false);
		yield return t.UntilGame(() => Flat(worker.transform.position, destination) < 2f, 40f, "the worker to walk where it was sent", 10f, () => t.Log(Describe(worker)));
		// The order's end ends its wait for the order (the hourglass).
		yield return t.UntilGame(() => worker.Autonomy.Id != AutonomyStatus.Ids.waitForOrder, 10f, "the worker to stop waiting for the order once it ended", 5f, () => t.Log(Describe(worker)));
	}

	// The game ends a bricktron's behaviour tree for good on a failure that nothing in it catches.
	private static void EndTree(Labor worker)
	{
		NodeRun run = worker.TreeRun;
		run.Halt();
		run.Exception = FailException.Generic;
		run.State = NodeState.Fail;
	}

	// The situation of #274 as the player had it. It does not reproduce what stopped that builder's behaviour (the
	// game wrote that only to its brix.log); it checks that the situation alone leaves the builder working and ordered.
	[GameTest("Tasks", "A builder put on a build task with nothing to build with keeps its behaviour and walks where the player sends it (#274)", TimeoutSeconds = 150f)]
	private static IEnumerator BuilderWithoutMaterialTakesMoveOrder(TestContext t)
	{
		XYZ site = Scenario.Site(t, 16, 6);
		Labor worker = null;
		yield return BuilderWithoutMaterial(t, site, (Labor w) => worker = w);
		// AssignNow's few seconds to start on the task, and some more.
		float until = Time.time + 8f;
		yield return t.UntilGame(() =>
		{
			t.True(StoppedBehaviour.Why(worker) == null, worker.name + "'s behaviour stopped on the build task: " + Describe(worker));
			return Time.time >= until;
		}, 12f, "8 game seconds on the build task");
		t.Log("On the build task: " + Describe(worker));
		t.Equal(0, Scenario.Count(FactoryBlocks.Stone_DoubleBrick), "Stone bricks in the world while the builder is on the task (it had material after all)");
		t.Equal(FrozenUnitRules.Kind.None, FrozenUnitLog.KindOf(worker), "What the frozen-unit watchdog makes of the worker");
		yield return MovesWhenOrdered(t, worker, new XYZ(site.x + 6, site.y, site.z + 2));
		t.True(StoppedBehaviour.Why(worker) == null, worker.name + "'s behaviour stopped after the move: " + Describe(worker));
	}

	[GameTest("Tasks", "Reset bricktrons starts again a builder whose behaviour stopped while it waited for a lost order on a build task without material (#274)", TimeoutSeconds = 120f)]
	private static IEnumerator ResetStartsStoppedBuilderAgain(TestContext t)
	{
		XYZ site = Scenario.Site(t, 16, 6);
		Labor worker = null;
		yield return BuilderWithoutMaterial(t, site, (Labor w) => worker = w);
		yield return t.UntilGame(() => !AssignNow.IsStarting(worker), 10f, "AssignNow to give up watching the worker start");
		// The frozen builder of #274: its tree has ended, and it waits for a player's order that is gone (the hourglass).
		EndTree(worker);
		worker.Autonomy = AutonomyStatus.WaitForOrders;
		worker.PendingTask = null;
		t.NotNull(StoppedBehaviour.Why(worker), "The worker's behaviour does not count as stopped: " + Describe(worker));
		t.Equal(FrozenUnitRules.Kind.Stopped, FrozenUnitLog.KindOf(worker), "What the frozen-unit watchdog makes of the stopped worker");
		t.Log("Stopped: " + Describe(worker));
		int revived = StoppedBehaviour.Revived;
		int reset = BricktronRecovery.ResetTeam(worker.faction);
		t.Log("Reset " + reset + " bricktrons: " + Describe(worker));
		t.True(StoppedBehaviour.Revived > revived, "The reset did not start the worker's behaviour again");
		t.True(StoppedBehaviour.Why(worker) == null, "The worker's behaviour is still stopped after the reset: " + Describe(worker));
		t.True(worker.enabled, "The worker's behaviour is switched off after the reset");
		t.True(worker.Autonomy.Id != AutonomyStatus.Ids.waitForOrder, "The worker still waits for an order after the reset: " + Describe(worker));
		yield return MovesWhenOrdered(t, worker, new XYZ(site.x + 6, site.y, site.z - 2));
	}

	[GameTest("Tasks", "A builder whose behaviour an error switched off is started again on its own, and one waiting for a lost order stops waiting (#274)", TimeoutSeconds = 120f)]
	private static IEnumerator StoppedBuilderStartsAgainOnItsOwn(TestContext t)
	{
		XYZ site = Scenario.Site(t, 16, 6);
		Labor worker = null;
		yield return BuilderWithoutMaterial(t, site, (Labor w) => worker = w);
		yield return t.UntilGame(() => !AssignNow.IsStarting(worker), 10f, "AssignNow to give up watching the worker start");
		// As the game's clock does after an error in the tree (Behavior.OnFixedUpdateError, StopOnError), and the error
		// as the mod's patch of it hears of it.
		worker.ErrorHappened = true;
		worker.enabled = false;
		StoppedBehaviour.ErrorStopped(worker, new System.InvalidOperationException("a test's error (#274)"));
		t.Equal(FrozenUnitRules.Kind.Stopped, FrozenUnitLog.KindOf(worker), "What the frozen-unit watchdog makes of the switched-off worker");
		int revived = StoppedBehaviour.Revived;
		yield return t.UntilGame(() => StoppedBehaviour.Why(worker) == null, RecoveryRules.StoppedSeconds + 6f, "the worker's behaviour to be started again", 5f, () => t.Log(Describe(worker)));
		t.True(StoppedBehaviour.Revived > revived, "The worker was not started again by the recovery");
		t.True(worker.enabled, "The worker's behaviour is still switched off");
		// The wait for an order that is gone: nothing ends it but the recovery.
		yield return t.Frames(5);
		worker.Autonomy = AutonomyStatus.WaitForOrders;
		Task current = worker.CurrentTask;
		if (current != null)
		{
			worker.AbortWorkSignal.Invoke(TaskResult.ProjectCancelledTask);
			yield return t.UntilGame(() => worker.CurrentTask == null, 10f, "the worker's task to end");
			worker.Autonomy = AutonomyStatus.WaitForOrders;
		}
		// The player's order, dropped before it started as the game's abort drops the next task: only a bricktron that was
		// given an order can have lost it (one merely told to wait, as other tests' bystanders are, is left waiting).
		Scenario.ProjectCommands.CallCmdAddMoveToGoal(worker.gameObject, Scenario.Walkable(new XYZ(site.x + 6, site.y, site.z - 2)).ToVector3(), drop: false, queued: false);
		worker.PendingTask = null;
		worker.InstructionQueue.Clear();
		t.True(worker.Autonomy.Id == AutonomyStatus.Ids.waitForOrder, "The player's order did not make the worker wait for it: " + Describe(worker));
		yield return t.UntilGame(() => StoppedBehaviour.WaitsForLostOrder(worker) || worker.Autonomy.Id != AutonomyStatus.Ids.waitForOrder, 5f, "the worker to wait for the lost order");
		if (StoppedBehaviour.WaitsForLostOrder(worker))
		{
			t.Equal(FrozenUnitRules.Kind.LostOrder, FrozenUnitLog.KindOf(worker), "What the frozen-unit watchdog makes of the worker waiting for a lost order");
		}
		yield return t.UntilGame(() => worker.Autonomy.Id != AutonomyStatus.Ids.waitForOrder, RecoveryRules.LostOrderSeconds + 6f, "the worker to stop waiting for the lost order", 5f, () => t.Log(Describe(worker)));
		yield return MovesWhenOrdered(t, worker, new XYZ(site.x + 6, site.y, site.z));
	}

	[GameTest("Tasks", "A player's move order to a builder whose behaviour stopped starts it again and is carried out (#274)", TimeoutSeconds = 120f)]
	private static IEnumerator MoveOrderStartsStoppedBuilderAgain(TestContext t)
	{
		XYZ site = Scenario.Site(t, 16, 6);
		Labor worker = null;
		yield return BuilderWithoutMaterial(t, site, (Labor w) => worker = w);
		yield return t.UntilGame(() => !AssignNow.IsStarting(worker), 10f, "AssignNow to give up watching the worker start");
		EndTree(worker);
		t.NotNull(StoppedBehaviour.Why(worker), "The worker's behaviour does not count as stopped: " + Describe(worker));
		int revived = StoppedBehaviour.Revived;
		yield return MovesWhenOrdered(t, worker, new XYZ(site.x + 6, site.y, site.z + 2));
		t.True(StoppedBehaviour.Revived > revived, "The order did not start the worker's behaviour again");
	}
}
