using System.Collections.Generic;

namespace CastleStoryPlus.WorkerAI;

// Which orders of a workshop's queue the resource targets put there (WorkshopTargets): one mark per order, in the
// queue's order (ids: the recipe of each order, ours: whether it was queued by the targets). Orders of one recipe are
// all alike, so a player's order and one of the targets are told apart only by where they stand: the workshop follows
// each change it sees (an order added, one taken off, one done) on the marks. A change it did not see (a looping queue
// turned round, a load) is made good by Reconcile.
public static class QueueMarks
{
	private static readonly List<bool> Scratch = new List<bool>();

	// Whether the marks still stand for this queue (the same recipes in the same order).
	public static bool Aligned(List<int> ids, List<int> queue)
	{
		if (ids.Count != queue.Count)
		{
			return false;
		}
		for (int i = 0; i < ids.Count; i++)
		{
			if (ids[i] != queue[i])
			{
				return false;
			}
		}
		return true;
	}

	// The marks brought in line with the queue as it is now: each recipe keeps as many of the targets' orders as it had
	// (no more than it now has), on its last orders: what was taken off unseen is taken as the player's.
	public static void Reconcile(List<int> ids, List<bool> ours, List<int> queue)
	{
		if (Aligned(ids, queue) && ours.Count == ids.Count)
		{
			return;
		}
		Scratch.Clear();
		for (int i = 0; i < queue.Count; i++)
		{
			Scratch.Add(false);
		}
		for (int i = queue.Count - 1; i >= 0; i--)
		{
			int id = queue[i];
			int used = 0;
			for (int j = i + 1; j < queue.Count; j++)
			{
				if (queue[j] == id && Scratch[j])
				{
					used++;
				}
			}
			Scratch[i] = used < Count(ids, ours, id);
		}
		ids.Clear();
		ids.AddRange(queue);
		ours.Clear();
		ours.AddRange(Scratch);
		Scratch.Clear();
	}

	// How many orders of the recipe are the targets'.
	public static int Count(List<int> ids, List<bool> ours, int id)
	{
		int count = 0;
		for (int i = 0; i < ids.Count && i < ours.Count; i++)
		{
			if (ours[i] && ids[i] == id)
			{
				count++;
			}
		}
		return count;
	}

	// How many orders are the targets'.
	public static int Count(List<bool> ours)
	{
		int count = 0;
		for (int i = 0; i < ours.Count; i++)
		{
			if (ours[i])
			{
				count++;
			}
		}
		return count;
	}
}
