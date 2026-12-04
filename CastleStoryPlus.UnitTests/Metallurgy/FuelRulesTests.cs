using CastleStoryPlus.Metallurgy;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Metallurgy;

[TestFixture]
internal class FuelRulesTests
{
	[TestCase(0, FuelMode.Auto)]
	[TestCase(1, FuelMode.Coal)]
	[TestCase(2, FuelMode.Crystal)]
	[TestCase(-1, FuelMode.Crystal)]
	[TestCase(3, FuelMode.Crystal)]
	public void FromRaw_ReadsModesAndFallsBack(int raw, FuelMode expected)
	{
		Assert.That(FuelRules.FromRaw(raw, FuelMode.Crystal), Is.EqualTo(expected));
	}

	[Test]
	public void Allowed_FollowsMode()
	{
		Assert.That(FuelRules.CoalAllowed(FuelMode.Auto), Is.True);
		Assert.That(FuelRules.CoalAllowed(FuelMode.Coal), Is.True);
		Assert.That(FuelRules.CoalAllowed(FuelMode.Crystal), Is.False);
		Assert.That(FuelRules.CrystalAllowed(FuelMode.Auto), Is.True);
		Assert.That(FuelRules.CrystalAllowed(FuelMode.Crystal), Is.True);
		Assert.That(FuelRules.CrystalAllowed(FuelMode.Coal), Is.False);
	}

	[TestCase(FuelMode.Auto, false, true, FuelFetch.Coal)]
	[TestCase(FuelMode.Auto, false, false, FuelFetch.Unchanged)]
	[TestCase(FuelMode.Auto, true, true, FuelFetch.Nothing)]
	[TestCase(FuelMode.Coal, false, false, FuelFetch.Coal)]
	[TestCase(FuelMode.Coal, false, true, FuelFetch.Coal)]
	[TestCase(FuelMode.Coal, true, false, FuelFetch.Nothing)]
	[TestCase(FuelMode.Crystal, false, true, FuelFetch.Unchanged)]
	[TestCase(FuelMode.Crystal, true, true, FuelFetch.Unchanged)]
	public void Fetch_ByMode(FuelMode mode, bool holdsCoal, bool coalFound, FuelFetch expected)
	{
		Assert.That(FuelRules.Fetch(mode, holdsCoal, coalFound), Is.EqualTo(expected));
	}

	[TestCase(FuelMode.Auto, false, 9, 9)]
	[TestCase(FuelMode.Coal, false, 9, 9)]
	[TestCase(FuelMode.Auto, true, 9, 2)]
	[TestCase(FuelMode.Auto, true, 1, 1)]
	[TestCase(FuelMode.Crystal, false, 9, 0)]
	[TestCase(FuelMode.Crystal, true, 9, 0)]
	public void Kept_ByMode(FuelMode mode, bool makesCoal, int stored, int expected)
	{
		Assert.That(FuelRules.Kept(mode, makesCoal, stored, 2), Is.EqualTo(expected));
	}
}
