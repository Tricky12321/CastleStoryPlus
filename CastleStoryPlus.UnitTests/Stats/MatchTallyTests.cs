using CastleStoryPlus.Stats;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Stats;

[TestFixture]
public class MatchTallyTests
{
	[Test]
	public void CountsPerTeam()
	{
		MatchTally tally = new MatchTally();
		tally.Add(0, StatKind.Kills, 1);
		tally.Add(0, StatKind.Kills, 2);
		tally.Add(1, StatKind.Lost, 5);
		Assert.That(tally.Get(0, StatKind.Kills), Is.EqualTo(3));
		Assert.That(tally.Get(1, StatKind.Lost), Is.EqualTo(5));
		Assert.That(tally.Get(1, StatKind.Kills), Is.EqualTo(0));
		Assert.That(tally.TeamCount, Is.EqualTo(2));
	}

	[Test]
	public void BadKindsAndAmountsAreIgnored()
	{
		MatchTally tally = new MatchTally();
		tally.Add(0, 99, 1);
		tally.Add(0, StatKind.Dug, 0);
		tally.Add(-1, StatKind.Dug, 1);
		Assert.That(tally.TeamCount, Is.EqualTo(0));
	}

	[Test]
	public void WavesKeepTheBestValue()
	{
		MatchTally tally = new MatchTally();
		tally.NoteWaves(7);
		tally.NoteWaves(3);
		Assert.That(tally.Waves, Is.EqualTo(7));
	}

	[Test]
	public void CountersStopAtTheLimit()
	{
		MatchTally tally = new MatchTally();
		tally.Add(0, StatKind.Built, 1000000000);
		tally.Add(0, StatKind.Built, 1000000000);
		Assert.That(tally.Get(0, StatKind.Built), Is.EqualTo(1000000000));
	}

	[Test]
	public void SerializesAndParsesBack()
	{
		MatchTally tally = new MatchTally();
		tally.SetName(0, "Pablo");
		tally.SetName(2, "Dima");
		tally.Add(0, StatKind.Kills, 12);
		tally.Add(2, StatKind.Harvested, 40);
		tally.NoteWaves(9);
		Assert.That(MatchTally.TryParse(tally.Serialize(), out MatchTally back), Is.True);
		Assert.That(back.Waves, Is.EqualTo(9));
		Assert.That(back.NameOf(2), Is.EqualTo("Dima"));
		Assert.That(back.Get(0, StatKind.Kills), Is.EqualTo(12));
		Assert.That(back.Get(2, StatKind.Harvested), Is.EqualTo(40));
		Assert.That(back.Serialize(), Is.EqualTo(tally.Serialize()));
	}

	[Test]
	public void NamesWithSeparatorsDoNotBreakTheText()
	{
		MatchTally tally = new MatchTally();
		tally.SetName(0, "a|b#c,d");
		Assert.That(MatchTally.TryParse(tally.Serialize(), out MatchTally back), Is.True);
		Assert.That(back.NameOf(0), Is.EqualTo("a b c d"));
	}

	[TestCase("")]
	[TestCase("s2|1")]
	[TestCase("s1")]
	[TestCase("s1|x")]
	[TestCase("s1|1|0#n#1,2,3")]
	[TestCase("s1|1|0#n#1,2,3,4,5,-6")]
	[TestCase("s1|1|zero#n#1,2,3,4,5,6")]
	[TestCase("s1|1|0#n#1,2,3,4,5,99999999999")]
	public void MalformedTextIsRefused(string text)
	{
		Assert.That(MatchTally.TryParse(text, out MatchTally back), Is.False);
		Assert.That(back, Is.Null);
	}

	[Test]
	public void TooLongTextIsRefused()
	{
		Assert.That(MatchTally.TryParse(new string('x', 5000), out MatchTally back), Is.False);
	}

	[Test]
	public void FormatNamesTheTeamsAndTheWaves()
	{
		MatchTally tally = new MatchTally();
		tally.SetName(0, "Pablo");
		tally.Add(0, StatKind.Kills, 2);
		tally.NoteWaves(4);
		string text = tally.Format();
		Assert.That(text, Does.StartWith("Waves survived: 4"));
		Assert.That(text, Does.Contain("Pablo: killed 2, lost 0"));
	}

	[Test]
	public void AnUnnamedTeamGetsANumber()
	{
		MatchTally tally = new MatchTally();
		tally.Add(1, StatKind.Dug, 1);
		Assert.That(tally.NameOf(1), Is.EqualTo("Team 2"));
	}

	[Test]
	public void ClearForgetsEverything()
	{
		MatchTally tally = new MatchTally();
		tally.Add(0, StatKind.Dug, 1);
		tally.NoteWaves(2);
		tally.Clear();
		Assert.That(tally.TeamCount, Is.EqualTo(0));
		Assert.That(tally.Waves, Is.EqualTo(0));
	}
}
