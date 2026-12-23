using System.Collections.Generic;
using CastleStoryPlus.Horde;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Horde;

// Army size (#294): which settings of a new world grow, and by how much.
[TestFixture]
public class ArmySizeRulesTests
{
	private static Dictionary<string, double> Invasion()
	{
		return new Dictionary<string, double>
		{
			["startingWorkersCount"] = 3,
			["startingKnightCount"] = 2,
			["startingArcherCount"] = 1,
			["bricktronCap"] = 15,
			["firstWaveBudget"] = 2,
			["additionalWaveBudget"] = 2.5,
			["waveBudgetRandom"] = 1
		};
	}

	[Test]
	public void DoubleDoublesTheBricktronsTheLimitAndInvasionsWaves()
	{
		Dictionary<string, double> changed = ArmySizeRules.Scaled("invasion", 2, Invasion());
		Assert.That(changed["startingWorkersCount"], Is.EqualTo(6));
		Assert.That(changed["startingKnightCount"], Is.EqualTo(4));
		Assert.That(changed["startingArcherCount"], Is.EqualTo(2));
		Assert.That(changed["bricktronCap"], Is.EqualTo(30));
		Assert.That(changed["firstWaveBudget"], Is.EqualTo(4));
		Assert.That(changed["additionalWaveBudget"], Is.EqualTo(5));
		Assert.That(changed["waveBudgetRandom"], Is.EqualTo(2));
		Assert.That(changed[ArmySizeRules.MarkKey], Is.EqualTo(2));
	}

	[Test]
	public void ConquestGrowsTheUnitsOnly()
	{
		Dictionary<string, double> values = Invasion();
		Dictionary<string, double> changed = ArmySizeRules.Scaled("Conquest", 3, values);
		Assert.That(changed["startingWorkersCount"], Is.EqualTo(9));
		Assert.That(changed["bricktronCap"], Is.EqualTo(45));
		Assert.That(changed.ContainsKey("firstWaveBudget"), Is.False);
		Assert.That(changed.ContainsKey("additionalWaveBudget"), Is.False);
	}

	[Test]
	public void NothingChangesAtOneInOtherModesOrTwice()
	{
		Assert.That(ArmySizeRules.Scaled("invasion", 1, Invasion()), Is.Empty);
		Assert.That(ArmySizeRules.Scaled("sandbox", 2, Invasion()), Is.Empty);
		Assert.That(ArmySizeRules.Scaled("invasion", 2, null), Is.Empty);
		Dictionary<string, double> scaled = Invasion();
		scaled[ArmySizeRules.MarkKey] = 2;
		Assert.That(ArmySizeRules.Scaled("invasion", 2, scaled), Is.Empty);
	}

	[Test]
	public void ASizeOutsideTheRangeIsBroughtInside()
	{
		Assert.That(ArmySizeRules.Scaled("invasion", 10, Invasion())["bricktronCap"], Is.EqualTo(45));
		Assert.That(ArmySizeRules.Scaled("invasion", -4, Invasion()), Is.Empty);
	}

	[Test]
	public void ASettingTheTableLacksIsLeftOut()
	{
		Dictionary<string, double> changed = ArmySizeRules.Scaled("invasion", 2, new Dictionary<string, double> { ["bricktronCap"] = 12 });
		Assert.That(changed.Count, Is.EqualTo(2));
		Assert.That(changed["bricktronCap"], Is.EqualTo(24));
	}

	[Test]
	public void TheModesAndLabels()
	{
		Assert.That(ArmySizeRules.AppliesTo("invasion"), Is.True);
		Assert.That(ArmySizeRules.AppliesTo("conquest"), Is.True);
		Assert.That(ArmySizeRules.AppliesTo("sandbox"), Is.False);
		Assert.That(ArmySizeRules.AppliesTo(null), Is.False);
		Assert.That(ArmySizeRules.Label(1), Is.EqualTo("NORMAL (X1)"));
		Assert.That(ArmySizeRules.Label(2), Is.EqualTo("DOUBLE (X2)"));
		Assert.That(ArmySizeRules.Label(3), Is.EqualTo("TRIPLE (X3)"));
	}
}
