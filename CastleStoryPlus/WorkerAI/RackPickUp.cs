using Brix.Game.AI;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Game.Semantique;
using CastleStoryPlus.Core;
using HarmonyLib;
using Motus.Behavior;
using UnityEngine;

namespace CastleStoryPlus.WorkerAI;

// Server: a pick-up order given to a weapon stand itself (the pie menu's "Pick up from" on the stand, instruction
// GoPickUpFrom) takes one of the things on the stand. The game's pick-up node walks to the stand as if it were an item
// and takes it: the builder stood next to the stand for good (a 15 minute task that nothing cancelled), whole kits on
// the stand or not. As a stockpile given whole is (SmartTransferStockpilePatch, StockpilePickup), the stand gives its
// first thing that fits the worker's bag, and a stand with nothing that fits fails the task at once (PickUpRules).
// The pick-up of that thing is the game's own (StockpilePickup then takes whichever of its kind is there).
[Feature(Features.StockpilePickup, Features.StockpilePickupInfo)]
[HarmonyPatch(typeof(PickUpNode), "_GoPickUp")]
internal static class RackPickUp
{
	[HarmonyPriority(Priority.First)]
	private static bool Prefix(Labor labor, GameComponent itemToPickUp, int upTo, ref Node __result)
	{
		if (labor == null || itemToPickUp == null || labor.recepteur == null)
		{
			return true;
		}
		ToolRack rack = itemToPickUp.GetComponent<ToolRack>();
		Recepteur stand = (rack != null) ? rack.recepteur : null;
		GameObject item = null;
		if (stand != null)
		{
			item = stand.FirstThatFitsIn(labor.recepteur);
		}
		PickUpRules.Way way = PickUpRules.ForTarget(rack != null && stand != null, labor.recepteur.Carries(itemToPickUp), item != null);
		if (way == PickUpRules.Way.AsGiven)
		{
			return true;
		}
		GameComponent component = (way == PickUpRules.Way.TakeItem) ? item.GetComponent<GameComponent>() : null;
		__result = (component != null) ? labor.GoPickUp(component, upTo) : Node.FailWork<Exceptions.CannotFindWhatINeedToPickUp>();
		return false;
	}
}
