using System.Collections.Generic;
using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

public class LobbyRulesTests
{
	[Test]
	public void EffectiveMaxIsTheColourCountWhenUnlimitedOrTooHigh()
	{
		Assert.That(LobbyRules.EffectiveMax(-1, 4), Is.EqualTo(4));
		Assert.That(LobbyRules.EffectiveMax(9, 4), Is.EqualTo(4));
		Assert.That(LobbyRules.EffectiveMax(1, 4), Is.EqualTo(1));
	}

	[Test]
	public void TheCoopInvasionPresetsOneColourCannotGiveTwoPlayersOwnColours()
	{
		Assert.That(LobbyRules.DistinctColoursPossible(2, 1, 4), Is.False);
	}

	[Test]
	public void SeparateColoursUnlimitedGivesFourPlayersOwnColoursNotFive()
	{
		Assert.That(LobbyRules.DistinctColoursPossible(4, -1, 4), Is.True);
		Assert.That(LobbyRules.DistinctColoursPossible(5, -1, 4), Is.False);
	}

	[Test]
	public void AColourInUseIsAcceptedEvenWhenTheLimitIsReached()
	{
		Assert.That(LobbyRules.ColourAccepted(new List<int> { 0 }, 1, 4, 0, 2), Is.True);
	}

	[Test]
	public void ANewColourIsRefusedAtTheLimitUnlessThePlayerIsAloneInHisOwn()
	{
		Assert.That(LobbyRules.ColourAccepted(new List<int> { 0 }, 1, 4, 1, 2), Is.False);
		Assert.That(LobbyRules.ColourAccepted(new List<int> { 0 }, 1, 4, 1, 1), Is.True);
	}

	[Test]
	public void ANewColourIsAcceptedBelowTheLimit()
	{
		Assert.That(LobbyRules.ColourAccepted(new List<int> { 0 }, -1, 4, 2, 2), Is.True);
	}

	[Test]
	public void AColourOutsideTheGameModesColoursIsRefused()
	{
		Assert.That(LobbyRules.ColourAccepted(new List<int>(), -1, 4, 4, 1), Is.False);
		Assert.That(LobbyRules.ColourAccepted(new List<int>(), -1, 4, -1, 1), Is.False);
	}

	private static List<string> Problems(int[] colours, int[] teams, bool ready, int maxFactions, int minPerFaction, int maxTeams)
	{
		return LobbyRules.StartProblems(colours, teams, ready, 4, 4, 1, maxFactions, minPerFaction, -1, 1, maxTeams, -1, -1);
	}

	[Test]
	public void TwoColoursInOneTeamStartWithSeparateColoursOn()
	{
		Assert.That(Problems(new[] { 0, 1 }, new[] { 0, 0 }, true, -1, -1, 1), Is.Empty);
	}

	[Test]
	public void TwoColoursBreakTheOneColourPreset()
	{
		Assert.That(Problems(new[] { 0, 1 }, new[] { 0, 0 }, true, 1, 1, 1), Has.Count.EqualTo(1));
	}

	[Test]
	public void TwoTeamsBreakAOneTeamPreset()
	{
		Assert.That(Problems(new[] { 0, 1 }, new[] { 0, 1 }, true, -1, -1, 1), Has.Count.EqualTo(1));
	}

	[Test]
	public void AnUnreadyPlayerAndAnEmptyLobbyAreReported()
	{
		Assert.That(Problems(new[] { 0, 0 }, new[] { 0, 0 }, false, 1, 1, 1), Has.Count.EqualTo(1));
		Assert.That(Problems(new int[0], new int[0], true, 1, 1, 1), Has.Count.EqualTo(1));
	}

	[TestCase("true", true, true)]
	[TestCase("OFF", false, true)]
	[TestCase(" 1 ", true, true)]
	[TestCase("maybe", false, false)]
	[TestCase("", false, false)]
	public void BoolsAreParsed(string text, bool expected, bool parsed)
	{
		Assert.That(LobbyRules.TryParseBool(text, out bool value), Is.EqualTo(parsed));
		Assert.That(value, Is.EqualTo(expected));
	}

	[Test]
	public void NumbersUseADecimalPointWhateverTheLanguage()
	{
		Assert.That(LobbyRules.TryParseFloat("1.5", out float f), Is.True);
		Assert.That(f, Is.EqualTo(1.5f));
		Assert.That(LobbyRules.TryParseFloat("1,5", out _), Is.False);
		Assert.That(LobbyRules.TryParseInt("20", out int i), Is.True);
		Assert.That(i, Is.EqualTo(20));
		Assert.That(LobbyRules.TryParseInt("2x", out _), Is.False);
	}

	[Test]
	public void SettingsAreSplitInOrderByCommaOrSemicolon()
	{
		List<KeyValuePair<string, string>> pairs = LobbyRules.ParseSettings("SeparateColours=false, CrystalsTogether=true;SharedStorage=true", out string error);
		Assert.That(error, Is.Null);
		Assert.That(pairs, Has.Count.EqualTo(3));
		Assert.That(pairs[0].Key, Is.EqualTo("SeparateColours"));
		Assert.That(pairs[0].Value, Is.EqualTo("false"));
		Assert.That(pairs[2].Key, Is.EqualTo("SharedStorage"));
	}

	[Test]
	public void ASettingWithoutNameOrEqualsIsAnError()
	{
		LobbyRules.ParseSettings("SeparateColours", out string error);
		Assert.That(error, Does.Contain("SeparateColours"));
		LobbyRules.ParseSettings("=3", out error);
		Assert.That(error, Is.Not.Null);
	}

	[Test]
	public void NothingGivesNoSettings()
	{
		Assert.That(LobbyRules.ParseSettings(null, out string error), Is.Empty);
		Assert.That(error, Is.Null);
		Assert.That(LobbyRules.ParseSettings(" , ", out error), Is.Empty);
	}
}
