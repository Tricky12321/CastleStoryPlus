using CastleStoryPlus.Horde;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Horde;

public class SharedStorageRulesTests
{
	[Test]
	public void AlliedPlayerSharesWhenOn()
	{
		Assert.That(SharedStorageRules.Shares(true, false, true, true), Is.True);
	}

	[Test]
	public void OffIsVanilla()
	{
		Assert.That(SharedStorageRules.Shares(false, false, true, true), Is.False);
	}

	[Test]
	public void OwnFactionIsLeftToTheGame()
	{
		Assert.That(SharedStorageRules.Shares(true, true, true, true), Is.False);
	}

	[Test]
	public void NeutralAndEnemyOwnersNeverShare()
	{
		Assert.That(SharedStorageRules.Shares(true, false, false, true), Is.False);
		Assert.That(SharedStorageRules.Shares(true, false, true, false), Is.False);
	}
}
