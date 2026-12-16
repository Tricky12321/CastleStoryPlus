namespace CastleStoryPlus.Horde;

// Whether one faction's bricktrons may use stock (stockpiles, weapon racks) another faction owns, as a pure function
// (no Unity, no game): SharedStorage reads the factions and calls this. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class SharedStorageRules
{
	// enabled: the host's "shared storage" setting. sameFaction: the owner is the user's own faction (vanilla already
	// allows it). ownerIsPlayer: the owner is a player's faction, not the neutral or an enemy (AI) one, whose goods stay
	// out of reach even if some rule calls them friendly. allied: the game's own relation between the two is Allied.
	// ownerOptedOut: the owner turned "Share my storage" off in the game, so its stock is kept to itself.
	internal static bool Shares(bool enabled, bool sameFaction, bool ownerIsPlayer, bool allied, bool ownerOptedOut)
	{
		return enabled && !sameFaction && ownerIsPlayer && allied && !ownerOptedOut;
	}

	// Whether an ally's stockpile at straightDistance blocks from the worker is close enough to use (range 0: any).
	internal static bool InReach(float straightDistance, float range)
	{
		return range <= 0f || straightDistance <= range;
	}
}
