using System.Collections.Generic;

namespace CastleStoryPlus.WorkerAI;

// The pure rule of the "stockpiles are full" warning (StorageFullWarning): a warning is due when at least `failures`
// storage failures came within `window` seconds, and then not again for `cooldown` seconds, so a worker crew failing
// all day gives one line per cooldown, not one per failure. One watch per resource.
internal sealed class StorageFullWatch
{
	private readonly Queue<float> _failures = new Queue<float>();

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
}
