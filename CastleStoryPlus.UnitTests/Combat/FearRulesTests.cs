using CastleStoryPlus.Combat;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Combat;

[TestFixture]
public class FearRulesTests
{
	[Test]
	public void AnEnemyWithinTheRadiusAcrossIsNear()
	{
		Assert.That(FearRules.Near(0f, 10f, 0f, 6f, 10f, 8f, 10f), Is.True);
		Assert.That(FearRules.Near(0f, 10f, 0f, 8f, 10f, 8f, 10f), Is.False);
	}

	[Test]
	public void AnEnemyFarAboveOrBelowIsNotNear()
	{
		Assert.That(FearRules.Near(0f, 10f, 0f, 1f, 19f, 1f, 10f), Is.True);
		Assert.That(FearRules.Near(0f, 10f, 0f, 1f, 21f, 1f, 10f), Is.False);
		Assert.That(FearRules.Near(0f, 10f, 0f, 1f, -1f, 1f, 10f), Is.False);
	}

	[Test]
	public void ASmallRadiusStillReachesMinHeightUpOrDown()
	{
		Assert.That(FearRules.Near(0f, 10f, 0f, 1f, 10f + FearRules.MinHeight, 0f, 3f), Is.True);
		Assert.That(FearRules.Near(0f, 10f, 0f, 1f, 10f + FearRules.MinHeight + 0.5f, 0f, 3f), Is.False);
	}

	[Test]
	public void NoRadiusIsNeverNear()
	{
		Assert.That(FearRules.Near(0f, 0f, 0f, 0f, 0f, 0f, 0f), Is.False);
	}

	[Test]
	public void AHitAlwaysScaresAnEnemyNearOnlyWithTheNearTrigger()
	{
		Assert.That(FearRules.Scared(FearTrigger.Near, enemyNear: true, attacked: false), Is.True);
		Assert.That(FearRules.Scared(FearTrigger.Attacked, enemyNear: true, attacked: false), Is.False);
		Assert.That(FearRules.Scared(FearTrigger.Attacked, enemyNear: false, attacked: true), Is.True);
		Assert.That(FearRules.Scared(FearTrigger.Near, enemyNear: false, attacked: true), Is.True);
		Assert.That(FearRules.Scared(FearTrigger.Near, enemyNear: false, attacked: false), Is.False);
	}

	[Test]
	public void CalmOnlyOnceNoEnemyWasNearForTheCalmSeconds()
	{
		Assert.That(FearRules.Calm(107.9f, 100f, 8f), Is.False);
		Assert.That(FearRules.Calm(108f, 100f, 8f), Is.True);
	}

	[Test]
	public void ArrivedWithinTheArriveDistance()
	{
		Assert.That(FearRules.Arrived(16f, 4f), Is.True);
		Assert.That(FearRules.Arrived(16.1f, 4f), Is.False);
	}

	[Test]
	public void OnlyTheFightFallbackFightsWhenCornered()
	{
		Assert.That(FearRules.FightsWhenCornered(FearFallback.Fight), Is.True);
		Assert.That(FearRules.FightsWhenCornered(FearFallback.Hold), Is.False);
	}
}
