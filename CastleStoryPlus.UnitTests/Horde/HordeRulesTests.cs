using CastleStoryPlus.Horde;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Horde;

[TestFixture]
public class HordeRulesTests
{
	[Test]
	public void StrengthStepsThroughTheOfferedValues()
	{
		Assert.That(HordeRules.StepStrength(1f, 1), Is.EqualTo(1.5f));
		Assert.That(HordeRules.StepStrength(1f, -1), Is.EqualTo(0.75f));
		Assert.That(HordeRules.StepStrength(3f, 1), Is.EqualTo(3f));
		Assert.That(HordeRules.StepStrength(0.5f, -1), Is.EqualTo(0.5f));
		// A value from the config between two steps goes to the next one in that direction.
		Assert.That(HordeRules.StepStrength(1.2f, 1), Is.EqualTo(1.5f));
		Assert.That(HordeRules.StepStrength(1.2f, -1), Is.EqualTo(1f));
	}

	[Test]
	public void APayloadComesBackAsItWasSent()
	{
		int[] payload = HordeRules.Pack(true, false, 1.5f, false, 0.75f);
		Assert.That(HordeRules.Unpack(payload, out bool crystals, out bool storage, out float strength, out bool separate, out float perPlayer), Is.True);
		Assert.That(crystals, Is.True);
		Assert.That(storage, Is.False);
		Assert.That(strength, Is.EqualTo(1.5f).Within(0.001f));
		Assert.That(separate, Is.False);
		Assert.That(perPlayer, Is.EqualTo(0.75f).Within(0.001f));
		Assert.That(HordeRules.Unpack(HordeRules.Pack(false, false, 1f, true, 0f), out _, out _, out _, out bool on, out float none), Is.True);
		Assert.That(on, Is.True);
		Assert.That(none, Is.EqualTo(0f));
	}

	[Test]
	public void APayloadOfAnotherLayoutIsIgnored()
	{
		Assert.That(HordeRules.Unpack(new[] { 1, 1, 1, 150 }, out _, out _, out _, out _, out _), Is.False);
		Assert.That(HordeRules.Unpack(new[] { HordeRules.Marker }, out _, out _, out _, out _, out _), Is.False);
		Assert.That(HordeRules.Unpack(null, out _, out _, out _, out _, out _), Is.False);
		// Layout 2 (bits above the length byte differ).
		Assert.That(HordeRules.Unpack(new[] { 0x40000000 | (2 << 8) | 6, 1, 1, 150, 1, 50 }, out _, out _, out _, out _, out _), Is.False);
	}

	[Test]
	public void AnOldPayloadOfTheLayoutLeavesTheNewFieldsAtTheirDefaults()
	{
		int oldMarker = 0x40000000 | (1 << 8) | 4;
		Assert.That(HordeRules.Unpack(new[] { oldMarker, 1, 0, 200 }, out bool crystals, out bool storage, out float strength, out bool separate, out float perPlayer), Is.True);
		Assert.That(crystals, Is.True);
		Assert.That(storage, Is.False);
		Assert.That(strength, Is.EqualTo(2f).Within(0.001f));
		Assert.That(separate, Is.True);
		Assert.That(perPlayer, Is.EqualTo(HordeRules.DefaultPerPlayer));
		// The sixth field's host (separate colours, no per-player field).
		int sixMarker = 0x40000000 | (1 << 8) | 5;
		Assert.That(HordeRules.Unpack(new[] { sixMarker, 1, 0, 200, 0 }, out _, out _, out _, out separate, out perPlayer), Is.True);
		Assert.That(separate, Is.False);
		Assert.That(perPlayer, Is.EqualTo(HordeRules.DefaultPerPlayer));
	}

	[Test]
	public void ALongerPayloadOfTheLayoutIsReadAsFarAsKnown()
	{
		int newerMarker = 0x40000000 | (1 << 8) | 8;
		Assert.That(HordeRules.Unpack(new[] { newerMarker, 0, 1, 150, 0, 25, 7, 9 }, out _, out bool storage, out _, out bool separate, out float perPlayer), Is.True);
		Assert.That(storage, Is.True);
		Assert.That(separate, Is.False);
		Assert.That(perPlayer, Is.EqualTo(0.25f).Within(0.001f));
		// The sender says 9 fields but only 6 arrived: ignored.
		Assert.That(HordeRules.Unpack(new[] { newerMarker, 0, 1, 150, 0 }, out _, out _, out _, out _, out _), Is.False);
	}

	[Test]
	public void ValuesOutOfRangeAreClamped()
	{
		int[] payload = { HordeRules.Marker, 1, 1, 900, 1, 500 };
		Assert.That(HordeRules.Unpack(payload, out _, out _, out float strength, out _, out float perPlayer), Is.True);
		Assert.That(strength, Is.EqualTo(3f));
		Assert.That(perPlayer, Is.EqualTo(1f));
	}

	[Test]
	public void StrengthPerPlayerStepsThroughTheOfferedValues()
	{
		Assert.That(HordeRules.StepPerPlayer(0.5f, 1), Is.EqualTo(0.75f));
		Assert.That(HordeRules.StepPerPlayer(0.5f, -1), Is.EqualTo(0.25f));
		Assert.That(HordeRules.StepPerPlayer(1f, 1), Is.EqualTo(1f));
		Assert.That(HordeRules.StepPerPlayer(0f, -1), Is.EqualTo(0f));
		Assert.That(HordeRules.StepPerPlayer(0.6f, 1), Is.EqualTo(0.75f));
		Assert.That(HordeRules.StepPerPlayer(0.6f, -1), Is.EqualTo(0.5f));
		Assert.That(HordeRules.ClampPerPlayer(-1f), Is.EqualTo(0f));
		Assert.That(HordeRules.ClampPerPlayer(float.NaN), Is.EqualTo(HordeRules.DefaultPerPlayer));
	}
}
