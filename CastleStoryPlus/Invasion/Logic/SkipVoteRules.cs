using System.Collections.Generic;

namespace CastleStoryPlus.Invasion;

// The vote to skip to the next wave (#295), as pure logic (no Unity, no game): the host keeps the votes in a
// SkipVoteTally and asks it whether the next wave is due; SkipVote (the feature) only reads the game and the network.
// - A voter is a player in the game whose release can vote (the host always): the host is HostVoter, another player its
//   connection's number. A player of an older release cannot vote and is not counted, so it cannot block a skip.
// - The next wave comes when more than half of the voters voted: Needed(voters) = voters / 2 + 1 (1 of 1, 2 of 2, 2 of 3,
//   3 of 4). A host alone (single player) skips at once with its own vote.
// - The votes are for one countdown, a round: every new wave (by its timer, by a vote, by the debug menu) starts a new
//   round with no votes, and a vote sent for an older round (a click that crossed the wave on its way) is ignored. A
//   vote from a player that has not heard of any round yet (round 0) counts for the current one.
// - No votes while the wave cannot be skipped (no countdown running, the game over): the votes are dropped and new
//   ones ignored. A voter that leaves takes its vote with it.
// Unit tests: CastleStoryPlus.UnitTests/Invasion.
internal sealed class SkipVoteTally
{
	internal const int HostVoter = -1;

	// The round of a player that has not had the host's state yet.
	internal const int AnyRound = 0;

	private readonly HashSet<int> _votes = new HashSet<int>();

	// Kept for Retain, so dropping votes allocates nothing.
	private readonly List<int> _gone = new List<int>();

	// The current round: 1 for the first countdown, one more for every reset.
	internal int Round { get; private set; } = 1;

	internal bool Skippable { get; private set; }

	internal int Count => _votes.Count;

	// The votes needed of that many voters: more than half (at least 1).
	internal static int Needed(int voters)
	{
		return (voters <= 0) ? 1 : voters / 2 + 1;
	}

	internal bool Has(int voter)
	{
		return _votes.Contains(voter);
	}

	// A voter's vote (on) or its withdrawal (off) for a round. True when the votes changed. Ignored while the wave
	// cannot be skipped and for an older (or unknown newer) round.
	internal bool Cast(int voter, bool on, int round)
	{
		if (!Skippable || (round != AnyRound && round != Round))
		{
			return false;
		}
		return on ? _votes.Add(voter) : _votes.Remove(voter);
	}

	// A new wave (or a new countdown): no votes, the next round. True when there were votes to drop.
	internal bool Reset()
	{
		bool had = _votes.Count > 0;
		_votes.Clear();
		Round++;
		return had;
	}

	// Whether the wave can be skipped now; while it cannot, there are no votes. True when that changed anything.
	internal bool SetSkippable(bool skippable)
	{
		if (skippable == Skippable)
		{
			return false;
		}
		Skippable = skippable;
		if (!skippable)
		{
			_votes.Clear();
		}
		return true;
	}

	// Only the votes of the voters still there count (the host's always does). True when a vote was dropped.
	internal bool Retain(ICollection<int> voters)
	{
		_gone.Clear();
		foreach (int voter in _votes)
		{
			if (voter != HostVoter && !voters.Contains(voter))
			{
				_gone.Add(voter);
			}
		}
		foreach (int voter in _gone)
		{
			_votes.Remove(voter);
		}
		bool dropped = _gone.Count > 0;
		_gone.Clear();
		return dropped;
	}

	// Whether enough of that many voters voted for the next wave to come now.
	internal bool Due(int voters)
	{
		return Skippable && voters > 0 && _votes.Count >= Needed(voters);
	}

	// Everything back to the start of a game.
	internal void Clear()
	{
		_votes.Clear();
		Skippable = false;
		Round = 1;
	}
}
