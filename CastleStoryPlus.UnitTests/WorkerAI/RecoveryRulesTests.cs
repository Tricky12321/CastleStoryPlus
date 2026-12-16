using System.Collections.Generic;
using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

[TestFixture]
public class RecoveryRulesTests
{
	[Test]
	public void FailuresInARowMakeALoop()
	{
		List<float> failures = new List<float>();
		Assert.That(RecoveryRules.RecordOutcome(failures, 0f, true), Is.False);
		Assert.That(RecoveryRules.RecordOutcome(failures, 5f, true), Is.False);
		Assert.That(RecoveryRules.RecordOutcome(failures, 10f, true), Is.False);
		Assert.That(RecoveryRules.RecordOutcome(failures, 15f, true), Is.True);
		Assert.That(failures, Is.Empty);
	}

	[Test]
	public void ATaskDoneWellEndsTheRun()
	{
		List<float> failures = new List<float>();
		RecoveryRules.RecordOutcome(failures, 0f, true);
		RecoveryRules.RecordOutcome(failures, 5f, true);
		RecoveryRules.RecordOutcome(failures, 10f, true);
		Assert.That(RecoveryRules.RecordOutcome(failures, 12f, false), Is.False);
		Assert.That(RecoveryRules.RecordOutcome(failures, 15f, true), Is.False);
	}

	[Test]
	public void SlowFailuresAreNoLoop()
	{
		List<float> failures = new List<float>();
		for (int i = 0; i < 20; i++)
		{
			Assert.That(RecoveryRules.RecordOutcome(failures, i * 30f, true), Is.False);
		}
	}

	[TestCase(-1f, 50f, false)]
	[TestCase(0f, 100f, true)]
	[TestCase(0f, 121f, false)]
	public void ARepeatedLoopEscalates(float last, float now, bool expected)
	{
		Assert.That(RecoveryRules.Escalates(last, now), Is.EqualTo(expected));
	}

	[TestCase(5f, false)]
	[TestCase(-19f, false)]
	[TestCase(-21f, true)]
	[TestCase(float.NaN, true)]
	public void BelowTheMapIsTheVoid(float y, bool expected)
	{
		Assert.That(RecoveryRules.InVoid(y), Is.EqualTo(expected));
	}

	[TestCase(true, -1f, 10f, true)]
	[TestCase(false, -1f, 10f, false)]
	[TestCase(true, 9f, 10f, false)]
	[TestCase(true, 7f, 10f, true)]
	public void AResetCommandNeedsATeamAndIsRateLimited(bool hasTeam, float last, float now, bool expected)
	{
		Assert.That(RecoveryRules.AcceptResetCommand(hasTeam, last, now), Is.EqualTo(expected));
	}

	[TestCase(0, 0, 0)]
	[TestCase(5, 5, 0)]
	[TestCase(8, 5, 3)]
	[TestCase(3, 5, 0)]
	public void ForeignPiecesAreTheOnesNotDug(int total, int dug, int expected)
	{
		Assert.That(RecoveryRules.ForeignCount(total, dug), Is.EqualTo(expected));
	}

	[TestCase(10f, 12f, false)]
	[TestCase(10f, 15f, false)]
	[TestCase(10f, 15.5f, true)]
	public void ALongGapWithoutATaskEndsTheStuckWatch(float lastSeen, float now, bool expected)
	{
		Assert.That(RecoveryRules.GapEndsWatch(lastSeen, now), Is.EqualTo(expected));
	}

	[TestCase(true, false, 10f)]
	[TestCase(false, true, 10f)]
	[TestCase(true, true, 10f)]
	[TestCase(false, false, 60f)]
	public void ARetryLoopGetsTheShortStuckLimit(bool walk, bool severalTasks, float expected)
	{
		Assert.That(RecoveryRules.StuckLimit(walk, severalTasks, 10f, 60f), Is.EqualTo(expected));
	}

	[TestCase(true, true, true)]
	[TestCase(true, false, true)]
	[TestCase(false, false, true)]
	[TestCase(false, true, false)]
	public void ABlueprintIsOnlyMarkedUnreachableAfterAFailedWalk(bool walkFailed, bool blueprint, bool expected)
	{
		Assert.That(RecoveryRules.MarksStoodStillGoal(walkFailed, blueprint), Is.EqualTo(expected));
	}

	[TestCase(0f, false)]
	[TestCase(1f, true)]
	[TestCase(0.25f, true)]
	[TestCase(20f, true)]
	public void TheResetWaitsWhileThePauseLasts(float timeScale, bool expected)
	{
		Assert.That(RecoveryRules.CanResetNow(timeScale), Is.EqualTo(expected));
	}

	[Test]
	public void APlayersOrderWaitsLessForTheLegsThanAnyOtherTask()
	{
		Assert.That(RecoveryRules.LegsWaitLimit(true), Is.EqualTo(RecoveryRules.OrderWaitSeconds));
		Assert.That(RecoveryRules.LegsWaitLimit(false), Is.EqualTo(RecoveryRules.LongWaitSeconds));
		Assert.That(RecoveryRules.LegsWaitLimit(true), Is.LessThan(RecoveryRules.LegsWaitLimit(false)));
		Assert.That(RecoveryRules.LegsWaitLimit(true), Is.GreaterThan(0f));
	}

	[TestCase(false, false, false, false, false, 0f, true)]
	[TestCase(true, false, false, false, false, 0f, false)]
	[TestCase(false, true, false, false, false, 0f, false)]
	[TestCase(false, false, true, false, false, 0f, false)]
	[TestCase(false, false, false, true, false, 0f, false)]
	[TestCase(false, false, false, false, true, 0.1f, true)]
	[TestCase(false, false, false, false, true, 0.5f, false)]
	[TestCase(false, false, false, false, true, 3f, false)]
	[TestCase(false, false, false, false, false, 3f, true)]
	public void LegsAreResetOnlyWhenNothingElseHoldsThem(bool dead, bool grabbed, bool phasedOut, bool climbing, bool flailing, float speed, bool expected)
	{
		Assert.That(RecoveryRules.LegsMayBeReset(dead, grabbed, phasedOut, climbing, flailing, speed), Is.EqualTo(expected));
	}

	[TestCase(false, true, false, true)]
	[TestCase(true, true, false, false)]
	[TestCase(false, false, false, false)]
	[TestCase(false, true, true, false)]
	public void LegsWaitingWhileTheAnimationStandsAreOutOfStep(bool canMove, bool stands, bool inTransition, bool expected)
	{
		Assert.That(RecoveryRules.LegsOutOfStep(canMove, stands, inTransition), Is.EqualTo(expected));
	}

	[Test]
	public void AShootOrderHangsOnlyAfterItsTime()
	{
		Assert.That(RecoveryRules.ShootOrderHung(100f, 100f + RecoveryRules.ShootOrderSeconds), Is.False);
		Assert.That(RecoveryRules.ShootOrderHung(100f, 100f + RecoveryRules.ShootOrderSeconds + 0.5f), Is.True);
		Assert.That(RecoveryRules.ShootOrderHung(0f, 1000f), Is.False);
	}

	// Issue #274: a stopped bricktron is started again, and a lost order's wait ended, after their time; the watchdog
	// reports them first.
	[Test]
	public void AStoppedBricktronAndALostWaitArePutRightAfterTheirTime()
	{
		Assert.That(RecoveryRules.PutRightNow(true, 100f, 100f + RecoveryRules.StoppedSeconds - 0.5f), Is.False);
		Assert.That(RecoveryRules.PutRightNow(true, 100f, 100f + RecoveryRules.StoppedSeconds), Is.True);
		Assert.That(RecoveryRules.PutRightNow(false, 100f, 100f + RecoveryRules.LostOrderSeconds - 0.5f), Is.False);
		Assert.That(RecoveryRules.PutRightNow(false, 100f, 100f + RecoveryRules.LostOrderSeconds), Is.True);
		Assert.That(RecoveryRules.StoppedSeconds, Is.GreaterThan(CastleStoryPlus.Diagnostics.FrozenUnitRules.HierarchySeconds + CastleStoryPlus.Diagnostics.FrozenUnitRules.CheckSeconds));
		Assert.That(RecoveryRules.LostOrderSeconds, Is.GreaterThan(CastleStoryPlus.Diagnostics.FrozenUnitRules.LostOrderSeconds));
	}

	[Test]
	public void AStoppedBricktronThatStopsAgainWaitsLongerEachTime()
	{
		Assert.That(RecoveryRules.ReviveWait(0), Is.EqualTo(RecoveryRules.StoppedSeconds));
		Assert.That(RecoveryRules.ReviveWait(1), Is.EqualTo(RecoveryRules.StoppedSeconds * 2f));
		Assert.That(RecoveryRules.ReviveWait(3), Is.EqualTo(RecoveryRules.StoppedSeconds * 8f));
		Assert.That(RecoveryRules.ReviveWait(50), Is.EqualTo(RecoveryRules.StoppedSeconds * (1 << RecoveryRules.MostReviveDoublings)));
		Assert.That(RecoveryRules.PutRightNow(true, 100f, 100f + RecoveryRules.StoppedSeconds, 2), Is.False);
		Assert.That(RecoveryRules.PutRightNow(true, 100f, 100f + RecoveryRules.StoppedSeconds * 4f, 2), Is.True);
		Assert.That(RecoveryRules.StartsForgotten(10f, 10f + RecoveryRules.StartsForgetSeconds - 1f), Is.False);
		Assert.That(RecoveryRules.StartsForgotten(10f, 10f + RecoveryRules.StartsForgetSeconds), Is.True);
	}

	[Test]
	public void ACancelIsIgnoredOnceTheLimitHasPassed()
	{
		Assert.That(RecoveryRules.CancelIgnored(29f, RecoveryRules.DefaultHardSeconds), Is.False);
		Assert.That(RecoveryRules.CancelIgnored(30f, RecoveryRules.DefaultHardSeconds), Is.True);
		Assert.That(RecoveryRules.CancelIgnored(500f, 0f), Is.False, "0 switches it off");
	}

	[Test]
	public void AnOrderIsBlockedOnlyByATaskThatCanBeInterruptedAndStaysSet()
	{
		Assert.That(RecoveryRules.OrderBlocked(true, 1f), Is.False, "the game cancels a task within a tick or two");
		Assert.That(RecoveryRules.OrderBlocked(true, RecoveryRules.OrderBlockedSeconds), Is.True);
		Assert.That(RecoveryRules.OrderBlocked(false, 60f), Is.False, "a task that heard the cancel (flag cleared) is on its way out; one that cannot be interrupted is left to finish");
	}
}
