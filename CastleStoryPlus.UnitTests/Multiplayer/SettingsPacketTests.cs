using System.Collections.Generic;
using System.Linq;
using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class SettingsPacketTests
{
	private static List<SettingValue> Sample()
	{
		return new List<SettingValue>
		{
			new SettingValue("Economy", "EnergyMultiplier", "2.5"),
			new SettingValue("Features", "Metallurgy", "false"),
			new SettingValue("Economy", "Other", string.Empty),
			new SettingValue("MixedStockpiles", "NeverMix", "Iron, Grüße; \"x\"\n=")
		};
	}

	private static string Key(SettingValue value)
	{
		return value.Section + "|" + value.Key + "|" + value.Value;
	}

	[Test]
	public void WhatIsPackedComesBackTheSame()
	{
		Assert.That(SettingsPacket.Unpack(SettingsPacket.Pack(Sample()), out List<SettingValue> back), Is.True);
		Assert.That(back.Select(Key), Is.EquivalentTo(Sample().Select(Key)));
	}

	[Test]
	public void AnEmptyTableIsATable()
	{
		Assert.That(SettingsPacket.Unpack(SettingsPacket.Pack(new List<SettingValue>()), out List<SettingValue> back), Is.True);
		Assert.That(back, Is.Empty);
	}

	[Test]
	public void ASectionsNameTravelsOnce()
	{
		List<SettingValue> many = new List<SettingValue>();
		for (int i = 0; i < 50; i++)
		{
			many.Add(new SettingValue("AVeryLongSectionNameIndeed", "K" + i, "1"));
		}
		Assert.That(SettingsPacket.Pack(many).Length, Is.LessThan(50 * 10));
	}

	[Test]
	public void BrokenBytesAreRefusedWhole()
	{
		byte[] bytes = SettingsPacket.Pack(Sample());
		Assert.That(SettingsPacket.Unpack(null, out List<SettingValue> none), Is.False);
		Assert.That(none, Is.Empty);
		Assert.That(SettingsPacket.Unpack(new byte[0], out _), Is.False);
		// Cut short.
		Assert.That(SettingsPacket.Unpack(bytes.Take(bytes.Length - 3).ToArray(), out List<SettingValue> cut), Is.False);
		Assert.That(cut, Is.Empty);
		// Bytes after the end.
		Assert.That(SettingsPacket.Unpack(bytes.Concat(new byte[] { 1 }).ToArray(), out _), Is.False);
		// Another version of the layout.
		byte[] other = (byte[])bytes.Clone();
		other[0] = (byte)(SettingsPacket.Version + 1);
		Assert.That(SettingsPacket.Unpack(other, out _), Is.False);
		// A count far past what is there.
		Assert.That(SettingsPacket.Unpack(new byte[] { SettingsPacket.Version, 255, 255, 255, 127 }, out _), Is.False);
	}

	[TestCase(0, 10, 1)]
	[TestCase(1, 10, 1)]
	[TestCase(10, 10, 1)]
	[TestCase(11, 10, 2)]
	[TestCase(2500, 1000, 3)]
	public void SplitCutsIntoPiecesOfTheSizeAtMost(int length, int chunk, int pieces)
	{
		byte[] bytes = Enumerable.Range(0, length).Select((int i) => (byte)i).ToArray();
		List<byte[]> chunks = SettingsPacket.Split(bytes, chunk);
		Assert.That(chunks.Count, Is.EqualTo(pieces));
		Assert.That(chunks.All((byte[] c) => c.Length <= chunk), Is.True);
		Assert.That(chunks.SelectMany((byte[] c) => c).ToArray(), Is.EqualTo(bytes));
	}

	[Test]
	public void ATableOfTheModsSizeGoesThroughPiecesInAnyOrder()
	{
		List<SettingValue> table = new List<SettingValue>();
		for (int i = 0; i < 600; i++)
		{
			table.Add(new SettingValue("Section" + (i / 8), "SomeSettingKey" + i, (i * 0.25f).ToString(System.Globalization.CultureInfo.InvariantCulture)));
		}
		List<byte[]> chunks = SettingsPacket.Split(SettingsPacket.Pack(table));
		Assert.That(chunks.Count, Is.GreaterThan(1).And.LessThan(SettingsPacket.MaxChunks));
		SettingsAssembler assembler = new SettingsAssembler();
		byte[] whole = null;
		// Last piece first, one piece twice.
		List<int> order = Enumerable.Range(0, chunks.Count).Reverse().ToList();
		order.Insert(1, order[0]);
		for (int n = 0; n < order.Count; n++)
		{
			bool done = assembler.Add(7, order[n], chunks.Count, chunks[order[n]], out whole);
			Assert.That(done, Is.EqualTo(n == order.Count - 1));
		}
		Assert.That(SettingsPacket.Unpack(whole, out List<SettingValue> back), Is.True);
		Assert.That(back.Select(Key), Is.EqualTo(table.Select(Key)));
	}

	[Test]
	public void PiecesOfANewerTableStartAfresh()
	{
		byte[] a = { 1, 2 };
		byte[] b = { 3, 4 };
		SettingsAssembler assembler = new SettingsAssembler();
		Assert.That(assembler.Add(1, 0, 2, a, out _), Is.False);
		// The host sent a newer table before the first was whole: its second piece does not finish the old one.
		Assert.That(assembler.Add(2, 1, 2, b, out _), Is.False);
		Assert.That(assembler.Add(2, 0, 2, b, out byte[] whole), Is.True);
		Assert.That(whole, Is.EqualTo(new byte[] { 3, 4, 3, 4 }));
		// Whole and handed out: the next table starts empty.
		Assert.That(assembler.Add(2, 1, 2, a, out _), Is.False);
	}

	[TestCase(0, 0)]
	[TestCase(-1, 2)]
	[TestCase(2, 2)]
	[TestCase(0, 100000)]
	public void PiecesThatCannotBeAreIgnored(int index, int count)
	{
		Assert.That(new SettingsAssembler().Add(1, index, count, new byte[1], out byte[] whole), Is.False);
		Assert.That(whole, Is.Null);
		Assert.That(new SettingsAssembler().Add(1, 0, 1, null, out _), Is.False);
	}
}
