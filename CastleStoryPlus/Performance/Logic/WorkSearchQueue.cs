using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Performance;

// Which idle workers may search for a task in an AI tick (WorkSearchBudget), as pure logic. Unit tests:
// CastleStoryPlus.UnitTests/Performance. At most `budget` searches run in one tick; a worker over it is put off to the
// back of a queue, and at the start of a tick the first `budget` waiting workers get a slot kept for them, so a
// put-off worker is served when it comes back. A waiting worker that does not come back for StaleSeconds has stopped
// looking (it got a task another way, a player's order, a fight, a hold) and leaves the queue: before, it kept its
// slot for good, and four such workers at the head left no slot for anyone, so every idle worker stood still.
internal sealed class WorkSearchQueue<T> where T : class
{
	// A worker's next round comes a few ticks later (well under a second); one that has not come for this long is not
	// looking for work any more.
	internal const float StaleSeconds = 1f;

	private readonly List<T> _waiting = new List<T>();

	// When each waiting worker last came for its turn.
	private readonly List<float> _cameAt = new List<float>();

	private readonly Predicate<T> _gone;

	private float _tick = float.NaN;

	private int _served;

	private int _reserved;

	// gone: a worker that no longer exists (released, destroyed) and leaves the queue.
	internal WorkSearchQueue(Predicate<T> gone)
	{
		_gone = gone;
	}

	internal int Waiting => _waiting.Count;

	// The searches served in the tick before the current one.
	internal int ServedLastTick { get; private set; }

	// Whether the worker searches now (tick: the AI tick's time, also used as the clock). False: put off.
	internal bool Ask(T worker, float tick, int budget)
	{
		if (tick != _tick)
		{
			ServedLastTick = _served;
			_tick = tick;
			_served = 0;
			Prune(tick);
			_reserved = Math.Min(budget, _waiting.Count);
		}
		int at = _waiting.IndexOf(worker);
		if (at >= 0 && at < _reserved)
		{
			// Its turn: it was put off before the others still waiting.
			RemoveAt(at);
			_reserved--;
			_served++;
			return true;
		}
		if (at < 0 && _served + _reserved < budget)
		{
			_served++;
			return true;
		}
		if (at < 0)
		{
			_waiting.Add(worker);
			_cameAt.Add(tick);
		}
		else
		{
			// Still waiting for its turn: it is still looking.
			_cameAt[at] = tick;
		}
		return false;
	}

	// The worker skipped this round on its own (another patch): it gives up its place and any slot kept for it.
	internal void Leave(T worker)
	{
		int at = _waiting.IndexOf(worker);
		if (at < 0)
		{
			return;
		}
		RemoveAt(at);
		if (at < _reserved)
		{
			_reserved--;
		}
	}

	internal void Clear()
	{
		_waiting.Clear();
		_cameAt.Clear();
		_tick = float.NaN;
		_served = 0;
		_reserved = 0;
	}

	private void Prune(float now)
	{
		for (int i = _waiting.Count - 1; i >= 0; i--)
		{
			if (_gone(_waiting[i]) || now - _cameAt[i] > StaleSeconds)
			{
				RemoveAt(i);
			}
		}
	}

	private void RemoveAt(int index)
	{
		_waiting.RemoveAt(index);
		_cameAt.RemoveAt(index);
	}
}
