using CastleStoryPlus.Horde;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Horde;

[TestFixture]
public class LobbyRowRulesTests
{
	[Test]
	public void EveryStepOfStrengthIsAChoiceOfItsOwn()
	{
		foreach (float step in HordeRules.StrengthSteps)
		{
			int index = LobbyRowRules.NearestIndex(HordeRules.StrengthSteps, step);
			Assert.That(HordeRules.StrengthSteps[index], Is.EqualTo(step));
		}
		Assert.That(LobbyRowRules.NearestIndex(HordeRules.StrengthSteps, 1.2f), Is.EqualTo(2));
		Assert.That(LobbyRowRules.NearestIndex(HordeRules.PerPlayerSteps, 0.6f), Is.EqualTo(2));
	}

	[Test]
	public void LabelsReadAsTheOldPanelDid()
	{
		Assert.That(LobbyRowRules.StrengthLabel(1f), Is.EqualTo("x1"));
		Assert.That(LobbyRowRules.StrengthLabel(0.75f), Is.EqualTo("x0.75"));
		Assert.That(LobbyRowRules.PerPlayerLabel(0.5f), Is.EqualTo("+50%"));
		Assert.That(LobbyRowRules.PerPlayerLabel(0f), Is.EqualTo("+0%"));
		Assert.That(LobbyRowRules.OnOffLabel(true), Is.EqualTo("ON"));
	}

	[Test]
	public void SeveralFactionsFollowThePresetOrSeparateColours()
	{
		Assert.That(LobbyRowRules.SeveralFactions(1, false), Is.False);
		Assert.That(LobbyRowRules.SeveralFactions(1, true), Is.True);
		Assert.That(LobbyRowRules.SeveralFactions(-1, false), Is.True);
		Assert.That(LobbyRowRules.SeveralFactions(2, false), Is.True);
	}

	[Test]
	public void ThePresetsFactionLimitIsReadFromItsSetting()
	{
		Assert.That(LobbyRowRules.PresetMaxFactions(1), Is.EqualTo(1));
		Assert.That(LobbyRowRules.PresetMaxFactions("1"), Is.EqualTo(1));
		Assert.That(LobbyRowRules.PresetMaxFactions(4L), Is.EqualTo(4));
		Assert.That(LobbyRowRules.PresetMaxFactions(null), Is.EqualTo(SeparateColoursRules.Unlimited));
		Assert.That(LobbyRowRules.PresetMaxFactions("many"), Is.EqualTo(SeparateColoursRules.Unlimited));
	}

	[Test]
	public void TheIconSizeFollowsTheScreenHeight()
	{
		Assert.That(LobbyRowRules.IconSize(720), Is.EqualTo(24));
		Assert.That(LobbyRowRules.IconSize(1080), Is.EqualTo(24));
		Assert.That(LobbyRowRules.IconSize(1200), Is.EqualTo(24));
		Assert.That(LobbyRowRules.IconSize(1440), Is.EqualTo(32));
		Assert.That(LobbyRowRules.IconSize(2160), Is.EqualTo(32));
	}
}
