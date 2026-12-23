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
// clients in a mod message of its own (ObjectExtras, so a player of another release never misreads the workshop's
// sync data); clients send changes to the host. A furnace not set has the host's [Metallurgy] DefaultFuel (sent to
// the players with the furnaces' data).
internal static class FuelChoice
{
	private const int SetFuelHash = 1129595241;

	// ObjectExtras' channel.
	internal const byte Channel = 1;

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

	// A client: the host's default (sent with each furnace's data; a host whose default is not Auto sends every
	// furnace), Auto until told otherwise. The host's default is what its furnaces burn, not the client's own setting.
	private static FuelMode _hostDefault = FuelMode.Auto;

	internal static void Enable()
	{
		_default = Plugin.Cfg.Bind("Metallurgy", "DefaultFuel", FuelMode.Auto, new ConfigDescription("What a furnace burns unless set in its own menu: Auto (coal first, then orange crystal), Coal (coal only) or Crystal (orange crystal only)."));
		GameSession.OnLeave(() =>
		{
			Modes.Clear();
			_hostDefault = FuelMode.Auto;
		});
		_default.SettingChanged += (object sender, System.EventArgs args) => DefaultChanged();
		GameSession.OnLeave(Fresh.Clear);
		Plugin.Root.AddComponent<FuelChoiceDriver>();
		NetworkBehaviour.RegisterCommandDelegate(typeof(UNetProjectCmd), SetFuelHash, InvokeSetFuel);
		GameUi.GameMenuItems.Extend(AddToMenu);
		Multiplayer.ObjectExtras.Register(new Multiplayer.ObjectExtras.Channel
		{
			Id = Channel,
			All = Owners,
			Write = Write,
			Read = Read
		});
	}

	// The furnace's own mode (+1, 0: the default), then the host's default (a player of an older release reads only the
	// first).
	private static void Write(NetworkBehaviour owner, NetworkWriter writer)
	{
		writer.WritePackedUInt32((uint)(Raw(owner as CraftingState) + 1));
		writer.WritePackedUInt32((uint)LocalDefault());
	}

	private static void Read(GameObject go, NetworkReader reader)
	{
		int raw = (int)reader.ReadPackedUInt32() - 1;
		if (reader.Position < reader.Length)
		{
			_hostDefault = FuelRules.FromRaw((int)reader.ReadPackedUInt32(), FuelMode.Auto);
		}
		Set(go.GetComponent<CraftingState>(), raw);
	}

	// The furnaces set to something else than the default, and with a default that is not Auto every furnace (the
	// players learn the host's default with them).
	private static IEnumerable<NetworkBehaviour> Owners()
	{
		List<NetworkBehaviour> owners = new List<NetworkBehaviour>();
		foreach (CraftingState state in Modes.Keys)
		{
			if (state != null)
			{
				owners.Add(state);
			}
		}
		if (LocalDefault() != FuelMode.Auto)
		{
			foreach (CraftingState state in Furnaces())
			{
				if (!Modes.ContainsKey(state))
				{
					owners.Add(state);
				}
			}
		}
		return owners;
	}

	private static List<CraftingState> Furnaces()
	{
		List<CraftingState> furnaces = new List<CraftingState>();
		foreach (Recepteur recepteur in Live<Recepteur>.Active())
		{
			CraftingStation station = recepteur.GetComponent<CraftingStation>();
			if (Heated(station) && station.state != null)
			{
				furnaces.Add(station.state);
			}
		}
		return furnaces;
	}

	// Host, a default that is not Auto: workshops that started (FuelChoiceFreshPatch), until they are spawned. A furnace
	// built later goes to the players too, so a player who had no furnace yet learns the host's default.
	private static readonly List<CraftingLabor> Fresh = new List<CraftingLabor>();

	internal static void Started(CraftingLabor labor)
	{
		if (NetworkServer.active && LocalDefault() != FuelMode.Auto && labor != null && !Fresh.Contains(labor))
		{
			Fresh.Add(labor);
		}
	}

	// Every couple of seconds (FuelChoiceDriver): the furnaces among them that are spawned now are sent.
	internal static void SendFresh()
	{
		for (int i = Fresh.Count - 1; i >= 0; i--)
		{
			CraftingLabor labor = Fresh[i];
			// Gone, or back in the pool unspawned.
			if (labor == null || !NetworkServer.active || !labor.gameObject.activeInHierarchy)
			{
				Fresh.RemoveAt(i);
				continue;
			}
			NetworkIdentity identity = labor.GetComponent<NetworkIdentity>();
			if (identity == null || identity.netId.IsEmpty())
			{
				continue;
			}
			Fresh.RemoveAt(i);
			CraftingStation station = labor.GetComponent<CraftingStation>();
			if (Heated(station) && station.state != null)
			{
				Multiplayer.ObjectExtras.MarkDirty(Channel, station.state);
			}
		}
	}

	// The host's default changed: every furnace's data goes to the players again.
	private static void DefaultChanged()
	{
		if (!NetworkServer.active)
		{
			return;
		}
		foreach (CraftingState state in Furnaces())
		{
			Multiplayer.ObjectExtras.MarkDirty(Channel, state);
		}
	}

	private static FuelMode LocalDefault()
	{
		return (_default != null) ? _default.Value : FuelMode.Auto;
	}

	// What a furnace not set burns: the host's default (on a client, the one the host sent).
	private static FuelMode Default()
	{
		return (!NetworkServer.active && NetworkClient.active) ? _hostDefault : LocalDefault();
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
		// A client of a host that cannot take the choice has no row.
		return Heated(GameUi.GameUiState.Station) && (NetworkServer.active || Multiplayer.PeerMessages.HostKnows(Multiplayer.ObjectExtras.Message));
	}

	// A workshop that burns fuel: one of the recipes it offers needs heat. The inventory's needsHeat is only set while
	// a heat recipe is queued (CraftingInventory.SetRecipes looks at the queue), so a furnace with an empty queue had
	// no Fuel row and could not be set before its first order.
	internal static bool Heated(CraftingStation station)
	{
		if (station == null)
		{
			return false;
		}
		if (station.inventory != null && station.inventory.needsHeat)
		{
			return true;
		}
		List<Brix.Lua.LuaCrafting.LuaRecipe> recipes = GameUi.CraftingCatalog.RecipesOf(station);
		if (recipes == null)
		{
			return false;
		}
		GameUi.CraftingCatalog.EnsureMapped();
		foreach (Brix.Lua.LuaCrafting.LuaRecipe recipe in recipes)
		{
			// A recipe the game has not mapped (ToRecipeInfo would throw) is skipped.
			if (Brix.Lua.LuaCrafting._luaRecipeToRecipeInfo == null || !Brix.Lua.LuaCrafting._luaRecipeToRecipeInfo.TryGetValue(recipe, out List<RecipeInfo> infos) || infos == null)
			{
				continue;
			}
			foreach (RecipeInfo info in infos)
			{
				if (info != null && info.heat > 0)
				{
					return true;
				}
			}
		}
		return false;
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
		return Default();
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
		Multiplayer.ObjectExtras.MarkDirty(Channel, state);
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
		// An older host has no receiver for the command.
		if (cmd == null || cmd.isServer || !Multiplayer.PeerMessages.HostKnows(Multiplayer.ObjectExtras.Message))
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

// A workshop that starts: FuelChoice sends a furnace built during the game (with a default that is not Auto).
[Feature(Features.Metallurgy, Features.MetallurgyInfo)]
[HarmonyPatch(typeof(CraftingLabor), nameof(CraftingLabor.Initialize))]
internal static class FuelChoiceFreshPatch
{
	private static void Postfix(CraftingLabor __instance)
	{
		FuelChoice.Started(__instance);
	}
}

internal sealed class FuelChoiceDriver : MonoBehaviour
{
	private const float Seconds = 2f;

	private float _at;

	private void Update()
	{
		if (Time.unscaledTime < _at)
		{
			return;
		}
		_at = Time.unscaledTime + Seconds;
		try
		{
			FuelChoice.SendFresh();
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("FuelChoice: " + ex.Message);
		}
	}
}
