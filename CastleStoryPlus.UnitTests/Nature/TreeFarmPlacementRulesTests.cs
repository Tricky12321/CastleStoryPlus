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
	public void FarmFlagWaitsForTheToolToComeOut()
	{
		// The game switches the tool a frame or more after the button: the flag must survive until then.
		bool flag = true;
		bool seen = false;
		TreeFarmPlacementRules.Track(false, ref flag, ref seen);
		TreeFarmPlacementRules.Track(false, ref flag, ref seen);
		Assert.That(flag, Is.True);
		Assert.That(seen, Is.False);
		TreeFarmPlacementRules.Track(true, ref flag, ref seen);
		Assert.That(flag, Is.True);
		Assert.That(seen, Is.True);
		TreeFarmPlacementRules.Track(true, ref flag, ref seen);
		Assert.That(flag, Is.True);
	}

	[Test]
	public void StaleFarmFlagIsDropped()
	{
		// #228: the flag of a farm placement must not survive the tool being put away.
		bool flag = true;
		bool seen = false;
		TreeFarmPlacementRules.Track(true, ref flag, ref seen);
		TreeFarmPlacementRules.Track(false, ref flag, ref seen);
		Assert.That(flag, Is.False);
		Assert.That(seen, Is.False);
	}

	[Test]
	public void NoFlagNoneSeen()
	{
		bool flag = false;
		bool seen = true;
		TreeFarmPlacementRules.Track(true, ref flag, ref seen);
		Assert.That(flag, Is.False);
		Assert.That(seen, Is.False);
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
