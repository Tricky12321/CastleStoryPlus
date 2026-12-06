using System.Collections.Generic;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using Brix.IO.Serialization.Contracts;
using CastleStoryPlus.Core;
using HarmonyLib;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Whether a workshop takes part in the targets' own queueing (WorkshopTargets): a row "Auto queue" in its menu, on by
// default. Off: nothing is queued there and the orders queued there by the targets are taken off; its queue is the
// player's alone. Kept per workshop, saved with it (an extra "autoQueueOff" property) and synced to multiplayer clients
// like FuelChoice's mode; clients send changes to the host.
internal static class WorkshopAutoChoice
{
	private const int SetHash = 1129595377;

	// A sync var bit CraftingState does not use (FuelChoice 0x04000000, WorkshopFetchRange 0x08000000, WorkshopPriority
	// 0x10000000, WideRecipeIds 0x20000000, CraftLoopLimit 0x40000000).
	internal const uint DirtyBit = 0x02000000u;

	private static readonly HashSet<CraftingState> Off = new HashSet<CraftingState>();

	internal static void Enable()
	{
		GameSession.OnLeave(Off.Clear);
		NetworkBehaviour.RegisterCommandDelegate(typeof(UNetProjectCmd), SetHash, InvokeSet);
		GameUi.GameMenuItems.Extend(AddToMenu);
	}

	private static void AddToMenu(GameUi.GameMenuModel menu)
	{
		GameUi.UiSection settings = GameUi.GamePopupMenu.WorkshopSettings(menu.Popup);
		settings.Add(new GameUi.UiChoice
		{
			Id = "workshopAutoQueue",
			Visible = () => Selected() != null,
			Label = () => "Auto queue",
			Options = new[] { "On", "Off" },
			Selected = () => Takes(Selected()) ? 0 : 1,
			Select = (int option) =>
			{
				if (Selected() != null && !GameUi.GameUiState.Paused)
				{
					Change(Selected(), option == 0);
				}
			}
		});
	}

	private static CraftingState Selected()
	{
		CraftingStation station = GameUi.GameUiState.Station;
		return (station != null) ? station.state : null;
	}

	// Whether the targets may queue at this workshop.
	internal static bool Takes(CraftingState state)
	{
		return state == null || !Off.Contains(state);
	}

	internal static bool Takes(CraftingLabor labor)
	{
		return labor == null || Takes(labor.GetComponent<CraftingState>());
	}

	internal static void Set(CraftingState state, bool takes)
	{
		if (state == null || Takes(state) == takes)
		{
			return;
		}
		if (takes)
		{
			Off.Remove(state);
		}
		else
		{
			Off.Add(state);
		}
		if (NetworkServer.active)
		{
			state.SetDirtyBit(DirtyBit);
		}
	}

	// Sets it here and, on a client, on the host.
	internal static void Change(CraftingState state, bool takes)
	{
		if (state == null)
		{
			return;
		}
		Set(state, takes);
		UNetProjectCmd cmd = (User.LocalUser != null) ? User.LocalUser.GetComponent<UNetProjectCmd>() : null;
		if (cmd == null || cmd.isServer)
		{
			return;
		}
		NetworkWriter writer = new NetworkWriter();
		writer.Write((short)0);
		writer.Write((short)5);
		writer.WritePackedUInt32((uint)SetHash);
		writer.Write(cmd.GetComponent<NetworkIdentity>().netId);
		writer.Write(state.gameObject);
		writer.Write(takes);
		cmd.SendCommandInternal(writer, 0, "CmdSetWorkshopAutoQueue");
	}

	private static void InvokeSet(NetworkBehaviour obj, NetworkReader reader)
	{
		if (!NetworkServer.active)
		{
			return;
		}
		GameObject station = reader.ReadGameObject();
		bool takes = reader.ReadBoolean();
		if (station == null || !Affiliation.IsOwnedBy(station, obj.gameObject))
		{
			return;
		}
		Set(station.GetComponent<CraftingState>(), takes);
	}
}

// Network: after the game's and the other features' data, in the initial state and every update.
[Feature(Features.ResourcePriority, Features.ResourcePriorityInfo)]
[HarmonyPatch(typeof(CraftingState), nameof(CraftingState.OnSerialize))]
internal static class WorkshopAutoChoiceWritePatch
{
	[HarmonyPriority(Priority.Last)]
	private static void Postfix(CraftingState __instance, NetworkWriter writer, ref bool __result)
	{
		writer.Write(WorkshopAutoChoice.Takes(__instance));
		__result = true;
	}
}

[Feature(Features.ResourcePriority, Features.ResourcePriorityInfo)]
[HarmonyPatch(typeof(CraftingState), nameof(CraftingState.OnDeserialize))]
internal static class WorkshopAutoChoiceReadPatch
{
	[HarmonyPriority(Priority.Last)]
	private static void Postfix(CraftingState __instance, NetworkReader reader)
	{
		WorkshopAutoChoice.Set(__instance, reader.ReadBoolean());
	}
}

// Saves: an extra "autoQueueOff" property on the workshop's CraftingState.
[Feature(Features.ResourcePriority, Features.ResourcePriorityInfo)]
[HarmonyPatch(typeof(DefaultGameContractResolver), nameof(DefaultGameContractResolver.GenerateDefaultMonoBehaviourContract))]
internal static class WorkshopAutoChoiceSave
{
	private const string Property = "autoQueueOff";

	private class Provider : IValueProvider
	{
		public object GetValue(object target)
		{
			return !WorkshopAutoChoice.Takes(target as CraftingState);
		}

		public void SetValue(object target, object value)
		{
			WorkshopAutoChoice.Set(target as CraftingState, !System.Convert.ToBoolean(value));
		}
	}

	private static void Postfix(System.Type objectType, JsonObjectContract __result)
	{
		if (objectType != typeof(CraftingState) || __result == null || __result.Properties.Contains(Property))
		{
			return;
		}
		__result.Properties.AddProperty(new JsonProperty
		{
			PropertyName = Property,
			UnderlyingName = Property,
			PropertyType = typeof(bool),
			DeclaringType = typeof(CraftingState),
			ValueProvider = new Provider(),
			Readable = true,
			Writable = true
		});
	}
}
