using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

[TestFixture]
public class DistributionRulesTests
{
	[TestCase(0, 10, 2)]
	[TestCase(-3, 10, 2)]
	[TestCase(1, 10, 1)]
	[TestCase(9, 10, 1)]
	[TestCase(10, 10, 0)]
	[TestCase(550, 10, 0)]
	public void ScarcityBoost(int stock, int below, int expected)
	{
		Assert.That(DistributionRules.ScarcityBoost(stock, below), Is.EqualTo(expected));
	}

	[TestCase(3, 2, 5)]
	[TestCase(3, 1, 4)]
	[TestCase(5, 2, 5)]
	[TestCase(1, 2, 3)]
	[TestCase(0, 2, 0)]
	[TestCase(3, 0, 3)]
	public void EffectiveKeepsNeverAndCaps(int manual, int boost, int expected)
	{
		Assert.That(DistributionRules.Effective(manual, boost), Is.EqualTo(expected));
	}

	[Test]
	public void SmallTeamHasNoSpecialists()
	{
		Assert.That(DistributionRules.SpecialistWeight(1, 6, 20), Is.EqualTo(0f));
		Assert.That(DistributionRules.SpecialistWeight(6, 6, 20), Is.EqualTo(0f));
	}

	[Test]
	public void WeightGrowsWithTheTeam()
	{
		Assert.That(DistributionRules.SpecialistWeight(13, 6, 20), Is.EqualTo(0.5f).Within(1e-5));
		Assert.That(DistributionRules.SpecialistWeight(20, 6, 20), Is.EqualTo(1f));
		Assert.That(DistributionRules.SpecialistWeight(60, 6, 20), Is.EqualTo(1f));
		Assert.That(DistributionRules.SpecialistWeight(7, 6, 6), Is.EqualTo(1f));
	}

	[Test]
	public void SkillBiasByTierAndWeight()
	{
		Assert.That(DistributionRules.SkillBias(0, 1f, 2f), Is.EqualTo(0f));
		Assert.That(DistributionRules.SkillBias(3, 1f, 2f), Is.EqualTo(2f).Within(1e-5));
		Assert.That(DistributionRules.SkillBias(3, 0.5f, 2f), Is.EqualTo(1f).Within(1e-5));
		Assert.That(DistributionRules.SkillBias(1, 1f, 3f), Is.EqualTo(1f).Within(1e-5));
		Assert.That(DistributionRules.SkillBias(9, 1f, 2f), Is.EqualTo(2f).Within(1e-5));
		Assert.That(DistributionRules.SkillBias(3, 0f, 2f), Is.EqualTo(0f));
	}
}
