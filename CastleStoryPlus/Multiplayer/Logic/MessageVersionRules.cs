namespace CastleStoryPlus.Multiplayer;

// Which mod messages a player of a given release can read, as a pure function. A message reaching a player with no
// handler for its number makes the network layer throw the rest of the packet away, other messages with it, so the host
// sends a message only to a player whose release knows it. Releases before 0.11 had handlers for 200 to 216
// (ModMessages); 217 and 218 (the system log's bricktrons) came with 0.11; 219 to 223 (the shared pause, the match
// table, the host's settings, "Share my storage" and the heartbeat) come with 0.12. A player who never said its version
// is taken for the oldest release that can join (0.11): it is an older client, since every newer client says it with
// its heartbeat. Unit tests: CastleStoryPlus.UnitTests/Multiplayer.
internal static class MessageVersionRules
{
	// The release a player is taken for when its version is not known.
	internal const int UnknownMajor = 0;

	internal const int UnknownMinor = 11;

	// The first release that reads the message: (major, minor); false for a number that is not the mod's.
	internal static bool Since(short message, out int major, out int minor)
	{
		major = 0;
		minor = 0;
		if (message < ModMessageRange.First || message > ModMessageRange.Last)
		{
			return false;
		}
		minor = (message <= 216) ? 1 : (message <= 218) ? 11 : 12;
		return true;
	}

	// Whether a player with this version (null or unreadable: not known) can read the message.
	internal static bool Knows(string peerVersion, short message)
	{
		if (!Since(message, out int major, out int minor))
		{
			return false;
		}
		if (!VersionRules.TryRelease(peerVersion, out int peerMajor, out int peerMinor))
		{
			peerMajor = UnknownMajor;
			peerMinor = UnknownMinor;
		}
		return peerMajor > major || (peerMajor == major && peerMinor >= minor);
	}
}

// The mod's message numbers, shared by ModMessages and the rules (no Unity here).
internal static class ModMessageRange
{
	internal const short First = 200;

	internal const short Last = 223;
}
