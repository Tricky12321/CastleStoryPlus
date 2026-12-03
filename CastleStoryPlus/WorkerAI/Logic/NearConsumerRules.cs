namespace CastleStoryPlus.WorkerAI;

// The pure rule of the "stockpile near its consumer" bonus (NearConsumer): a stockpile close to a workshop that uses
// the resource being stored is worth more to the worker storing it, the closer the better, nothing past the radius.
// Taken off the walking distance like every store bonus (blocks).
internal static class NearConsumerRules
{
	internal const float DefaultRadius = 30f;

	internal const float DefaultBonus = 25f;

	// Full bonus at the workshop, half of it at the edge of the radius, nothing beyond.
	internal static float Bonus(float distance, float radius, float maxBonus)
	{
		if (radius <= 0f || maxBonus <= 0f || distance < 0f || distance > radius)
		{
			return 0f;
		}
		return maxBonus * (1f - 0.5f * distance / radius);
	}

	// The best bonus over the distances to the workshops that use the resource (nearest wins), 0 with none in range.
	internal static float Best(float[] distances, int count, float radius, float maxBonus)
	{
		float best = 0f;
		for (int i = 0; i < count; i++)
		{
			float bonus = Bonus(distances[i], radius, maxBonus);
			if (bonus > best)
			{
				best = bonus;
			}
		}
		return best;
	}
}
