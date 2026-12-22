using System.Collections.Generic;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using Brix.Game.Semantique;
using Brix.UI.GameSelector;
using CastleStoryPlus.Core;
using UnityEngine;

namespace CastleStoryPlus.Building;

// A stockpile can be limited to some resources: select it and a small window (CsStockpileFilterWindow) lists the
// resources, each lit when the stockpile takes it. It is the game's own "accept only" list made several-at-a-time: the
// game's wheel can make a stockpile take one resource only, this takes any set (metal near the furnaces, stone near
// the builds). A resource left out is one of the stockpile's exclusions (Recepteur.AddExclusion / RemoveExclusion),
// so it is kept by the game: its room for that resource is nil (no worker is sent to store it there, and a worker on
// its way finds it full), it is synced to the other players, saved with the stockpile, and what is already on the
// stockpile stays.
[Feature(Features.StockpileFilter, Features.StockpileFilterInfo)]
internal static class StockpileFilter
{
	internal sealed class Kind
	{
		public string Name;

		public Ressource Resource;
	}

	private static Kind[] _kinds;

	internal static Kind[] Kinds
	{
		get
		{
			if (_kinds == null)
			{
				_kinds = new Kind[]
				{
					new Kind { Name = "Stone", Resource = Adjectif.stones },
					new Kind { Name = "Bricks", Resource = Adjectif.stoneBlock },
					new Kind { Name = "Wood", Resource = Adjectif.woodBlock },
					new Kind { Name = "Planks", Resource = Adjectif.plankBlock },
					new Kind { Name = "Raw iron", Resource = Adjectif.rawIron },
					new Kind { Name = "Iron", Resource = Adjectif.iron },
					new Kind { Name = "Coal", Resource = Adjectif.clay },
					new Kind { Name = "Orange crystal", Resource = Adjectif.orangeCrystal },
					new Kind { Name = "Blue crystal", Resource = Adjectif.blueCrystal },
					new Kind { Name = "Plants", Resource = Adjectif.plant },
					new Kind { Name = "Glass", Resource = Adjectif.glass },
					new Kind { Name = "Cogs", Resource = Adjectif.cog },
					new Kind { Name = "Fabric", Resource = Adjectif.fabric },
					new Kind { Name = "Rope", Resource = Adjectif.rope },
					// Metallurgy's steel ingots (the game's terracotta).
					new Kind { Name = "Steel", Resource = Adjectif.terracotta }
				};
			}
			return _kinds;
		}
	}

	// The stockpile (pallet, large stockpile or warehouse) selected now, of the local player, or null.
	internal static Recepteur Selected()
	{
		if (UIGameSelector.instance == null)
		{
			return null;
		}
		// Asked every frame by the window: one list, kept.
		List<GameObject> selected = SelectedScratch;
		selected.Clear();
		UIGameSelector.GetSelectedOfType(ref selected, SelectionType.DynamicObjects);
		Recepteur found = null;
		foreach (GameObject go in selected)
		{
			Recepteur recepteur = (go != null) ? go.GetComponent<Recepteur>() : null;
			if (recepteur != null && !recepteur.Released && EmptyStockpile.IsStorage(recepteur) && Affiliation.BelongsToMe(go))
			{
				found = recepteur;
				break;
			}
		}
		selected.Clear();
		return found;
	}

	private static readonly List<GameObject> SelectedScratch = new List<GameObject>();

	// The name of the resource as the filter window shows it, or null for one it does not list.
	internal static string NameOf(Ressource resource)
	{
		if (resource == null)
		{
			return null;
		}
		foreach (Kind kind in Kinds)
		{
			if (kind.Resource.GetType() == resource.GetType())
			{
				return kind.Name;
			}
		}
		return null;
	}

	// "Keep empty" (the game's wheel, Recepteur.ExcludeAll) takes nothing, whatever the exclusions.
	internal static bool Takes(Recepteur recepteur, int kind)
	{
		return recepteur != null && !recepteur.ExcludeAll && !recepteur.IsExcluding(Kinds[kind].Resource);
	}

	// The resource let in or left out, here and, through the game's commands, on the host and the other players.
	internal static void Toggle(Recepteur recepteur, int kind)
	{
		if (recepteur == null || kind < 0 || kind >= Kinds.Length || User.LocalUser == null)
		{
			return;
		}
		Ressource resource = Kinds[kind].Resource;
		// A stockpile kept empty: the resource let in is the only one it takes (the game's "accept only", which also
		// ends "keep empty"; adding or taking off exclusions alone left it empty).
		if (recepteur.ExcludeAll)
		{
			UNetProjectCmd cmd = User.LocalUser.GetComponent<UNetProjectCmd>();
			if (cmd != null)
			{
				cmd.CallCmdStockpileAcceptOnly(recepteur.gameObject, resource.GetType().ToString());
			}
			return;
		}
		if (recepteur.IsExcluding(resource))
		{
			recepteur.RemoveExclusion(resource);
		}
		else
		{
			recepteur.AddExclusion(resource);
		}
	}
}
