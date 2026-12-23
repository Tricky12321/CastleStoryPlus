using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class MessageVersionRulesTests
{
	[TestCase((short)63)]
	[TestCase((short)199)]
	[TestCase((short)228)]
	public void OtherNumbersAreNotTheMods(short message)
	{
		Assert.That(MessageVersionRules.IsMods(message), Is.False);
		Assert.That(MessageVersionRules.Knows(ModMessageRange.Last, message), Is.False);
	}

	[TestCase(0, (short)216, true)]
	[TestCase(0, (short)218, true)]
	[TestCase(0, (short)219, false)]
	[TestCase(0, (short)223, false)]
	[TestCase(-1, (short)220, false)]
	[TestCase(218, (short)219, false)]
	[TestCase(223, (short)223, true)]
	[TestCase(223, (short)224, false)]
	[TestCase(224, (short)224, true)]
	[TestCase(224, (short)225, false)]
	[TestCase(225, (short)225, true)]
	[TestCase(225, (short)226, false)]
	[TestCase(226, (short)226, true)]
	[TestCase(226, (short)227, false)]
	[TestCase(227, (short)227, true)]
	public void APlayerReadsUpToTheLastNumberItSaid(int peerLast, short message, bool knows)
	{
		Assert.That(MessageVersionRules.Knows(peerLast, message), Is.EqualTo(knows));
	}

	[Test]
	public void APlayerThatSaidNothingIsTakenForTheOlderReleases()
	{
		Assert.That(MessageVersionRules.KnownLast, Is.EqualTo((short)218));
		Assert.That(MessageVersionRules.Knows(0, MessageVersionRules.KnownLast), Is.True);
		Assert.That(MessageVersionRules.Knows(0, (short)(MessageVersionRules.KnownLast + 1)), Is.False);
	}

	[Test]
	public void ThisReleaseReadsEveryNumberUpToItsLast()
	{
		for (short id = ModMessageRange.First; id <= ModMessageRange.Last; id++)
		{
			Assert.That(MessageVersionRules.Knows(ModMessageRange.Last, id), Is.True, "message " + id);
		}
	}
	[TestCase("0.10.0", 0, 215)]
	[TestCase("0.10.3", 0, 215)]
	[TestCase("0.11.0", 0, 216)]
	[TestCase("0.11.2", 0, 216)]
	[TestCase("0.11.3", 0, 216)]
	[TestCase("0.11.4", 0, 218)]
	[TestCase("v0.11.5-beta", 0, 218)]
	[TestCase("dev", 0, 215)]
	[TestCase(null, 0, 215)]
	[TestCase("0.12.0", 225, 225)]
	[TestCase("0.11.4", 223, 223)]
	public void AHostThatSaidNoNumberIsJudgedByItsVersion(string version, int said, int last)
	{
		Assert.That(MessageVersionRules.HostLast(version, said), Is.EqualTo(last));
	}

	[TestCase((short)203)]
	[TestCase((short)212)]
	[TestCase((short)214)]
	[TestCase((short)217)]
	[TestCase((short)219)]
	public void AHostNotHeardFromReadsNoneOfTheMods(short message)
	{
		Assert.That(MessageVersionRules.HostKnows(false, ModMessageRange.Last, message), Is.False);
	}

	[Test]
	public void AnOlderHostIsSentOnlyWhatItsReleaseReads()
	{
		int v010 = MessageVersionRules.HostLast("0.10.0", 0);
		Assert.That(MessageVersionRules.HostKnows(true, v010, 212), Is.True);
		Assert.That(MessageVersionRules.HostKnows(true, v010, 214), Is.True);
		Assert.That(MessageVersionRules.HostKnows(true, v010, 217), Is.False);
		int v0112 = MessageVersionRules.HostLast("0.11.2", 0);
		Assert.That(MessageVersionRules.HostKnows(true, v0112, 217), Is.False);
		int v0115 = MessageVersionRules.HostLast("0.11.5", 0);
		Assert.That(MessageVersionRules.HostKnows(true, v0115, 217), Is.True);
		Assert.That(MessageVersionRules.HostKnows(true, v0115, 219), Is.False);
		Assert.That(MessageVersionRules.HostKnows(true, ModMessageRange.Last, 63), Is.False);
	}
}
