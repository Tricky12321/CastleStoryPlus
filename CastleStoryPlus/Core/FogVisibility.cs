using Brix.Game;
using Brix.Game.Components;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Core;

// Whether the local player sees a unit or object through the fog of war, for the mod's own effects drawn at it (a
// healer's ring, a floating text...): the game hides an object in the fog by turning its renderers off
// (LocalFactionVision.UpdateHostVisibility), but an effect the mod draws as an object of its own stays visible and
// gives the unit's place away.
// - Fog off (LocalFactionVision.AllVisible, a sandbox, the debug switch) or no vision on the object: seen.
// - Host and single player: the game's own rule for the local faction (owned, allied, a unit of the faction or an
//   ally sees it, always visible...).
// - Client: the game's rule answers yes for the local faction whatever it sees, so it cannot be asked; the host
//   hides an object the client's faction cannot see (the network's observers) and the object is not active then.
internal static class FogVisibility
{
	internal static bool SeenLocally(Component thing)
	{
		if (thing == null || !thing.gameObject.activeInHierarchy)
		{
			return false;
		}
		if (!LocalFactionVision.IsEnabled())
		{
			return true;
		}
		LocalFactionVision vision = thing.GetComponent<LocalFactionVision>();
		if (vision == null)
		{
			return true;
		}
		User local = User.LocalUser;
		if (local == null || local.faction == null || !NetworkServer.active)
		{
			return true;
		}
		return vision.IsVisibleForFaction(local.faction);
	}

	// Whether the thing belongs to the local player's faction or an allied one, for marks the mod shows only for the
	// player's own side (a blueprint's priority ring, a task nobody can reach...). No local player: yes.
	internal static bool OwnOrAllied(GameObject thing)
	{
		return OwnOrAllied((thing != null) ? Faction.GetFaction(thing) : null);
	}

	internal static bool OwnOrAllied(Faction faction)
	{
		User local = User.LocalUser;
		if (local == null || local.faction == null)
		{
			return true;
		}
		return faction != null && Affiliation.IsAllied(local.faction, faction);
	}
}
