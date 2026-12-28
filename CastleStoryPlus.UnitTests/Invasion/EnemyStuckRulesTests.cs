using CastleStoryPlus.Invasion;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Invasion;

[TestFixture]
public class EnemyStuckRulesTests
{
	private const float Minutes20 = 20f * 60f;

	[Test]
	public void AUnitThatStaysWithinTheBlocksForTheTimeIsStuck()
	{
		EnemyStuckRules.MoveClock clock = new EnemyStuckRules.MoveClock();
		Assert.That(clock.Update(0f, 10f, 0f, 0f, 15f, Minutes20), Is.False);
		Assert.That(clock.Update(10f, 10f, 0f, 600f, 15f, Minutes20), Is.False);
		Assert.That(clock.Update(-10f, 12f, 5f, Minutes20 - 1f, 15f, Minutes20), Is.False);
		Assert.That(clock.Update(0f, 10f, 14f, Minutes20, 15f, Minutes20), Is.True);
	}

	[Test]
	public void AMoveFartherThanTheBlocksStartsTheTimeAgain()
	{
		EnemyStuckRules.MoveClock clock = new EnemyStuckRules.MoveClock();
		clock.Update(0f, 10f, 0f, 0f, 15f, Minutes20);
		Assert.That(clock.Update(16f, 10f, 0f, 1000f, 15f, Minutes20), Is.False);
		Assert.That(clock.Update(16f, 10f, 0f, Minutes20 + 10f, 15f, Minutes20), Is.False, "The time ran from the first place, not from where the unit moved to");
		Assert.That(clock.Update(16f, 10f, 0f, 1000f + Minutes20, 15f, Minutes20), Is.True);
	}

	[Test]
	public void NoTimeMeansNeverStuck()
	{
		EnemyStuckRules.MoveClock clock = new EnemyStuckRules.MoveClock();
		clock.Update(0f, 0f, 0f, 0f, 15f, 0f);
		Assert.That(clock.Update(0f, 0f, 0f, 100000f, 15f, 0f), Is.False);
	}

	[Test]
	public void AStuckUnitIsPutBackOnceTheTimeIsUp()
	{
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20 - 1f, Minutes20, float.MaxValue, false), Is.False);
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20, Minutes20, float.MaxValue, false), Is.True);
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20 * 10f, 0f, float.MaxValue, false), Is.False, "No time means never");
	}

	[Test]
	public void FightingOrBreakingPutsTheResetOffButNotForGood()
	{
		// #307: a unit on a ledge hacking at the cliff (or a ruin's block) beside it, or in a fight stance at defenders
		// out of reach, is busy all the time and was never put back.
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20, Minutes20, 5f, false), Is.False, "Busy a moment ago: not put back at once");
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20, Minutes20, EnemyStuckRules.BusyHoldSeconds, false), Is.True, "Not busy for the hold: put back");
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20 + EnemyStuckRules.BusyGraceSeconds - 1f, Minutes20, 0f, false), Is.False);
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20 + EnemyStuckRules.BusyGraceSeconds, Minutes20, 0f, false), Is.True, "Busy all the time: put back once the grace is over");
	}

	[Test]
	public void ADigPutsTheResetOffAndTheTimeKeepsCounting()
	{
		// #307: a dig used to start the time again, so a unit whose digs were given up never stayed the set time.
		EnemyStuckRules.MoveClock clock = new EnemyStuckRules.MoveClock();
		clock.Update(0f, 10f, 0f, 0f, 15f, Minutes20);
		Assert.That(clock.Update(1f, 10f, 0f, Minutes20 + 60f, 15f, Minutes20), Is.True);
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20 + 60f - clock.Since, Minutes20, float.MaxValue, true), Is.False, "Put back while digging");
		Assert.That(clock.Update(2f, 10f, 0f, Minutes20 + 300f, 15f, Minutes20), Is.True);
		Assert.That(EnemyStuckRules.ResetsNow(Minutes20 + 300f - clock.Since, Minutes20, float.MaxValue, false), Is.True, "Not put back once the dig was over");
	}

	[Test]
	public void AUnitThatComesNoCloserIsStuck()
	{
		EnemyStuckRules.ProgressClock clock = new EnemyStuckRules.ProgressClock();
		Assert.That(clock.Update(50f, 0f, 15f), Is.False);
		Assert.That(clock.Update(49f, 10f, 15f), Is.False);
		Assert.That(clock.Update(52f, 14.9f, 15f), Is.False);
		Assert.That(clock.Update(49.5f, 15f, 15f), Is.True);
	}

	[Test]
	public void ComingCloserBitByBitStartsTheTimeAgain()
	{
		EnemyStuckRules.ProgressClock clock = new EnemyStuckRules.ProgressClock();
		clock.Update(50f, 0f, 15f);
		Assert.That(clock.Update(49.2f, 10f, 15f), Is.False);
		Assert.That(clock.Update(48.4f, 14f, 15f), Is.False);
		Assert.That(clock.Update(48.4f, 20f, 15f), Is.False, "1.6 blocks closer in all did not start the time again");
		Assert.That(clock.Update(48.4f, 29f, 15f), Is.True);
	}

	[Test]
	public void BreakingWaitsLongerButNotForGood()
	{
		Assert.That(EnemyStuckRules.DigSeconds(15f, false), Is.EqualTo(15f));
		Assert.That(EnemyStuckRules.DigSeconds(5f, true), Is.EqualTo(EnemyStuckRules.BusyDigSeconds));
		Assert.That(EnemyStuckRules.DigSeconds(120f, true), Is.EqualTo(120f));
		Assert.That(EnemyStuckRules.BusyDigSeconds, Is.LessThan(60f), "The dig must start before the game's own breaking out of a pit (a block up a minute) takes its next step");
	}
}
