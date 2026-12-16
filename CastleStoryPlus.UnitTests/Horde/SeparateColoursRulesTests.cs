using CastleStoryPlus.Horde;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Horde;

[TestFixture]
public class SeparateColoursRulesTests
{
	[Test]
	public void OnlyAMultiplayerInvasionWithTheSettingOnIsActive()
	{
		Assert.That(SeparateColoursRules.Active(true, "invasion", true, false), Is.True);
		Assert.That(SeparateColoursRules.Active(false, "invasion", true, false), Is.False);
		Assert.That(SeparateColoursRules.Active(true, "invasion", false, false), Is.False);
		Assert.That(SeparateColoursRules.Active(true, "conquest", true, false), Is.False);
		Assert.That(SeparateColoursRules.Active(true, "sandbox", true, false), Is.False);
		Assert.That(SeparateColoursRules.Active(true, null, true, false), Is.False);
	}

	[Test]
	public void ASavedInvasionLoadsWithItsColoursWhateverTheSetting()
	{
		Assert.That(SeparateColoursRules.Active(false, "invasion", true, true), Is.True);
		Assert.That(SeparateColoursRules.Active(false, "invasion", false, true), Is.False);
		Assert.That(SeparateColoursRules.Active(false, "conquest", true, true), Is.False);
	}

	[Test]
	public void WhenActiveTheLimitsAreLiftedAndOtherwiseThePresetsStay()
	{
		Assert.That(SeparateColoursRules.MaxFactions(true, 1), Is.EqualTo(SeparateColoursRules.Unlimited));
		Assert.That(SeparateColoursRules.MaxFactions(false, 1), Is.EqualTo(1));
		Assert.That(SeparateColoursRules.MinPlayersPerFaction(true, 1), Is.EqualTo(-1));
		Assert.That(SeparateColoursRules.MinPlayersPerFaction(false, 1), Is.EqualTo(1));
		// Applying it twice changes nothing more.
		Assert.That(SeparateColoursRules.MaxFactions(true, SeparateColoursRules.Unlimited), Is.EqualTo(SeparateColoursRules.Unlimited));
	}

	[Test]
	public void SeparateColoursForceTheCrystalsTogether()
	{
		Assert.That(SeparateColoursRules.CrystalsTogether(false, true), Is.True);
		Assert.That(SeparateColoursRules.CrystalsTogether(true, false), Is.True);
		Assert.That(SeparateColoursRules.CrystalsTogether(false, false), Is.False);
	}
}
