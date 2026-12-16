using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

[TestFixture]
public class PickUpRulesTests
{
	[Test]
	public void ANotARackIsLeftToTheGame()
	{
		Assert.That(PickUpRules.ForTarget(false, false, true), Is.EqualTo(PickUpRules.Way.AsGiven));
		Assert.That(PickUpRules.ForTarget(false, false, false), Is.EqualTo(PickUpRules.Way.AsGiven));
	}

	[Test]
	public void ARackTheWorkerCarriesIsLeftToTheGame()
	{
		Assert.That(PickUpRules.ForTarget(true, true, true), Is.EqualTo(PickUpRules.Way.AsGiven));
	}

	[Test]
	public void ARackWithSomethingThatFitsGivesAnItem()
	{
		Assert.That(PickUpRules.ForTarget(true, false, true), Is.EqualTo(PickUpRules.Way.TakeItem));
	}

	[Test]
	public void ARackWithNothingThatFitsFailsTheTask()
	{
		Assert.That(PickUpRules.ForTarget(true, false, false), Is.EqualTo(PickUpRules.Way.Fail));
	}
}
