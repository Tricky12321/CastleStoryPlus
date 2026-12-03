using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class NetworkWatchRulesTests
{
	[Test]
	public void APeerHeardRegularlyIsNeverSilent()
	{
		PeerWatch watch = new PeerWatch();
		for (float t = 0f; t < 60f; t += 2f)
		{
			Assert.That(watch.Heard(t), Is.EqualTo(PeerEvent.None));
			Assert.That(watch.Check(t + 1f, 8f), Is.EqualTo(PeerEvent.None));
		}
	}

	[Test]
	public void SilenceIsToldOnce()
	{
		PeerWatch watch = new PeerWatch();
		watch.Heard(0f);
		Assert.That(watch.Check(8f, 8f), Is.EqualTo(PeerEvent.None));
		Assert.That(watch.Check(9f, 8f), Is.EqualTo(PeerEvent.Silent));
		Assert.That(watch.Check(10f, 8f), Is.EqualTo(PeerEvent.None));
		Assert.That(watch.IsSilent, Is.True);
		Assert.That(watch.SilentFor(12f), Is.EqualTo(12f));
	}

	[Test]
	public void ASilentPeerThatBeatsAgainIsBack()
	{
		PeerWatch watch = new PeerWatch();
		watch.Heard(0f);
		watch.Check(20f, 8f);
		Assert.That(watch.Heard(21f), Is.EqualTo(PeerEvent.Back));
		Assert.That(watch.IsSilent, Is.False);
		Assert.That(watch.Heard(23f), Is.EqualTo(PeerEvent.None));
	}

	[Test]
	public void APeerThatNeverBeatsIsSilentOnceExpected()
	{
		PeerWatch watch = new PeerWatch();
		Assert.That(watch.Check(100f, 8f), Is.EqualTo(PeerEvent.None));
		watch.Expect(100f);
		Assert.That(watch.Check(105f, 8f), Is.EqualTo(PeerEvent.None));
		Assert.That(watch.Check(109f, 8f), Is.EqualTo(PeerEvent.Silent));
	}
}
