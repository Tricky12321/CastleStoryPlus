namespace CastleStoryPlus.Army;

// The pure rule of which weapon stand a soldier's gear is brought to (RackSorting): the stand that already holds the
// same class is worth more, fuller stands first, so one stand is filled with one class before the next is started,
// and an empty stand is worth more than a stand of another class. The bonus is added to the game's own, in blocks
// (it is taken off the walking distance, like every store bonus).
internal static class RackSortRules
{
	internal const float DefaultSameClassBonus = 25f;

	// sameClass: items of the piece's class on the stand (bundles count as their pieces); otherItems: gear of the
	// other classes; capacity: room for this resource on the stand when empty.
	internal static float Bonus(int sameClass, int otherItems, int capacity, float sameClassBonus)
	{
		if (sameClassBonus <= 0f)
		{
			return 0f;
		}
		if (sameClass > 0)
		{
			float fill = capacity > 0 ? (float)sameClass / capacity : 1f;
			if (fill > 1f)
			{
				fill = 1f;
			}
			// The full stand is the better one to finish, but a stand with no room is never asked for.
			return sameClassBonus * (0.6f + 0.4f * fill);
		}
		if (otherItems <= 0)
		{
			return sameClassBonus * 0.4f;
		}
		return 0f;
	}
}
