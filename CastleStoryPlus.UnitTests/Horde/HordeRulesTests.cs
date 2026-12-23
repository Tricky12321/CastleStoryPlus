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
		int[] payload = HordeRules.Pack(true, false, 1.5f, false, 0.75f, new[] { 3, 1 });
		Assert.That(HordeRules.Unpack(payload, out bool crystals, out bool storage, out float strength, out bool separate, out float perPlayer, out int[] optedOut), Is.True);
		Assert.That(crystals, Is.True);
		Assert.That(storage, Is.False);
		Assert.That(strength, Is.EqualTo(1.5f).Within(0.001f));
		Assert.That(separate, Is.False);
		Assert.That(perPlayer, Is.EqualTo(0.75f).Within(0.001f));
		Assert.That(optedOut, Is.EqualTo(new[] { 1, 3 }));
		Assert.That(HordeRules.Unpack(HordeRules.Pack(false, false, 1f, true, 0f, null), out _, out _, out _, out bool on, out float none, out _), Is.True);
		Assert.That(on, Is.True);
		Assert.That(none, Is.EqualTo(0f));
	}

	[Test]
	public void APayloadOfAnotherLayoutIsIgnored()
	{
		Assert.That(HordeRules.Unpack(new[] { 1, 1, 1, 150 }, out _, out _, out _, out _, out _, out _), Is.False);
		Assert.That(HordeRules.Unpack(new[] { HordeRules.Marker }, out _, out _, out _, out _, out _, out _), Is.False);
		Assert.That(HordeRules.Unpack(null, out _, out _, out _, out _, out _, out _), Is.False);
		// Layout 2 (bits above the length byte differ).
		Assert.That(HordeRules.Unpack(new[] { 0x40000000 | (2 << 8) | 6, 1, 1, 150, 1, 50 }, out _, out _, out _, out _, out _, out _), Is.False);
	}

	[Test]
	public void AnOldPayloadOfTheLayoutLeavesTheNewFieldsAtTheirDefaults()
	{
		int oldMarker = 0x40000000 | (1 << 8) | 4;
		Assert.That(HordeRules.Unpack(new[] { oldMarker, 1, 0, 200 }, out bool crystals, out bool storage, out float strength, out bool separate, out float perPlayer, out int[] optedOut), Is.True);
		Assert.That(crystals, Is.True);
		Assert.That(storage, Is.False);
		Assert.That(strength, Is.EqualTo(2f).Within(0.001f));
		Assert.That(separate, Is.True);
		Assert.That(perPlayer, Is.EqualTo(HordeRules.DefaultPerPlayer));
		Assert.That(optedOut, Is.Empty);
		// The sixth field's host (separate colours, no per-player field).
		int sixMarker = 0x40000000 | (1 << 8) | 5;
		Assert.That(HordeRules.Unpack(new[] { sixMarker, 1, 0, 200, 0 }, out _, out _, out _, out separate, out perPlayer, out optedOut), Is.True);
		Assert.That(separate, Is.False);
		Assert.That(perPlayer, Is.EqualTo(HordeRules.DefaultPerPlayer));
		Assert.That(optedOut, Is.Empty);
	}

	[Test]
	public void ALongerPayloadOfTheLayoutIsReadAsFarAsKnown()
	{
		// Two opted-out factions (4 and 6), then a field this version does not know.
		int newerMarker = 0x40000000 | (1 << 8) | 10;
		Assert.That(HordeRules.Unpack(new[] { newerMarker, 0, 1, 150, 0, 25, 2, 4, 6, 99 }, out _, out bool storage, out _, out bool separate, out float perPlayer, out int[] optedOut), Is.True);
		Assert.That(storage, Is.True);
		Assert.That(separate, Is.False);
		Assert.That(perPlayer, Is.EqualTo(0.25f).Within(0.001f));
		Assert.That(optedOut, Is.EqualTo(new[] { 4, 6 }));
		// The sender says 11 fields but only 6 arrived: ignored.
		Assert.That(HordeRules.Unpack(new[] { newerMarker, 0, 1, 150, 0 }, out _, out _, out _, out _, out _, out _), Is.False);
	}

	[Test]
	public void TheListOfOptedOutFactionsIsBoundedAndSorted()
	{
		int[] payload = HordeRules.Pack(false, true, 1f, true, 0.5f, new[] { 9, 2, 2, -1, 5 });
		Assert.That(payload[0] & 0xFF, Is.EqualTo(payload.Length));
		Assert.That(HordeRules.Unpack(payload, out _, out _, out _, out _, out _, out int[] ids), Is.True);
		Assert.That(ids, Is.EqualTo(new[] { 2, 5, 9 }));
		// Nobody opted out: the field is there, empty.
		Assert.That(HordeRules.Unpack(HordeRules.Pack(false, true, 1f, true, 0.5f, new int[0]), out _, out _, out _, out _, out _, out ids), Is.True);
		Assert.That(ids, Is.Empty);
		// More ids than a game has factions are cut off.
		int[] many = new int[40];
		for (int i = 0; i < many.Length; i++)
		{
			many[i] = i;
		}
		Assert.That(HordeRules.Unpack(HordeRules.Pack(false, true, 1f, true, 0.5f, many), out _, out _, out _, out _, out _, out ids), Is.True);
		Assert.That(ids.Length, Is.EqualTo(HordeRules.MostOptedOut));
		// A sender that claims more ids than it sent is read as far as it sent.
		int claimMarker = 0x40000000 | (1 << 8) | 8;
		Assert.That(HordeRules.Unpack(new[] { claimMarker, 0, 1, 150, 0, 25, 5, 3 }, out _, out _, out _, out _, out _, out ids), Is.True);
		Assert.That(ids, Is.EqualTo(new[] { 3 }));
	}

	[Test]
	public void ValuesOutOfRangeAreClamped()
	{
		int[] payload = { HordeRules.Marker, 1, 1, 900, 1, 500 };
		Assert.That(HordeRules.Unpack(payload, out _, out _, out float strength, out _, out float perPlayer, out _), Is.True);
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

	[Test]
	public void TheArmySizeTravelsInFreeBitsOfTheSwitchField()
	{
		int[] payload = HordeRules.Pack(false, true, 1f, false, 0f, null, true, 3);
		Assert.That(HordeRules.Unpack(payload, out _, out bool storage, out _, out _, out _, out _, out bool buildings, out int armySize), Is.True);
		Assert.That(storage, Is.True);
		Assert.That(buildings, Is.True);
		Assert.That(armySize, Is.EqualTo(3));
		// An older client reads the switches only (bits 0 and 1).
		Assert.That(payload[2] & 1, Is.EqualTo(1));
		Assert.That(payload[2] & 2, Is.EqualTo(2));
		Assert.That(HordeRules.Unpack(HordeRules.Pack(false, false, 1f, false, 0f, null, false, 2), out _, out bool none, out _, out _, out _, out _, out bool noBuildings, out int two), Is.True);
		Assert.That(none, Is.False);
		Assert.That(noBuildings, Is.False);
		Assert.That(two, Is.EqualTo(2));
	}

	[Test]
	public void AnOlderHostSendsNoArmySize()
	{
		int[] payload = HordeRules.Pack(true, true, 1f, false, 0f, null, true);
		Assert.That(HordeRules.Unpack(payload, out _, out _, out _, out _, out _, out _, out _, out int armySize), Is.True);
		Assert.That(armySize, Is.EqualTo(1));
		Assert.That(HordeRules.ClampArmySize(0), Is.EqualTo(1));
		Assert.That(HordeRules.ClampArmySize(7), Is.EqualTo(3));
	}
}
