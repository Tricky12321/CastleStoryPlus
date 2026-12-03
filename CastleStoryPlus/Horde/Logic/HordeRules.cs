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

	// A payload starts with this number: the layout and its length. A payload of another layout (another version of the
	// mod) does not have it and is ignored, so its numbers are never read as other settings.
	private const int Layout = 1;

	private const int Length = 4;

	internal const int Marker = 0x40000000 | (Layout << 8) | Length;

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

	// The payload the host sends: marker, crystals together, shared storage, strength in hundredths.
	internal static int[] Pack(bool crystalsTogether, bool sharedStorage, float strength)
	{
		return new[] { Marker, crystalsTogether ? 1 : 0, sharedStorage ? 1 : 0, (int)Math.Round(ClampStrength(strength) * 100f) };
	}

	// A client: the host's settings from a payload, or false for one of another layout.
	internal static bool Unpack(int[] payload, out bool crystalsTogether, out bool sharedStorage, out float strength)
	{
		crystalsTogether = false;
		sharedStorage = false;
		strength = 1f;
		if (payload == null || payload.Length != Length || payload[0] != Marker)
		{
			return false;
		}
		crystalsTogether = payload[1] != 0;
		sharedStorage = payload[2] != 0;
		strength = ClampStrength(payload[3] / 100f);
		return true;
	}
}
