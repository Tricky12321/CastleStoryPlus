using CastleStoryPlus.Army;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Army;

[TestFixture]
public class RackSortRulesTests
{
	private const float Bonus = 25f;

	[Test]
	public void StandOfTheSameClassBeatsEmptyStand()
	{
		float same = RackSortRules.Bonus(1, 0, 10, Bonus);
		float empty = RackSortRules.Bonus(0, 0, 10, Bonus);
		Assert.That(same, Is.GreaterThan(empty));
	}

	[Test]
	public void EmptyStandBeatsStandOfAnotherClass()
	{
		float empty = RackSortRules.Bonus(0, 0, 10, Bonus);
		float other = RackSortRules.Bonus(0, 4, 10, Bonus);
		Assert.That(empty, Is.GreaterThan(other));
		Assert.That(other, Is.EqualTo(0f));
	}

	[Test]
	public void FullerStandOfTheSameClassIsFinishedFirst()
	{
		Assert.That(RackSortRules.Bonus(8, 0, 10, Bonus), Is.GreaterThan(RackSortRules.Bonus(2, 0, 10, Bonus)));
	}

	[Test]
	public void MixedStandWithTheClassStillCountsAsSameClass()
	{
		Assert.That(RackSortRules.Bonus(3, 5, 10, Bonus), Is.GreaterThan(0f));
	}

	[Test]
	public void FillIsCappedAndNoCapacityIsSafe()
	{
		Assert.That(RackSortRules.Bonus(20, 0, 10, Bonus), Is.EqualTo(Bonus).Within(0.001f));
		Assert.That(RackSortRules.Bonus(3, 0, 0, Bonus), Is.EqualTo(Bonus).Within(0.001f));
	}

	[Test]
	public void SwitchedOffBonusIsZero()
	{
		Assert.That(RackSortRules.Bonus(3, 0, 10, 0f), Is.EqualTo(0f));
	}
}
