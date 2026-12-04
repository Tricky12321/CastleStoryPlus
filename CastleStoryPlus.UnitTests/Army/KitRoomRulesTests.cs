using CastleStoryPlus.Army;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Army;

[TestFixture]
public class KitRoomRulesTests
{
	[Test]
	public void WithoutABundleThePiecesDecide()
	{
		Assert.That(KitRoomRules.Room(2, bundleFits: false, bundleRoom: 5), Is.EqualTo(2));
		Assert.That(KitRoomRules.Room(0, bundleFits: false, bundleRoom: 5), Is.EqualTo(0));
	}

	[Test]
	public void AStandWithFullPieceSlotsStillTakesABundle()
	{
		Assert.That(KitRoomRules.Room(0, bundleFits: true, bundleRoom: 3), Is.EqualTo(3));
	}

	[Test]
	public void ABundleThatFitsCountsAtLeastOne()
	{
		Assert.That(KitRoomRules.Room(0, bundleFits: true, bundleRoom: 0), Is.EqualTo(1));
	}

	[Test]
	public void TheLargerRoomCounts()
	{
		Assert.That(KitRoomRules.Room(4, bundleFits: true, bundleRoom: 2), Is.EqualTo(4));
	}

	[Test]
	public void NegativeRoomIsNone()
	{
		Assert.That(KitRoomRules.Room(-1, bundleFits: false, bundleRoom: 0), Is.EqualTo(0));
	}
}
