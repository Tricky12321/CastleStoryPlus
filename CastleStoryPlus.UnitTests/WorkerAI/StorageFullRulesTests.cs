using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

[TestFixture]
public class StorageFullRulesTests
{
	[Test]
	public void FullHandsAreNoStockpileProblem()
	{
		// A worker holding an orange crystal weighs a dig of stone: no room in its hands, whatever the stockpiles.
		Assert.That(StorageFullRules.Classify(false, false), Is.EqualTo(StorageFullRules.Failure.NoRoomInHands));
		Assert.That(StorageFullRules.Classify(false, true), Is.EqualTo(StorageFullRules.Failure.NoRoomInHands));
	}

	[Test]
	public void RoomInHandsAndNoStockpileCounts()
	{
		Assert.That(StorageFullRules.Classify(true, false), Is.EqualTo(StorageFullRules.Failure.NoStorage));
	}

	[Test]
	public void RoomInHandsAndAStockpileIsFine()
	{
		Assert.That(StorageFullRules.Classify(true, true), Is.EqualTo(StorageFullRules.Failure.None));
	}

	[Test]
	public void FullStockpilesSayFull()
	{
		string text = StorageFullRules.Message("Orange crystal", false);
		Assert.That(text, Does.StartWith("stockpiles are full for orange crystal"));
		Assert.That(text, Does.Contain("Build more stockpiles"));
	}

	[Test]
	public void RoomOutOfReachDoesNotSayFull()
	{
		string text = StorageFullRules.Message("Orange crystal", true);
		Assert.That(text, Does.StartWith("workers cannot reach a stockpile with room for orange crystal"));
		Assert.That(text, Does.Not.Contain("full"));
	}

	[Test]
	public void UnnamedResourceLeavesTheNameOut()
	{
		Assert.That(StorageFullRules.Message(null, false), Does.StartWith("stockpiles are full, "));
		Assert.That(StorageFullRules.Message(string.Empty, true), Does.StartWith("workers cannot reach a stockpile with room. "));
	}
}
