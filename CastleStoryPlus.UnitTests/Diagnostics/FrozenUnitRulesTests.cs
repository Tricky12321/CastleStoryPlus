using CastleStoryPlus.Diagnostics;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Diagnostics;

// Issue #199: the watchdog that logs a player's bricktron that looks frozen.
[TestFixture]
public class FrozenUnitRulesTests
{
	// A player's live bricktron, active, in its own live task group's crew holder.
	private static FrozenUnitRules.Facts InPlace()
	{
		return new FrozenUnitRules.Facts { Players = true, ActiveInHierarchy = true, HasGroup = true, InOwnHolder = true };
	}

	// The same on the host with the stall watch on, standing without work or a reason to wait.
	private static FrozenUnitRules.Facts Standing()
	{
		FrozenUnitRules.Facts facts = InPlace();
		facts.WatchStall = true;
		return facts;
	}

	[Test]
	public void ABricktronInPlaceIsFine()
	{
		Assert.That(FrozenUnitRules.Classify(InPlace()), Is.EqualTo(FrozenUnitRules.Kind.None));
	}

	[Test]
	public void WithoutTheStallWatchStandingStillIsFine()
	{
		FrozenUnitRules.Facts facts = Standing();
		facts.WatchStall = false;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
	}

	[Test]
	public void WithTheStallWatchABricktronStandingWithoutWorkOrReasonIsStalled()
	{
		Assert.That(FrozenUnitRules.Classify(Standing()), Is.EqualTo(FrozenUnitRules.Kind.Stalled));
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.Stalled), Is.False);
	}

	[Test]
	public void DeadPooledPhasedOutAndEnemyBricktronsAreNeverFrozen()
	{
		FrozenUnitRules.Facts released = Standing();
		released.Released = true;
		released.ActiveInHierarchy = false;
		FrozenUnitRules.Facts phasedOut = Standing();
		phasedOut.PhasedOut = true;
		FrozenUnitRules.Facts dead = Standing();
		dead.Dead = true;
		FrozenUnitRules.Facts enemy = Standing();
		enemy.Players = false;
		Assert.That(FrozenUnitRules.Classify(released), Is.EqualTo(FrozenUnitRules.Kind.None));
		Assert.That(FrozenUnitRules.Classify(phasedOut), Is.EqualTo(FrozenUnitRules.Kind.None));
		Assert.That(FrozenUnitRules.Classify(dead), Is.EqualTo(FrozenUnitRules.Kind.None));
		Assert.That(FrozenUnitRules.Classify(enemy), Is.EqualTo(FrozenUnitRules.Kind.None));
	}

	[Test]
	public void TheHierarchyComesFirst()
	{
		FrozenUnitRules.Facts facts = InPlace();
		facts.ActiveInHierarchy = false;
		facts.UnderReleased = true;
		facts.UnderPool = true;
		facts.HasGroup = false;
		facts.InOwnHolder = false;
		facts.HasWork = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.InReleasedTask));
		facts.UnderReleased = false;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.InPool));
		facts.UnderPool = false;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.Inactive));
		facts.ActiveInHierarchy = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.NoGroup));
		facts.HasGroup = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.WrongHolder));
		facts.InOwnHolder = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
	}

	[Test]
	public void HierarchyKindsAreAnomalies()
	{
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.Inactive), Is.True);
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.InPool), Is.True);
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.InReleasedTask), Is.True);
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.NoGroup), Is.True);
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.WrongHolder), Is.True);
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.None), Is.False);
	}

	[Test]
	public void WorkOrAReasonToWaitIsNoStall()
	{
		FrozenUnitRules.Facts facts = Standing();
		facts.HasWork = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
		facts = Standing();
		facts.InIdleGroup = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
		facts = Standing();
		facts.HoldsPosition = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
		facts = Standing();
		facts.Held = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
		facts = Standing();
		facts.Fighting = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
		facts = Standing();
		facts.Chilling = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
		facts = Standing();
		facts.Moved = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
	}

	[Test]
	public void AnEpisodeIsReportedOnceWhenItHasLastedLongEnough()
	{
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.Stalled, 100f, 100f + FrozenUnitRules.StallSeconds - 1f, false), Is.False);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.Stalled, 100f, 100f + FrozenUnitRules.StallSeconds, false), Is.True);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.Stalled, 100f, 100f + FrozenUnitRules.StallSeconds, true), Is.False);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.Inactive, 100f, 100f + FrozenUnitRules.HierarchySeconds - 1f, false), Is.False);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.Inactive, 100f, 100f + FrozenUnitRules.HierarchySeconds, false), Is.True);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.WrongHolder, 100f, 100f + FrozenUnitRules.HierarchySeconds, false), Is.True);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.None, 0f, 10000f, false), Is.False);
	}

	[Test]
	public void ARepeatedLineWaitsItsTime()
	{
		Assert.That(FrozenUnitRules.Repeat(10f, 10f + FrozenUnitRules.RepeatSeconds - 1f), Is.False);
		Assert.That(FrozenUnitRules.Repeat(10f, 10f + FrozenUnitRules.RepeatSeconds), Is.True);
	}

	[TestCase(true, true, true)]
	[TestCase(true, false, true)]
	[TestCase(false, true, true)]
	[TestCase(false, false, false)]
	public void AClientWatchesOnlyItsOwnBricktrons(bool host, bool ownTeam, bool expected)
	{
		Assert.That(FrozenUnitRules.Watches(host, ownTeam), Is.EqualTo(expected));
	}

	// Issue #274: a bricktron whose behaviour tree no longer runs, or that waits for a player's order it no longer has.
	[Test]
	public void AStoppedBehaviourAndALostOrderAreAnomalies()
	{
		FrozenUnitRules.Facts stopped = InPlace();
		stopped.BehaviourStopped = true;
		stopped.WaitsForLostOrder = true;
		Assert.That(FrozenUnitRules.Classify(stopped), Is.EqualTo(FrozenUnitRules.Kind.Stopped));
		FrozenUnitRules.Facts lost = InPlace();
		lost.WaitsForLostOrder = true;
		Assert.That(FrozenUnitRules.Classify(lost), Is.EqualTo(FrozenUnitRules.Kind.LostOrder));
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.Stopped), Is.True);
		Assert.That(FrozenUnitRules.IsAnomaly(FrozenUnitRules.Kind.LostOrder), Is.True);
	}

	[Test]
	public void AStoppedBehaviourIsReportedWithoutTheStallWatchAndAfterTheHierarchy()
	{
		FrozenUnitRules.Facts facts = InPlace();
		facts.BehaviourStopped = true;
		facts.WatchStall = false;
		facts.HasWork = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.Stopped));
		facts.InOwnHolder = false;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.WrongHolder));
		facts.InOwnHolder = true;
		facts.PhasedOut = true;
		Assert.That(FrozenUnitRules.Classify(facts), Is.EqualTo(FrozenUnitRules.Kind.None));
	}

	[Test]
	public void StoppedAndLostOrderAreReportedAfterTheirTime()
	{
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.Stopped, 100f, 100f + FrozenUnitRules.HierarchySeconds - 1f, false), Is.False);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.Stopped, 100f, 100f + FrozenUnitRules.HierarchySeconds, false), Is.True);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.LostOrder, 100f, 100f + FrozenUnitRules.LostOrderSeconds - 1f, false), Is.False);
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.LostOrder, 100f, 100f + FrozenUnitRules.LostOrderSeconds, false), Is.True);
	}
}
