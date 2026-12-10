using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

// The shorter fixed waits in the game's work routines (#256).
[TestFixture]
public class WaitRulesTests
{
	[Test]
	public void APlayersWorkerWaitsTheSettingAfterATurn()
	{
		Assert.That(WaitRules.TurnWait(WaitRules.GameTurnTicks, WaitRules.TurnTicks, true, false), Is.EqualTo(4));
		Assert.That(WaitRules.TurnWait(WaitRules.GameTurnTicks, 0, true, false), Is.EqualTo(0));
	}

	[Test]
	public void FightsAndEnemiesKeepTheGamesTurnWait()
	{
		Assert.That(WaitRules.TurnWait(WaitRules.GameTurnTicks, 4, true, true), Is.EqualTo(20), "An archer turning to aim");
		Assert.That(WaitRules.TurnWait(WaitRules.GameTurnTicks, 4, false, false), Is.EqualTo(20), "An enemy");
	}

	[Test]
	public void TheTurnSettingNeverMakesTheWaitLonger()
	{
		Assert.That(WaitRules.TurnWait(WaitRules.GameTurnTicks, 30, true, false), Is.EqualTo(20));
		Assert.That(WaitRules.TurnWait(WaitRules.GameTurnTicks, -1, true, false), Is.EqualTo(20));
	}

	[Test]
	public void ABlockedWorkerWaitsTheSettingAndTheOtherHalfAsMuchAgain()
	{
		Assert.That(WaitRules.BlockedWait(WaitRules.GameBlockedTicks, WaitRules.BlockedTicks, true), Is.EqualTo(50));
		Assert.That(WaitRules.BlockedWait(WaitRules.GameBlockedTicksLonger, WaitRules.BlockedTicks, true), Is.EqualTo(75));
	}

	[Test]
	public void EnemiesAndOtherWaitsKeepTheGamesBlockedWait()
	{
		Assert.That(WaitRules.BlockedWait(WaitRules.GameBlockedTicks, 50, false), Is.EqualTo(200));
		Assert.That(WaitRules.BlockedWait(WaitRules.GameBlockedTicksLonger, 50, false), Is.EqualTo(300));
		Assert.That(WaitRules.BlockedWait(120, 50, true), Is.EqualTo(120), "A wait that is not one of the game's two");
	}

	[Test]
	public void TheBlockedSettingNeverMakesTheWaitLonger()
	{
		Assert.That(WaitRules.BlockedWait(WaitRules.GameBlockedTicks, 200, true), Is.EqualTo(200));
		Assert.That(WaitRules.BlockedWait(WaitRules.GameBlockedTicksLonger, 200, true), Is.EqualTo(300));
		Assert.That(WaitRules.BlockedWait(WaitRules.GameBlockedTicks, -1, true), Is.EqualTo(200));
	}
}
