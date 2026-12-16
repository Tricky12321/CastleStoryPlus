using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

// The wait for the player's next order after a player's order (#73, #211).
[TestFixture]
public class HoldRulesTests
{
	[Test]
	public void AMoveOrderHolds()
	{
		Assert.That(HoldRules.Decide(true, true, true, false, false, false, true, false, false), Is.EqualTo(HoldRules.Kind.Move));
		Assert.That(HoldRules.Decide(true, true, true, false, false, false, true, true, false), Is.EqualTo(HoldRules.Kind.Move), "Carrying something too");
	}

	[Test]
	public void ADigOrderHoldsAsADig()
	{
		Assert.That(HoldRules.Decide(true, true, true, false, false, true, false, false, false), Is.EqualTo(HoldRules.Kind.Dig));
		Assert.That(HoldRules.Decide(true, true, true, false, false, true, false, true, false), Is.EqualTo(HoldRules.Kind.Dig));
	}

	[Test]
	public void AnotherOrderHoldsOnlyWhileCarrying()
	{
		Assert.That(HoldRules.Decide(true, true, true, false, false, false, false, true, false), Is.EqualTo(HoldRules.Kind.Carry));
		Assert.That(HoldRules.Decide(true, true, true, false, false, false, false, false, false), Is.EqualTo(HoldRules.Kind.None));
	}

	[Test]
	public void NoHoldOutsideAPlayersOrderOnTheHost()
	{
		Assert.That(HoldRules.Decide(false, true, true, false, false, false, true, false, false), Is.EqualTo(HoldRules.Kind.None), "A client decides nothing");
		Assert.That(HoldRules.Decide(true, false, true, false, false, false, true, false, false), Is.EqualTo(HoldRules.Kind.None), "An enemy");
		Assert.That(HoldRules.Decide(true, true, false, false, false, false, true, true, false), Is.EqualTo(HoldRules.Kind.None), "A task's own move");
	}

	[Test]
	public void NoHoldWithANextOrderOrWhenBrokenOff()
	{
		Assert.That(HoldRules.Decide(true, true, true, true, false, false, true, false, false), Is.EqualTo(HoldRules.Kind.None), "A queued order takes over");
		Assert.That(HoldRules.Decide(true, true, true, false, true, false, true, false, false), Is.EqualTo(HoldRules.Kind.None), "Put on a task while it walked");
		Assert.That(HoldRules.Decide(true, true, true, false, true, true, false, true, false), Is.EqualTo(HoldRules.Kind.None), "A dig broken off by a reset");
	}

	[Test]
	public void AMoveEndedOnATaskDoesNotHold()
	{
		Assert.That(HoldRules.Decide(true, true, true, false, false, false, true, false, true), Is.EqualTo(HoldRules.Kind.None), "Put on a task while it walked");
		Assert.That(HoldRules.Decide(true, true, true, false, false, false, true, true, true), Is.EqualTo(HoldRules.Kind.None), "Carrying something too");
	}

	[Test]
	public void EachHoldHasItsTime()
	{
		Assert.That(HoldRules.Until(HoldRules.Kind.Carry, 100f, 60f), Is.EqualTo(100f + HoldRules.CarrySeconds));
		Assert.That(HoldRules.Until(HoldRules.Kind.Dig, 100f, 60f), Is.EqualTo(100f + HoldRules.DigSeconds));
		Assert.That(HoldRules.Until(HoldRules.Kind.Move, 100f, 45f), Is.EqualTo(145f));
	}

	[Test]
	public void AMoveHoldOfZeroLastsUntilTheNextOrder()
	{
		float until = HoldRules.Until(HoldRules.Kind.Move, 100f, 0f);
		Assert.That(float.IsPositiveInfinity(until), Is.True);
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Move, 1000000f, until, true), Is.True);
	}

	[Test]
	public void TheMoveHoldDefaultsToFifteenSeconds()
	{
		Assert.That(HoldRules.MoveSeconds, Is.EqualTo(15f));
	}

	[Test]
	public void AHoldEndsWhenItsTimeIsUp()
	{
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Move, 159f, 160f, true), Is.True);
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Move, 161f, 160f, true), Is.False);
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Dig, 111f, 110f, false), Is.False);
	}

	[Test]
	public void OnlyACarryHoldEndsWithEmptyHands()
	{
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Carry, 100f, 115f, false), Is.True);
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Carry, 100f, 115f, true), Is.False);
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Dig, 100f, 110f, true), Is.True);
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.Move, 100f, 160f, true), Is.True);
	}

	[Test]
	public void NoKindNoHold()
	{
		Assert.That(HoldRules.StillHeld(HoldRules.Kind.None, 100f, 200f, false), Is.False);
	}

	[Test]
	public void ANewTaskOrARaisedPriorityEndsTheWaitAfterAMove()
	{
		Assert.That(HoldRules.EndsWithTaskOrder(HoldRules.Kind.Move), Is.True);
	}

	[Test]
	public void ANewTaskDoesNotEndTheWaitAfterACarryOrADig()
	{
		Assert.That(HoldRules.EndsWithTaskOrder(HoldRules.Kind.Carry), Is.False);
		Assert.That(HoldRules.EndsWithTaskOrder(HoldRules.Kind.Dig), Is.False);
		Assert.That(HoldRules.EndsWithTaskOrder(HoldRules.Kind.None), Is.False);
	}
}
