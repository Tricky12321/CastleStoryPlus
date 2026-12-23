using CastleStoryPlus.Pathfinding;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Pathfinding;

[TestFixture]
public class LadderRulesTests
{
	[Test]
	public void PlayerUnitThatDoesNotBreakItsWayMayUseLadders()
	{
		Assert.That(LadderRules.MayUse(knownFaction: true, aiFaction: false, breaksWay: false), Is.True);
	}

	[Test]
	public void WayBreakersNeverUseLadders()
	{
		Assert.That(LadderRules.MayUse(knownFaction: true, aiFaction: true, breaksWay: true), Is.False);
		Assert.That(LadderRules.MayUse(knownFaction: true, aiFaction: false, breaksWay: true), Is.False);
		Assert.That(LadderRules.MayUse(knownFaction: false, aiFaction: false, breaksWay: true), Is.False);
	}

	[Test]
	public void UnitsOfAnAiFactionNeverUseLadders()
	{
		Assert.That(LadderRules.MayUse(knownFaction: true, aiFaction: true, breaksWay: false), Is.False);
	}

	[Test]
	public void UnitOfNoKnownFactionIsJudgedByItsWayBreakingOnly()
	{
		Assert.That(LadderRules.MayUse(knownFaction: false, aiFaction: true, breaksWay: false), Is.True);
		Assert.That(LadderRules.MayUse(knownFaction: false, aiFaction: false, breaksWay: false), Is.True);
	}

	[Test]
	public void StepUpNeedsALadderBelow()
	{
		Assert.That(LadderRules.StepHolds(5, 6, fromIsLadder: true, toIsLadder: false, toStandable: true), Is.True);
		Assert.That(LadderRules.StepHolds(5, 6, fromIsLadder: true, toIsLadder: true, toStandable: true), Is.True);
		// A gap in the ladder: the place above the gap is ladder again, but nothing holds the step into it.
		Assert.That(LadderRules.StepHolds(5, 6, fromIsLadder: false, toIsLadder: true, toStandable: true), Is.False);
	}

	[Test]
	public void StepDownNeedsALadderBelow()
	{
		Assert.That(LadderRules.StepHolds(6, 5, fromIsLadder: false, toIsLadder: true, toStandable: true), Is.True);
		Assert.That(LadderRules.StepHolds(6, 5, fromIsLadder: true, toIsLadder: false, toStandable: true), Is.False);
	}

	[Test]
	public void SideStepNeedsALadderAtEitherEnd()
	{
		Assert.That(LadderRules.StepHolds(5, 5, fromIsLadder: true, toIsLadder: false, toStandable: true), Is.True);
		Assert.That(LadderRules.StepHolds(5, 5, fromIsLadder: false, toIsLadder: true, toStandable: true), Is.True);
		Assert.That(LadderRules.StepHolds(5, 5, fromIsLadder: false, toIsLadder: false, toStandable: true), Is.False);
	}

	[Test]
	public void StepDoesNotHoldWhereTheBricktronCannotStand()
	{
		Assert.That(LadderRules.StepHolds(5, 6, fromIsLadder: true, toIsLadder: true, toStandable: false), Is.False);
		Assert.That(LadderRules.StepHolds(5, 5, fromIsLadder: true, toIsLadder: false, toStandable: false), Is.False);
	}
}
