using System;
using CastleStoryPlus.Invasion;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Invasion;

[TestFixture]
public class CrystalRingRulesTests
{
	[Test]
	public void TheFirstTeamStaysAtTheStartingPoint()
	{
		CrystalRingRules.Offset(0, 3, 4, out int dx, out int dz);
		Assert.That(dx, Is.EqualTo(0));
		Assert.That(dz, Is.EqualTo(0));
	}

	[Test]
	public void ASingleTeamHasNoRing()
	{
		CrystalRingRules.Offset(0, 1, 4, out int dx, out int dz);
		Assert.That(dx + dz, Is.EqualTo(0));
		CrystalRingRules.Offset(1, 1, 4, out dx, out dz);
		Assert.That(dx + dz, Is.EqualTo(0));
	}

	[Test]
	public void TwoTeamsAreRadiusApart()
	{
		CrystalRingRules.Offset(1, 2, 4, out int dx, out int dz);
		Assert.That(dx, Is.EqualTo(4));
		Assert.That(dz, Is.EqualTo(0));
	}

	[Test]
	public void ThreeTeamsAreOppositeEachOther()
	{
		CrystalRingRules.Offset(1, 3, 4, out int ax, out int az);
		CrystalRingRules.Offset(2, 3, 4, out int bx, out int bz);
		Assert.That(ax, Is.EqualTo(-bx));
		Assert.That(az, Is.EqualTo(-bz));
	}

	[Test]
	public void EightTeamsAllGetTheirOwnVoxelAtTheRing()
	{
		var seen = new System.Collections.Generic.HashSet<(int, int)>();
		seen.Add((0, 0));
		for (int team = 1; team < 8; team++)
		{
			CrystalRingRules.Offset(team, 8, CrystalRingRules.Radius, out int dx, out int dz);
			Assert.That(seen.Add((dx, dz)), Is.True, "team " + team + " shares a voxel");
			double distance = Math.Sqrt(dx * dx + dz * dz);
			Assert.That(distance, Is.InRange(CrystalRingRules.Radius - 1.0, CrystalRingRules.Radius + 1.0));
		}
	}

	[Test]
	public void ALevelFurtherAwayThanTheStepIsRefused()
	{
		Assert.That(CrystalRingRules.PickLevel(new[] { 10, 20 }, 15, 2), Is.Null);
		Assert.That(CrystalRingRules.PickLevel(new int[0], 15, 2), Is.Null);
	}

	[Test]
	public void TheClosestLevelWins()
	{
		Assert.That(CrystalRingRules.PickLevel(new[] { 12, 15, 16 }, 15, 2), Is.EqualTo(15));
		Assert.That(CrystalRingRules.PickLevel(new[] { 17, 14 }, 15, 2), Is.EqualTo(14));
	}
}
