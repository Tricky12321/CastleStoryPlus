using System.Collections.Generic;
using CastleStoryPlus.Invasion;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Invasion;

[TestFixture]
public class SkipVoteRulesTests
{
	private const int Host = SkipVoteTally.HostVoter;

	private static SkipVoteTally Open()
	{
		SkipVoteTally tally = new SkipVoteTally();
		tally.SetSkippable(true);
		return tally;
	}

	[TestCase(0, 1)]
	[TestCase(1, 1)]
	[TestCase(2, 2)]
	[TestCase(3, 2)]
	[TestCase(4, 3)]
	[TestCase(5, 3)]
	[TestCase(8, 5)]
	public void MoreThanHalfOfTheVotersAreNeeded(int voters, int needed)
	{
		Assert.That(SkipVoteTally.Needed(voters), Is.EqualTo(needed));
	}

	[Test]
	public void AHostAloneSkipsWithItsOwnVote()
	{
		SkipVoteTally tally = Open();
		Assert.That(tally.Due(1), Is.False);
		Assert.That(tally.Cast(Host, true, tally.Round), Is.True);
		Assert.That(tally.Due(1), Is.True);
	}

	[Test]
	public void TwoOfThreeSkipOneDoesNot()
	{
		SkipVoteTally tally = Open();
		tally.Cast(Host, true, tally.Round);
		Assert.That(tally.Due(3), Is.False);
		tally.Cast(4, true, tally.Round);
		Assert.That(tally.Due(3), Is.True);
	}

	[Test]
	public void HalfIsNotAMajority()
	{
		SkipVoteTally tally = Open();
		tally.Cast(Host, true, tally.Round);
		tally.Cast(2, true, tally.Round);
		Assert.That(tally.Due(4), Is.False);
		tally.Cast(3, true, tally.Round);
		Assert.That(tally.Due(4), Is.True);
	}

	[Test]
	public void ASecondVoteOfTheSamePlayerCountsOnce()
	{
		SkipVoteTally tally = Open();
		Assert.That(tally.Cast(2, true, tally.Round), Is.True);
		Assert.That(tally.Cast(2, true, tally.Round), Is.False);
		Assert.That(tally.Count, Is.EqualTo(1));
	}

	[Test]
	public void AVoteCanBeTakenBack()
	{
		SkipVoteTally tally = Open();
		tally.Cast(Host, true, tally.Round);
		tally.Cast(2, true, tally.Round);
		Assert.That(tally.Cast(2, false, tally.Round), Is.True);
		Assert.That(tally.Has(2), Is.False);
		Assert.That(tally.Due(2), Is.False);
		Assert.That(tally.Cast(2, false, tally.Round), Is.False, "taking back a vote that is not there changes nothing");
	}

	[Test]
	public void NoVotesWhileTheWaveCannotBeSkipped()
	{
		SkipVoteTally tally = new SkipVoteTally();
		Assert.That(tally.Cast(Host, true, tally.Round), Is.False);
		Assert.That(tally.Due(1), Is.False);
	}

	[Test]
	public void TheVotesAreDroppedWhenTheCountdownStops()
	{
		SkipVoteTally tally = Open();
		tally.Cast(Host, true, tally.Round);
		tally.Cast(2, true, tally.Round);
		Assert.That(tally.SetSkippable(false), Is.True);
		Assert.That(tally.Count, Is.EqualTo(0));
		Assert.That(tally.SetSkippable(false), Is.False, "no change the second time");
		tally.SetSkippable(true);
		Assert.That(tally.Count, Is.EqualTo(0), "the votes do not come back with the countdown");
	}

	[Test]
	public void ANewWaveStartsANewRoundWithoutVotes()
	{
		SkipVoteTally tally = Open();
		int round = tally.Round;
		tally.Cast(Host, true, round);
		Assert.That(tally.Reset(), Is.True);
		Assert.That(tally.Count, Is.EqualTo(0));
		Assert.That(tally.Round, Is.EqualTo(round + 1));
		Assert.That(tally.Reset(), Is.False, "nothing to drop");
	}

	[Test]
	public void AVoteForAnOlderRoundIsIgnored()
	{
		// A click that was on its way while the wave came does not vote for the next one.
		SkipVoteTally tally = Open();
		int old = tally.Round;
		tally.Reset();
		Assert.That(tally.Cast(2, true, old), Is.False);
		Assert.That(tally.Cast(2, true, tally.Round + 1), Is.False, "nor one for a round that has not come");
		Assert.That(tally.Count, Is.EqualTo(0));
	}

	[Test]
	public void AVoteBeforeThePlayerHeardTheCountCountsForTheCurrentRound()
	{
		SkipVoteTally tally = Open();
		tally.Reset();
		Assert.That(tally.Cast(2, true, SkipVoteTally.AnyRound), Is.True);
	}

	[Test]
	public void APlayerThatLeftTakesItsVoteWithIt()
	{
		SkipVoteTally tally = Open();
		tally.Cast(Host, true, tally.Round);
		tally.Cast(2, true, tally.Round);
		tally.Cast(3, true, tally.Round);
		HashSet<int> still = new HashSet<int> { 3 };
		Assert.That(tally.Retain(still), Is.True);
		Assert.That(tally.Has(2), Is.False);
		Assert.That(tally.Has(3), Is.True);
		Assert.That(tally.Has(Host), Is.True, "the host's vote is never dropped");
		Assert.That(tally.Retain(still), Is.False);
	}

	[Test]
	public void APlayerLeavingCanMakeTheVotesLeftEnough()
	{
		// The host and one client voted: of four voters 3 are needed; one that did not vote leaves, and 2 of 3 are enough.
		SkipVoteTally tally = Open();
		tally.Cast(Host, true, tally.Round);
		tally.Cast(2, true, tally.Round);
		Assert.That(tally.Due(4), Is.False);
		tally.Retain(new HashSet<int> { 2, 3 });
		Assert.That(tally.Due(3), Is.True);
	}

	[Test]
	public void ClearGoesBackToTheStartOfAGame()
	{
		SkipVoteTally tally = Open();
		tally.Cast(Host, true, tally.Round);
		tally.Reset();
		tally.Clear();
		Assert.That(tally.Count, Is.EqualTo(0));
		Assert.That(tally.Skippable, Is.False);
		Assert.That(tally.Round, Is.EqualTo(1));
	}
}
