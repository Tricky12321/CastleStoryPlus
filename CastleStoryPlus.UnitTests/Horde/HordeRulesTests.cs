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
		int[] payload = HordeRules.Pack(true, false, 1.5f, false);
		Assert.That(HordeRules.Unpack(payload, out bool crystals, out bool storage, out float strength, out bool separate), Is.True);
		Assert.That(crystals, Is.True);
		Assert.That(storage, Is.False);
		Assert.That(strength, Is.EqualTo(1.5f).Within(0.001f));
		Assert.That(separate, Is.False);
		Assert.That(HordeRules.Unpack(HordeRules.Pack(false, false, 1f, true), out _, out _, out _, out bool on), Is.True);
		Assert.That(on, Is.True);
	}

	[Test]
	public void APayloadOfAnotherLayoutIsIgnored()
	{
		Assert.That(HordeRules.Unpack(new[] { 1, 1, 1, 150 }, out _, out _, out _, out _), Is.False);
		Assert.That(HordeRules.Unpack(new[] { HordeRules.Marker }, out _, out _, out _, out _), Is.False);
		Assert.That(HordeRules.Unpack(null, out _, out _, out _, out _), Is.False);
		// Layout 2 (bits above the length byte differ).
		Assert.That(HordeRules.Unpack(new[] { 0x40000000 | (2 << 8) | 5, 1, 1, 150, 1 }, out _, out _, out _, out _), Is.False);
	}

	[Test]
	public void AnOldPayloadOfTheLayoutLeavesTheNewFieldAtItsDefault()
	{
		int oldMarker = 0x40000000 | (1 << 8) | 4;
		Assert.That(HordeRules.Unpack(new[] { oldMarker, 1, 0, 200 }, out bool crystals, out bool storage, out float strength, out bool separate), Is.True);
		Assert.That(crystals, Is.True);
		Assert.That(storage, Is.False);
		Assert.That(strength, Is.EqualTo(2f).Within(0.001f));
		Assert.That(separate, Is.True);
	}

	[Test]
	public void ALongerPayloadOfTheLayoutIsReadAsFarAsKnown()
	{
		int newerMarker = 0x40000000 | (1 << 8) | 7;
		Assert.That(HordeRules.Unpack(new[] { newerMarker, 0, 1, 150, 0, 7, 9 }, out _, out bool storage, out _, out bool separate), Is.True);
		Assert.That(storage, Is.True);
		Assert.That(separate, Is.False);
		// The sender says 7 fields but only 5 arrived: ignored.
		Assert.That(HordeRules.Unpack(new[] { newerMarker, 0, 1, 150, 0 }, out _, out _, out _, out _), Is.False);
	}

	[Test]
	public void ValuesOutOfRangeAreClamped()
	{
		int[] payload = { HordeRules.Marker, 1, 1, 900, 1 };
		Assert.That(HordeRules.Unpack(payload, out _, out _, out float strength, out _), Is.True);
		Assert.That(strength, Is.EqualTo(3f));
	}
}
