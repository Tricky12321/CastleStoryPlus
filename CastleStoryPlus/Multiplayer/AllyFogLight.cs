using System.Collections.Generic;
using Brix.Game;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Multiplayer;

// In the fog of war the game lights the ground around everything of the player's side that sees (bricktrons, and the
// lantern wards that are there for it: 20 blocks, 40 when linked): FogOfWarRenderer keeps a list of those and draws
// a lit circle around each (#306). It decides whether a thing is of the player's side only twice: when the thing
// appears (LocalFactionVision.OnRequested) and when its faction changes (AffiliationComponent.AnyObjectChangedFaction),
// and never again.
// - On a client a thing the host spawns appears before its faction has arrived (the pool hands it out first, neutral
//   or with the faction it last had), and the faction is then set without the signal (AffiliationComponent's
//   PreStartClient sets the field directly). Such a lantern was never put in the list, so it lit the fog for the host
//   (where the faction is set with the signal) but not in the teammates' games.
// - A relation that changes later (a saved faction given its team after loading, SavedTeams) was not looked at again.
// - The renderer takes the player's faction once, a tenth of a second after the level is ready.
// Twice a second the list is now made to match the game's own rule: every seeing thing whose faction is the player's
// or allied to it is in, everything else out. Only what the local player sees is changed, on the host and the clients.
[Feature(Features.AllyFogLight, Features.AllyFogLightInfo)]
[HarmonyPatch(typeof(FogOfWarRenderer), "Update")]
internal static class AllyFogLight
{
	private const float Interval = 0.5f;

	private static float _next;

	private static readonly List<LocalFactionVision> Gone = new List<LocalFactionVision>();

	private static void Postfix(FogOfWarRenderer __instance)
	{
		float now = Time.unscaledTime;
		if (now < _next)
		{
			return;
		}
		_next = now + Interval;
		Refresh(__instance);
	}

	// Whether the renderer should light the ground around the thing: it sees, and it is the player's side.
	internal static bool Lights(Faction mine, LocalFactionVision vision)
	{
		return vision != null && vision.LineOfSightRange > 0 && mine != null && mine.IsAlliedTo(vision.gameObject);
	}

	internal static void Refresh(FogOfWarRenderer renderer)
	{
		if (renderer == null || UIGameObserver.fogObjects == null)
		{
			return;
		}
		// The local player's faction first: the game takes Faction.DefaultAllied once when the level is ready, which on
		// a client can still be null then (the very case this is for).
		User local = User.LocalUser;
		if (local != null && local.faction != null && renderer.faction != local.faction)
		{
			renderer.faction = local.faction;
		}
		if (renderer.faction == null)
		{
			return;
		}
		Faction mine = renderer.faction;
		HashSet<LocalFactionVision> all = renderer._allVisions;
		HashSet<LocalFactionVision> existing = UIGameObserver.fogObjects.CheckCreated();
		foreach (LocalFactionVision vision in existing)
		{
			if (Lights(mine, vision))
			{
				all.Add(vision);
			}
		}
		Gone.Clear();
		foreach (LocalFactionVision vision in all)
		{
			if (vision == null || !existing.Contains(vision) || !Lights(mine, vision))
			{
				Gone.Add(vision);
			}
		}
		foreach (LocalFactionVision vision in Gone)
		{
			all.Remove(vision);
		}
		Gone.Clear();
		renderer.allVisionCount = all.Count;
	}
}
