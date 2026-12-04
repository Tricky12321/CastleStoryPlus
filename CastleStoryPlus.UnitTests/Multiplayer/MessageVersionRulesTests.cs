using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class MessageVersionRulesTests
{
	[TestCase((short)200, 0, 1)]
	[TestCase((short)216, 0, 1)]
	[TestCase((short)217, 0, 11)]
	[TestCase((short)218, 0, 11)]
	[TestCase((short)219, 0, 12)]
	[TestCase((short)223, 0, 12)]
	public void EachMessageHasTheReleaseThatBroughtIt(short message, int major, int minor)
	{
		Assert.That(MessageVersionRules.Since(message, out int a, out int b), Is.True);
		Assert.That((a, b), Is.EqualTo((major, minor)));
	}

	[TestCase((short)63)]
	[TestCase((short)199)]
	[TestCase((short)224)]
	public void OtherNumbersAreNotTheMods(short message)
	{
		Assert.That(MessageVersionRules.Since(message, out _, out _), Is.False);
		Assert.That(MessageVersionRules.Knows("9.9.9", message), Is.False);
	}

	[TestCase("0.10.2", (short)216, true)]
	[TestCase("0.10.2", (short)217, false)]
	[TestCase("0.11.5", (short)218, true)]
	[TestCase("0.11.5", (short)219, false)]
	[TestCase("0.11.5", (short)223, false)]
	[TestCase("0.12.0-rc1", (short)220, true)]
	[TestCase("v0.12.1", (short)223, true)]
	[TestCase("1.0.0", (short)221, true)]
	public void APlayerReadsWhatItsReleaseKnows(string version, short message, bool knows)
	{
		Assert.That(MessageVersionRules.Knows(version, message), Is.EqualTo(knows));
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("garbage")]
	public void AnUnknownVersionIsTakenForTheOldestThatCanJoin(string version)
	{
		Assert.That(MessageVersionRules.Knows(version, 216), Is.True);
		Assert.That(MessageVersionRules.Knows(version, 218), Is.True);
		Assert.That(MessageVersionRules.Knows(version, 219), Is.False);
		Assert.That(MessageVersionRules.Knows(version, 223), Is.False);
	}

	[Test]
	public void TheRangeCoversEveryNumberUpToTheLast()
	{
		for (short id = ModMessageRange.First; id <= ModMessageRange.Last; id++)
		{
			Assert.That(MessageVersionRules.Since(id, out _, out _), Is.True, "message " + id);
		}
	}
}
