using CastleStoryPlus.WorkerAI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.WorkerAI;

[TestFixture]
public class StorageFullWatchTests
{
	private const int Failures = 3;

	private const float Window = 60f;

	private const float Cooldown = 180f;

	[Test]
	public void FewFailuresDoNotWarn()
	{
		StorageFullWatch watch = new StorageFullWatch();
		Assert.That(watch.Record(0f, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(5f, Failures, Window, Cooldown), Is.False);
	}

	[Test]
	public void RepeatedFailuresWarnOnce()
	{
		StorageFullWatch watch = new StorageFullWatch();
		watch.Record(0f, Failures, Window, Cooldown);
		watch.Record(5f, Failures, Window, Cooldown);
		Assert.That(watch.Record(10f, Failures, Window, Cooldown), Is.True);
		Assert.That(watch.Record(11f, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(12f, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(13f, Failures, Window, Cooldown), Is.False);
	}

	[Test]
	public void WarnsAgainAfterTheCooldownIfItKeepsFailing()
	{
		StorageFullWatch watch = new StorageFullWatch();
		for (float t = 0f; t < 3f; t++)
		{
			watch.Record(t, Failures, Window, Cooldown);
		}
		Assert.That(watch.Record(200f, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(201f, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(202f, Failures, Window, Cooldown), Is.True);
	}

	[Test]
	public void SlowFailuresNeverAddUp()
	{
		StorageFullWatch watch = new StorageFullWatch();
		for (float t = 0f; t < 600f; t += 40f)
		{
			Assert.That(watch.Record(t, Failures, Window, Cooldown), Is.False);
		}
	}

	[Test]
	public void OneWorkerWeighingManyGoalsCountsOnce()
	{
		StorageFullWatch watch = new StorageFullWatch();
		for (int i = 0; i < 50; i++)
		{
			Assert.That(watch.Record(10f, 7, Failures, Window, Cooldown), Is.False);
		}
		Assert.That(watch.Record(10.5f, 7, Failures, Window, Cooldown), Is.False);
	}

	[Test]
	public void OneWorkerFailingAgainAndAgainStillAddsUp()
	{
		StorageFullWatch watch = new StorageFullWatch();
		Assert.That(watch.Record(0f, 7, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(StorageFullWatch.WorkerGap, 7, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(2f * StorageFullWatch.WorkerGap, 7, Failures, Window, Cooldown), Is.True);
	}

	[Test]
	public void SeveralWorkersAtOnceAddUp()
	{
		StorageFullWatch watch = new StorageFullWatch();
		Assert.That(watch.Record(10f, 1, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(10f, 2, Failures, Window, Cooldown), Is.False);
		Assert.That(watch.Record(10f, 3, Failures, Window, Cooldown), Is.True);
	}

	[Test]
	public void ManyWorkersAreForgottenWithoutLosingTheCount()
	{
		StorageFullWatch watch = new StorageFullWatch();
		for (int worker = 0; worker < 300; worker++)
		{
			watch.Record(worker * 100f, worker, 1000, Window, Cooldown);
		}
		Assert.That(watch.Record(30000f, 5, 1000, Window, Cooldown), Is.False);
	}
}
