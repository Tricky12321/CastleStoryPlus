using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

[TestFixture]
public class NearConsumerRulesTests
{
	[Test]
	public void NearerStockpileIsWorthMore()
	{
		Assert.That(NearConsumerRules.Bonus(5f, 30f, 20f), Is.GreaterThan(NearConsumerRules.Bonus(25f, 30f, 20f)));
	}

	[Test]
	public void FullBonusAtTheWorkshopHalfAtTheEdge()
	{
		Assert.That(NearConsumerRules.Bonus(0f, 30f, 20f), Is.EqualTo(20f).Within(0.001f));
		Assert.That(NearConsumerRules.Bonus(30f, 30f, 20f), Is.EqualTo(10f).Within(0.001f));
	}

	[Test]
	public void NothingBeyondTheRadiusOrWithoutSettings()
	{
		Assert.That(NearConsumerRules.Bonus(31f, 30f, 20f), Is.EqualTo(0f));
		Assert.That(NearConsumerRules.Bonus(5f, 0f, 20f), Is.EqualTo(0f));
		Assert.That(NearConsumerRules.Bonus(5f, 30f, 0f), Is.EqualTo(0f));
		Assert.That(NearConsumerRules.Bonus(-1f, 30f, 20f), Is.EqualTo(0f));
	}

	[Test]
	public void NearestWorkshopWins()
	{
		Assert.That(NearConsumerRules.Best(new[] { 20f, 4f, 40f }, 3, 30f, 20f), Is.EqualTo(NearConsumerRules.Bonus(4f, 30f, 20f)).Within(0.001f));
		Assert.That(NearConsumerRules.Best(new[] { 40f }, 1, 30f, 20f), Is.EqualTo(0f));
		Assert.That(NearConsumerRules.Best(new float[0], 0, 30f, 20f), Is.EqualTo(0f));
	}
}
