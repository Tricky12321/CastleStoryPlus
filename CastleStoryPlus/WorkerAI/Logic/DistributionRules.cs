using System;

namespace CastleStoryPlus.WorkerAI;

// Pure rules of SmartDistribution: how scarce a resource is in the team's stock.
public static class DistributionRules
{
	public const int Never = 0;

	public const int Most = 5;

	public const int DefaultScarceBelow = 10;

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
}
