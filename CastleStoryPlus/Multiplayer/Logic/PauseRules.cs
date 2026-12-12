namespace CastleStoryPlus.Multiplayer;

// The shared pause (SharedPause): the host decides, the clients follow. Pure.
internal static class PauseRules
{
	// A request to pause or resume reached the host: from the host's own player it is always taken, from another
	// player only when the host lets clients pause.
	internal static bool Accept(bool fromHost, bool clientsCanPause)
	{
		return fromHost || clientsCanPause;
	}

	// A client whose pause differs from the host's has to take the host's: true when it must change (to hostPaused).
	internal static bool ClientMustChange(bool hostPaused, bool clientPaused)
	{
		return hostPaused != clientPaused;
	}
}
