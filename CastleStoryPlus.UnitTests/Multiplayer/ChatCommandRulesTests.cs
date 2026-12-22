using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class ChatCommandRulesTests
{
	[Test]
	public void OrdinaryMessagesAreNotCommands()
	{
		Assert.That(ChatCommandRules.Parse("hello", 4).Kind, Is.EqualTo(ChatCommandKind.None));
		Assert.That(ChatCommandRules.Parse("", 4).Kind, Is.EqualTo(ChatCommandKind.None));
		Assert.That(ChatCommandRules.Parse(null, 4).Kind, Is.EqualTo(ChatCommandKind.None));
		Assert.That(ChatCommandRules.Parse("/unknown", 4).Kind, Is.EqualTo(ChatCommandKind.None));
	}

	[Test]
	public void TeamsTakesNoArgument()
	{
		ChatCommand teams = ChatCommandRules.Parse("/teams", 4);
		Assert.That(teams.Kind, Is.EqualTo(ChatCommandKind.Teams));
		Assert.That(teams.Valid, Is.True);
		Assert.That(ChatCommandRules.Parse("/Teams  ", 4).Kind, Is.EqualTo(ChatCommandKind.Teams));
		Assert.That(ChatCommandRules.Parse("/teams 3", 4).Valid, Is.False);
	}

	[Test]
	public void TeamNeedsANumberInRange()
	{
		ChatCommand ok = ChatCommandRules.Parse("/team 2", 4);
		Assert.That(ok.Kind, Is.EqualTo(ChatCommandKind.Team));
		Assert.That(ok.Valid, Is.True);
		Assert.That(ok.Number, Is.EqualTo(2));
		Assert.That(ChatCommandRules.Parse("/team 4", 4).Valid, Is.False);
		Assert.That(ChatCommandRules.Parse("/team -1", 4).Valid, Is.False);
		Assert.That(ChatCommandRules.Parse("/team x", 4).Valid, Is.False);
		Assert.That(ChatCommandRules.Parse("/team", 4).Valid, Is.False);
		Assert.That(ChatCommandRules.Parse("/team 0", 4).Number, Is.EqualTo(0));
	}

	[Test]
	public void KickNeedsAName()
	{
		ChatCommand kick = ChatCommandRules.Parse("/kick  Dima Boy ", 4);
		Assert.That(kick.Kind, Is.EqualTo(ChatCommandKind.Kick));
		Assert.That(kick.Argument, Is.EqualTo("Dima Boy"));
		Assert.That(kick.Valid, Is.True);
		Assert.That(ChatCommandRules.Parse("/kick", 4).Valid, Is.False);
	}

	[Test]
	public void PauseAndStatsAreCommands()
	{
		Assert.That(ChatCommandRules.Parse("/pause", 4).Kind, Is.EqualTo(ChatCommandKind.Pause));
		Assert.That(ChatCommandRules.Parse("/stats", 4).Kind, Is.EqualTo(ChatCommandKind.Stats));
	}

	[Test]
	public void EveryPlayerGetsATeamInOrder()
	{
		Assert.That(ChatCommandRules.Spread(3, 4), Is.EqualTo(new[] { 0, 1, 2 }));
		Assert.That(ChatCommandRules.Spread(5, 4), Is.EqualTo(new[] { 0, 1, 2, 3, 0 }));
		Assert.That(ChatCommandRules.Spread(0, 4), Is.Empty);
		Assert.That(ChatCommandRules.Spread(2, 0), Is.EqualTo(new[] { 0, 0 }));
	}

	[Test]
	public void FindNamePrefersExactThenPrefixThenPart()
	{
		string[] names = { "Pablo", "Dima", "Dimaz", "Alexey" };
		Assert.That(ChatCommandRules.FindName(names, "dima"), Is.EqualTo(1));
		Assert.That(ChatCommandRules.FindName(names, "pab"), Is.EqualTo(0));
		Assert.That(ChatCommandRules.FindName(names, "lex"), Is.EqualTo(3));
	}

	[Test]
	public void FindNameSaysWhenNothingOrSeveralFit()
	{
		string[] names = { "Pablo", "Paul", "Dima" };
		Assert.That(ChatCommandRules.FindName(names, "pa"), Is.EqualTo(-2));
		Assert.That(ChatCommandRules.FindName(names, "zzz"), Is.EqualTo(-1));
		Assert.That(ChatCommandRules.FindName(names, ""), Is.EqualTo(-1));
		Assert.That(ChatCommandRules.FindName(null, "a"), Is.EqualTo(-1));
	}
	[Test]
	public void TwoPlayersOfOneNameAreListedWithNumbers()
	{
		string[] names = { "Bob", "Alice", "bob" };
		Assert.That(ChatCommandRules.FindName(names, "bob"), Is.EqualTo(-2));
		Assert.That(ChatCommandRules.Fitting(names, "bob"), Is.EqualTo(new[] { 0, 2 }));
		string text = ChatCommandRules.Several(names, ChatCommandRules.Fitting(names, "bob"), "bob");
		Assert.That(text, Does.Contain("#1 Bob"));
		Assert.That(text, Does.Contain("#3 bob"));
		Assert.That(text, Does.Not.Contain("Alice"));
	}

	[Test]
	public void AHashANumberAndTheNameMeanThatPlayer()
	{
		string[] names = { "Bob", "Alice", "Bob" };
		Assert.That(ChatCommandRules.FindName(names, "#3 Bob"), Is.EqualTo(2));
		Assert.That(ChatCommandRules.FindName(names, "#1 bob"), Is.EqualTo(0));
		Assert.That(ChatCommandRules.FindName(names, "#4 Bob"), Is.EqualTo(-1));
		Assert.That(ChatCommandRules.FindName(names, "#0 Bob"), Is.EqualTo(-1));
		Assert.That(ChatCommandRules.FindName(names, "#"), Is.EqualTo(-1));
	}

	[Test]
	public void ANumberWhoseNameChangedHitsNobody()
	{
		// The list changed since the host was shown "#2 Bob": the second player now is Alice.
		string[] names = { "Bob", "Alice", "Bob" };
		Assert.That(ChatCommandRules.FindName(names, "#2 Bob"), Is.EqualTo(-1));
		Assert.That(ChatCommandRules.FindName(names, "#3"), Is.EqualTo(-1));
	}

	[Test]
	public void ANameThatIsAHashAndANumberWinsOverTheNumber()
	{
		string[] names = { "Bob", "#1" };
		Assert.That(ChatCommandRules.FindName(names, "#1"), Is.EqualTo(1));
	}
}
