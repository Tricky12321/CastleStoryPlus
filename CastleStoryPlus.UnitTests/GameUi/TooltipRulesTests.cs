using CastleStoryPlus.GameUi;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.GameUi;

// A tooltip's title and the article's own heading are not shown twice (#243).
[TestFixture]
public class TooltipRulesTests
{
	private static string H(string title)
	{
		return "<color=#ffc50a><b>" + title + "</b></color>";
	}

	[Test]
	public void ArticleWithItsOwnTitleIsNotGivenItTwice()
	{
		string text = "<color=#ffc50a>OK</color>\n\nConfirm changes and close edit mode";
		Assert.That(TooltipRules.Compose("OK", text), Is.EqualTo(H("OK") + "\nConfirm changes and close edit mode"));
	}

	[Test]
	public void ArticleWithoutATitleGetsTheLabel()
	{
		Assert.That(TooltipRules.Compose("OK", "Confirm changes and close edit mode"), Is.EqualTo(H("OK") + "\nConfirm changes and close edit mode"));
	}

	[Test]
	public void TitleInAnotherCaseCountsAsTheSame()
	{
		Assert.That(TooltipRules.Compose("Ok", "OK\n\nConfirm changes"), Is.EqualTo(H("OK") + "\nConfirm changes"));
		Assert.That(TooltipRules.Compose(" select task ", "<b>Select Task</b>\nSelect this task"), Is.EqualTo(H("Select Task") + "\nSelect this task"));
	}

	[Test]
	public void LocalizedArticleKeepsItsHeading()
	{
		string text = "<color=#ffc50a>Annuler</color>\n\nAnnule les changements";
		Assert.That(TooltipRules.Compose("Annuler", text), Is.EqualTo(H("Annuler") + "\nAnnule les changements"));
	}

	[Test]
	public void StyledHeadingThatDiffersFromTheLabelReplacesIt()
	{
		// The goals button's label is "Goals" (its count is shown on the button); the article's heading names the goal.
		string text = "<color=#ffc50a>Blocks</color>\n\nNumber of bricks, blocks and structures to build";
		Assert.That(TooltipRules.Compose("Goals", text), Is.EqualTo(H("Blocks") + "\nNumber of bricks, blocks and structures to build"));
	}

	[Test]
	public void PlainFirstLineThatDiffersIsNotAHeading()
	{
		Assert.That(TooltipRules.Compose("Pallet", "Stores resources.\nMore text."), Is.EqualTo(H("Pallet") + "\nStores resources.\nMore text."));
	}

	[Test]
	public void SingleStyledLineThatDiffersIsText()
	{
		Assert.That(TooltipRules.Compose("Build", "<i>Not enough wood</i>"), Is.EqualTo(H("Build") + "\n<i>Not enough wood</i>"));
	}

	[Test]
	public void StyledFirstLineInAnotherStyleIsContent()
	{
		string warning = "<color=red>Not enough wood</color>\nGather more first";
		Assert.That(TooltipRules.Compose("Build", warning), Is.EqualTo(H("Build") + "\n" + warning));
		string bold = "<b>Careful</b>\nThis cannot be undone";
		Assert.That(TooltipRules.Compose("Delete", bold), Is.EqualTo(H("Delete") + "\n" + bold));
	}

	[Test]
	public void HeadingColourInAnotherCaseIsAHeading()
	{
		Assert.That(TooltipRules.Compose("Goals", "<COLOR=#FFC50A>Blocks</color>\nMore"), Is.EqualTo(H("Blocks") + "\nMore"));
	}

	[Test]
	public void EmptyOrMissingTextGivesTheTitle()
	{
		Assert.That(TooltipRules.Compose("OK", null), Is.EqualTo("OK"));
		Assert.That(TooltipRules.Compose("OK", string.Empty), Is.EqualTo("OK"));
		Assert.That(TooltipRules.Compose("OK", " \n "), Is.EqualTo("OK"));
		Assert.That(TooltipRules.Compose(null, null), Is.Null);
		Assert.That(TooltipRules.Compose(string.Empty, string.Empty), Is.Null);
	}

	[Test]
	public void NullTitleLeavesPlainTextAlone()
	{
		Assert.That(TooltipRules.Compose(null, "Confirm changes"), Is.EqualTo("Confirm changes"));
		Assert.That(TooltipRules.Compose(string.Empty, "Confirm changes"), Is.EqualTo("Confirm changes"));
	}

	[Test]
	public void NullTitleStillNormalisesTheArticleHeading()
	{
		Assert.That(TooltipRules.Compose(null, "<color=#ffc50a>OK</color>\n\nConfirm changes"), Is.EqualTo(H("OK") + "\nConfirm changes"));
	}

	[Test]
	public void TextOfOnlyTheTitleIsJustTheHeading()
	{
		Assert.That(TooltipRules.Compose("OK", "<color=#ffc50a>OK</color>"), Is.EqualTo(H("OK")));
		Assert.That(TooltipRules.Compose("OK", "OK"), Is.EqualTo(H("OK")));
		Assert.That(TooltipRules.Compose("OK", "<color=#ffc50a>OK</color>\n\n"), Is.EqualTo(H("OK")));
	}

	[Test]
	public void WindowsLineEndingsAreHandled()
	{
		Assert.That(TooltipRules.Compose("OK", "<color=#ffc50a>OK</color>\r\n\r\nConfirm changes"), Is.EqualTo(H("OK") + "\nConfirm changes"));
	}

	[Test]
	public void StripTagsRemovesRichTextTags()
	{
		Assert.That(TooltipRules.StripTags("<color=#ffc50a><b>OK</b></color>"), Is.EqualTo("OK"));
		Assert.That(TooltipRules.StripTags("<size=20><i>Big</i></size>"), Is.EqualTo("Big"));
		Assert.That(TooltipRules.StripTags("1 < 2"), Is.EqualTo("1 < 2"));
		Assert.That(TooltipRules.StripTags("1 < 2 > 0"), Is.EqualTo("1 < 2 > 0"));
		Assert.That(TooltipRules.StripTags("<Name> <b>x</b>"), Is.EqualTo("<Name> x"));
		Assert.That(TooltipRules.StripTags("<color=#ffc50a>OK"), Is.EqualTo("OK"));
		Assert.That(TooltipRules.StripTags("<size=20><b>A</b> B</size>"), Is.EqualTo("A B"));
		Assert.That(TooltipRules.StripTags(null), Is.EqualTo(string.Empty));
	}
}
