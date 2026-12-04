using CastleStoryPlus.Army;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Army;

[TestFixture]
public class BackToWorkRulesTests
{
	[Test]
	public void EverySoldierGetsTheOrder()
	{
		Assert.That(BackToWorkRules.SendOrder(builder: false, inIdleGroup: false), Is.True);
		Assert.That(BackToWorkRules.SendOrder(builder: false, inIdleGroup: true), Is.True);
	}

	[Test]
	public void OnlyBuildersInTheIdleGroupGetTheOrder()
	{
		Assert.That(BackToWorkRules.SendOrder(builder: true, inIdleGroup: true), Is.True);
		Assert.That(BackToWorkRules.SendOrder(builder: true, inIdleGroup: false), Is.False);
	}

	[Test]
	public void TheHostCarriesOutTheOrderForSoldiersAndForBuildersOnACallToArmsRun()
	{
		Assert.That(BackToWorkRules.Accept(builder: false, onCallToArmsRun: false), Is.True);
		Assert.That(BackToWorkRules.Accept(builder: true, onCallToArmsRun: true), Is.True);
		Assert.That(BackToWorkRules.Accept(builder: true, onCallToArmsRun: false), Is.False);
	}

	[Test]
	public void ASoldierWhoseKitIsAwayResumesAtOnce()
	{
		Assert.That(BackToWorkRules.ResumeAtOnce(host: true, players: true, backToWorkOrder: true, builder: true), Is.True);
	}

	[TestCase(false, true, true, true)]
	[TestCase(true, false, true, true)]
	[TestCase(true, true, false, true)]
	[TestCase(true, true, true, false)]
	public void NoResumeOffTheHostForEnemiesOtherOrdersOrWhileArmed(bool host, bool players, bool order, bool builder)
	{
		Assert.That(BackToWorkRules.ResumeAtOnce(host, players, order, builder), Is.False);
	}

	[Test]
	public void WithNoStandAtAllTheSoldierStaysArmed()
	{
		Assert.That((int)BackToWorkRules.WhenNoRoom(0, anyStand: false), Is.EqualTo((int)BackToWorkRules.NoRoom.GiveUp));
		Assert.That((int)BackToWorkRules.WhenNoRoom(BackToWorkRules.StoreRetries, anyStand: false), Is.EqualTo((int)BackToWorkRules.NoRoom.GiveUp));
	}

	[Test]
	public void ItLooksAgainThenPutsTheKitDownByAStand()
	{
		for (int attempt = 0; attempt < BackToWorkRules.StoreRetries; attempt++)
		{
			Assert.That((int)BackToWorkRules.WhenNoRoom(attempt, anyStand: true), Is.EqualTo((int)BackToWorkRules.NoRoom.Retry), "attempt " + attempt);
		}
		Assert.That((int)BackToWorkRules.WhenNoRoom(BackToWorkRules.StoreRetries, anyStand: true), Is.EqualTo((int)BackToWorkRules.NoRoom.DropAtStand));
		Assert.That((int)BackToWorkRules.WhenNoRoom(BackToWorkRules.StoreRetries + 5, anyStand: true), Is.EqualTo((int)BackToWorkRules.NoRoom.DropAtStand));
	}

	[Test]
	public void TheWaitBeforeTheDropIsShort()
	{
		Assert.That(BackToWorkRules.StoreRetrySeconds, Is.GreaterThan(0f));
		Assert.That(BackToWorkRules.StoreRetries * BackToWorkRules.StoreRetrySeconds, Is.LessThanOrEqualTo(10f));
	}
}
