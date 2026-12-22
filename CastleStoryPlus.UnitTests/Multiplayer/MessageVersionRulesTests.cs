using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class MessageVersionRulesTests
{
	[TestCase((short)63)]
	[TestCase((short)199)]
	[TestCase((short)227)]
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
}
