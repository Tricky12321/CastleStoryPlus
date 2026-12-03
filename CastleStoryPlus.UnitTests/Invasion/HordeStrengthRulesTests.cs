using CastleStoryPlus.Invasion;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Invasion;

[TestFixture]
public class HordeStrengthRulesTests
{
	[Test]
	public void AStrengthOfOneLeavesTheBudgetAlone()
	{
		Assert.That(HordeStrengthRules.WaveBudget(40f, 1f, 150), Is.EqualTo(40f));
	}

	[Test]
	public void ABudgetGrowsAndShrinksWithTheStrength()
	{
		Assert.That(HordeStrengthRules.WaveBudget(40f, 2f, 150), Is.EqualTo(80f));
		Assert.That(HordeStrengthRules.WaveBudget(40f, 0.5f, 150), Is.EqualTo(20f));
	}

	[Test]
	public void AGrowingBudgetStopsAtTheCap()
	{
		// 150 enemies at about 6 a piece.
		Assert.That(HordeStrengthRules.WaveBudget(500f, 3f, 150), Is.EqualTo(150f * HordeStrengthRules.AverageUnitCost));
	}

	[Test]
	public void AWaveBiggerThanTheCapIsNotCutDown()
	{
		Assert.That(HordeStrengthRules.WaveBudget(1200f, 3f, 150), Is.EqualTo(1200f));
	}

	[Test]
	public void ASmallerStrengthIsNeverCapped()
	{
		Assert.That(HordeStrengthRules.WaveBudget(1200f, 0.5f, 150), Is.EqualTo(600f));
	}

	[Test]
	public void NoBudgetStaysNone()
	{
		Assert.That(HordeStrengthRules.WaveBudget(0f, 3f, 150), Is.EqualTo(0f));
	}

	// x, z, far enough from the players' blocks (1) or not (0), per spawn point.
	private static readonly float[] Map = { 0f, 0f, 1f, 30f, 0f, 1f, 400f, 0f, 1f, 0f, 500f, 0f };

	[Test]
	public void TheSecondFrontIsFarFromTheFirst()
	{
		for (double roll = 0.0; roll < 1.0; roll += 0.05)
		{
			int picked = HordeStrengthRules.PickFlank(Map, 0f, 0f, roll);
			// Points 2 (30 blocks) and the first itself are too near; 3 and 4 are fine, 4 is not far from the players.
			Assert.That(picked, Is.EqualTo(2), "roll " + roll);
		}
	}

	[Test]
	public void WithoutAFarEnoughPointThereIsNoSecondFront()
	{
		float[] near = { 0f, 0f, 1f, 30f, 0f, 1f };
		Assert.That(HordeStrengthRules.PickFlank(near, 0f, 0f, 0.5), Is.EqualTo(-1));
		Assert.That(HordeStrengthRules.PickFlank(new float[0], 0f, 0f, 0.5), Is.EqualTo(-1));
		Assert.That(HordeStrengthRules.PickFlank(null, 0f, 0f, 0.5), Is.EqualTo(-1));
	}

	[Test]
	public void WhenNoneIsFarFromThePlayersAnyFarEnoughPointDoes()
	{
		float[] points = { 0f, 0f, 0f, 200f, 0f, 0f, 0f, 200f, 0f };
		int picked = HordeStrengthRules.PickFlank(points, 0f, 0f, 0.9);
		Assert.That(picked, Is.AnyOf(1, 2));
	}

	[Test]
	public void FartherPointsAreLikelier()
	{
		// Points at 100 and 300 blocks: weights 10000 and 90000, so the near one has 10%.
		float[] points = { 100f, 0f, 1f, 300f, 0f, 1f };
		Assert.That(HordeStrengthRules.PickFlank(points, 0f, 0f, 0.05), Is.EqualTo(0));
		Assert.That(HordeStrengthRules.PickFlank(points, 0f, 0f, 0.5), Is.EqualTo(1));
	}

	[Test]
	public void AConquestAttackGrowsAndShrinksWithTheStrength()
	{
		Assert.That(HordeStrengthRules.RaidAggro(12f, 2f, 150), Is.EqualTo(24f));
		Assert.That(HordeStrengthRules.RaidAggro(12f, 0.5f, 150), Is.EqualTo(6f));
		Assert.That(HordeStrengthRules.RaidAggro(12f, 1f, 150), Is.EqualTo(12f));
	}

	[Test]
	public void AConquestAttackStopsAtTheCapInAggro()
	{
		Assert.That(HordeStrengthRules.RaidAggro(400f, 3f, 150), Is.EqualTo(150f * HordeStrengthRules.AverageUnitAggro));
		Assert.That(HordeStrengthRules.RaidAggro(900f, 3f, 150), Is.EqualTo(900f));
	}

	[Test]
	public void AnInvasionWaveEnemyCounts()
	{
		Assert.That(HordeStrengthRules.IsHordeUnit(true, false, 3, false), Is.True);
	}

	[Test]
	public void AConquestAttackerOfAPlayersCrystalCounts()
	{
		Assert.That(HordeStrengthRules.IsHordeUnit(true, false, 0, true), Is.True);
	}

	[Test]
	public void ACrystalDefenderDoesNot()
	{
		Assert.That(HordeStrengthRules.IsHordeUnit(true, false, 0, false), Is.False);
	}

	[Test]
	public void ATreasureGuardDoesNot()
	{
		Assert.That(HordeStrengthRules.IsHordeUnit(true, true, 0, true), Is.False);
		Assert.That(HordeStrengthRules.IsHordeUnit(true, true, 2, false), Is.False);
	}

	[Test]
	public void AUnitOfAPlayerFactionDoesNot()
	{
		Assert.That(HordeStrengthRules.IsHordeUnit(false, false, 3, true), Is.False);
	}

	[Test]
	public void EveryPlayerBeyondTheFirstAddsTheShare()
	{
		Assert.That(HordeStrengthRules.Effective(1f, 0.5f, 1), Is.EqualTo(1f));
		Assert.That(HordeStrengthRules.Effective(1f, 0.5f, 2), Is.EqualTo(1.5f));
		Assert.That(HordeStrengthRules.Effective(1f, 0.5f, 3), Is.EqualTo(2f));
		Assert.That(HordeStrengthRules.Effective(2f, 0.5f, 3), Is.EqualTo(4f));
		Assert.That(HordeStrengthRules.Effective(1.5f, 1f, 4), Is.EqualTo(6f));
	}

	[Test]
	public void NoShareOrNoPlayersLeavesTheMultiplier()
	{
		Assert.That(HordeStrengthRules.Effective(1.5f, 0f, 4), Is.EqualTo(1.5f));
		Assert.That(HordeStrengthRules.Effective(1.5f, 0.5f, 0), Is.EqualTo(1.5f));
		Assert.That(HordeStrengthRules.Effective(1.5f, -1f, 4), Is.EqualTo(1.5f));
		Assert.That(HordeStrengthRules.Effective(1.5f, float.NaN, 4), Is.EqualTo(1.5f));
		Assert.That(HordeStrengthRules.Effective(float.NaN, 0.5f, 4), Is.EqualTo(1f));
	}

	[Test]
	public void ThePlayersAreTheOwnersOfThePlayerFactions()
	{
		Assert.That(HordeStrengthRules.Players(new[] { 1, 1, 0, 0 }), Is.EqualTo(2));
		// Five players on four colours, one colour shared.
		Assert.That(HordeStrengthRules.Players(new[] { 1, 2, 1, 1 }), Is.EqualTo(5));
		Assert.That(HordeStrengthRules.Players(new int[0]), Is.EqualTo(1));
		Assert.That(HordeStrengthRules.Players(null), Is.EqualTo(1));
		Assert.That(HordeStrengthRules.Players(new[] { 0, -2 }), Is.EqualTo(1));
	}

	[Test]
	public void TheLobbyShowsTheResultAndWhereItComesFrom()
	{
		Assert.That(HordeStrengthRules.Describe(1f, 0.5f, 3), Is.EqualTo("x2.0 (1.0 + 50% x 2 extra players)"));
		Assert.That(HordeStrengthRules.Describe(1f, 0.5f, 2), Is.EqualTo("x1.5 (1.0 + 50% x 1 extra player)"));
		Assert.That(HordeStrengthRules.Describe(1.5f, 0.5f, 1), Is.EqualTo("x1.5"));
		Assert.That(HordeStrengthRules.Describe(2f, 0f, 4), Is.EqualTo("x2.0"));
	}

	[Test]
	public void EffectiveStrengthIsCappedForLargeGroups()
	{
		Assert.That(HordeStrengthRules.Effective(3f, 1f, 8), Is.EqualTo(HordeStrengthRules.MaxEffective));
		Assert.That(HordeStrengthRules.Effective(1f, 0.5f, 3), Is.EqualTo(2f).Within(0.0001f));
	}
}
