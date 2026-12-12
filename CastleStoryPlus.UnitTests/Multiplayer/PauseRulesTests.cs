using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class PauseRulesTests
{
	[Test]
	public void OnlyTheHostsOwnPauseOrAllowedClientsPause()
	{
		Assert.That(PauseRules.Accept(true, false), Is.True);
		Assert.That(PauseRules.Accept(false, true), Is.True);
		Assert.That(PauseRules.Accept(false, false), Is.False);
	}

	[Test]
	public void AClientFollowsTheHost()
	{
		Assert.That(PauseRules.ClientMustChange(true, false), Is.True);
		Assert.That(PauseRules.ClientMustChange(false, true), Is.True);
		Assert.That(PauseRules.ClientMustChange(true, true), Is.False);
	}
}
