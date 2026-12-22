using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CastleStoryPlus.Multiplayer;

// One setting as it travels: its place in the config file and its value in the file's own text form.
internal struct SettingValue
{
	public string Section;

	public string Key;

	public string Value;

	public SettingValue(string section, string key, string value)
	{
		Section = section;
		Key = key;
		Value = value;
	}
}

// The host's settings as bytes, and the bytes cut into messages small enough for one network packet each (pure; no
// Unity, no BepInEx). Layout: a version byte, the number of sections, then for each section its name, the number of
// values and each value's key and text. A table of another version, or bytes that do not read to the end, are refused
// whole (Unpack false), never read as other settings. Unit tests: CastleStoryPlus.UnitTests/Multiplayer.
internal static class SettingsPacket
{
	internal const byte Version = 1;

	// The bytes of one message: well under a packet (about 1400), with room for the message's own fields.
	internal const int ChunkBytes = 1000;

	// More than any table of the mod (about 600 values in 12 KB); bounds what a broken message can make this player hold.
	internal const int MaxChunks = 200;

	private const int MaxValues = 20000;

	internal static byte[] Pack(IEnumerable<SettingValue> values)
	{
		// Section by section, in the order the sections first appear, so a section's name travels once.
		List<string> order = new List<string>();
		Dictionary<string, List<SettingValue>> bySection = new Dictionary<string, List<SettingValue>>(StringComparer.Ordinal);
		foreach (SettingValue value in values)
		{
			string section = value.Section ?? string.Empty;
			if (!bySection.TryGetValue(section, out List<SettingValue> list))
			{
				list = new List<SettingValue>();
				bySection[section] = list;
				order.Add(section);
			}
			list.Add(value);
		}
		using (MemoryStream stream = new MemoryStream())
		using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
		{
			writer.Write(Version);
			writer.Write(order.Count);
			foreach (string section in order)
			{
				List<SettingValue> list = bySection[section];
				writer.Write(section);
				writer.Write(list.Count);
				foreach (SettingValue value in list)
				{
					writer.Write(value.Key ?? string.Empty);
					writer.Write(value.Value ?? string.Empty);
				}
			}
			writer.Flush();
			return stream.ToArray();
		}
	}

	internal static bool Unpack(byte[] bytes, out List<SettingValue> values)
	{
		values = new List<SettingValue>();
		if (bytes == null || bytes.Length == 0)
		{
			return false;
		}
		try
		{
			using (MemoryStream stream = new MemoryStream(bytes))
			using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
			{
				if (reader.ReadByte() != Version)
				{
					return false;
				}
				int sections = reader.ReadInt32();
				if (sections < 0 || sections > MaxValues)
				{
					return false;
				}
				for (int s = 0; s < sections; s++)
				{
					string section = reader.ReadString();
					int count = reader.ReadInt32();
					if (count < 0 || values.Count + count > MaxValues)
					{
						values.Clear();
						return false;
					}
					for (int i = 0; i < count; i++)
					{
						string key = reader.ReadString();
						values.Add(new SettingValue(section, key, reader.ReadString()));
					}
				}
				if (stream.Position != stream.Length)
				{
					values.Clear();
					return false;
				}
				return true;
			}
		}
		catch (Exception)
		{
			// Cut short or not this layout (EndOfStream, a string length past the end).
			values.Clear();
			return false;
		}
	}

	// The bytes in pieces of chunkBytes at most (the last one shorter); no bytes: one empty piece.
	internal static List<byte[]> Split(byte[] bytes, int chunkBytes = ChunkBytes)
	{
		List<byte[]> chunks = new List<byte[]>();
		bytes = bytes ?? new byte[0];
		chunkBytes = Math.Max(1, chunkBytes);
		for (int at = 0; at < bytes.Length; at += chunkBytes)
		{
			byte[] chunk = new byte[Math.Min(chunkBytes, bytes.Length - at)];
			Buffer.BlockCopy(bytes, at, chunk, 0, chunk.Length);
			chunks.Add(chunk);
		}
		if (chunks.Count == 0)
		{
			chunks.Add(new byte[0]);
		}
		return chunks;
	}
}

// Puts the pieces of one table together again. Each piece says which table it is of (its revision), its place and how
// many there are; a piece of another revision starts afresh (the host sent a newer table before the last one was
// whole), so pieces of two tables never mix. Pieces may come in any order and twice.
internal sealed class SettingsAssembler
{
	private uint _revision;

	private byte[][] _chunks;

	private int _have;

	// Takes a piece; true once the table is whole (bytes: all of it, in order), and the assembler is empty again.
	internal bool Add(uint revision, int index, int count, byte[] chunk, out byte[] bytes)
	{
		bytes = null;
		if (count < 1 || count > SettingsPacket.MaxChunks || index < 0 || index >= count || chunk == null)
		{
			return false;
		}
		if (_chunks == null || revision != _revision || count != _chunks.Length)
		{
			_revision = revision;
			_chunks = new byte[count][];
			_have = 0;
		}
		if (_chunks[index] == null)
		{
			_have++;
		}
		_chunks[index] = chunk;
		if (_have < count)
		{
			return false;
		}
		int length = 0;
		foreach (byte[] part in _chunks)
		{
			length += part.Length;
		}
		bytes = new byte[length];
		int at = 0;
		foreach (byte[] part in _chunks)
		{
			Buffer.BlockCopy(part, 0, bytes, at, part.Length);
			at += part.Length;
		}
		Reset();
		return true;
	}

	internal void Reset()
	{
		_chunks = null;
		_have = 0;
	}

	// A table has begun to come and is not whole yet.
	internal bool Waiting => _chunks != null;
}

// When a client asks the host for its settings again (HostSettings): a piece of the table can be lost (the host's send
// queue was full), and the host sends a table once per request or change. Pure.
internal static class SettingsRetry
{
	// Seconds without a whole table (or without a new piece of one) before the client asks again.
	internal const float Seconds = 10f;

	// How often a client asks again on one connection (a host whose tables cannot be read is not asked forever).
	internal const int MaxRetries = 6;

	// haveTable: the client plays by a table of the host's; waiting: a newer table has begun to come; sinceAsked and
	// sinceLastPiece: seconds since the client last asked and since the last piece came; retries: asked again so far.
	internal static bool AskAgain(bool haveTable, bool waiting, float sinceAsked, float sinceLastPiece, int retries)
	{
		if (retries >= MaxRetries || sinceAsked < Seconds)
		{
			return false;
		}
		if (waiting)
		{
			return sinceLastPiece >= Seconds;
		}
		return !haveTable;
	}
}
