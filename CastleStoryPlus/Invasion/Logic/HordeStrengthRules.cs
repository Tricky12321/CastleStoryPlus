using System;
using System.Collections.Generic;
using System.Globalization;

namespace CastleStoryPlus.Invasion;

// HordeStrength's pure decisions (no Unity, no game): how big a wave is made at a strength multiplier, and which spawn
// point the second front of a wave uses. Unit tests: CastleStoryPlus.UnitTests/Invasion.
internal static class HordeStrengthRules
{
	// The strength the horde has with players players: the host's multiplier, and for every player beyond the first a
	// further perPlayer share of it (1 + k per extra player). One player (or none) gets the multiplier as it is. The wave
	// budget's cap (MaxWaveUnits) is applied on top of it, where the budget is scaled.
	// Ceiling of the effective strength: with 8 players at the top settings it would reach 24x health and damage.
	internal const float MaxEffective = 6f;

	internal static float Effective(float multiplier, float perPlayer, int players)
	{
		if (float.IsNaN(multiplier) || multiplier <= 0f)
		{
			return 1f;
		}
		float k = float.IsNaN(perPlayer) ? 0f : Math.Max(0f, perPlayer);
		return Math.Min(MaxEffective, multiplier * (1f + k * Math.Max(0, players - 1)));
	}

	// The strength as the lobby shows it: the result and where it comes from, e.g. "x2.0 (1.0 + 50% x 2 extra players)".
	internal static string Describe(float multiplier, float perPlayer, int players)
	{
		float effective = Effective(multiplier, perPlayer, players);
		int extra = Math.Max(0, players - 1);
		string result = "x" + effective.ToString("0.0", CultureInfo.InvariantCulture);
		if (extra == 0 || perPlayer <= 0f || float.IsNaN(perPlayer))
		{
			return result;
		}
		return result + " (" + multiplier.ToString("0.0", CultureInfo.InvariantCulture) + " + " + (perPlayer * 100f).ToString("0", CultureInfo.InvariantCulture) + "% x " + extra + (extra == 1 ? " extra player)" : " extra players)");
	}

	// The number of players, from how many owners (users) each player faction has: a faction several players share
	// counts all of them, a colour nobody plays counts none; never below 1 (a single player, or nobody asked yet).
	internal static int Players(IList<int> ownersPerFaction)
	{
		int players = 0;
		if (ownersPerFaction != null)
		{
			for (int i = 0; i < ownersPerFaction.Count; i++)
			{
				players += Math.Max(0, ownersPerFaction[i]);
			}
		}
		return Math.Max(1, players);
	}

	// What one enemy costs in a wave's budget, on average over the game's raid presets (minitron 3, corruptron 5,
	// biftron 20, magitron 30; the presets cost about 6 per enemy). It turns the cap in enemies into a budget.
	internal const float AverageUnitCost = 6f;

	// The same for a Conquest raid's size, which the game counts in aggro (a corruptron is 3: Raid.lua's "hardcoded
	// corruptron aggro").
	internal const float AverageUnitAggro = 3f;

	// A second front must start at least this far (blocks) from the first one, or both come from the same side.
	internal const float MinFlankSeparation = 60f;

	// Farther than this does not weigh more when a spawn point is drawn.
	private const float MaxWeightedDistance = 1000f;

	// The budget a wave is made from (the game spends it on raid presets until none is affordable, so the number of
	// enemies follows it). Below 1 it simply shrinks; above 1 it grows up to maxUnits enemies' worth, but never below
	// what the game would have spent: a wave already bigger than the cap stays as it was.
	internal static float WaveBudget(float budget, float multiplier, int maxUnits)
	{
		return Scaled(budget, multiplier, maxUnits, AverageUnitCost);
	}

	// A Conquest attack squad's size (the aggro the game wants to send), scaled the same way and capped at maxUnits enemies.
	internal static float RaidAggro(float aggro, float multiplier, int maxUnits)
	{
		return Scaled(aggro, multiplier, maxUnits, AverageUnitAggro);
	}

	// Whether an enemy unit takes part in the strength setting: an enemy faction's unit in a raid that is not a treasure
	// guards'. In Invasion that is a wave (it has a wave number); in Conquest the raids have none, so it is an attacker: a
	// raid sent against a player's crystal. The crystals' own defenders (a raid of a neutral or corrupted crystal) stay as
	// the game makes them, as the guards do.
	internal static bool IsHordeUnit(bool enemyFaction, bool guardRaid, int waveNumber, bool attacksPlayerCrystal)
	{
		return enemyFaction && !guardRaid && (waveNumber > 0 || attacksPlayerCrystal);
	}

	private static float Scaled(float budget, float multiplier, int maxUnits, float costPerUnit)
	{
		if (budget <= 0f || float.IsNaN(multiplier) || multiplier <= 0f)
		{
			return budget;
		}
		float scaled = budget * multiplier;
		if (multiplier <= 1f)
		{
			return scaled;
		}
		float cap = Math.Max(budget, Math.Max(0, maxUnits) * costPerUnit);
		return Math.Min(scaled, cap);
	}

	// The spawn point of a wave's second front, or -1 for none (every point is too near the first one). points holds
	// three numbers per spawn point: x, z, and 1 when the point is far enough from the players' blocks (SpawnDistance)
	// else 0. Only points at least MinFlankSeparation from the first one count; the ones that are far from the players'
	// blocks are preferred; and the farther from the first, the likelier (weighted by the distance squared, as
	// SpawnDistance does). roll is a random number in [0, 1).
	internal static int PickFlank(IList<float> points, float firstX, float firstZ, double roll)
	{
		int count = (points != null) ? points.Count / 3 : 0;
		double limit = (double)MinFlankSeparation * MinFlankSeparation;
		bool anyClear = false;
		for (int i = 0; i < count; i++)
		{
			if (Separation(points, i, firstX, firstZ) >= limit && points[3 * i + 2] > 0.5f)
			{
				anyClear = true;
				break;
			}
		}
		double total = 0.0;
		for (int i = 0; i < count; i++)
		{
			total += Weight(points, i, firstX, firstZ, limit, anyClear);
		}
		if (total <= 0.0)
		{
			return -1;
		}
		double left = Math.Min(Math.Max(roll, 0.0), 0.999999) * total;
		int last = -1;
		for (int i = 0; i < count; i++)
		{
			double weight = Weight(points, i, firstX, firstZ, limit, anyClear);
			if (weight <= 0.0)
			{
				continue;
			}
			last = i;
			left -= weight;
			if (left < 0.0)
			{
				return i;
			}
		}
		return last;
	}

	private static double Separation(IList<float> points, int i, float firstX, float firstZ)
	{
		double dx = points[3 * i] - firstX;
		double dz = points[3 * i + 1] - firstZ;
		return dx * dx + dz * dz;
	}

	private static double Weight(IList<float> points, int i, float firstX, float firstZ, double limit, bool anyClear)
	{
		double distance = Separation(points, i, firstX, firstZ);
		if (distance < limit || (anyClear && points[3 * i + 2] <= 0.5f))
		{
			return 0.0;
		}
		return Math.Min(distance, (double)MaxWeightedDistance * MaxWeightedDistance);
	}
}
