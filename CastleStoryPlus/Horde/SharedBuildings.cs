using System.Collections.Generic;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Network;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine.Networking;

namespace CastleStoryPlus.Horde;

// Shared buildings between allies (the host's HordeSettings.CurrentSharedBuildings, the same on every machine). With
// separate colours every player is a faction of their own, and the game sends a blueprint to its own faction only
// (Blueprint.OnRebuildObservers), then shows it only to that faction (BuildGoalProvider.ToggleMaterialVisibility): the
// host, being the server, had every blueprint, the other players saw an ally's building only as its blocks appeared.
// With the setting on, an allied player's blueprints reach every ally and are drawn as their own. Crystals, bricktrons
// and their orders stay each player's own. Off: nothing here does anything.
internal static class SharedBuildings
{
	internal static bool Active => HordeSettings.CurrentSharedBuildings;

	// Whether the viewer's faction sees what owner's faction builds.
	internal static bool Sees(Faction viewer, Faction owner)
	{
		if (!Active || viewer == null || owner == null)
		{
			return false;
		}
		bool players = IsPlayer(viewer) && IsPlayer(owner);
		return SharedBuildingRules.Sees(true, viewer == owner, players, players && Affiliation.IsAllied(viewer, owner));
	}

	internal static bool IsPlayer(Faction faction)
	{
		return faction != Faction.DefaultNeutral && !faction.isAI && !faction.IsSpectator;
	}

	// The host adds the connections of the allied players to an object's observers (who the server sends it to).
	internal static void AddAllies(Faction owner, HashSet<NetworkConnection> observers)
	{
		if (!Active || owner == null || observers == null || UNetManager.instance == null || UNetManager.instance.UserList == null)
		{
			return;
		}
		foreach (User user in UNetManager.instance.UserList)
		{
			if (user != null && user.connectionToClient != null && Sees(user.faction, owner))
			{
				observers.Add(user.connectionToClient);
			}
		}
	}
}

[Feature(Features.SharedBuildings, Features.SharedBuildingsInfo)]
[HarmonyPatch(typeof(Blueprint), nameof(Blueprint.OnRebuildObservers))]
internal static class SharedBuildingsObserversPatch
{
	private static void Postfix(Blueprint __instance, HashSet<NetworkConnection> observers)
	{
		SharedBuildings.AddAllies(__instance.faction, observers);
	}
}

// The game hides a blueprint of another faction (its renderers off) whenever its material changes or its project is
// selected; an ally's is shown the way one's own is.
[Feature(Features.SharedBuildings, Features.SharedBuildingsInfo)]
[HarmonyPatch(typeof(BuildGoalProvider), nameof(BuildGoalProvider.ToggleMaterialVisibility))]
internal static class SharedBuildingsShowPatch
{
	private static void Postfix(BuildGoal goal, bool value)
	{
		User local = User.LocalUser;
		if (!SharedBuildings.Active || goal == null || local == null || goal.faction == local.faction || !SharedBuildings.Sees(local.faction, goal.faction))
		{
			return;
		}
		StateRenderer renderer = goal.GetComponent<StateRenderer>();
		Blueprint blueprint = goal.Blueprint;
		if (renderer != null && blueprint != null && blueprint.recepteur != null)
		{
			renderer.Show(SharedBuildingRules.ShowBlueprint(true, false, !blueprint.recepteur.IsEmpty(), value));
		}
	}
}
