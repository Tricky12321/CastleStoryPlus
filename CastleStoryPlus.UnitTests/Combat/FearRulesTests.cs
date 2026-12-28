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

	[Test]
	public void TheDefaultSightReachesFartherThanTheOldDefault()
	{
		// #312: workers saw a charging enemy too late at 10 blocks.
		Assert.That(FearRules.DefaultDistance, Is.GreaterThanOrEqualTo(2 * FearRules.OldDefaultDistance));
		Assert.That(FearRules.DefaultDistance, Is.LessThanOrEqualTo(40));
	}

	[Test]
	public void OnlyTheOldDefaultDistanceIsMovedToTheNewDefault()
	{
		Assert.That(FearRules.MigratedDistance(FearRules.OldDefaultDistance), Is.EqualTo(FearRules.DefaultDistance));
		Assert.That(FearRules.MigratedDistance(15), Is.EqualTo(15));
		Assert.That(FearRules.MigratedDistance(3), Is.EqualTo(3));
		Assert.That(FearRules.MigratedDistance(FearRules.DefaultDistance), Is.EqualTo(FearRules.DefaultDistance));
	}

	[Test]
	public void AFartherSightDoesNotWidenTheShelterDangerRadius()
	{
		Assert.That(FearRules.ShelterDangerRadius(FearRules.DefaultDistance), Is.EqualTo(FearRules.ShelterRadius));
		Assert.That(FearRules.ShelterDangerRadius(40f), Is.EqualTo(FearRules.ShelterRadius));
		Assert.That(FearRules.ShelterDangerRadius(6f), Is.EqualTo(6f));
	}

	[Test]
	public void EnemiesAreCheckedAtLeastFourTimesASecond()
	{
		// #312: the check every half second added to the time before a worker ran.
		Assert.That(FearRules.CheckSeconds, Is.LessThanOrEqualTo(0.25f));
		Assert.That(FearRules.CheckSeconds, Is.GreaterThan(0f));
	}
}
