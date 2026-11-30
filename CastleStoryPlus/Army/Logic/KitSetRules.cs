using System.Collections.Generic;

namespace CastleStoryPlus.Army;

// The pure rule of combining loose kit pieces into whole kits (KitSetCombiner), without the game. The pieces of one kit
// (e.g. the knight's sword, shield and helmet) of a whole faction are pooled, whatever stand they lie on, and grouped
// into kits, one piece of every kind each. What is left at the end still makes a kit while at least two thirds of
// the kit's kinds are there (the missing pieces are granted): 2 of a 3-piece kit make a kit, 1 of 3 does not, and for
// a 2-piece kit (alchemist, halberdier) both pieces are needed, as 1 of 2 is less than two thirds.
internal static class KitSetRules
{
	// A kit is made of the kinds present when they are at least two thirds of the kit's kinds.
	internal static bool MakesSet(int kindsPresent, int kindsInKit)
	{
		return kindsInKit > 0 && kindsPresent > 0 && kindsPresent * 3 >= kindsInKit * 2;
	}

	// The kits made of the pieces counted per kind (index = kind of the kit). Each kit lists the kinds whose piece it
	// takes (one piece of each); a kind not listed is granted. Whole kits come first; leftover holds the pieces of
	// every kind that are left over (too few kinds to make a kit).
	internal static List<List<int>> Group(int[] counts, out int[] leftover)
	{
		List<List<int>> sets = new List<List<int>>();
		leftover = (counts != null) ? (int[])counts.Clone() : new int[0];
		int kinds = leftover.Length;
		if (kinds == 0)
		{
			return sets;
		}
		for (int i = 0; i < kinds; i++)
		{
			if (leftover[i] < 0)
			{
				leftover[i] = 0;
			}
		}
		while (true)
		{
			List<int> present = new List<int>();
			for (int i = 0; i < kinds; i++)
			{
				if (leftover[i] > 0)
				{
					present.Add(i);
				}
			}
			if (!MakesSet(present.Count, kinds))
			{
				break;
			}
			foreach (int kind in present)
			{
				leftover[kind]--;
			}
			sets.Add(present);
		}
		return sets;
	}

	// Pieces granted to make the kits whole (kinds the kits do not take a piece of).
	internal static int Granted(List<List<int>> sets, int kindsInKit)
	{
		int granted = 0;
		foreach (List<int> set in sets)
		{
			granted += kindsInKit - set.Count;
		}
		return granted;
	}
}
