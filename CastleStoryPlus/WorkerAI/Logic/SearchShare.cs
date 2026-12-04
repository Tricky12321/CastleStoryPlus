using System;
using System.Collections.Generic;

namespace CastleStoryPlus.WorkerAI;

// The fair share of the task search's time per frame (TaskSearchBudget), without the game. All task searches together
// get FrameBudgetMs of real time per frame. With one budget for all, the searches that ran first in a frame used it up and
// every later one checked a single task per tick: in a game with two players (or after Back to Work, when many soldiers
// turned builders at once) one side's workers searched at full speed while the other's stood idle until those were done
// (#246). Now each search gets an equal slice of the budget: the budget divided by the number of searches of the last
// frame (or of this one, when more are searching). A search pauses only after a task, so each one overshoots its slice
// by up to one task; the hard cap for all (twice the budget) leaves room for that, so the last searches of a frame still
// get their slice, and still bounds the frame.
// A search is known by a key of the caller's (the game's search data); progress is the search's own running count
// (its estimated cost so far), which starts again from 0 for a new search, so a reused key is seen as a new search.
internal sealed class SearchShare
{
	public const double FrameBudgetMs = 3.0;

	public const double HardCapMs = 2 * FrameBudgetMs;

	private sealed class Searcher
	{
		// Time of the search's last call in its current run (NaN: the run has not started, it paused or is new).
		public double LastCallMs = double.NaN;

		public double UsedMs;

		public float Progress;
	}

	private readonly Dictionary<object, Searcher> _searchers = new Dictionary<object, Searcher>();

	// Searchers of earlier frames, used again (a search a frame per worker would otherwise leave garbage every frame).
	private readonly List<Searcher> _spare = new List<Searcher>();

	private int _frame = int.MinValue;

	private int _lastFrameSearchers;

	private double _usedMs;

	// Time all searches have used this frame.
	public double UsedMs => _usedMs;

	// Searches seen in the last frame that had any.
	public int LastFrameSearchers => _lastFrameSearchers;

	// One search's share of this frame's budget.
	public double Slice => FrameBudgetMs / Math.Max(1, Math.Max(_lastFrameSearchers, _searchers.Count));

	// Called after each task a search has checked. True: the search pauses until the next tick. The time between two calls
	// of the same run is the search's own (a run is the search's work within one tick, it runs without a break).
	public bool ShouldPause(object searcher, int frame, double nowMs, float progress)
	{
		if (frame != _frame)
		{
			if (_searchers.Count > 0)
			{
				_lastFrameSearchers = _searchers.Count;
				_spare.AddRange(_searchers.Values);
			}
			_searchers.Clear();
			_usedMs = 0;
			_frame = frame;
		}
		if (!_searchers.TryGetValue(searcher, out Searcher s))
		{
			s = Take();
			_searchers[searcher] = s;
		}
		else if (progress < s.Progress)
		{
			// The key was reused by a new search: its time starts with this call.
			s.LastCallMs = double.NaN;
		}
		else if (!double.IsNaN(s.LastCallMs))
		{
			double spent = Math.Max(0, nowMs - s.LastCallMs);
			s.UsedMs += spent;
			_usedMs += spent;
		}
		s.LastCallMs = nowMs;
		s.Progress = progress;
		bool pause = s.UsedMs >= Slice || _usedMs >= HardCapMs;
		if (pause)
		{
			// The next call is in a later tick: the time in between is not this search's.
			s.LastCallMs = double.NaN;
		}
		return pause;
	}

	private Searcher Take()
	{
		int last = _spare.Count - 1;
		if (last < 0)
		{
			return new Searcher();
		}
		Searcher s = _spare[last];
		_spare.RemoveAt(last);
		s.LastCallMs = double.NaN;
		s.UsedMs = 0;
		s.Progress = 0;
		return s;
	}
}
