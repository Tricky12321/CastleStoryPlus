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
}
