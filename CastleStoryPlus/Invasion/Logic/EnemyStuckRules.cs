using System;

namespace CastleStoryPlus.Invasion;

// When an enemy of a wave counts as stuck, as pure logic (no Unity, no game). Unit tests:
// CastleStoryPlus.UnitTests/Invasion.
// - EnemyStuckReset (#213): a unit that has not moved more than a number of blocks from where it was for a number of
//   minutes (MoveClock).
// - EnemyDigThrough (#260): a unit that has not come closer to its raid's target for a number of seconds
//   (ProgressClock).
internal static class EnemyStuckRules
{
	// EnemyStuckReset's defaults: 15 blocks in 20 minutes.
	internal const int DefaultResetBlocks = 15;

	internal const float DefaultResetMinutes = 20f;

	// EnemyDigThrough's default: no closer to the target for 15 seconds.
	internal const float DefaultDigSeconds = 15f;

	// How much closer (blocks) counts as coming closer.
	internal const float ProgressBlocks = 1.5f;

	// EnemyDigThrough: a unit breaking something (a wall it sieges, the ground beside it) may come no closer for at least
	// this long before its way is dug: it is working its way, but the game's own breaking out of a pit gets about a block
	// up a minute, which is no way out.
	internal const float BusyDigSeconds = 45f;

	// The seconds without coming closer after which a unit's way is dug (seconds: [EnemyDigThrough] StuckSeconds).
	internal static float DigSeconds(float seconds, bool breaking)
	{
		return breaking ? Math.Max(seconds, BusyDigSeconds) : seconds;
	}

	// Whether two places are more than blocks apart.
	internal static bool MovedFar(float ax, float ay, float az, float bx, float by, float bz, float blocks)
	{
		float dx = ax - bx;
		float dy = ay - by;
		float dz = az - bz;
		return dx * dx + dy * dy + dz * dz > blocks * blocks;
	}

	// Where a unit was last seen to move more than the limit from, and since when.
	internal sealed class MoveClock
	{
		public float X;

		public float Y;

		public float Z;

		public float Since;

		public bool Started;

		// The unit stands at (x, y, z) at now: true when it has stayed within blocks of the anchor for seconds. A move
		// farther than blocks sets the anchor there and starts the time again.
		public bool Update(float x, float y, float z, float now, float blocks, float seconds)
		{
			if (!Started || MovedFar(x, y, z, X, Y, Z, blocks))
			{
				Restart(x, y, z, now);
				return false;
			}
			return seconds > 0f && now - Since >= seconds;
		}

		public void Restart(float x, float y, float z, float now)
		{
			X = x;
			Y = y;
			Z = z;
			Since = now;
			Started = true;
		}
	}

	// How far a unit was from its target when it last came closer, and since when it has not come closer.
	internal sealed class ProgressClock
	{
		public float Best;

		public float Since;

		public bool Started;

		// The unit is distance from its target at now: true when it has not come ProgressBlocks closer than Best for
		// seconds. Coming that much closer (also bit by bit) sets Best there and starts the time again.
		public bool Update(float distance, float now, float seconds)
		{
			if (!Started || distance < Best - ProgressBlocks)
			{
				Best = distance;
				Since = now;
				Started = true;
				return false;
			}
			return now - Since >= seconds;
		}

		public void Restart(float distance, float now)
		{
			Best = distance;
			Since = now;
			Started = true;
		}
	}
}
