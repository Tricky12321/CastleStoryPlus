using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Horde;

// Whether a player sees (and later works on) an allied player's blueprints, as a pure function (no Unity, no game):
// SharedBuildings reads the factions and calls this. Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class SharedBuildingRules
{
	// enabled: the host's "shared buildings" setting. sameFaction: the blueprint is the viewer's own (the game shows it
	// anyway). bothPlayers: the viewer and the owner are players' factions, not the neutral or an AI one. allied: the
	// game's relation between the two is Allied.
	internal static bool Sees(bool enabled, bool sameFaction, bool bothPlayers, bool allied)
	{
		return enabled && !sameFaction && bothPlayers && allied;
	}

	// The game shows a blueprint while it holds material or its project shows its goals (BuildGoalProvider); an ally's the
	// same way when it is shared.
	internal static bool ShowBlueprint(bool shared, bool own, bool holdsMaterial, bool goalsVisible)
	{
		return (own || shared) && (holdsMaterial || goalsVisible);
	}

	// The factions a pylon link of own's connects to (SharedPylons): its own first, then, with the setting on, every
	// allied player's faction (the same ones that see its blueprints). Off or no ally: its own only.
	internal static void LinkFactions<T>(bool enabled, T own, IList<T> all, Func<T, bool> isPlayer, Func<T, T, bool> allied, List<T> into) where T : class
	{
		into.Clear();
		into.Add(own);
		if (!enabled || all == null)
		{
			return;
		}
		for (int i = 0; i < all.Count; i++)
		{
			T other = all[i];
			if (other == null || other == own)
			{
				continue;
			}
			bool players = isPlayer(own) && isPlayer(other);
			if (Sees(true, false, players, players && allied(own, other)))
			{
				into.Add(other);
			}
		}
	}
}
