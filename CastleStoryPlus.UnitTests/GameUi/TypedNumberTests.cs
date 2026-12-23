using CastleStoryPlus.GameUi;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.GameUi;

// A number typed into a counter in place of pressing "+" many times (#293).
[TestFixture]
public class TypedNumberTests
{
	[Test]
	public void OnlyDigitsCanBeTyped()
	{
		Assert.That(TypedNumber.Digit('0'), Is.EqualTo('0'));
		Assert.That(TypedNumber.Digit('7'), Is.EqualTo('7'));
		Assert.That(TypedNumber.Digit('9'), Is.EqualTo('9'));
		Assert.That(TypedNumber.Digit('-'), Is.EqualTo('\0'), "No negative numbers");
		Assert.That(TypedNumber.Digit('a'), Is.EqualTo('\0'));
		Assert.That(TypedNumber.Digit(' '), Is.EqualTo('\0'));
		Assert.That(TypedNumber.Digit('.'), Is.EqualTo('\0'));
	}

	[Test]
	public void AnEmptyFieldIsOff()
	{
		Assert.That(TypedNumber.Parse(string.Empty, 999), Is.EqualTo(0));
		Assert.That(TypedNumber.Parse(null, 999), Is.EqualTo(0));
		Assert.That(TypedNumber.Parse("0", 999), Is.EqualTo(0));
		Assert.That(TypedNumber.Parse("000", 999), Is.EqualTo(0));
	}

	[Test]
	public void ANumberIsReadAsTyped()
	{
		Assert.That(TypedNumber.Parse("100", 999), Is.EqualTo(100));
		Assert.That(TypedNumber.Parse("7", 999), Is.EqualTo(7));
		Assert.That(TypedNumber.Parse("007", 999), Is.EqualTo(7), "Leading zeros");
		Assert.That(TypedNumber.Parse("999", 999), Is.EqualTo(999));
	}

	[Test]
	public void ANumberPastTheHighestIsTheHighest()
	{
		Assert.That(TypedNumber.Parse("1000", 999), Is.EqualTo(999));
		Assert.That(TypedNumber.Parse("99999999999999999999", 999), Is.EqualTo(999), "Too long for an int");
		Assert.That(TypedNumber.Parse("99999999999999999999", int.MaxValue), Is.EqualTo(int.MaxValue));
		Assert.That(TypedNumber.Parse("5", -1), Is.EqualTo(0), "A negative highest value counts as 0");
	}

	[Test]
	public void PastedCharactersThatAreNotDigitsAreSkipped()
	{
		Assert.That(TypedNumber.Parse(" 1 2 ", 999), Is.EqualTo(12));
		Assert.That(TypedNumber.Parse("-15", 999), Is.EqualTo(15));
		Assert.That(TypedNumber.Parse("Off", 999), Is.EqualTo(0));
	}

	[Test]
	public void TheFieldStartsWithTheValueShown()
	{
		Assert.That(TypedNumber.Prefill("15"), Is.EqualTo("15"));
		Assert.That(TypedNumber.Prefill("500"), Is.EqualTo("500"));
		Assert.That(TypedNumber.Prefill("015"), Is.EqualTo("15"));
	}

	[Test]
	public void TheFieldStartsEmptyWhileOff()
	{
		Assert.That(TypedNumber.Prefill("Off"), Is.EqualTo(string.Empty));
		Assert.That(TypedNumber.Prefill("0"), Is.EqualTo(string.Empty));
		Assert.That(TypedNumber.Prefill(string.Empty), Is.EqualTo(string.Empty));
		Assert.That(TypedNumber.Prefill(null), Is.EqualTo(string.Empty));
		Assert.That(TypedNumber.Prefill("1/2"), Is.EqualTo(string.Empty), "Not a plain number");
	}

	[Test]
	public void TheCharacterLimitFitsTheHighestValue()
	{
		Assert.That(TypedNumber.Digits(0), Is.EqualTo(1));
		Assert.That(TypedNumber.Digits(9), Is.EqualTo(1));
		Assert.That(TypedNumber.Digits(10), Is.EqualTo(2));
		Assert.That(TypedNumber.Digits(99), Is.EqualTo(2));
		Assert.That(TypedNumber.Digits(999), Is.EqualTo(3));
		Assert.That(TypedNumber.Digits(1000), Is.EqualTo(4));
	}
}
