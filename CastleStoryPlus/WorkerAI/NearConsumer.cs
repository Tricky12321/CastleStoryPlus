using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Lua;
using CastleStoryPlus.Building;
using CastleStoryPlus.Core;
using CastleStoryPlus.GameUi;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.WorkerAI;

// Experimental, off by default ([Storage] NearConsumer): a stockpile within [Storage] NearConsumerRadius blocks of a
// workshop that uses a resource is worth more to a worker storing that resource, so iron ore, iron and fuel pile up
// by the furnace and forge, planks and logs by the workbenches, bricks by whatever uses them, and a resource nobody
// uses goes to the nearest stockpile as before. What a workshop uses is read from its recipes (every recipe of its
// type, CraftingCatalog, and what is queued on it), not listed here; a recipe that needs heat adds the fuels.
// The workshops are looked at every few seconds and the bonus of a stockpile for a resource is kept until then, so
// the search for a stockpile (asked for every load a worker brings) only does a dictionary look-up. Pallets only
// (large ones too): warehouses take everything and stay where they are.
[Feature(Features.NearConsumer, Features.NearConsumerInfo)]
internal static class NearConsumer
{
	private sealed class Workshop
	{
		public Vector3 Position;

		public Faction Faction;

		public HashSet<Type> Inputs;
	}

	private const float RefreshSeconds = 5f;

	private static ConfigEntry<bool> _on;

	private static ConfigEntry<float> _radius;

	private static ConfigEntry<float> _maxBonus;

	private static readonly List<Workshop> Workshops = new List<Workshop>();

	// Per workshop type (its Lua handle): the resource types its recipes use.
	private static readonly Dictionary<string, HashSet<Type>> TypeInputs = new Dictionary<string, HashSet<Type>>();

	// Per stockpile, per resource type: the bonus until the next look at the workshops.
	private static readonly Dictionary<Recepteur, Dictionary<Type, float>> Cache = new Dictionary<Recepteur, Dictionary<Type, float>>();

	private static readonly List<Recepteur> Scratch = new List<Recepteur>();

	private static float[] _distances = new float[16];

	private static float _refreshAt;

	private static void Enable()
	{
		_on = Plugin.Cfg.Bind("Storage", "NearConsumer", false, "Experimental. A stockpile near a workshop that uses a resource (furnace: raw iron and fuel, workbench: logs...) is preferred for storing it. A resource nobody uses goes to the nearest stockpile as before.");
		_radius = Plugin.Cfg.Bind("Storage", "NearConsumerRadius", NearConsumerRules.DefaultRadius, new ConfigDescription("How near (blocks) a stockpile is to a workshop to count as its supply.", new AcceptableValueRange<float>(5f, 150f)));
		_maxBonus = Plugin.Cfg.Bind("Storage", "NearConsumerBonus", NearConsumerRules.DefaultBonus, new ConfigDescription("How many blocks of walking a stockpile right at the workshop is worth.", new AcceptableValueRange<float>(0f, 200f)));
		GameSession.OnLeave(() =>
		{
			Workshops.Clear();
			Cache.Clear();
			_refreshAt = 0f;
		});
	}

	internal static float Bonus(Recepteur stockpile, Ressource item)
	{
		if (_on == null || !_on.Value || stockpile == null || item == null || !MixedStockpiles.IsPallet(stockpile))
		{
			return 0f;
		}
		if (Time.time >= _refreshAt)
		{
			Refresh();
		}
		Type type = item.GetType();
		if (!Cache.TryGetValue(stockpile, out Dictionary<Type, float> byType))
		{
			byType = new Dictionary<Type, float>();
			Cache[stockpile] = byType;
		}
		if (!byType.TryGetValue(type, out float bonus))
		{
			bonus = Compute(stockpile, type);
			byType[type] = bonus;
		}
		return bonus;
	}

	private static float Compute(Recepteur stockpile, Type type)
	{
		if (Workshops.Count == 0)
		{
			return 0f;
		}
		Vector3 at = stockpile.transform.position;
		int count = 0;
		foreach (Workshop workshop in Workshops)
		{
			if (!workshop.Inputs.Contains(type) || !Affiliation.IsSameOrNeutral(workshop.Faction, stockpile.faction))
			{
				continue;
			}
			if (count == _distances.Length)
			{
				Array.Resize(ref _distances, count * 2);
			}
			_distances[count++] = Vector3.Distance(at, workshop.Position);
		}
		return NearConsumerRules.Best(_distances, count, _radius.Value, _maxBonus.Value);
	}

	private static void Refresh()
	{
		_refreshAt = Time.time + RefreshSeconds;
		Cache.Clear();
		Workshops.Clear();
		Live<Recepteur>.Active(Scratch);
		foreach (Recepteur recepteur in Scratch)
		{
			CraftingStation station = recepteur.GetComponent<CraftingStation>();
			if (station == null || station.Released)
			{
				continue;
			}
			HashSet<Type> inputs = InputsOf(station);
			if (inputs.Count > 0)
			{
				Workshops.Add(new Workshop { Position = station.transform.position, Faction = station.faction, Inputs = inputs });
			}
		}
		Scratch.Clear();
	}

	// What the workshop's type uses (cached per type) and what is queued on it now (the mod's own workshops may have
	// no entry in the catalog).
	private static HashSet<Type> InputsOf(CraftingStation station)
	{
		string handle = GameUiState.TypeOf(station);
		HashSet<Type> inputs = new HashSet<Type>();
		if (handle != null)
		{
			if (!TypeInputs.TryGetValue(handle, out HashSet<Type> known))
			{
				known = new HashSet<Type>();
				List<LuaCrafting.LuaRecipe> recipes = CraftingCatalog.RecipesOf(station);
				if (recipes != null)
				{
					CraftingCatalog.EnsureMapped();
					foreach (LuaCrafting.LuaRecipe recipe in recipes)
					{
						foreach (RecipeInfo info in LuaCrafting.ToRecipeInfo(recipe))
						{
							AddInputs(info, known);
						}
					}
				}
				TypeInputs[handle] = known;
			}
			inputs.UnionWith(known);
		}
		foreach (RecipeInfo queued in station.QueuedRecipes)
		{
			AddInputs(queued, inputs);
		}
		return inputs;
	}

	private static void AddInputs(RecipeInfo info, HashSet<Type> into)
	{
		Description ingredients = new Description();
		info.AddTo(ingredients);
		foreach (KeyValuePair<Type, Adjectif> pair in ingredients.DicoAdjectif)
		{
			if (pair.Value is Ressource)
			{
				into.Add(pair.Key);
			}
		}
		// Heat: orange crystal, and coal where the mod burns it.
		if (info.heat > 0)
		{
			into.Add(Adjectif.orangeCrystal.GetType());
			into.Add(Adjectif.clay.GetType());
		}
	}
}

// The bonus is added to what the game's choice (or the mod's StockpileChoice) gives a stockpile.
[Feature(Features.NearConsumer, Features.NearConsumerInfo)]
[HarmonyPatch(typeof(Recepteur), nameof(Recepteur.StoreDistanceBonusFor))]
internal static class NearConsumerPatch
{
	private static void Postfix(Recepteur __instance, Ressource item, ref float __result)
	{
		__result += NearConsumer.Bonus(__instance, item ?? __instance.FirstResource());
	}
}
