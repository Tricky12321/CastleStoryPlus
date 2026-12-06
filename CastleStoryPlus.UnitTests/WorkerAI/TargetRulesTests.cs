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
		Assert.That(TargetRules.Adjust(0, 50, 0), Is.EqualTo(2));
		Assert.That(TargetRules.Adjust(49, 50, 100), Is.EqualTo(2));
	}

	[Test]
	public void InsideTheRangeIsAsSet()
	{
		Assert.That(TargetRules.Adjust(10, 10, 30), Is.EqualTo(0));
		Assert.That(TargetRules.Adjust(30, 10, 30), Is.EqualTo(0));
	}

	[Test]
	public void AboveMaximumWaitsButIsNotLocked()
	{
		Assert.That(TargetRules.Adjust(31, 10, 30), Is.EqualTo(-2));
		Assert.That(TargetRules.Effective(1, -2), Is.EqualTo(1));
		Assert.That(TargetRules.Effective(3, -2), Is.EqualTo(1));
	}

	[Test]
	public void NeverStaysNeverAndTheTopHolds()
	{
		Assert.That(TargetRules.Effective(0, 2), Is.EqualTo(0));
		Assert.That(TargetRules.Effective(4, 2), Is.EqualTo(5));
		Assert.That(TargetRules.Effective(3, 2), Is.EqualTo(5));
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
}
