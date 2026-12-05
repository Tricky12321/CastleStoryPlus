using System.Collections.Generic;
using CastleStoryPlus.Performance;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Performance;

// The work-search budget's queue (WorkSearchBudget): at most `budget` searches a tick, put-off workers first next
// time, and a put-off worker that stops looking does not keep a slot for good (every idle worker stood still).
[TestFixture]
public class WorkSearchQueueTests
{
	private const float Tick = 0.04f;

	private sealed class W
	{
		public string Name;

		public bool Gone;

		public override string ToString() => Name;
	}

	private static List<W> Workers(int count)
	{
		List<W> list = new List<W>();
		for (int i = 0; i < count; i++)
		{
			list.Add(new W { Name = "w" + i });
		}
		return list;
	}

	private static WorkSearchQueue<W> Queue() => new WorkSearchQueue<W>((W w) => w.Gone);

	[Test]
	public void AtMostTheBudgetSearchInOneTick()
	{
		WorkSearchQueue<W> queue = Queue();
		int served = 0;
		foreach (W w in Workers(6))
		{
			if (queue.Ask(w, 1f, 4))
			{
				served++;
			}
		}
		Assert.That(served, Is.EqualTo(4));
		Assert.That(queue.Waiting, Is.EqualTo(2));
	}

	[Test]
	public void PutOffWorkersAreServedFirstNextTick()
	{
		WorkSearchQueue<W> queue = Queue();
		List<W> w = Workers(6);
		foreach (W x in w)
		{
			queue.Ask(x, 1f, 4);
		}
		// Next tick the fresh ones come first, but two slots are kept for w4 and w5.
		Assert.That(queue.Ask(w[0], 1f + Tick, 4), Is.True);
		Assert.That(queue.Ask(w[1], 1f + Tick, 4), Is.True);
		Assert.That(queue.Ask(w[2], 1f + Tick, 4), Is.False);
		Assert.That(queue.Ask(w[4], 1f + Tick, 4), Is.True);
		Assert.That(queue.Ask(w[5], 1f + Tick, 4), Is.True);
	}

	[Test]
	public void WorkersThatStoppedLookingDoNotBlockEveryoneElse()
	{
		WorkSearchQueue<W> queue = Queue();
		List<W> busy = Workers(4);
		W idle = new W { Name = "idle" };
		// Four searches use the budget; four more are put off and then get a task another way (never come back).
		foreach (W x in Workers(4))
		{
			queue.Ask(x, 1f, 4);
		}
		foreach (W x in busy)
		{
			queue.Ask(x, 1f, 4);
		}
		Assert.That(queue.Waiting, Is.EqualTo(4));
		// While they could still come, their slots are kept.
		Assert.That(queue.Ask(idle, 1f + Tick, 4), Is.False);
		// Later they have stopped looking: the idle worker gets its search.
		bool served = false;
		for (float t = 1f + 2 * Tick; t < 1f + WorkSearchQueue<W>.StaleSeconds + 0.5f && !served; t += 2 * Tick)
		{
			served = queue.Ask(idle, t, 4);
		}
		Assert.That(served, Is.True);
	}

	[Test]
	public void AWorkerStillWaitingKeepsItsPlace()
	{
		WorkSearchQueue<W> queue = Queue();
		List<W> w = Workers(40);
		// 40 workers ask every other tick for 3 s with a budget of 4: everyone is served in turn, no one is dropped
		// for waiting long.
		HashSet<W> served = new HashSet<W>();
		for (float t = 1f; t < 4f; t += 2 * Tick)
		{
			foreach (W x in w)
			{
				if (queue.Ask(x, t, 4))
				{
					served.Add(x);
				}
			}
		}
		Assert.That(served.Count, Is.EqualTo(40));
	}

	[Test]
	public void GoneWorkersLeaveTheQueue()
	{
		WorkSearchQueue<W> queue = Queue();
		List<W> w = Workers(8);
		foreach (W x in w)
		{
			queue.Ask(x, 1f, 4);
		}
		for (int i = 4; i < 8; i++)
		{
			w[i].Gone = true;
		}
		Assert.That(queue.Ask(new W { Name = "new" }, 1f + Tick, 4), Is.True);
		Assert.That(queue.Waiting, Is.EqualTo(0));
	}

	[Test]
	public void LeaveFreesTheKeptSlot()
	{
		WorkSearchQueue<W> queue = Queue();
		List<W> w = Workers(5);
		foreach (W x in w)
		{
			queue.Ask(x, 1f, 1);
		}
		// w1..w4 wait; next tick one slot is kept for w1, who skips the round on its own.
		W fresh = new W { Name = "fresh" };
		Assert.That(queue.Ask(fresh, 1f + Tick, 1), Is.False);
		queue.Leave(w[1]);
		Assert.That(queue.Waiting, Is.EqualTo(4));
		Assert.That(queue.Ask(new W { Name = "other" }, 1f + Tick, 1), Is.True);
	}
}
