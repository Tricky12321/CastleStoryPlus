using CastleStoryPlus.UI;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.GameUi;

// The lobby's number boxes (#292): what was typed, the value it makes and the text to type over.
[TestFixture]
public class NumberBoxRulesTests
{
	private static NumberBoxRules.Range Minutes()
	{
		return new NumberBoxRules.Range { Min = 2, Max = 60, Step = 0.5, Scale = 60 };
	}

	private static NumberBoxRules.Range Percent()
	{
		return new NumberBoxRules.Range { Min = 0, Max = 100, Step = 1, Scale = 0.01 };
	}

	[Test]
	public void TheNumberIsFoundAmongTheLabelsCharacters()
	{
		Assert.That(NumberBoxRules.TryParse("12", out double a) && a == 12, Is.True);
		Assert.That(NumberBoxRules.TryParse("x1.5", out double b) && b == 1.5, Is.True);
		Assert.That(NumberBoxRules.TryParse("+25%", out double c) && c == 25, Is.True);
		Assert.That(NumberBoxRules.TryParse("8 MIN", out double d) && d == 8, Is.True);
		Assert.That(NumberBoxRules.TryParse(" 7,5 ", out double e) && e == 7.5, Is.True);
		Assert.That(NumberBoxRules.TryParse("-3", out double f) && f == -3, Is.True);
	}

	[Test]
	public void TextWithoutANumberIsNoValue()
	{
		Assert.That(NumberBoxRules.TryParse(null, out _), Is.False);
		Assert.That(NumberBoxRules.TryParse("", out _), Is.False);
		Assert.That(NumberBoxRules.TryParse("lots", out _), Is.False);
		Assert.That(NumberBoxRules.TryFit(Minutes(), "none", out _), Is.False);
	}

	[Test]
	public void ATypedValueIsKeptInTheRangeAndOnTheStep()
	{
		Assert.That(NumberBoxRules.Fit(Minutes(), 8), Is.EqualTo(480));
		Assert.That(NumberBoxRules.Fit(Minutes(), 7.3), Is.EqualTo(450));
		Assert.That(NumberBoxRules.Fit(Minutes(), 7.75), Is.EqualTo(480));
		Assert.That(NumberBoxRules.Fit(Minutes(), 1), Is.EqualTo(120));
		Assert.That(NumberBoxRules.Fit(Minutes(), 500), Is.EqualTo(3600));
		Assert.That(NumberBoxRules.Fit(Percent(), 25), Is.EqualTo(0.25));
		Assert.That(NumberBoxRules.Fit(Percent(), 33.4), Is.EqualTo(0.33));
		Assert.That(NumberBoxRules.Fit(Percent(), -5), Is.EqualTo(0));
	}

	[Test]
	public void AStepThatDoesNotFitTheMaximumStaysBelowIt()
	{
		NumberBoxRules.Range range = new NumberBoxRules.Range { Min = 0.5, Max = 3, Step = 0.4 };
		Assert.That(NumberBoxRules.Fit(range, 3), Is.EqualTo(2.9).Within(1e-9));
	}

	[Test]
	public void TheBoxIsTypedOverInTheShownUnit()
	{
		Assert.That(NumberBoxRules.EditText(Minutes(), 480), Is.EqualTo("8"));
		Assert.That(NumberBoxRules.EditText(Minutes(), 450), Is.EqualTo("7.5"));
		Assert.That(NumberBoxRules.EditText(Percent(), 0.25), Is.EqualTo("25"));
		Assert.That(NumberBoxRules.EditText(new NumberBoxRules.Range { Min = 0.5, Max = 3, Step = 0.05 }, 1.5), Is.EqualTo("1.5"));
	}

	[Test]
	public void TheHintNamesTheRangeInTheShownUnit()
	{
		Assert.That(NumberBoxRules.Hint(Minutes(), " minutes"), Is.EqualTo("Type a number from 2 to 60 minutes."));
		Assert.That(NumberBoxRules.Hint(Percent(), "%"), Is.EqualTo("Type a number from 0 to 100%."));
	}

	[Test]
	public void ATimeAsTheRowsShowItIsMinutesAndSeconds()
	{
		Assert.That(NumberBoxRules.TryParse("8:30", out double a) && a == 8.5, Is.True);
		Assert.That(NumberBoxRules.TryParse("8:30 MIN", out double b) && b == 8.5, Is.True);
		Assert.That(NumberBoxRules.TryParse("+4:30 MIN", out double c) && c == 4.5, Is.True);
		Assert.That(NumberBoxRules.TryParse("8:75", out _), Is.False);
		Assert.That(NumberBoxRules.TryParse("8:", out _), Is.False);
		Assert.That(NumberBoxRules.Fit(Minutes(), 8.5), Is.EqualTo(510));
	}

	[Test]
	public void AMinusInsideALabelIsNoSign()
	{
		Assert.That(NumberBoxRules.TryParse("+/- 2", out double a) && a == 2, Is.True);
		Assert.That(NumberBoxRules.TryParse("NONE", out _), Is.False);
		Assert.That(NumberBoxRules.TryParse("-", out _), Is.False);
	}
}
