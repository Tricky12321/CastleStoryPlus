using System.Collections;
using Brix.Engine;
using Brix.Game.AI;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.WorkerAI;
using Motus.Behavior;
using UnityEngine;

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
}
