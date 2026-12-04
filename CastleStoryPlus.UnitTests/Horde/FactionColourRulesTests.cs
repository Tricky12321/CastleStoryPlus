using System.Collections.Generic;
using System.Linq;
using CastleStoryPlus.Horde;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Horde;

[TestFixture]
public class FactionColourRulesTests
{
	private static Rgb C(string hex)
	{
		Assert.That(FactionColourRules.TryParse(hex, out Rgb colour), Is.True, hex);
		return colour;
	}

	[TestCase(4, 4, 0)]
	[TestCase(5, 4, 1)]
	[TestCase(8, 4, 4)]
	[TestCase(12, 4, 4)]
	[TestCase(3, 4, 0)]
	[TestCase(8, 0, 8)]
	[TestCase(-1, 4, 0)]
	[TestCase(6, -2, 6)]
	public void ExtraColoursAreThePlayersBeyondTheColoursUpToEight(int players, int colours, int extra)
	{
		Assert.That(FactionColourRules.ExtraNeeded(players, colours), Is.EqualTo(extra));
	}

	[TestCase("#FF8000", 255, 128, 0)]
	[TestCase("ff8000", 255, 128, 0)]
	[TestCase(" #00ff7f ", 0, 255, 127)]
	public void HexColoursAreRead(string text, int r, int g, int b)
	{
		Assert.That(FactionColourRules.TryParse(text, out Rgb c), Is.True);
		Assert.That((c.R, c.G, c.B), Is.EqualTo(((byte)r, (byte)g, (byte)b)));
		Assert.That(c.ToString(), Is.EqualTo(text.Trim().TrimStart('#').ToUpperInvariant().Insert(0, "#")));
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("#FFF")]
	[TestCase("#GG0000")]
	[TestCase("#FF00001")]
	public void OtherTextIsNotAColour(string text)
	{
		Assert.That(FactionColourRules.TryParse(text, out _), Is.False);
	}

	[Test]
	public void AListSkipsWhatItCannotRead()
	{
		Assert.That(FactionColourRules.ParseList("#FF0000, nope,00FF00,"), Is.EqualTo(new[] { C("#FF0000"), C("#00FF00") }));
		Assert.That(FactionColourRules.ParseList(null), Is.Empty);
	}

	[Test]
	public void TheDefaultListIsEightReadableColours()
	{
		Assert.That(FactionColourRules.ParseList(FactionColourRules.DefaultCandidates).Count, Is.EqualTo(8));
	}

	[Test]
	public void DistanceIsDeltaE()
	{
		Assert.That(FactionColourRules.Distance(C("#000000"), C("#FFFFFF")), Is.EqualTo(100.0).Within(0.01));
		Assert.That(FactionColourRules.Distance(C("#123456"), C("#123456")), Is.EqualTo(0.0));
		Assert.That(FactionColourRules.Distance(C("#FF0000"), C("#0000FF")), Is.EqualTo(FactionColourRules.Distance(C("#0000FF"), C("#FF0000"))));
		Assert.That(FactionColourRules.Distance(C("#FF0000"), C("#FE0000")), Is.LessThan(2.3));
		Assert.That(FactionColourRules.Distance(C("#FF0000"), C("#00FF00")), Is.GreaterThan(80.0));
	}

	[Test]
	public void ACandidateTooNearATakenColourIsSkipped()
	{
		List<Rgb> taken = new List<Rgb> { C("#FF0000"), C("#0000FF") };
		List<Rgb> candidates = new List<Rgb> { C("#F00808"), C("#00C000"), C("#FFFF00") };
		Assert.That(FactionColourRules.PickExtra(taken, candidates, 2, 25.0), Is.EqualTo(new[] { C("#00C000"), C("#FFFF00") }));
	}

	[Test]
	public void PickedColoursKeepTheirDistanceFromEachOther()
	{
		List<Rgb> candidates = new List<Rgb> { C("#00C000"), C("#00C405"), C("#FFFF00") };
		Assert.That(FactionColourRules.PickExtra(new Rgb[0], candidates, 2, 25.0), Is.EqualTo(new[] { C("#00C000"), C("#FFFF00") }));
	}

	[Test]
	public void WhenTooFewAreFarEnoughTheFarthestFillIn()
	{
		List<Rgb> taken = new List<Rgb> { C("#FF0000") };
		List<Rgb> candidates = new List<Rgb> { C("#FE0101"), C("#F01010"), C("#00FF00") };
		List<Rgb> picked = FactionColourRules.PickExtra(taken, candidates, 3, 25.0);
		Assert.That(picked, Is.EqualTo(new[] { C("#00FF00"), C("#F01010"), C("#FE0101") }));
	}

	[Test]
	public void NeverMoreThanAskedOrThanTheCandidates()
	{
		List<Rgb> candidates = FactionColourRules.ParseList(FactionColourRules.DefaultCandidates);
		Assert.That(FactionColourRules.PickExtra(null, candidates, 0, 25.0), Is.Empty);
		Assert.That(FactionColourRules.PickExtra(null, candidates, 3, 25.0).Count, Is.EqualTo(3));
		Assert.That(FactionColourRules.PickExtra(null, candidates, 20, 25.0).Count, Is.EqualTo(8));
		Assert.That(FactionColourRules.PickExtra(null, null, 3, 25.0), Is.Empty);
	}

	[Test]
	public void TheDefaultListGivesFourDistinctColoursBesideTheUsualFour()
	{
		// Red, blue, green and white stand in for a mode's four colours here; the game's own are read at run time.
		List<Rgb> usual = new List<Rgb> { C("#C0392B"), C("#2E5CB8"), C("#3A9D3A"), C("#E8E8E8") };
		List<Rgb> extra = FactionColourRules.PickExtra(usual, FactionColourRules.ParseList(FactionColourRules.DefaultCandidates), 4, FactionColourRules.DefaultMinDistance);
		Assert.That(extra.Count, Is.EqualTo(4));
		List<Rgb> all = usual.Concat(extra).ToList();
		foreach (Rgb c in extra)
		{
			Assert.That(FactionColourRules.Nearest(c, all.Where(o => !o.Equals(c)).ToList()), Is.GreaterThanOrEqualTo(FactionColourRules.DefaultMinDistance), c.ToString());
		}
	}

	[TestCase(1f, 0.5f, 8, 4.5f)]
	[TestCase(2f, 0.5f, 8, 6f)]
	[TestCase(3f, 1f, 8, 6f)]
	[TestCase(1f, 0.5f, 5, 3f)]
	public void EightPlayersStayUnderTheStrengthCeiling(float multiplier, float perPlayer, int players, float effective)
	{
		Assert.That(CastleStoryPlus.Invasion.HordeStrengthRules.Effective(multiplier, perPlayer, players), Is.EqualTo(effective).Within(0.0001f));
	}
}
