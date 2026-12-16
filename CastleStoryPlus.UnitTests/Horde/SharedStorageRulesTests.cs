using CastleStoryPlus.Horde;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Horde;

public class SharedStorageRulesTests
{
	[Test]
	public void AlliedPlayerSharesWhenOn()
	{
		Assert.That(SharedStorageRules.Shares(true, false, true, true, false), Is.True);
	}

	[Test]
	public void OffIsVanilla()
	{
		Assert.That(SharedStorageRules.Shares(false, false, true, true, false), Is.False);
	}

	[Test]
	public void OwnFactionIsLeftToTheGame()
	{
		Assert.That(SharedStorageRules.Shares(true, true, true, true, false), Is.False);
	}

	[Test]
	public void NeutralAndEnemyOwnersNeverShare()
	{
		Assert.That(SharedStorageRules.Shares(true, false, false, true, false), Is.False);
		Assert.That(SharedStorageRules.Shares(true, false, true, false, false), Is.False);
	}

	[Test]
	public void AnAllyThatKeepsItsStorageIsNotUsed()
	{
		Assert.That(SharedStorageRules.Shares(true, false, true, true, true), Is.False);
	}

	[TestCase(10f, 48f, true)]
	[TestCase(48f, 48f, true)]
	[TestCase(130f, 48f, false)]
	[TestCase(500f, 0f, true)]
	public void AnAllyStockpileFarAwayIsNotUsed(float distance, float range, bool used)
	{
		Assert.That(SharedStorageRules.InReach(distance, range), Is.EqualTo(used));
	}
}
