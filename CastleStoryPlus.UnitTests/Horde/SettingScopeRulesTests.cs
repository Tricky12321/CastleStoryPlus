using CastleStoryPlus.Horde;
using NUnit.Framework;
using static CastleStoryPlus.Horde.SettingScopeRules;

namespace CastleStoryPlus.UnitTests.Horde;

[TestFixture]
public class SettingScopeRulesTests
{
	[Test]
	public void EnemySettingsApplyOnlyWhereEnemiesExist()
	{
		Assert.That(Applies(Setting.EnemyStrength, "invasion", false, false), Is.True);
		Assert.That(Applies(Setting.EnemyStrength, "conquest", true, true), Is.True);
		Assert.That(Applies(Setting.EnemyStrength, "sandbox", true, true), Is.False);
		Assert.That(Applies(Setting.EnemyStrength, "grabthegems", true, true), Is.False);
		Assert.That(Applies(Setting.PerPlayerStrength, "invasion", true, true), Is.True);
		Assert.That(Applies(Setting.PerPlayerStrength, "conquest", true, true), Is.True);
		Assert.That(Applies(Setting.PerPlayerStrength, "invasion", false, false), Is.False);
		Assert.That(Applies(Setting.PerPlayerStrength, "sandbox", true, true), Is.False);
	}

	[Test]
	public void SharedStorageNeedsAlliesInAPlayableMode()
	{
		Assert.That(Applies(Setting.SharedStorage, "invasion", true, true), Is.True);
		Assert.That(Applies(Setting.SharedStorage, "conquest", true, true), Is.True);
		Assert.That(Applies(Setting.SharedStorage, "sandbox", true, true), Is.True);
		Assert.That(Applies(Setting.SharedStorage, "grabthegems", true, true), Is.True);
		Assert.That(Applies(Setting.SharedStorage, "sandbox", false, true), Is.False);
		Assert.That(Applies(Setting.SharedStorage, "sandbox", true, false), Is.False);
		Assert.That(Applies(Setting.SharedStorage, "tutorial", true, true), Is.False);
	}

	[Test]
	public void CrystalsTogetherNeedsSeveralFactionsInAModeThatStartsCrystalsPerFaction()
	{
		Assert.That(Applies(Setting.CrystalsTogether, "invasion", true, true), Is.True);
		Assert.That(Applies(Setting.CrystalsTogether, "conquest", true, true), Is.True);
		Assert.That(Applies(Setting.CrystalsTogether, "conquest", true, false), Is.False);
		Assert.That(Applies(Setting.CrystalsTogether, "invasion", false, true), Is.False);
		Assert.That(Applies(Setting.CrystalsTogether, "sandbox", true, true), Is.False);
	}

	[Test]
	public void SeparateColoursIsForMultiplayerInvasionOnly()
	{
		Assert.That(Applies(Setting.SeparateColours, "invasion", true, true), Is.True);
		Assert.That(Applies(Setting.SeparateColours, "invasion", false, true), Is.False);
		Assert.That(Applies(Setting.SeparateColours, "conquest", true, true), Is.False);
	}

	[Test]
	public void SettingsBelongToTheGameOrTheEnemiesGroup()
	{
		Assert.That(GroupOf(Setting.CrystalsTogether), Is.EqualTo(Group.Game));
		Assert.That(GroupOf(Setting.SharedStorage), Is.EqualTo(Group.Game));
		Assert.That(GroupOf(Setting.SeparateColours), Is.EqualTo(Group.Game));
		Assert.That(GroupOf(Setting.EnemyStrength), Is.EqualTo(Group.Enemies));
		Assert.That(GroupOf(Setting.PerPlayerStrength), Is.EqualTo(Group.Enemies));
	}

	[Test]
	public void AGroupShowsOnlyWhereOneOfItsSettingsApplies()
	{
		// The game group has no setting for one player alone: shared storage and buildings need allies.
		Assert.That(GroupApplies(Group.Game, "sandbox", false, false), Is.False);
		Assert.That(GroupApplies(Group.Game, "sandbox", true, true), Is.True);
		Assert.That(GroupApplies(Group.Enemies, "sandbox", true, true), Is.False);
		Assert.That(GroupApplies(Group.Enemies, "invasion", false, false), Is.True);
		Assert.That(GroupApplies(Group.Game, "tutorial", true, true), Is.False);
		Assert.That(GroupApplies(Group.Enemies, "tutorial", true, true), Is.False);
	}

	[Test]
	public void ArmySizeIsAGameSettingOfInvasionAndConquest()
	{
		Assert.That(GroupOf(Setting.ArmySize), Is.EqualTo(Group.Game));
		Assert.That(Applies(Setting.ArmySize, "invasion", false, false), Is.True);
		Assert.That(Applies(Setting.ArmySize, "conquest", true, true), Is.True);
		Assert.That(Applies(Setting.ArmySize, "sandbox", true, true), Is.False);
		Assert.That(Applies(Setting.ArmySize, "tutorial", false, false), Is.False);
		// Single player Invasion has a game group now: the army size.
		Assert.That(GroupApplies(Group.Game, "invasion", false, false), Is.True);
	}
}
