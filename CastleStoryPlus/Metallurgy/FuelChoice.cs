using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Game.Network;
using Brix.IO.Serialization.Contracts;
using CastleStoryPlus.Core;
using HarmonyLib;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Metallurgy;

// A furnace's fuel: Auto (coal first, as before), Coal only or Crystal only (FuelRules), set per furnace in a row at
// the bottom of its menu. Kept per workshop, saved with it (an extra "fuelMode" property) and synced to multiplayer
// clients like WorkshopFetchRange's range; clients send changes to the host. A furnace not set has [Metallurgy]
// DefaultFuel.
internal static class FuelChoice
{
	private const int SetFuelHash = 1129595241;

	// A sync var bit CraftingState does not use (WideRecipeIds, CraftLoopLimit, WorkshopPriority and
	// WorkshopFetchRange use 0x20000000, 0x40000000, 0x10000000 and 0x08000000).
	internal const uint DirtyBit = 0x04000000u;

	private static readonly string[] Names = { "Auto", "Coal", "Crystal" };

	private static readonly string[] Icons = { "fuel-auto", "fuel-coal", "fuel-crystal" };

	private static readonly string[] Tips =
	{
		"Auto: coal first, orange crystal when there is no coal",
		"Coal only: the furnace waits for coal and burns no orange crystal",
		"Crystal only: no coal is fetched or burnt, coal in the furnace is carried out"
	};

	// A furnace's own mode; a furnace not in here has the default.
	private static readonly Dictionary<CraftingState, FuelMode> Modes = new Dictionary<CraftingState, FuelMode>();

	private static ConfigEntry<FuelMode> _default;

	internal static void Enable()
	{
		_default = Plugin.Cfg.Bind("Metallurgy", "DefaultFuel", FuelMode.Auto, new ConfigDescription("What a furnace burns unless set in its own menu: Auto (coal first, then orange crystal), Coal (coal only) or Crystal (orange crystal only)."));
		GameSession.OnLeave(Modes.Clear);
		NetworkBehaviour.RegisterCommandDelegate(typeof(UNetProjectCmd), SetFuelHash, InvokeSetFuel);
		GameUi.GameMenuItems.Extend(AddToMenu);
	}

	// The C# in-game menu: a "Fuel" row under the recipes of a furnace, the three modes side by side.
	private static void AddToMenu(GameUi.GameMenuModel menu)
	{
		GameUi.UiSection settings = GameUi.GamePopupMenu.WorkshopSettings(menu.Popup);
		settings.Add(new GameUi.UiRow
		{
			Id = "furnaceFuelIcon",
			Visible = IsFurnace,
			Icon = () => CastleStoryPlus.UI.ModIcons.Get(Icons[(int)Get(Selected())], 32),
			Text = () => Tips[(int)Get(Selected())]
		});
		settings.Add(new GameUi.UiChoice
		{
			Id = "furnaceFuel",
			Visible = IsFurnace,
			Label = () => "Fuel",
			Options = Names,
			Selected = () => (int)Get(Selected()),
			Select = (int option) =>
			{
				if (Selected() != null && !GameUi.GameUiState.Paused)
				{
					Change(Selected(), FuelRules.FromRaw(option, FuelMode.Auto));
				}
			}
		});
	}

	private static bool IsFurnace()
	{
		CraftingStation station = GameUi.GameUiState.Station;
		return station != null && station.inventory != null && station.inventory.needsHeat;
	}

	private static CraftingState Selected()
	{
		CraftingStation station = GameUi.GameUiState.Station;
		return (station != null) ? station.state : null;
	}

	internal static FuelMode Get(CraftingState state)
	{
		if (state != null && Modes.TryGetValue(state, out FuelMode mode))
		{
			return mode;
		}
		return (_default != null) ? _default.Value : FuelMode.Auto;
	}

	// Of the workshop a recepteur belongs to (Auto for anything else).
	internal static FuelMode Get(Recepteur recepteur)
	{
		return (recepteur != null) ? Get(recepteur.GetComponent<CraftingState>()) : FuelMode.Auto;
	}

	// -1: back to the default.
	internal static void Set(CraftingState state, int raw)
	{
		if (state == null)
		{
			return;
		}
		bool had = Modes.TryGetValue(state, out FuelMode current);
		if (raw < 0)
		{
			if (!had)
			{
				return;
			}
			Modes.Remove(state);
		}
		else
		{
			FuelMode mode = FuelRules.FromRaw(raw, FuelMode.Auto);
			if (had && current == mode)
			{
				return;
			}
			Modes[state] = mode;
		}
		if (NetworkServer.active)
		{
			state.SetDirtyBit(DirtyBit);
		}
	}

	// The value saved and synced: the furnace's own mode, or -1 for the default.
	internal static int Raw(CraftingState state)
	{
		return (state != null && Modes.TryGetValue(state, out FuelMode mode)) ? (int)mode : -1;
	}

	// Sets a furnace's mode here and, on a client, on the host.
	internal static void Change(CraftingState state, FuelMode mode)
	{
		if (state == null)
		{
			return;
		}
		Set(state, (int)mode);
		UNetProjectCmd cmd = (User.LocalUser != null) ? User.LocalUser.GetComponent<UNetProjectCmd>() : null;
		if (cmd == null || cmd.isServer)
		{
			return;
		}
		NetworkWriter writer = new NetworkWriter();
		writer.Write((short)0);
		writer.Write((short)5);
		writer.WritePackedUInt32((uint)SetFuelHash);
		writer.Write(cmd.GetComponent<NetworkIdentity>().netId);
		writer.Write(state.gameObject);
		writer.WritePackedUInt32((uint)mode);
		cmd.SendCommandInternal(writer, 0, "CmdSetFurnaceFuel");
	}

	private static void InvokeSetFuel(NetworkBehaviour obj, NetworkReader reader)
	{
		if (!NetworkServer.active)
		{
			return;
		}
		GameObject station = reader.ReadGameObject();
		int raw = (int)reader.ReadPackedUInt32();
		if (station == null || !Affiliation.IsOwnedBy(station, obj.gameObject))
		{
			return;
		}
		Set(station.GetComponent<CraftingState>(), (int)FuelRules.FromRaw(raw, FuelMode.Auto));
	}
}

// Network: the mode after the game's and the other features' data, in the initial state and every update (between
// WorkshopFetchRange's and WorkshopPriority's).
[Feature(Features.Metallurgy, Features.MetallurgyInfo)]
[HarmonyPatch(typeof(CraftingState), nameof(CraftingState.OnSerialize))]
internal static class FuelChoiceWritePatch
{
	[HarmonyPriority(Priority.VeryLow)]
	private static void Postfix(CraftingState __instance, NetworkWriter writer, ref bool __result)
	{
		writer.WritePackedUInt32((uint)(FuelChoice.Raw(__instance) + 1));
		__result = true;
	}
}

[Feature(Features.Metallurgy, Features.MetallurgyInfo)]
[HarmonyPatch(typeof(CraftingState), nameof(CraftingState.OnDeserialize))]
internal static class FuelChoiceReadPatch
{
	[HarmonyPriority(Priority.VeryLow)]
	private static void Postfix(CraftingState __instance, NetworkReader reader)
	{
		FuelChoice.Set(__instance, (int)reader.ReadPackedUInt32() - 1);
	}
}

// Saves: an extra "fuelMode" property on the workshop's CraftingState (-1: the default).
[Feature(Features.Metallurgy, Features.MetallurgyInfo)]
[HarmonyPatch(typeof(DefaultGameContractResolver), nameof(DefaultGameContractResolver.GenerateDefaultMonoBehaviourContract))]
internal static class FuelChoiceSave
{
	private const string Property = "fuelMode";

	private class ModeProvider : IValueProvider
	{
		public object GetValue(object target)
		{
			return FuelChoice.Raw(target as CraftingState);
		}

		public void SetValue(object target, object value)
		{
			FuelChoice.Set(target as CraftingState, System.Convert.ToInt32(value));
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
			PropertyType = typeof(int),
			DeclaringType = typeof(CraftingState),
			ValueProvider = new ModeProvider(),
			Readable = true,
			Writable = true
		});
	}
}
