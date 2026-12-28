using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Brix.Game;
using Brix.Game.Components.Wards;
using CastleStoryPlus.Core;
using HarmonyLib;

namespace CastleStoryPlus.Horde;

// Pylon power between allies (issue #304), part of the host's "shared buildings" setting. A pylon powers a building
// (a ward, a workshop) by linking to it (WardLink): the link searches for a powered output near a building and for
// unpowered inputs near a pylon only among its own faction's objects (TrackingRegistry.GetCollisions with
// faction.AsList). With separate colours every player is a faction of their own, so a team's pylons only powered the
// buildings of the player who placed them. With the setting on, the search also takes the allied players' links, so a
// pylon powers the whole team's buildings and a building takes power from any teammate's pylon. Off, single player and
// the game's co-op presets (all players in one faction): the faction's own list, as the game.
// The links are made on the host only (FindAndTryTo... check NetworkServer.active); the parent is a SyncVar, so the
// clients get the powered state with it. The placement preview runs on each machine with the same replicated setting.
internal static class SharedPylons
{
	// Reused: the tracking request reads the factions once, when its enumerator is made, so nothing holds on to it.
	private static readonly List<Faction> Factions = new List<Faction>(8);

	// Made once: the placement preview asks every frame.
	private static readonly Func<Faction, bool> IsPlayer = SharedBuildings.IsPlayer;

	private static readonly Func<Faction, Faction, bool> IsAllied = Affiliation.IsAllied;

	// The factions whose links a link of faction's may connect to: its own, plus the allied players' when shared.
	internal static List<Faction> LinkFactions(Faction faction)
	{
		if (faction == null || !SharedBuildings.Active)
		{
			return faction?.AsList;
		}
		SharedBuildingRules.LinkFactions(true, faction, Faction.GetAllFactions(), IsPlayer, IsAllied, Factions);
		return (Factions.Count == 1) ? faction.AsList : Factions;
	}

	// Swaps the read of faction.AsList for LinkFactions(faction): the same stack shape (a Faction in, a list out).
	internal static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions, string where)
	{
		MethodInfo asList = AccessTools.PropertyGetter(typeof(Faction), nameof(Faction.AsList));
		MethodInfo linkFactions = AccessTools.Method(typeof(SharedPylons), nameof(LinkFactions));
		int found = 0;
		foreach (CodeInstruction instruction in instructions)
		{
			if (instruction.Calls(asList))
			{
				found++;
				yield return new CodeInstruction(OpCodes.Call, linkFactions).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
			}
			else
			{
				yield return instruction;
			}
		}
		if (found != 1)
		{
			Plugin.Log.LogWarning("SharedBuildings: " + found + " faction lists found in WardLink." + where + ", 1 expected");
		}
	}
}

[Feature(Features.SharedBuildings, Features.SharedBuildingsInfo)]
[HarmonyPatch(typeof(WardLink), nameof(WardLink.FindClosestOutputLink))]
internal static class SharedPylonsOutputPatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return SharedPylons.Transpile(instructions, nameof(WardLink.FindClosestOutputLink));
	}
}

[Feature(Features.SharedBuildings, Features.SharedBuildingsInfo)]
[HarmonyPatch(typeof(WardLink), nameof(WardLink.GetAllInputInRange))]
internal static class SharedPylonsInputPatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return SharedPylons.Transpile(instructions, nameof(WardLink.GetAllInputInRange));
	}
}
