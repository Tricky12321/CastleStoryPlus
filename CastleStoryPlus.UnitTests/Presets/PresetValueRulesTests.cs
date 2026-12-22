using CastleStoryPlus.Presets;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static CastleStoryPlus.Presets.PresetValueRules;

namespace CastleStoryPlus.UnitTests.Presets;

[TestFixture]
public class PresetValueRulesTests
{
	[Test]
	public void NumbersAndSwitchesOfAPresetStayAsTheyAre()
	{
		Assert.That(ToScriptValue(600L, Kind.Number, out object number, out _), Is.True);
		Assert.That(number, Is.EqualTo(600.0));
		Assert.That(ToScriptValue(1.5, Kind.Number, out object fraction, out _), Is.True);
		Assert.That(fraction, Is.EqualTo(1.5));
		Assert.That(ToScriptValue(true, Kind.Switch, out object on, out _), Is.True);
		Assert.That(on, Is.EqualTo(true));
	}

	[Test]
	public void ANumberWrittenAsTextBecomesTheNumber()
	{
		Assert.That(ToScriptValue("600", Kind.Number, out object value, out _), Is.True);
		Assert.That(value, Is.EqualTo(600.0));
		Assert.That(ToScriptValue(" 1.5 ", Kind.Number, out object fraction, out _), Is.True);
		Assert.That(fraction, Is.EqualTo(1.5));
	}

	[Test]
	public void TextThatIsNoNumberIsLeftOutWhereANumberBelongs()
	{
		Assert.That(ToScriptValue("ten minutes", Kind.Number, out _, out string problem), Is.False);
		Assert.That(problem, Does.Contain("not a number"));
		Assert.That(ToScriptValue("NaN", Kind.Number, out _, out _), Is.False);
	}

	[Test]
	public void ASwitchWrittenAsTextBecomesTheSwitch()
	{
		Assert.That(ToScriptValue("True", Kind.Switch, out object on, out _), Is.True);
		Assert.That(on, Is.EqualTo(true));
		Assert.That(ToScriptValue("false", Kind.Switch, out object off, out _), Is.True);
		Assert.That(off, Is.EqualTo(false));
		Assert.That(ToScriptValue("yes", Kind.Switch, out _, out _), Is.False);
	}

	[Test]
	public void TextStaysTextWhereTheScriptHasNoNumberOrSwitch()
	{
		Assert.That(ToScriptValue("night", Kind.Text, out object text, out _), Is.True);
		Assert.That(text, Is.EqualTo("night"));
		Assert.That(ToScriptValue("600", Kind.None, out object unknown, out _), Is.True);
		Assert.That(unknown, Is.EqualTo("600"));
	}

	[Test]
	public void ListsObjectsAndEmptyValuesAreLeftOut()
	{
		Assert.That(ToScriptValue(new JArray(1, 2), Kind.None, out _, out string list), Is.False);
		Assert.That(list, Does.Contain("list"));
		Assert.That(ToScriptValue(new JObject(), Kind.Number, out _, out _), Is.False);
		Assert.That(ToScriptValue(null, Kind.Number, out _, out _), Is.False);
	}

	[Test]
	public void AJsonValueIsReadAsWhatItHolds()
	{
		Assert.That(ToScriptValue(new JValue(480L), Kind.Number, out object value, out _), Is.True);
		Assert.That(value, Is.EqualTo(480.0));
	}
}
