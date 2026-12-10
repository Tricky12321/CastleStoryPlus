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
}
