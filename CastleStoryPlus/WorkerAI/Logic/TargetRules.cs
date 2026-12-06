using System;

namespace CastleStoryPlus.WorkerAI;

// Pure rules of the resource targets (the "Priorities" window): the player gives a resource a minimum and a maximum
// stock, and the work that yields it is weighed by where the team's stock stands. Below the minimum it is wanted most
// (+2 priority steps), between the two as the player set it, above the maximum it waits (-2 steps, but never down to
// "never": a target does not lock a task). No target (both 0) changes nothing.
public static class TargetRules
{
	public const int Step = 2;

	public static bool HasTarget(int min, int max)
	{
		return min > 0 || max > 0;
	}

	// Priority steps the target adds to work yielding the resource.
	public static int Adjust(int stock, int min, int max)
	{
		if (min > 0 && stock < min)
		{
			return Step;
		}
		if (max > 0 && stock > max)
		{
			return -Step;
		}
		return 0;
	}

	// The priority the workers go by: the player's (0 never, 1 to 5) moved by the target, kept within 1 to 5.
	public static int Effective(int manual, int adjust)
	{
		if (manual <= DistributionRules.Never)
		{
			return DistributionRules.Never;
		}
		return Math.Max(1, Math.Min(DistributionRules.Most, manual + adjust));
	}

	// How many a workshop should make on its own when the stock is under the minimum: up to the maximum (or the minimum
	// when there is no maximum); 0 when nothing is needed.
	public static int AutoAmount(int stock, int min, int max)
	{
		if (min <= 0 || stock >= min)
		{
			return 0;
		}
		int goal = (max >= min) ? max : min;
		return Math.Max(0, goal - Math.Max(0, stock));
	}

	// A recipe the targets added that is no longer wanted: the stock is over the maximum.
	public static bool AutoDone(int stock, int min, int max)
	{
		return (max > 0) ? stock >= max : stock >= min;
	}

	// A min/max pair kept sane: neither below 0, the maximum not under the minimum (0 = no maximum).
	public static void Normalise(ref int min, ref int max)
	{
		min = Math.Max(0, min);
		max = Math.Max(0, max);
		if (max > 0 && max < min)
		{
			max = min;
		}
	}
}
