using System;

namespace CastleStoryPlus.Combat;

// What makes an unarmed worker afraid ([Fear] Trigger).
internal enum FearTrigger
{
	// An enemy within [Fear] Distance blocks (being hit counts too).
	Near,

	// Only being hit by an enemy.
	Attacked
}

// Where an afraid worker runs to ([Fear] Shelter).
internal enum FearShelter
{
	// The team's home crystal.
	Crystal,

	// The nearest of the team's healing wards and its home crystal.
	WardOrCrystal
}

// What a worker with no way to safety does ([Fear] Fallback).
internal enum FearFallback
{
	// It fights the enemies that reach it (the game's instinct), as a last resort.
	Fight,

	// It stands still and does not fight until the danger is gone.
	Hold
}

// The decisions of WorkerFear as plain functions of numbers, with no call into the game or Unity, so they can be tested
// without the game (CastleStoryPlus.UnitTests). WorkerFear holds the state and the game side.
internal static class FearRules
{
	// How far above or below a worker an enemy still counts as near it, at the least (a wall top over it is near too
	// when the distance is larger).
	internal const float MinHeight = 4f;

	// [Fear] Distance by default (#312): far enough that a worker sees a charging enemy in time to get away. It was 10,
	// and an enemy running at the worker covered that in under two seconds, so the worker was caught before it got
	// going. A bricktron's own sight reaches about 40 blocks, the setting's upper end.
	internal const int DefaultDistance = 20;

	// The default before #312: a config still holding it is moved to DefaultDistance once (WorkerFear).
	internal const int OldDefaultDistance = 10;

	// How near an enemy may come to a shelter (or the way's end) before the shelter counts as taken. Kept at the old
	// distance, not the sight: an enemy 20 blocks from the crystal does not make it unsafe, and a larger radius there
	// would only corner more workers.
	internal const float ShelterRadius = 10f;

	// Seconds between the checks for enemies near the workers (#312: was 0.5). Each check snapshots the units once and
	// costs workers x enemies distance tests, so a quarter second is still cheap.
	internal const float CheckSeconds = 0.25f;

	// The config's distance after the one-time move from the old default (#312); any other value is the player's own.
	internal static int MigratedDistance(int distance)
	{
		return distance == OldDefaultDistance ? DefaultDistance : distance;
	}

	// The radius within which an enemy makes a shelter unsafe: ShelterRadius, or the sight when that is smaller.
	internal static float ShelterDangerRadius(float distance)
	{
		return Math.Min(distance, ShelterRadius);
	}

	// Whether an enemy at (ex, ey, ez) is within radius of the place (x, y, z): across within radius, and up or down
	// within radius (at least MinHeight).
	internal static bool Near(float x, float y, float z, float ex, float ey, float ez, float radius)
	{
		if (radius <= 0f)
		{
			return false;
		}
		float dy = Math.Abs(y - ey);
		if (dy > Math.Max(radius, MinHeight))
		{
			return false;
		}
		float dx = x - ex;
		float dz = z - ez;
		return dx * dx + dz * dz <= radius * radius;
	}

	// Whether a worker that is not afraid yet becomes afraid: being hit by an enemy always scares it; an enemy near it
	// only with the Near trigger.
	internal static bool Scared(FearTrigger trigger, bool enemyNear, bool attacked)
	{
		return attacked || (trigger == FearTrigger.Near && enemyNear);
	}

	// Whether the danger is over: no enemy has been near for calmSeconds.
	internal static bool Calm(float now, float lastDangerAt, float calmSeconds)
	{
		return now - lastDangerAt >= calmSeconds;
	}

	// Whether the worker has reached its shelter (within arriveDistance of it, straight line, squared distance given).
	internal static bool Arrived(float sqrDistance, float arriveDistance)
	{
		return sqrDistance <= arriveDistance * arriveDistance;
	}

	// Whether a cornered worker (no way to safety) is let fight, or stays still.
	internal static bool FightsWhenCornered(FearFallback fallback)
	{
		return fallback == FearFallback.Fight;
	}
}
