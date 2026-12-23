using CastleStoryPlus.Horde;
using NUnit.Framework;
using static CastleStoryPlus.Horde.WorldSettingsRules;

namespace CastleStoryPlus.UnitTests.Horde;

[TestFixture]
public class WorldSettingsRulesTests
{
	private static Values Sample()
	{
		return new Values { CrystalsTogether = true, SharedStorage = true, SeparateColours = false, StrengthMultiplier = 1.5f, PerPlayerStrength = 0.25f };
	}

	private static Values Defaults()
	{
		return new Values { CrystalsTogether = false, SharedStorage = false, SeparateColours = true, StrengthMultiplier = 1f, PerPlayerStrength = 0.5f };
	}

	[Test]
	public void ValuesSurviveAWriteAndARead()
	{
		Values back = FromJson(ToJson(Sample()), Defaults());
		Assert.That(back, Is.Not.Null);
		Assert.That(back.CrystalsTogether, Is.True);
		Assert.That(back.SharedStorage, Is.True);
		Assert.That(back.SeparateColours, Is.False);
		Assert.That(back.StrengthMultiplier, Is.EqualTo(1.5f).Within(0.001f));
		Assert.That(back.PerPlayerStrength, Is.EqualTo(0.25f).Within(0.001f));
	}

	[Test]
	public void NoFileOrAnEmptyOneIsNoSettings()
	{
		Assert.That(FromJson(null, Defaults()), Is.Null);
		Assert.That(FromJson("", Defaults()), Is.Null);
		Assert.That(FromJson("   ", Defaults()), Is.Null);
	}

	[Test]
	public void ABrokenFileOrOfAnotherLayoutIsNotRead()
	{
		Assert.That(FromJson("{not json", Defaults()), Is.Null);
		Assert.That(FromJson("[1,2]", Defaults()), Is.Null);
		Assert.That(FromJson("{\"crystalsTogether\":true}", Defaults()), Is.Null);
		Assert.That(FromJson("{\"format\":99,\"crystalsTogether\":true}", Defaults()), Is.Null);
	}

	[Test]
	public void AMissingOrWrongTypedValueIsTheFallbacks()
	{
		Values back = FromJson("{\"format\":1,\"strengthMultiplier\":\"lots\",\"sharedStorage\":true}", Defaults());
		Assert.That(back.SharedStorage, Is.True);
		Assert.That(back.SeparateColours, Is.True);
		Assert.That(back.StrengthMultiplier, Is.EqualTo(1f));
		Assert.That(back.PerPlayerStrength, Is.EqualTo(0.5f));
	}

	[Test]
	public void ValuesOutsideTheirRangeAreBroughtInside()
	{
		Values back = FromJson("{\"format\":1,\"strengthMultiplier\":50,\"perPlayerStrength\":-3}", Defaults());
		Assert.That(back.StrengthMultiplier, Is.EqualTo(HordeRules.MostStrength));
		Assert.That(back.PerPlayerStrength, Is.EqualTo(HordeRules.LeastPerPlayer));
	}

	[Test]
	public void AnAcceptedFileHoldsOnlyKnownKeysOfTheLayout()
	{
		string json = ToJson(Sample());
		Assert.That(json, Does.Contain("\"format\":1"));
		Assert.That(json, Does.Contain("\"crystalsTogether\":true"));
		Assert.That(json, Does.Not.Contain("\n"));
	}

	[Test]
	public void TheArmySizeIsKeptAndAnOlderFileIsX1()
	{
		Values sample = Sample();
		sample.ArmySize = 2;
		Values back = FromJson(ToJson(sample), Defaults());
		Assert.That(back.ArmySize, Is.EqualTo(2));
		Values fallback = Defaults();
		fallback.ArmySize = 3;
		Assert.That(FromJson("{\"format\":1,\"sharedStorage\":true}", fallback).ArmySize, Is.EqualTo(1));
		Assert.That(FromJson("{\"format\":1,\"armySize\":9}", fallback).ArmySize, Is.EqualTo(HordeRules.MostArmySize));
	}
}
