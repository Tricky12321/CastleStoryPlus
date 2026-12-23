namespace CastleStoryPlus.Multiplayer;

// Which mod messages another player can read, as a pure function. A message reaching a player with no handler for its
// number makes the network layer throw the rest of the packet away, other messages with it, so a message is sent only to
// a player that has a handler for it. Every release registers handlers for 200 up to its own last message number
// (ModMessages): 0.10.x up to 215, 0.11.0 to 0.11.3 up to 216, 0.11.4 and 0.11.5 up to 218, 0.12.0 up to 225, 0.12.1 and 0.12.2 up to 226, this release up to
// ModMessageRange.Last. A player says its last number (PeerMessages: message 224 from a client, a field of message 207
// from the host).
// - A client that said nothing is an older one and is taken for KnownLast (the messages it may lack, 217 and 218, are
//   only ever sent as the answer to a request from a release that has them).
// - A host is judged by its message 207: one that sent none (vanilla, or before its first 207 reached this player) reads
//   none of the mod's messages; one that sent its edition and version but no last number is an older release, whose last
//   number follows from its version (HostLast). Unit tests: CastleStoryPlus.UnitTests/Multiplayer.
internal static class MessageVersionRules
{
	// The last message number of the releases that do not say theirs (0.11.4, 0.11.5: the system log's 217 and 218).
	internal const short KnownLast = 218;

	// The lowest last number of a release that sends its edition (0.10.x).
	internal const short OldestLast = 215;

	// Whether the number is one of the mod's messages.
	internal static bool IsMods(short message)
	{
		return message >= ModMessageRange.First && message <= ModMessageRange.Last;
	}

	// Whether a player whose last message number is peerLast (0 or less: not said) can read the message.
	internal static bool Knows(int peerLast, short message)
	{
		if (!IsMods(message))
		{
			return false;
		}
		int last = (peerLast >= ModMessageRange.First) ? peerLast : KnownLast;
		return message <= last;
	}

	// A client: whether its host can read the message. heardHost: the host's message 207 with its edition reached this
	// player (false for a vanilla host, a host before 0.10.0 and before the first 207); hostLast: the last number the
	// host said or HostLast made of its version.
	internal static bool HostKnows(bool heardHost, int hostLast, short message)
	{
		return heardHost && IsMods(message) && message <= hostLast;
	}

	// The last message number of a host from its message 207: the number it said, else the one of its release (a host
	// that sent its edition but no number is 0.10.0 to 0.11.5).
	internal static int HostLast(string hostVersion, int said)
	{
		if (said >= ModMessageRange.First)
		{
			return said;
		}
		if (!VersionRules.TryRelease(hostVersion, out int major, out int minor) || major != 0 || minor < 11)
		{
			// 0.10.x, and anything that cannot be read: the lowest of the releases that say their edition.
			return OldestLast;
		}
		if (minor > 11)
		{
			// A later release always says its number; one that did not is read as the last that did not.
			return KnownLast;
		}
		return (VersionRules.Patch(hostVersion) <= 3) ? 216 : KnownLast;
	}
}

// The mod's message numbers, shared by ModMessages and the rules (no Unity here).
internal static class ModMessageRange
{
	internal const short First = 200;

	internal const short Last = 227;
}
