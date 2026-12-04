using System.Collections.Generic;
using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

[TestFixture]
public class SearchShareTests
{
	// One run of a search within a tick: a call after each task, stepMs apart, until it pauses or maxTasks are done.
	// Returns the tasks checked. Steps of 1/16 ms and its multiples are exact in binary, so the sums are too.
	private static int Run(SearchShare share, object searcher, int frame, ref double now, double stepMs, int maxTasks, ref float progress)
	{
		int tasks = 0;
		while (tasks < maxTasks)
		{
			tasks++;
			now += stepMs;
			progress += 0.1f;
			if (share.ShouldPause(searcher, frame, now, progress))
			{
				break;
			}
		}
		return tasks;
	}

	[Test]
	public void ASingleSearchGetsTheWholeBudget()
	{
		SearchShare share = new SearchShare();
		double now = 0;
		float progress = 0;
		int tasks = Run(share, new object(), 1, ref now, 0.125, 1000, ref progress);
		// 3 ms at 1/8 ms a task: the first task's time is not measured (its start is unknown), then 24 more.
		Assert.That(tasks, Is.EqualTo(25));
	}

	[Test]
	public void TheBudgetIsSharedEquallyOnceTheSearchesAreKnown()
	{
		SearchShare share = new SearchShare();
		object a = new object();
		object b = new object();
		double now = 0;
		float pa = 0;
		float pb = 0;
		// Frame 1: a runs first and alone takes the whole budget; b, seen second, still gets its half (hard cap).
		Assert.That(Run(share, a, 1, ref now, 0.125, 1000, ref pa), Is.EqualTo(25));
		Assert.That(Run(share, b, 1, ref now, 0.125, 1000, ref pb), Is.EqualTo(13));
		// Frame 2: two searches were seen, each gets half.
		Assert.That(Run(share, a, 2, ref now, 0.125, 1000, ref pa), Is.EqualTo(13));
		Assert.That(Run(share, b, 2, ref now, 0.125, 1000, ref pb), Is.EqualTo(13));
		Assert.That(share.LastFrameSearchers, Is.EqualTo(2));
		Assert.That(share.UsedMs, Is.EqualTo(SearchShare.FrameBudgetMs));
	}

	[Test]
	public void ManySearchesAllProgressEveryFrame()
	{
		SearchShare share = new SearchShare();
		List<object> searchers = new List<object>();
		for (int i = 0; i < 30; i++)
		{
			searchers.Add(new object());
		}
		float[] progress = new float[30];
		double now = 0;
		int[] last = new int[30];
		for (int frame = 1; frame <= 3; frame++)
		{
			for (int i = 0; i < 30; i++)
			{
				last[i] = Run(share, searchers[i], frame, ref now, 0.0625, 1000, ref progress[i]);
			}
		}
		// 3 ms / 30 = 0.1 ms each: the unmeasured task and two of 1/16 ms. The last search gets as many as the first.
		Assert.That(last[0], Is.EqualTo(3));
		Assert.That(last[29], Is.EqualTo(last[0]));
		Assert.That(share.UsedMs, Is.LessThanOrEqualTo(SearchShare.HardCapMs));
	}

	[Test]
	public void TheHardCapBoundsTheFrame()
	{
		SearchShare share = new SearchShare();
		double now = 0;
		for (int i = 0; i < 10; i++)
		{
			float own = 0;
			Run(share, new object(), 1, ref now, 0.5, 1000, ref own);
		}
		// At most one task past the cap.
		Assert.That(share.UsedMs, Is.LessThanOrEqualTo(SearchShare.HardCapMs + 0.5));
		// Once it is spent, a search gets one task and pauses.
		float p = 0;
		Assert.That(Run(share, new object(), 1, ref now, 0.5, 1000, ref p), Is.EqualTo(1));
	}

	[Test]
	public void ANewFrameStartsAFreshBudget()
	{
		SearchShare share = new SearchShare();
		object a = new object();
		double now = 0;
		float p = 0;
		Run(share, a, 1, ref now, 0.125, 1000, ref p);
		Assert.That(Run(share, a, 2, ref now, 0.125, 1000, ref p), Is.EqualTo(25));
	}

	[Test]
	public void TheTimeBetweenTicksIsNotCounted()
	{
		SearchShare share = new SearchShare();
		object a = new object();
		Assert.That(share.ShouldPause(a, 1, 0, 0.1f), Is.False);
		Assert.That(share.ShouldPause(a, 1, 1, 0.2f), Is.False);
		Assert.That(share.UsedMs, Is.EqualTo(1));
		// A new frame, 100 ms later: the gap is not this search's.
		Assert.That(share.ShouldPause(a, 2, 100, 0.3f), Is.False);
		Assert.That(share.UsedMs, Is.EqualTo(0));
	}

	[Test]
	public void AfterAPauseTheGapIsNotCounted()
	{
		SearchShare share = new SearchShare();
		object a = new object();
		double now = 0;
		float p = 0;
		Run(share, a, 1, ref now, 1, 1000, ref p);
		double used = share.UsedMs;
		// The next tick in the same frame (several fixed updates in one frame), 10 ms later: only its own task counts.
		Assert.That(share.ShouldPause(a, 1, now + 10, p + 0.1f), Is.True);
		Assert.That(share.UsedMs, Is.EqualTo(used));
	}

	[Test]
	public void AReusedKeyStartsANewSearch()
	{
		SearchShare share = new SearchShare();
		object key = new object();
		Assert.That(share.ShouldPause(key, 1, 0, 0.5f), Is.False);
		Assert.That(share.ShouldPause(key, 1, 0.25, 0.6f), Is.False);
		// The search ended without a pause and its data was reused for another one, 2 ms later in the same frame.
		Assert.That(share.ShouldPause(key, 1, 2.25, 0.1f), Is.False);
		Assert.That(share.UsedMs, Is.EqualTo(0.25));
	}
}
