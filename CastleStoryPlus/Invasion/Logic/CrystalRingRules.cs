using System;

namespace CastleStoryPlus.Invasion;

// Where each team's starting crystal goes when the teams of an Invasion game start together (CrystalsTogether), as
// pure logic (no Unity, no game). The first team keeps the map's starting point; up to four teams stand on the corners
// of a square of side radius: two in a row, three in a right-angled triangle (half the square), four in the square.
// More teams are placed in a ring of whole voxels around the first, spread evenly. The same teams always get the same
// spots on every run. Unit tests:
// CastleStoryPlus.UnitTests/Invasion.
internal static class CrystalRingRules
{
	// Voxels from the first crystal to the ring: far enough that the crystals (and the bricktrons spawned around each)
	// do not overlap, near enough that the friends build one castle.
	internal const int Radius = 4;

	// How many voxels further out a spot is tried when the ground at its first choice is not usable.
	internal const int MaxExtraRadius = 3;

	// The offset in voxels (dx, dz) of team number team (0: the first team, which stays at the starting point) among
	// teams in all, at distance radius.
	internal static void Offset(int team, int teams, int radius, out int dx, out int dz)
	{
		dx = 0;
		dz = 0;
		if (team <= 0 || teams < 2 || team >= teams)
		{
			return;
		}
		// Up to four: the square's corners, in the order row, triangle, square.
		if (teams <= 4)
		{
			dx = (team == 1 || team == 3) ? radius : 0;
			dz = (team >= 2) ? radius : 0;
			return;
		}
		// The others share the ring: the first of them at angle 0, the rest evenly around.
		double angle = 2.0 * Math.PI * (team - 1) / (teams - 1);
		dx = (int)Math.Round(Math.Cos(angle) * radius);
		dz = (int)Math.Round(Math.Sin(angle) * radius);
	}

	// Of the levels (y) a column can be stood on, the closest to reference; null when none is within maxStep of it
	// (a cliff or a pit: the caller tries a spot further out).
	internal static int? PickLevel(int[] fits, int reference, int maxStep)
	{
		int? best = null;
		foreach (int level in fits)
		{
			int distance = Math.Abs(level - reference);
			if (distance <= maxStep && (best == null || distance < Math.Abs(best.Value - reference)))
			{
				best = level;
			}
		}
		return best;
	}
}
