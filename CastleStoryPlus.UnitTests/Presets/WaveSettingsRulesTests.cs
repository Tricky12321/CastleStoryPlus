using System.Collections.Generic;
using CastleStoryPlus.Presets;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static CastleStoryPlus.Presets.WaveSettingsRules;

namespace CastleStoryPlus.UnitTests.Presets;

[TestFixture]
public class WaveSettingsRulesTests
{
	// The game's Normal Invasion preset, as its file is read (numbers are long or double).
	private static Dictionary<string, object> Normal()
	{
		return new Dictionary<string, object>
		{
			{ "displayTimeBeforeWave", true },
			{ "firstWaveDurationBonus", 300L },
			{ "waveDuration", 600L },
			{ "firstWaveBudget", 10L },
			{ "additionalWaveBudget", 6L },
			{ "waveBudgetMultiplier", 1.2 },
			{ "waveBudgetRandom", 0L },
			{ "canManualTriggerWaves", true },
			{ "startingWorkersCount", 5L },
			{ "startingKnightCount", 0L },
			{ "startingArcherCount", 0L },
			{ "canDigGround", true }
		};
	}

	[Test]
	public void TheRowsAreThePresetsWaveSettings()
	{
		string[] keys = { "startingWorkersCount", "startingKnightCount", "startingArcherCount", "firstWaveDurationBonus", "waveDuration", "firstWaveBudget", "additionalWaveBudget", "waveBudgetMultiplier", "waveBudgetRandom" };
		Assert.That(All.Length, Is.EqualTo(keys.Length));
		foreach (string key in keys)
		{
			Assert.That(Find(key), Is.Not.Null, key);
		}
	}

	[Test]
	public void ARowStartsAtThePresetsValue()
	{
		Dictionary<string, double> values = Effective(Normal(), null);
		Assert.That(values["waveDuration"], Is.EqualTo(600));
		Assert.That(values["waveBudgetMultiplier"], Is.EqualTo(1.2));
		Assert.That(values["startingWorkersCount"], Is.EqualTo(5));
	}

	[Test]
	public void APresetWithoutTheSettingHasTheGameModesOwn()
	{
		Assert.That(PresetValue(Find("startingKnightCount"), new Dictionary<string, object>()), Is.EqualTo(2));
		Assert.That(PresetValue(Find("waveDuration"), null), Is.EqualTo(480));
		Assert.That(PresetValue(Find("waveDuration"), new Dictionary<string, object> { { "waveDuration", "720" } }), Is.EqualTo(720));
	}

	[Test]
	public void AChoiceIsOverThePresetsValue()
	{
		Dictionary<string, double> values = Effective(Normal(), new Dictionary<string, double> { { "firstWaveBudget", 15 } });
		Assert.That(values["firstWaveBudget"], Is.EqualTo(15));
		Assert.That(values["additionalWaveBudget"], Is.EqualTo(6));
	}

	[Test]
	public void TheChoicesHaveThePresetsOwnValueAndTheCurrentOne()
	{
		Setting duration = Find("waveDuration");
		double[] options = Options(duration, 555, 777);
		Assert.That(options, Does.Contain(555.0));
		Assert.That(options, Does.Contain(777.0));
		Assert.That(options, Is.Ordered);
		Assert.That(options[IndexOf(options, 555)], Is.EqualTo(555));
		double[] usual = Options(duration, 600, 600);
		Assert.That(usual.Length, Is.EqualTo(duration.Steps.Length));
	}

	[TestCase("waveDuration", 600, "10 MIN")]
	[TestCase("waveDuration", 270, "4:30 MIN")]
	[TestCase("firstWaveDurationBonus", 0, "NONE")]
	[TestCase("firstWaveDurationBonus", 300, "+5 MIN")]
	[TestCase("waveBudgetMultiplier", 1.5, "x1.5")]
	[TestCase("waveBudgetMultiplier", 1.25, "x1.25")]
	[TestCase("waveBudgetRandom", 0, "NONE")]
	[TestCase("waveBudgetRandom", 2, "+/- 2")]
	[TestCase("startingWorkersCount", 5, "5")]
	public void ValuesShowAsTheLobbyWritesThem(string key, double value, string label)
	{
		Assert.That(Label(Find(key), value), Is.EqualTo(label));
	}

	[Test]
	public void TheHostsValuesTravelWhole()
	{
		Dictionary<string, double> values = Effective(Normal(), new Dictionary<string, double> { { "waveBudgetMultiplier", 1.75 } });
		Assert.That(Unpack(Pack(values), out Dictionary<string, double> back), Is.True);
		Assert.That(back, Is.EquivalentTo(values));
	}

	[Test]
	public void AMessageOfAnotherLayoutIsIgnored()
	{
		Assert.That(Unpack("ws2;waveDuration=600", out _), Is.False);
		Assert.That(Unpack(null, out _), Is.False);
		Assert.That(Unpack("ws1;unknown=3;waveDuration=x;firstWaveBudget=12", out Dictionary<string, double> values), Is.True);
		Assert.That(values.Count, Is.EqualTo(1));
		Assert.That(values["firstWaveBudget"], Is.EqualTo(12));
	}

	[Test]
	public void AWorldStartsWithAtLeastOneBricktron()
	{
		Dictionary<string, double> values = new Dictionary<string, double> { { "startingWorkersCount", 1 }, { "startingKnightCount", 0 }, { "startingArcherCount", 0 } };
		Assert.That(Allowed(Find("startingWorkersCount"), 0, values), Is.False);
		Assert.That(Allowed(Find("startingKnightCount"), 0, values), Is.True);
		values["startingArcherCount"] = 2;
		Assert.That(Allowed(Find("startingWorkersCount"), 0, values), Is.True);
		Dictionary<string, double> none = new Dictionary<string, double> { { "startingWorkersCount", 0 }, { "startingKnightCount", 0 }, { "startingArcherCount", 0 } };
		Assert.That(Sanitize(none), Is.EquivalentTo(new[] { "startingWorkersCount" }));
		Assert.That(none["startingWorkersCount"], Is.EqualTo(1));
	}

	[Test]
	public void TheGrowthsRandomnessIsNeverMoreThanTheGrowth()
	{
		Dictionary<string, double> values = new Dictionary<string, double> { { "additionalWaveBudget", 2 }, { "waveBudgetMultiplier", 1.5 }, { "waveBudgetRandom", 2 } };
		Assert.That(Allowed(Find("waveBudgetRandom"), 3, values), Is.True);
		Assert.That(Allowed(Find("waveBudgetRandom"), 4, values), Is.False);
		Assert.That(Allowed(Find("additionalWaveBudget"), 1, values), Is.False, "1 x 1.5 is less than the randomness 2");
		Assert.That(Allowed(Find("waveBudgetMultiplier"), 0.5, values), Is.False);
		values["waveBudgetRandom"] = 10;
		Assert.That(Sanitize(values), Does.Contain("waveBudgetRandom"));
		Assert.That(values["waveBudgetRandom"], Is.EqualTo(3));
	}

	[Test]
	public void ASavedPresetGetsTheFirstFreeName()
	{
		Assert.That(NextName("Normal", new List<string>()), Is.EqualTo("Normal (custom 1)"));
		Assert.That(NextName("Normal", new List<string> { "Normal (custom 1)", "Normal (custom 2)" }), Is.EqualTo("Normal (custom 3)"));
		Assert.That(NextName("Normal (custom 1)", new List<string> { "Normal (custom 1)" }), Is.EqualTo("Normal (custom 2)"), "a saved preset saved again");
		Assert.That(NextName("Normal (custom 1) (custom 1)", new List<string>()), Is.EqualTo("Normal (custom 1)"));
		Assert.That(NextName("(custom 3)", new List<string>()), Is.EqualTo("Invasion (custom 1)"));
		Assert.That(FileName("Normal (custom 1)", "abc"), Is.EqualTo("invasion_normal_custom_1_abc.json"));
		Assert.That(FileName("!!!", "abc"), Is.EqualTo("invasion_custom_abc.json"));
	}

	[Test]
	public void ASavedPresetIsTheBasePresetWithTheValuesInForce()
	{
		Dictionary<string, double> values = Effective(Normal(), new Dictionary<string, double> { { "waveDuration", 300 }, { "waveBudgetMultiplier", 1.5 } });
		JObject json = JObject.Parse(PresetJson("Normal (custom 1)", "id1", 1, Normal(), values));
		Assert.That((string)json["__CODENAME"], Is.EqualTo("invasion_custom_id1"));
		Assert.That((string)json["__DISPLAYNAME"], Is.EqualTo("Normal (custom 1)"));
		Assert.That((string)json["__PRESET_GAMEMODE"], Is.EqualTo("invasion"));
		Assert.That((bool)json["__PRESET_ISDEFAULT"], Is.False);
		Assert.That((long)json["__PLAYABLECONTEXT"], Is.EqualTo(1));
		Assert.That(json["waveDuration"].Type, Is.EqualTo(JTokenType.Integer), "a whole number is written as one (the game reads its preset numbers as long)");
		Assert.That((long)json["waveDuration"], Is.EqualTo(300));
		Assert.That((double)json["waveBudgetMultiplier"], Is.EqualTo(1.5));
		Assert.That((bool)json["canDigGround"], Is.True, "the base preset's other settings are kept");
		Assert.That((long)json["firstWaveBudget"], Is.EqualTo(10));
	}

	private static Dictionary<string, double> StartValues()
	{
		return Effective(null, null);
	}

	[Test]
	public void EverySettingHasANumberBoxAndADescription()
	{
		foreach (Setting setting in All)
		{
			Assert.That(setting.Range, Is.Not.Null, setting.Key);
			Assert.That(setting.Range.Min, Is.LessThanOrEqualTo(setting.Default / setting.Range.Scale), setting.Key);
			Assert.That(setting.Range.Max, Is.GreaterThanOrEqualTo(setting.Default / setting.Range.Scale), setting.Key);
			Assert.That(setting.Description, Is.Not.Empty, setting.Key);
		}
	}

	[Test]
	public void ATypedTimeIsMinutesKeptAsSeconds()
	{
		Assert.That(Fit(Find("waveDuration"), "7.5", StartValues(), out double value), Is.True);
		Assert.That(value, Is.EqualTo(450));
		Assert.That(Fit(Find("firstWaveDurationBonus"), "0", StartValues(), out double none), Is.True);
		Assert.That(none, Is.EqualTo(0));
		Assert.That(Fit(Find("waveDuration"), "soon", StartValues(), out _), Is.False);
	}

	[Test]
	public void ATypedValueIsMadeOneAWorldCanStartWith()
	{
		Dictionary<string, double> values = StartValues();
		values["startingKnightCount"] = 0;
		values["startingArcherCount"] = 0;
		Assert.That(Fit(Find("startingWorkersCount"), "0", values, out double workers), Is.True);
		Assert.That(workers, Is.EqualTo(1));
		values["additionalWaveBudget"] = 4;
		values["waveBudgetMultiplier"] = 1.5;
		Assert.That(Fit(Find("waveBudgetRandom"), "20", values, out double random), Is.True);
		Assert.That(random, Is.EqualTo(6));
		values["waveBudgetRandom"] = 6;
		Assert.That(Fit(Find("additionalWaveBudget"), "1", values, out double growth), Is.True);
		Assert.That(growth, Is.EqualTo(4));
	}

	[Test]
	public void ATypedCountIsKeptInItsRange()
	{
		Assert.That(Fit(Find("startingWorkersCount"), "500", StartValues(), out double workers), Is.True);
		Assert.That(workers, Is.EqualTo(Find("startingWorkersCount").Range.Max));
		Assert.That(Fit(Find("startingKnightCount"), "2.4", StartValues(), out double knights), Is.True);
		Assert.That(knights, Is.EqualTo(2));
	}
}
