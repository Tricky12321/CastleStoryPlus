using System;

namespace CastleStoryPlus.Horde;

// The co-op Invasion settings as pure logic (no Unity, no game): the steps the lobby offers, the clamps the host's
// values go through, and the payload the host sends to the other players. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class HordeRules
{
	internal const float LeastStrength = 0.5f;

	internal const float MostStrength = 3f;

	// The horde strengths the lobby steps through: a few useful ones, not every tenth.
	internal static readonly float[] StrengthSteps = { 0.5f, 0.75f, 1f, 1.5f, 2f, 3f };

	// A payload starts with this number: the layout and its length. A payload of another layout does not have the same
	// layout bits and is ignored, so its numbers are never read as other settings. Fields are only ever appended, so a
	// longer payload of the same layout is read as far as this version knows it (the tail is ignored), and a shorter
	// one leaves the fields it lacks at their defaults.
	private const int Layout = 1;

	// The fields of the first version of the layout (marker, crystals together, shared storage, strength).
	private const int BaseLength = 4;

	private const int Length = 5;

	internal const int Marker = 0x40000000 | (Layout << 8) | Length;

	private const int LayoutMask = ~0xFF;

	internal static float ClampStrength(float strength)
	{
		return Math.Max(LeastStrength, Math.Min(MostStrength, strength));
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

	// The payload the host sends: marker, crystals together, shared storage, strength in hundredths, separate colours.
	internal static int[] Pack(bool crystalsTogether, bool sharedStorage, float strength, bool separateColours)
	{
		return new[] { Marker, crystalsTogether ? 1 : 0, sharedStorage ? 1 : 0, (int)Math.Round(ClampStrength(strength) * 100f), separateColours ? 1 : 0 };
	}

	// A client: the host's settings from a payload, or false for one of another layout. A payload with fewer fields than
	// this version has (an older host of the layout) leaves the missing ones at their default (separate colours on).
	internal static bool Unpack(int[] payload, out bool crystalsTogether, out bool sharedStorage, out float strength, out bool separateColours)
	{
		crystalsTogether = false;
		sharedStorage = false;
		strength = 1f;
		separateColours = true;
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
		sharedStorage = payload[2] != 0;
		strength = ClampStrength(payload[3] / 100f);
		if (declared > BaseLength)
		{
			separateColours = payload[4] != 0;
		}
		return true;
	}
}
