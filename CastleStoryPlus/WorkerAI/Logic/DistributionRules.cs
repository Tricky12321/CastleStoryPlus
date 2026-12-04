using System;

namespace CastleStoryPlus.WorkerAI;

// Pure rules of SmartDistribution: how scarce a resource is in the team's stock, and how much a worker's mastery of a
// profession counts when it picks a task, by how many workers the team has.
public static class DistributionRules
{
	public const int Never = 0;

	public const int Most = 5;

	public const int DefaultScarceBelow = 10;

	public const int DefaultSpecialistsFrom = 6;

	public const int DefaultSpecialistsFull = 20;

	public const float DefaultSpecialistBonus = 2f;

	public const int MaxTier = 3;

	// Priority steps added to a resource the team is short of: none in stock +2, under the threshold +1.
	public static int ScarcityBoost(int stock, int scarceBelow)
	{
		if (stock <= 0)
		{
			return 2;
		}
		return (stock < scarceBelow) ? 1 : 0;
	}

	// The priority the workers go by: the player's, raised by the shortage. Never stays never (the player's word), and
	// it does not go above the top.
	public static int Effective(int manual, int boost)
	{
		if (manual <= Never)
		{
			return Never;
		}
		return Math.Min(Most, manual + Math.Max(0, boost));
	}

	// How much mastery counts, 0 to 1: a small team (up to `from` workers) does everything, no specialists; from
	// `full` workers on, each worker leans to what it is best at; linear between.
	public static float SpecialistWeight(int workers, int from, int full)
	{
		if (workers <= from)
		{
			return 0f;
		}
		if (full <= from || workers >= full)
		{
			return 1f;
		}
		return (float)(workers - from) / (full - from);
	}

	// The priority bias a worker adds to a task of a profession it has mastered (tier 0 to 3): at most `bonus` for a
	// grandmaster at full weight. A step of the game's task priority is 2 (low 0, medium 4, high 8), one more crew
	// member costs 1, so the default bonus of 2 is one priority step: specialists prefer their work, a task the player
	// raised still wins.
	public static float SkillBias(int tier, float weight, float bonus)
	{
		if (tier <= 0 || weight <= 0f || bonus <= 0f)
		{
			return 0f;
		}
		return bonus * Math.Min(tier, MaxTier) / MaxTier * Math.Min(1f, weight);
	}
}
