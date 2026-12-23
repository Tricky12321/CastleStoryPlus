using System.Collections.Generic;

namespace CastleStoryPlus.WorkerAI;

// The pure rule of the "stockpiles are full" warning (StorageFullWarning): a warning is due when at least `failures`
// storage failures came within `window` seconds, and then not again for `cooldown` seconds, so a worker crew failing
// all day gives one line per cooldown, not one per failure. One watch per resource.
//
// A worker weighs many goals in one decision (every block of a quarry, every item of a clean-up area) and each gives
// a failure: one worker's single decision used to fill the count at once. So a worker counts once per
// WorkerGap seconds.
internal sealed class StorageFullWatch
{
	internal const float WorkerGap = 1f;

	private readonly Queue<float> _failures = new Queue<float>();

	private readonly Dictionary<int, float> _lastByWorker = new Dictionary<int, float>();

	private float _quietUntil = float.NegativeInfinity;

	// A failure at this time; true when the player should be told now.
	internal bool Record(float now, int failures, float window, float cooldown)
	{
		_failures.Enqueue(now);
		while (_failures.Count > 0 && now - _failures.Peek() > window)
		{
			_failures.Dequeue();
		}
		if (_failures.Count < failures || now < _quietUntil)
		{
			return false;
		}
		_quietUntil = now + cooldown;
		_failures.Clear();
		return true;
	}

	// A failure of this worker at this time: counted only when the worker's last counted one is WorkerGap seconds
	// back or more.
	internal bool Record(float now, int worker, int failures, float window, float cooldown)
	{
		if (_lastByWorker.TryGetValue(worker, out float last) && now - last < WorkerGap && now >= last)
		{
			return false;
		}
		_lastByWorker[worker] = now;
		if (_lastByWorker.Count > 256)
		{
			Forget(now, window);
		}
		return Record(now, failures, window, cooldown);
	}

	private void Forget(float now, float window)
	{
		List<int> old = new List<int>();
		foreach (KeyValuePair<int, float> pair in _lastByWorker)
		{
			if (now - pair.Value > window)
			{
				old.Add(pair.Key);
			}
		}
		foreach (int worker in old)
		{
			_lastByWorker.Remove(worker);
		}
	}
}
