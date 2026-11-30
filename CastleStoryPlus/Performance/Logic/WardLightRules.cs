using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Performance;

// One ward's light as WardEffects sees it each quarter second.
internal struct WardLight
{
	// Blocks from the camera.
	internal float Distance;

	// Closer than WardEffectsDistance (with its margin).
	internal bool Near;

	// Switched on by the game (ActivateAtNight: at night, for allies).
	internal bool Lit;

	// A lantern ward (standing or on a wall).
	internal bool Lantern;
}

// Which wards' lights WardEffects hides, as pure logic. Unit tests: CastleStoryPlus.UnitTests/Performance.
// - With LanternsAlwaysLit a lantern's light is never hidden and does not count toward MaxLights: lanterns are there
//   to light the base at night (#212).
// - Any other ward's light is hidden far from the camera.
// - Of the other lit wards near the camera only the MaxLights nearest are shown (0: all of them). A light the game has
//   off is not hidden (it lights nothing anyway) and does not count.
internal static class WardLightRules
{
	// Whether the ward's light is kept lit whatever its distance and however many other lights are lit.
	internal static bool Exempt(WardLight light, bool lanternsAlwaysLit)
	{
		return lanternsAlwaysLit && light.Lantern;
	}

	// Fills hidden[i] for each lights[i]. ranked is a buffer (cleared here), so a caller that ticks reuses it.
	internal static void Choose(IList<WardLight> lights, int maxLights, bool lanternsAlwaysLit, bool[] hidden, List<int> ranked)
	{
		ranked.Clear();
		for (int i = 0; i < lights.Count; i++)
		{
			WardLight light = lights[i];
			if (Exempt(light, lanternsAlwaysLit))
			{
				hidden[i] = false;
			}
			else if (!light.Near)
			{
				hidden[i] = true;
			}
			else if (!light.Lit)
			{
				hidden[i] = false;
			}
			else
			{
				ranked.Add(i);
			}
		}
		// Nearest first; equal distances by their order, so the same lights stay lit from one tick to the next. The
		// comparison is one cached delegate reading _sorting, so a tick allocates nothing (WardEffects ticks on the main
		// thread only).
		_sorting = lights;
		ranked.Sort(ByDistance);
		_sorting = null;
		for (int rank = 0; rank < ranked.Count; rank++)
		{
			hidden[ranked[rank]] = maxLights > 0 && rank >= maxLights;
		}
	}

	// The lights being sorted by Choose.
	private static IList<WardLight> _sorting;

	private static readonly Comparison<int> ByDistance = CompareByDistance;

	private static int CompareByDistance(int a, int b)
	{
		int byDistance = _sorting[a].Distance.CompareTo(_sorting[b].Distance);
		return byDistance != 0 ? byDistance : a.CompareTo(b);
	}
}
