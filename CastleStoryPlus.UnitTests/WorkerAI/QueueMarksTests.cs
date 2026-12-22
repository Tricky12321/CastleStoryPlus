using System.Collections.Generic;
using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

public class QueueMarksTests
{
	[Test]
	public void AnUnchangedQueueKeepsItsMarks()
	{
		List<int> ids = new List<int> { 5, 5, 7 };
		List<bool> ours = new List<bool> { false, true, true };
		QueueMarks.Reconcile(ids, ours, new List<int> { 5, 5, 7 });
		Assert.That(ours, Is.EqualTo(new[] { false, true, true }), "the player's first order stays the player's");
	}

	[Test]
	public void ATurnedQueueKeepsHowManyAreOurs()
	{
		List<int> ids = new List<int> { 5, 7, 5 };
		List<bool> ours = new List<bool> { true, false, false };
		QueueMarks.Reconcile(ids, ours, new List<int> { 7, 5, 5 });
		Assert.That(ids, Is.EqualTo(new[] { 7, 5, 5 }));
		Assert.That(QueueMarks.Count(ids, ours, 5), Is.EqualTo(1));
		Assert.That(QueueMarks.Count(ids, ours, 7), Is.EqualTo(0));
	}

	[Test]
	public void OrdersGoneUnseenAreTakenAsThePlayers()
	{
		List<int> ids = new List<int> { 5, 5, 5 };
		List<bool> ours = new List<bool> { false, true, true };
		QueueMarks.Reconcile(ids, ours, new List<int> { 5 });
		Assert.That(ours, Is.EqualTo(new[] { true }), "no more marks than orders");
		QueueMarks.Reconcile(ids, ours, new List<int> { 5, 9 });
		Assert.That(ours, Is.EqualTo(new[] { true, false }), "an order added unseen is the player's");
	}

	[Test]
	public void CountsAndAlignment()
	{
		List<int> ids = new List<int> { 3, 5, 3 };
		List<bool> ours = new List<bool> { true, false, true };
		Assert.That(QueueMarks.Count(ours), Is.EqualTo(2));
		Assert.That(QueueMarks.Count(ids, ours, 3), Is.EqualTo(2));
		Assert.That(QueueMarks.Aligned(ids, new List<int> { 3, 5, 3 }), Is.True);
		Assert.That(QueueMarks.Aligned(ids, new List<int> { 3, 3, 5 }), Is.False);
	}
}
