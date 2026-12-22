namespace CastleStoryPlus.Multiplayer;

// Which mod messages another player can read, as a pure function. A message reaching a player with no handler for its
// number makes the network layer throw the rest of the packet away, other messages with it, so a message is sent only to
// a player that has a handler for it. Every release registers handlers for 200 up to its own last message number
// (ModMessages): 0.10.0 up to 215, 0.11.0 to 0.11.2 up to 216, 0.11.4 and 0.11.5 up to 218, 0.12.0 up to 225, this release up to
// ModMessageRange.Last. A player says its last number (PeerMessages: message 224 from a client, a field of message 207
// from the host); a player that said nothing is an older one and is taken for KnownLast (the messages it may lack, 217
// and 218, are only ever sent as the answer to a request from a release that has them). Unit tests:
// CastleStoryPlus.UnitTests/Multiplayer.
internal static class MessageVersionRules
{
	// The last message number of the releases that do not say theirs (0.11.4, 0.11.5: the system log's 217 and 218).
	internal const short KnownLast = 218;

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
}

// The mod's message numbers, shared by ModMessages and the rules (no Unity here).
internal static class ModMessageRange
{
	internal const short First = 200;

	internal const short Last = 226;
}
