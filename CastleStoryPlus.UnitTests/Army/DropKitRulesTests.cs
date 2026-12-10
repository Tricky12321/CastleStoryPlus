using CastleStoryPlus.Army;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Army;

[TestFixture]
public class DropKitRulesTests
{
	private const string Buttons = "\tBUTTON EquipTool\n\tName : ##gamemenu_actionwheel_equiptools\n\tTooltip :  ##gamemenu_actionwheel_equiptools_text\n\t\t\n\tBUTTON UnequipTools\n\tCondition: Condition_CanUnequipTools\n\tName : ##gamemenu_actionwheel_unequiptools\n\tAction : Action_UnequipTools\n\tIcon : _Knight\n\tTooltip :  ##gamemenu_actionwheel_unequiptools_text\n\t\t\n\tBUTTON Pick Up\n\tName : ##gamemenu_actionwheel_pickup\n\tIcon : _Pick_Up\n";

	[Test]
	public void TheGamesButtonIsRelabelled()
	{
		string text = DropKitRules.Relabel(Buttons);
		Assert.That(text, Does.Contain("\tName : " + DropKitRules.Label + "\n"));
		Assert.That(text, Does.Contain("\tIcon : " + DropKitRules.Icon + "\n"));
		Assert.That(text, Does.Contain("\tTooltip : " + DropKitRules.Tooltip + "\n"));
		Assert.That(text, Does.Not.Contain("##gamemenu_actionwheel_unequiptools"));
	}

	[Test]
	public void ItsConditionAndActionStay()
	{
		string text = DropKitRules.Relabel(Buttons);
		Assert.That(text, Does.Contain("\tCondition: Condition_CanUnequipTools\n"));
		Assert.That(text, Does.Contain("\tAction : Action_UnequipTools\n"));
	}

	[Test]
	public void OtherButtonsStay()
	{
		string text = DropKitRules.Relabel(Buttons);
		Assert.That(text, Does.Contain("\tName : ##gamemenu_actionwheel_equiptools\n"));
		Assert.That(text, Does.Contain("\tName : ##gamemenu_actionwheel_pickup\n\tIcon : _Pick_Up\n"));
	}

	[Test]
	public void OtherFilesStayAsTheyAre()
	{
		string menus = "MENU KnightAnywhere\r\n\tIf :Condition_CanUnequipTools\r\n\t\tButton: UnequipTools\r\n";
		Assert.That(DropKitRules.Relabel(menus), Is.SameAs(menus));
		Assert.That(DropKitRules.Relabel(null), Is.Null);
	}

	[Test]
	public void TheTooltipHasNothingTheWheelReaderCutsAt()
	{
		Assert.That(DropKitRules.Tooltip, Does.Not.Contain(":").And.Not.Contain("/").And.Not.Contain("\""));
	}

	[Test]
	public void OnlyThePlayersOwnSoldiersCanDropAKit()
	{
		Assert.That(DropKitRules.CanDrop(mine: true, builder: false), Is.True);
		Assert.That(DropKitRules.CanDrop(mine: true, builder: true), Is.False);
		Assert.That(DropKitRules.CanDrop(mine: false, builder: false), Is.False);
	}

	[Test]
	public void ABuilderAfterDropKitResumesAtOnceOnTheHost()
	{
		Assert.That(DropKitRules.ResumeAtOnce(host: true, players: true, dropKitOrder: true, builder: true), Is.True);
		Assert.That(DropKitRules.ResumeAtOnce(host: false, players: true, dropKitOrder: true, builder: true), Is.False);
		Assert.That(DropKitRules.ResumeAtOnce(host: true, players: false, dropKitOrder: true, builder: true), Is.False);
		Assert.That(DropKitRules.ResumeAtOnce(host: true, players: true, dropKitOrder: false, builder: true), Is.False);
		Assert.That(DropKitRules.ResumeAtOnce(host: true, players: true, dropKitOrder: true, builder: false), Is.False);
	}
}
