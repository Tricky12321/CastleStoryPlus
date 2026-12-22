using System;
using System.Text;

namespace CastleStoryPlus.WorkerAI;

// Pure rules of the resource targets (the "Priorities" window): the player gives a resource a minimum and a maximum
// stock, and the work that yields it is weighed by where the team's stock stands. Below the minimum it is wanted most
// (+2 priority steps), between the two as the player set it, above the maximum it waits (-2 steps, but never down to
// "never": a target does not lock a task). No target (both 0) changes nothing.
public static class TargetRules
{
	// The priority scale the workers go by: 1 (wanted least) to 7 (wanted most), 4 neutral; 0 is "never" (a
	// player's old 0 from before the targets).
	public const int Lowest = 1;

	public const int Middle = 4;

	public const int Top = 7;

	public static bool HasTarget(int min, int max)
	{
		return min > 0 || max > 0;
	}

	// The level a stock stands at against its target, 1 to 7: far under the minimum (under half) 7, under it 6, in the
	// lower half of the range 5, in the upper half 4, over the maximum 2, over twice the maximum 1. No target: 4.
	public static int Level(int stock, int min, int max)
	{
		stock = Math.Max(0, stock);
		if (min > 0 && stock < min)
		{
			return (stock * 2 < min) ? Top : Top - 1;
		}
		if (max > 0 && stock > max)
		{
			return (stock > max * 2) ? Lowest : Lowest + 1;
		}
		if (min > 0 && max > min && stock * 2 < min + max)
		{
			return Middle + 1;
		}
		return Middle;
	}

	// Steps from neutral the target gives the work that yields the resource, -3 to +3.
	public static int Adjust(int stock, int min, int max)
	{
		return Level(stock, min, max) - Middle;
	}

	// The level the workers go by: the player's old priority (0 never, 1 to 5, 3 neutral) moved onto the 1 to 7 scale
	// (3 is 4) plus the target's steps, within 1 to 7.
	public static int Effective(int manual, int adjust)
	{
		if (manual <= DistributionRules.Never)
		{
			return DistributionRules.Never;
		}
		return Math.Max(Lowest, Math.Min(Top, manual + 1 + adjust));
	}

	// What a filled stock is: the maximum, or the minimum when there is no maximum (or it is under the minimum).
	public static int Goal(int min, int max)
	{
		return (max >= min) ? max : min;
	}

	// How many are missing up to the goal.
	public static int Remaining(int stock, int min, int max)
	{
		return Math.Max(0, Goal(min, max) - Math.Max(0, stock));
	}

	// How many a workshop should make on its own when the stock is under the minimum: up to the maximum (or the minimum
	// when there is no maximum); 0 when nothing is needed.
	public static int AutoAmount(int stock, int min, int max)
	{
		return (min <= 0 || stock >= min) ? 0 : Remaining(stock, min, max);
	}

	// Whether the workshops are filling the stock: as long as it is under its goal (the maximum, or the minimum when
	// there is none), as in a settlement game, so they make up to the maximum and stop there. Once stopped at the goal
	// (was: false) they start again when the stock is under the minimum or has dropped a step (Restart) below the goal:
	// a stock at its goal that a worker takes one from does not queue an order, take it off and queue it again every few
	// seconds.
	public static bool Filling(bool was, int stock, int min, int max)
	{
		int goal = Goal(min, max);
		if (goal <= 0)
		{
			return false;
		}
		if (was || (min > 0 && stock < min))
		{
			return stock < goal;
		}
		return stock < goal - Restart(goal);
	}

	// How far under its goal a stopped stock drops before the workshops fill it again: a tenth of the goal, at least 1.
	public static int Restart(int goal)
	{
		return Math.Max(1, goal / 10);
	}

	// Orders of a recipe that makes batch at once for that many.
	public static int Orders(int amount, int batch)
	{
		return (amount <= 0) ? 0 : (amount + Math.Max(1, batch) - 1) / Math.Max(1, batch);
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

	// A task's priority bias (the game's: low 0, medium 4, high 8) moved by a target's steps, 2 a step: a resource
	// far short raises its work 6 (a low task over a high one), one far over lowers it 6, not under 0. A locked task
	// stays locked.
	public static float TaskBias(float bias, int adjust)
	{
		if (bias < 0f || adjust == 0)
		{
			return bias;
		}
		return Math.Max(0f, bias + adjust * 2f);
	}

	// A task's steps from what it yields: each kind's steps weighed by how many of its goals yield that kind, rounded
	// half away from zero; nothing yielded: 0.
	public static int Weighted(int[] counts, Func<int, int> steps)
	{
		int total = 0;
		int sum = 0;
		for (int kind = 0; counts != null && kind < counts.Length; kind++)
		{
			if (counts[kind] > 0)
			{
				total += counts[kind];
				sum += counts[kind] * steps(kind);
			}
		}
		return (total == 0) ? 0 : (int)Math.Round((double)sum / total, MidpointRounding.AwayFromZero);
	}

	public const int Highest = 995;

	// The window's steppers: 5 at a time under 50, then 10; 0 (none) to Highest.
	public static int Next(int value, int direction)
	{
		int step = (direction > 0) ? ((value < 50) ? 5 : 10) : ((value <= 50) ? 5 : 10);
		return Math.Max(0, Math.Min(Highest, value + Math.Sign(direction) * step));
	}

	// The maximum's stepper: it does not stop under the minimum, down from there is "no maximum" (0) and up from none
	// starts at the minimum.
	public static int NextMax(int max, int min, int direction)
	{
		int next = Next(max, direction);
		if (direction > 0)
		{
			return Math.Max(next, min);
		}
		return (next < min) ? 0 : next;
	}

	// How full the bar is, 0 to 1: the stock against the goal.
	public static float Fill(int stock, int min, int max)
	{
		int goal = Goal(min, max);
		return (goal <= 0) ? 0f : Math.Max(0f, Math.Min(1f, (float)stock / goal));
	}

	// Saves: "auto;stone:10-30,rawIron:50-0": the workshops' mode first (only when they queue on their own), then the
	// resources that have a target, by the id of ResourcePriority's table.
	// manual: the resources the workshops do not queue on their own (saved as "glass:0-0!").
	public static string Encode(string[] ids, int[] min, int[] max, bool auto, bool[] manual = null)
	{
		StringBuilder text = new StringBuilder();
		for (int i = 0; i < ids.Length && i < min.Length && i < max.Length; i++)
		{
			bool own = manual != null && i < manual.Length && manual[i];
			if (HasTarget(min[i], max[i]) || own)
			{
				text.Append((text.Length > 0) ? "," : string.Empty).Append(ids[i]).Append(':').Append(min[i]).Append('-').Append(max[i]);
				if (own)
				{
					text.Append('!');
				}
			}
		}
		return auto ? "auto;" + text : text.ToString();
	}

	// Fills min and max (cleared first) from a save's text; answers the workshops' mode. Unknown ids and broken parts
	// are left out.
	public static bool Decode(string text, string[] ids, int[] min, int[] max, bool[] manual = null)
	{
		Array.Clear(min, 0, min.Length);
		Array.Clear(max, 0, max.Length);
		if (manual != null)
		{
			Array.Clear(manual, 0, manual.Length);
		}
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		bool auto = text.StartsWith("auto;", StringComparison.Ordinal);
		foreach (string item in (auto ? text.Substring(5) : text).Split(','))
		{
			bool own = item.EndsWith("!", StringComparison.Ordinal);
			string part = own ? item.Substring(0, item.Length - 1) : item;
			string[] pair = part.Split(':');
			string[] range = (pair.Length == 2) ? pair[1].Split('-') : null;
			int at = (pair.Length == 2) ? Array.IndexOf(ids, pair[0]) : -1;
			if (at < 0 || at >= min.Length || at >= max.Length || range.Length != 2 || !int.TryParse(range[0], out int low) || !int.TryParse(range[1], out int high))
			{
				continue;
			}
			Normalise(ref low, ref high);
			min[at] = low;
			max[at] = high;
			if (manual != null && at < manual.Length)
			{
				manual[at] = own;
			}
		}
		return auto;
	}
}
