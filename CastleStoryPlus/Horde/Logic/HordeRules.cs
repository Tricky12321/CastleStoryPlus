using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Horde;

// The co-op Invasion settings as pure logic (no Unity, no game): the steps the lobby offers, the clamps the host's
// values go through, and the payload the host sends to the other players. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class HordeRules
{
	internal const float LeastStrength = 0.5f;

	internal const float MostStrength = 3f;

	// "Enemies: + per player": the share of its strength a horde gains for every player beyond the first.
	internal const float LeastPerPlayer = 0f;

	internal const float MostPerPlayer = 1f;

	internal const float DefaultPerPlayer = 0f;

	internal static readonly float[] PerPlayerSteps = { 0f, 0.25f, 0.5f, 0.75f, 1f };

	// The horde strengths the lobby steps through: a few useful ones, not every tenth.
	internal static readonly float[] StrengthSteps = { 0.5f, 0.75f, 1f, 1.5f, 2f, 3f };

	// A payload starts with this number: the layout and its length. A payload of another layout does not have the same
	// layout bits and is ignored, so its numbers are never read as other settings. Fields are only ever appended, so a
	// longer payload of the same layout is read as far as this version knows it (the tail is ignored), and a shorter
	// one leaves the fields it lacks at their defaults.
	private const int Layout = 1;

	// The fields of the first version of the layout (marker, crystals together, shared storage, strength).
	private const int BaseLength = 4;

	// Marker, the four fields, separate colours (the fifth), strength per player in hundredths (the sixth).
	private const int Length = 6;

	// The seventh field is how many factions opted out of sharing their storage (HordeSettings.OptedOutFactions); their ids
	// (Faction.ID) follow it, so the payload is as long as the list. No more than MostOptedOut are sent: a game has no more
	// player factions.
	private const int OptOutLength = 7;

	internal const int MostOptedOut = 16;

	internal const int Marker = 0x40000000 | (Layout << 8) | Length;

	private const int LayoutMask = ~0xFF;

	// Army size (#294): the starting bricktrons, the bricktron limit and, in Invasion, the enemies of every wave times this.
	internal const int LeastArmySize = 1;

	internal const int MostArmySize = 3;

	internal static readonly int[] ArmySizeSteps = { 1, 2, 3 };

	internal static int ClampArmySize(int armySize)
	{
		return Math.Max(LeastArmySize, Math.Min(MostArmySize, armySize));
	}

	internal static float ClampStrength(float strength)
	{
		return Math.Max(LeastStrength, Math.Min(MostStrength, strength));
	}

	internal static float ClampPerPlayer(float perPlayer)
	{
		return float.IsNaN(perPlayer) ? DefaultPerPlayer : Math.Max(LeastPerPlayer, Math.Min(MostPerPlayer, perPlayer));
	}

	// The strength one step up or down; a value between two steps goes to the next one in that direction.
	internal static float StepStrength(float strength, int direction)
	{
		float[] steps = StrengthSteps;
		if (direction > 0)
		{
			foreach (float step in steps)
			{
				if (step > strength + 0.001f)
				{
					return step;
				}
			}
			return steps[steps.Length - 1];
		}
		for (int i = steps.Length - 1; i >= 0; i--)
		{
			if (steps[i] < strength - 0.001f)
			{
				return steps[i];
			}
		}
		return steps[0];
	}

	// The strength per player one step up or down (a value between two steps goes to the next one in that direction).
	internal static float StepPerPlayer(float perPlayer, int direction)
	{
		float[] steps = PerPlayerSteps;
		if (direction > 0)
		{
			foreach (float step in steps)
			{
				if (step > perPlayer + 0.001f)
				{
					return step;
				}
			}
			return steps[steps.Length - 1];
		}
		for (int i = steps.Length - 1; i >= 0; i--)
		{
			if (steps[i] < perPlayer - 0.001f)
			{
				return steps[i];
			}
		}
		return steps[0];
	}

	// The third field holds shared storage (bit 0) and shared buildings (bit 1): the fields after it end with a list, so a
	// new switch goes into a free bit instead of a new field. An older host sends 0 or 1 (no shared buildings).
	private const int StorageBit = 1;

	private const int BuildingsBit = 2;

	// Bits 2 and 3 of the third field: the army size less one (0 = x1). An older client reads bits 0 and 1 only.
	private const int ArmySizeShift = 2;

	private const int ArmySizeMask = 3 << ArmySizeShift;

	// The payload the host sends: marker, crystals together, shared storage and buildings, strength in hundredths,
	// separate colours, strength per player in hundredths, the number of factions that keep their storage to themselves and
	// their ids. The army size goes into the third field's free bits.
	internal static int[] Pack(bool crystalsTogether, bool sharedStorage, float strength, bool separateColours, float perPlayer, IEnumerable<int> optedOut, bool sharedBuildings = false, int armySize = 1)
	{
		List<int> ids = new List<int>();
		if (optedOut != null)
		{
			foreach (int id in optedOut)
			{
				if (id >= 0 && !ids.Contains(id) && ids.Count < MostOptedOut)
				{
					ids.Add(id);
				}
			}
			ids.Sort();
		}
		List<int> payload = new List<int>
		{
			0x40000000 | (Layout << 8) | (OptOutLength + ids.Count),
			crystalsTogether ? 1 : 0,
			(sharedStorage ? StorageBit : 0) | (sharedBuildings ? BuildingsBit : 0) | ((ClampArmySize(armySize) - 1) << ArmySizeShift),
			(int)Math.Round(ClampStrength(strength) * 100f),
			separateColours ? 1 : 0,
			(int)Math.Round(ClampPerPlayer(perPlayer) * 100f),
			ids.Count
		};
		payload.AddRange(ids);
		return payload.ToArray();
	}

	// A client: the host's settings from a payload, or false for one of another layout. A payload with fewer fields than
	// this version has (an older host of the layout) leaves the missing ones at their default (separate colours on,
	// strength per player at its default, everyone shares).
	internal static bool Unpack(int[] payload, out bool crystalsTogether, out bool sharedStorage, out float strength, out bool separateColours, out float perPlayer, out int[] optedOut)
	{
		return Unpack(payload, out crystalsTogether, out sharedStorage, out strength, out separateColours, out perPlayer, out optedOut, out _);
	}

	internal static bool Unpack(int[] payload, out bool crystalsTogether, out bool sharedStorage, out float strength, out bool separateColours, out float perPlayer, out int[] optedOut, out bool sharedBuildings)
	{
		return Unpack(payload, out crystalsTogether, out sharedStorage, out strength, out separateColours, out perPlayer, out optedOut, out sharedBuildings, out _);
	}

	// An older host sends no army size: x1.
	internal static bool Unpack(int[] payload, out bool crystalsTogether, out bool sharedStorage, out float strength, out bool separateColours, out float perPlayer, out int[] optedOut, out bool sharedBuildings, out int armySize)
	{
		armySize = LeastArmySize;
		sharedBuildings = false;
		crystalsTogether = false;
		sharedStorage = false;
		strength = 1f;
		separateColours = true;
		perPlayer = DefaultPerPlayer;
		optedOut = new int[0];
		if (payload == null || payload.Length < BaseLength || (payload[0] & LayoutMask) != (Marker & LayoutMask))
		{
			return false;
		}
		// The length the sender says it sent must be what arrived (at least).
		int declared = payload[0] & 0xFF;
		if (declared < BaseLength || payload.Length < declared)
		{
			return false;
		}
		crystalsTogether = payload[1] != 0;
		sharedStorage = (payload[2] & StorageBit) != 0;
		sharedBuildings = (payload[2] & BuildingsBit) != 0;
		armySize = ClampArmySize(((payload[2] & ArmySizeMask) >> ArmySizeShift) + 1);
		strength = ClampStrength(payload[3] / 100f);
		if (declared > 4)
		{
			separateColours = payload[4] != 0;
		}
		if (declared > 5)
		{
			perPlayer = ClampPerPlayer(payload[5] / 100f);
		}
		if (declared > 6)
		{
			// As many ids as the sender says, as far as it sent them.
			int count = Math.Max(0, Math.Min(Math.Min(payload[6], MostOptedOut), declared - OptOutLength));
			optedOut = new int[count];
			Array.Copy(payload, OptOutLength, optedOut, 0, count);
		}
		return true;
	}
}
