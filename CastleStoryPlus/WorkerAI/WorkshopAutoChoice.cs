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

	// ObjectExtras' channel (the switch travels in a mod message of its own, not in the workshop's sync data, so a
	// player of another release never misreads that).
	internal const byte Channel = 2;

	private static readonly HashSet<CraftingState> Off = new HashSet<CraftingState>();

	internal static void Enable()
	{
		GameSession.OnLeave(Off.Clear);
		NetworkBehaviour.RegisterCommandDelegate(typeof(UNetProjectCmd), SetHash, InvokeSet);
		GameUi.GameMenuItems.Extend(AddToMenu);
		Multiplayer.ObjectExtras.Register(new Multiplayer.ObjectExtras.Channel
		{
			Id = Channel,
			All = Owners,
			Write = (NetworkBehaviour owner, NetworkWriter writer) => writer.Write(Takes(owner as CraftingState)),
			Read = (GameObject go, NetworkReader reader) => Set(go.GetComponent<CraftingState>(), reader.ReadBoolean())
		});
	}

	// The workshops with the switch off.
	private static IEnumerable<NetworkBehaviour> Owners()
	{
		List<NetworkBehaviour> owners = new List<NetworkBehaviour>();
		foreach (CraftingState state in Off)
		{
			if (state != null)
			{
				owners.Add(state);
			}
		}
		return owners;
	}

	private static void AddToMenu(GameUi.GameMenuModel menu)
	{
		GameUi.UiSection settings = GameUi.GamePopupMenu.WorkshopSettings(menu.Popup);
		settings.Add(new GameUi.UiChoice
		{
			Id = "workshopAutoQueue",
			Visible = () => Selected() != null && (NetworkServer.active || Multiplayer.PeerMessages.HostKnows(Multiplayer.ObjectExtras.Message)),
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
		Multiplayer.ObjectExtras.MarkDirty(Channel, state);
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
		// An older host has no receiver for the command.
		if (cmd == null || cmd.isServer || !Multiplayer.PeerMessages.HostKnows(Multiplayer.ObjectExtras.Message))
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

// Saves: an extra "autoQueueOff" property on the workshop's CraftingState.
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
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
