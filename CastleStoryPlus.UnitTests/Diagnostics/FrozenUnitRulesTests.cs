using CastleStoryPlus.Diagnostics;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Diagnostics;

// Issue #199: the watchdog that logs a player's bricktron that looks frozen.
[TestFixture]
public class FrozenUnitRulesTests
{
	// A player's live bricktron on the host, active, in a task, standing without work.
	private static FrozenUnitRules.Facts Standing()
	{
		return new FrozenUnitRules.Facts { Players = true, ActiveInHierarchy = true, Host = true };
	}

	[Test]
	public void ABricktronStandingWithoutWorkOrReasonIsStalled()
	{
		Assert.That(FrozenUnitRules.Classify(Standing()), Is.EqualTo(FrozenUnitRules.Kind.Stalled));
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
	public void TheHierarchyComesFirstAndCountsOnClientsToo()
	{
		FrozenUnitRules.Facts inTask = Standing();
		inTask.Host = false;
		inTask.ActiveInHierarchy = false;
		inTask.UnderReleased = true;
		inTask.UnderPool = true;
		inTask.HasWork = true;
		Assert.That(FrozenUnitRules.Classify(inTask), Is.EqualTo(FrozenUnitRules.Kind.InReleasedTask));
		inTask.UnderReleased = false;
		Assert.That(FrozenUnitRules.Classify(inTask), Is.EqualTo(FrozenUnitRules.Kind.InPool));
		inTask.UnderPool = false;
		Assert.That(FrozenUnitRules.Classify(inTask), Is.EqualTo(FrozenUnitRules.Kind.Inactive));
	}

	[Test]
	public void AClientNeverReportsAStall()
	{
		FrozenUnitRules.Facts client = Standing();
		client.Host = false;
		Assert.That(FrozenUnitRules.Classify(client), Is.EqualTo(FrozenUnitRules.Kind.None));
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
		Assert.That(FrozenUnitRules.Report(FrozenUnitRules.Kind.None, 0f, 10000f, false), Is.False);
	}

	[Test]
	public void ARepeatedLineWaitsItsTime()
	{
		Assert.That(FrozenUnitRules.Repeat(10f, 10f + FrozenUnitRules.RepeatSeconds - 1f), Is.False);
		Assert.That(FrozenUnitRules.Repeat(10f, 10f + FrozenUnitRules.RepeatSeconds), Is.True);
	}

	[Test]
	public void PoolContainersAreKnownByName()
	{
		Assert.That(FrozenUnitRules.IsPoolName("GameObjectPool Labor"), Is.True);
		Assert.That(FrozenUnitRules.IsPoolName("POOL"), Is.True);
		Assert.That(FrozenUnitRules.IsPoolName("CharactersHolder"), Is.False);
		Assert.That(FrozenUnitRules.IsPoolName(null), Is.False);
	}
}
