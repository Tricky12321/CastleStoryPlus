using CastleStoryPlus.Nature;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Nature;

[TestFixture]
public class TreeFarmPlacementRulesTests
{
	[Test]
	public void FarmIsPlacedOnlyWhileTheLandscapeToolIsOut()
	{
		Assert.That(TreeFarmPlacementRules.IsPlacingFarm(true, true), Is.True);
		Assert.That(TreeFarmPlacementRules.IsPlacingFarm(true, false), Is.False);
		Assert.That(TreeFarmPlacementRules.IsPlacingFarm(false, true), Is.False);
		Assert.That(TreeFarmPlacementRules.IsPlacingFarm(false, false), Is.False);
	}

	[Test]
	public void StaleFarmFlagIsDropped()
	{
		// #228: the flag of a farm placed earlier must not survive the tool being put away.
		Assert.That(TreeFarmPlacementRules.KeepFarmFlag(true, false), Is.False);
		Assert.That(TreeFarmPlacementRules.KeepFarmFlag(true, true), Is.True);
		Assert.That(TreeFarmPlacementRules.KeepFarmFlag(false, true), Is.False);
	}

	[Test]
	public void LandscapeButtonIsNotLitWhilePlacingFarm()
	{
		Assert.That(TreeFarmPlacementRules.LandscapeHighlight(true, false), Is.True);
		Assert.That(TreeFarmPlacementRules.LandscapeHighlight(true, true), Is.False);
		Assert.That(TreeFarmPlacementRules.LandscapeHighlight(false, false), Is.False);
	}

	[Test]
	public void FarmHasNoLevelActions()
	{
		Assert.That(TreeFarmPlacementRules.ShowsLevelActions(true, false), Is.True);
		Assert.That(TreeFarmPlacementRules.ShowsLevelActions(true, true), Is.False);
		Assert.That(TreeFarmPlacementRules.ShowsLevelActions(false, false), Is.False);
	}
}
