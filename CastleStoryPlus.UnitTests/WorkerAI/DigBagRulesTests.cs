using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

// A digger that finds no task right after a dig waits for the area's next block instead of storing a part-full bag
// (issue #305).
[TestFixture]
public class DigBagRulesTests
{
	[Test]
	public void ALoadedDiggerWithRoomWaitsForTheNextBlock()
	{
		Assert.That(DigBagRules.Holds(0f, false, 0, true, false), Is.True, "Right after the dig");
		Assert.That(DigBagRules.Holds(DigBagRules.HoldSeconds, false, 0, true, false), Is.True, "At the end of the wait");
	}

	[Test]
	public void ItStoresOnceTheWaitIsOver()
	{
		Assert.That(DigBagRules.Holds(DigBagRules.HoldSeconds + 0.1f, false, 0, true, false), Is.False);
	}

	[Test]
	public void AWorkerThatDidNotComeFromADigDoesNotWait()
	{
		Assert.That(DigBagRules.Holds(-1f, false, 0, true, false), Is.False);
	}

	[Test]
	public void AFullBagIsStored()
	{
		Assert.That(DigBagRules.Holds(1f, true, 0, true, false), Is.False);
	}

	[Test]
	public void ABagWithSomethingElseInItIsStored()
	{
		Assert.That(DigBagRules.Holds(1f, false, 2, true, false), Is.False, "Glass from a furnace, planks");
	}

	[Test]
	public void ALoadNothingTakesIsNotHeldBack()
	{
		Assert.That(DigBagRules.Holds(1f, false, 0, false, false), Is.False, "Storing or putting it down is what helps");
	}

	[Test]
	public void WhenNoBlockFitsTheBagIsStored()
	{
		Assert.That(DigBagRules.Holds(1f, false, 0, true, true), Is.False, "The game digs only what fits");
	}

	[Test]
	public void TheRoomLeftIsCountedAsTheGameDoes()
	{
		Assert.That(DigBagRules.Space(0, 0, 0, 0), Is.EqualTo(20));
		Assert.That(DigBagRules.Space(3, 0, 0, 0), Is.EqualTo(17));
		Assert.That(DigBagRules.Space(10, 2, 1, 2), Is.EqualTo(5));
	}

	[Test]
	public void TheAreaIsAskedForNewBlocksAtMostEveryFewSeconds()
	{
		Assert.That(DigBagRules.MayRefresh(-1f), Is.True, "Never asked");
		Assert.That(DigBagRules.MayRefresh(DigBagRules.RefreshSeconds), Is.True);
		Assert.That(DigBagRules.MayRefresh(DigBagRules.RefreshSeconds - 0.5f), Is.False);
	}
}
