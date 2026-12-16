using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

// The pace of the search for work: fast for work, the game's own for the instinct's fight orders.
[TestFixture]
public class WorkPaceRulesTests
{
	[Test]
	public void FightOrdersKeepTheGamesPace()
	{
		int game = WorkPaceRules.GameWait + WorkPaceRules.GameInterval;
		Assert.That(WorkPaceRules.FightWait(WorkPaceRules.Interval) + WorkPaceRules.Interval, Is.EqualTo(game));
		Assert.That(WorkPaceRules.FightWait(WorkPaceRules.GameInterval), Is.EqualTo(WorkPaceRules.GameWait), "At the game's interval the game's wait");
	}

	[Test]
	public void TheFightWaitIsNeverShorterThanTheGames()
	{
		Assert.That(WorkPaceRules.FightWait(50), Is.EqualTo(WorkPaceRules.GameWait));
	}

	[Test]
	public void OnlyTheFirstWaitIsTheFightWait()
	{
		Assert.That(WorkPaceRules.Wait(0, WorkPaceRules.Interval), Is.EqualTo(18));
		Assert.That(WorkPaceRules.Wait(1, WorkPaceRules.Interval), Is.EqualTo(WorkPaceRules.WorkWait));
		Assert.That(WorkPaceRules.Wait(2, WorkPaceRules.Interval), Is.EqualTo(WorkPaceRules.WorkWait));
	}
}
