using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

public class TargetRulesTests
{
	[Test]
	public void NoTargetChangesNothing()
	{
		Assert.That(TargetRules.HasTarget(0, 0), Is.False);
		Assert.That(TargetRules.Adjust(0, 0, 0), Is.EqualTo(0));
		Assert.That(TargetRules.Adjust(500, 0, 0), Is.EqualTo(0));
	}

	[Test]
	public void BelowMinimumIsWantedMost()
	{
		Assert.That(TargetRules.Level(0, 50, 0), Is.EqualTo(7), "far under the minimum");
		Assert.That(TargetRules.Level(24, 50, 0), Is.EqualTo(7));
		Assert.That(TargetRules.Level(49, 50, 100), Is.EqualTo(6), "just under");
		Assert.That(TargetRules.Adjust(0, 50, 0), Is.EqualTo(3));
	}

	[Test]
	public void InsideTheRangeIsAsSet()
	{
		Assert.That(TargetRules.Level(10, 10, 30), Is.EqualTo(5), "lower half of the range");
		Assert.That(TargetRules.Level(25, 10, 30), Is.EqualTo(4), "upper half");
		Assert.That(TargetRules.Level(30, 10, 30), Is.EqualTo(4));
		Assert.That(TargetRules.Level(500, 0, 0), Is.EqualTo(4), "no target");
	}

	[Test]
	public void AboveMaximumWaitsButIsNotLocked()
	{
		Assert.That(TargetRules.Level(31, 10, 30), Is.EqualTo(2));
		Assert.That(TargetRules.Level(61, 10, 30), Is.EqualTo(1), "over twice the maximum");
		Assert.That(TargetRules.Effective(3, -3), Is.EqualTo(1));
		Assert.That(TargetRules.Effective(1, -3), Is.EqualTo(1));
	}

	[Test]
	public void NeverStaysNeverAndTheTopHolds()
	{
		Assert.That(TargetRules.Effective(0, 3), Is.EqualTo(0));
		Assert.That(TargetRules.Effective(3, 3), Is.EqualTo(7), "neutral 3 is 4 on the scale, +3 is the top");
		Assert.That(TargetRules.Effective(5, 3), Is.EqualTo(7));
		Assert.That(TargetRules.Effective(3, 0), Is.EqualTo(4));
	}

	[Test]
	public void AutoAmountFillsUpToTheMaximum()
	{
		Assert.That(TargetRules.AutoAmount(0, 10, 30), Is.EqualTo(30));
		Assert.That(TargetRules.AutoAmount(4, 10, 0), Is.EqualTo(6));
		Assert.That(TargetRules.AutoAmount(10, 10, 30), Is.EqualTo(0));
		Assert.That(TargetRules.AutoAmount(0, 0, 30), Is.EqualTo(0));
	}

	[Test]
	public void AutoRecipeIsDoneAtTheMaximum()
	{
		Assert.That(TargetRules.AutoDone(29, 10, 30), Is.False);
		Assert.That(TargetRules.AutoDone(30, 10, 30), Is.True);
		Assert.That(TargetRules.AutoDone(10, 10, 0), Is.True);
	}

	[Test]
	public void NormaliseKeepsTheMaximumOverTheMinimum()
	{
		int min = 40, max = 20;
		TargetRules.Normalise(ref min, ref max);
		Assert.That((min, max), Is.EqualTo((40, 40)));
		min = -5; max = 0;
		TargetRules.Normalise(ref min, ref max);
		Assert.That((min, max), Is.EqualTo((0, 0)));
	}

	[Test]
	public void WorkshopsFillFromUnderTheMinimumUpToTheGoal()
	{
		Assert.That(TargetRules.Filling(false, 9, 10, 30), Is.True);
		Assert.That(TargetRules.Filling(false, 15, 10, 30), Is.True, "under the maximum: made up to it");
		Assert.That(TargetRules.Filling(true, 15, 10, 30), Is.True);
		Assert.That(TargetRules.Filling(true, 30, 10, 30), Is.False);
		Assert.That(TargetRules.Filling(true, 0, 0, 30), Is.True, "a maximum alone is a goal too");
		Assert.That(TargetRules.Filling(false, 0, 0, 0), Is.False, "no target");
		Assert.That(TargetRules.Remaining(15, 10, 30), Is.EqualTo(15));
		Assert.That(TargetRules.Remaining(40, 10, 30), Is.EqualTo(0));
		Assert.That(TargetRules.Goal(10, 0), Is.EqualTo(10));
	}

	[Test]
	public void StoppedAtTheGoalStartsAgainAStepUnderIt()
	{
		Assert.That(TargetRules.Filling(false, 29, 10, 30), Is.False, "one taken from a full stock: no new order yet");
		Assert.That(TargetRules.Filling(false, 27, 10, 30), Is.False);
		Assert.That(TargetRules.Filling(false, 26, 10, 30), Is.True, "a tenth under the goal");
		Assert.That(TargetRules.Filling(true, 29, 10, 30), Is.True, "still filling: up to the goal");
		Assert.That(TargetRules.Filling(false, 9, 10, 10), Is.True, "under the minimum always starts");
		Assert.That(TargetRules.Filling(false, 10, 10, 10), Is.False);
		Assert.That(TargetRules.Filling(false, 4, 0, 5), Is.False, "a small goal: a step of 1");
		Assert.That(TargetRules.Filling(false, 3, 0, 5), Is.True);
		Assert.That(TargetRules.Restart(30), Is.EqualTo(3));
		Assert.That(TargetRules.Restart(5), Is.EqualTo(1));
	}

	[Test]
	public void OrdersAreWholeBatches()
	{
		Assert.That(TargetRules.Orders(0, 3), Is.EqualTo(0));
		Assert.That(TargetRules.Orders(1, 3), Is.EqualTo(1));
		Assert.That(TargetRules.Orders(7, 3), Is.EqualTo(3));
		Assert.That(TargetRules.Orders(5, 0), Is.EqualTo(5));
	}

	[Test]
	public void TaskBiasMovesTwoAStep()
	{
		Assert.That(TargetRules.TaskBias(4f, 3), Is.EqualTo(10f), "far short: a medium task over a high one");
		Assert.That(TargetRules.TaskBias(0f, 3), Is.EqualTo(6f));
		Assert.That(TargetRules.TaskBias(8f, -3), Is.EqualTo(2f));
		Assert.That(TargetRules.TaskBias(2f, -3), Is.EqualTo(0f), "not under low");
		Assert.That(TargetRules.TaskBias(4f, 0), Is.EqualTo(4f));
	}

	[Test]
	public void LockedTaskStaysLocked()
	{
		Assert.That(TargetRules.TaskBias(-10f, 3), Is.EqualTo(-10f));
	}

	[Test]
	public void SteppersGoByFiveThenTen()
	{
		Assert.That(TargetRules.Next(0, 1), Is.EqualTo(5));
		Assert.That(TargetRules.Next(50, 1), Is.EqualTo(60));
		Assert.That(TargetRules.Next(60, -1), Is.EqualTo(50));
		Assert.That(TargetRules.Next(50, -1), Is.EqualTo(45));
		Assert.That(TargetRules.Next(0, -1), Is.EqualTo(0));
		Assert.That(TargetRules.Next(TargetRules.Highest, 1), Is.EqualTo(TargetRules.Highest));
	}

	[Test]
	public void MaximumStepsRoundTheMinimum()
	{
		Assert.That(TargetRules.NextMax(0, 20, 1), Is.EqualTo(20));
		Assert.That(TargetRules.NextMax(20, 20, -1), Is.EqualTo(0));
		Assert.That(TargetRules.NextMax(30, 20, -1), Is.EqualTo(25));
		Assert.That(TargetRules.NextMax(0, 0, 1), Is.EqualTo(5));
	}

	[Test]
	public void BarFillsToTheGoal()
	{
		Assert.That(TargetRules.Fill(15, 10, 30), Is.EqualTo(0.5f));
		Assert.That(TargetRules.Fill(60, 10, 30), Is.EqualTo(1f));
		Assert.That(TargetRules.Fill(5, 10, 0), Is.EqualTo(0.5f));
		Assert.That(TargetRules.Fill(5, 0, 0), Is.EqualTo(0f));
	}

	[Test]
	public void TargetsSurviveASave()
	{
		string[] ids = { "stone", "wood", "rawIron" };
		string text = TargetRules.Encode(ids, new int[] { 0, 10, 50 }, new int[] { 0, 30, 0 }, auto: true);
		Assert.That(text, Is.EqualTo("auto;wood:10-30,rawIron:50-0"));
		int[] min = { 9, 9, 9 };
		int[] max = { 9, 9, 9 };
		Assert.That(TargetRules.Decode(text, ids, min, max), Is.True);
		Assert.That(min, Is.EqualTo(new int[] { 0, 10, 50 }));
		Assert.That(max, Is.EqualTo(new int[] { 0, 30, 0 }));
	}

	[Test]
	public void SaveTextWithoutModeOrWithRubbish()
	{
		string[] ids = { "stone", "wood" };
		Assert.That(TargetRules.Encode(ids, new int[2], new int[2], auto: false), Is.EqualTo(string.Empty));
		Assert.That(TargetRules.Encode(ids, new int[2], new int[2], auto: true), Is.EqualTo("auto;"));
		int[] min = new int[2];
		int[] max = new int[2];
		Assert.That(TargetRules.Decode("gold:1-2,wood,stone:x-3,wood:40-20", ids, min, max), Is.False);
		Assert.That(min, Is.EqualTo(new int[] { 0, 40 }));
		Assert.That(max, Is.EqualTo(new int[] { 0, 40 }));
		Assert.That(TargetRules.Decode("auto;", ids, min, max), Is.True);
		Assert.That(min, Is.EqualTo(new int[] { 0, 0 }));
		Assert.That(TargetRules.Decode(null, ids, min, max), Is.False);
	}

	[Test]
	public void ATaskIsWeighedByWhatItMostlyYields()
	{
		// kind 0 stone wanted (+2), kind 1 iron over its maximum (-2).
		System.Func<int, int> steps = kind => (kind == 0) ? 2 : -2;
		Assert.That(TargetRules.Weighted(new[] { 3, 7 }, steps), Is.EqualTo(-1), "an iron vein with some stone waits");
		Assert.That(TargetRules.Weighted(new[] { 10, 0 }, steps), Is.EqualTo(2), "a stone quarry is wanted");
		Assert.That(TargetRules.Weighted(new[] { 5, 5 }, steps), Is.EqualTo(0));
		Assert.That(TargetRules.Weighted(new[] { 0, 0 }, steps), Is.EqualTo(0), "nothing yielded");
	}

	[Test]
	public void TheAutoBoxIsSavedAndRead()
	{
		string[] ids = { "stone", "glass" };
		string text = TargetRules.Encode(ids, new[] { 10, 0 }, new[] { 30, 0 }, true, new[] { false, true });
		Assert.That(text, Is.EqualTo("auto;stone:10-30,glass:0-0!"));
		int[] min = new int[2];
		int[] max = new int[2];
		bool[] manual = new bool[2];
		Assert.That(TargetRules.Decode(text, ids, min, max, manual), Is.True);
		Assert.That(min, Is.EqualTo(new[] { 10, 0 }));
		Assert.That(manual, Is.EqualTo(new[] { false, true }));
		Assert.That(TargetRules.Decode("stone:5-9", ids, min, max), Is.False, "an old save without boxes still reads");
		Assert.That(min[0], Is.EqualTo(5));
	}
}
