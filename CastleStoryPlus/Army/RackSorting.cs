using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Engine;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using CastleStoryPlus.Core;

namespace CastleStoryPlus.Army;

// Workers brought every kit to whichever weapon stand was nearest, so the six classes' gear ended up spread over all
// stands. With [Storage] RackSameClassFirst a stand already holding the class's gear is worth more to a worker
// carrying more of it (and an empty stand more than a stand of another class), so one stand is filled with one
// class before the next one is started (RackSortRules). Added to the stand's own bonus (KitBundleBonusPatch), for
// kit bundles and loose pieces; MixedRacks still lets every stand take every class, so a stand with no room for the
// class is simply not asked for.
[Feature(Features.RackSorting, Features.RackSortingInfo)]
internal static class RackSorting
{
	private static ConfigEntry<bool> _sameClass;

	private static ConfigEntry<float> _bonus;

	// Class (index in ToolRack.AllClasses) per resource type, -1 for gear that is in none.
	private static readonly Dictionary<Type, int> ClassOf = new Dictionary<Type, int>();

	private static void Enable()
	{
		_sameClass = Plugin.Cfg.Bind("Storage", "RackSameClassFirst", true, "Gear is brought to the weapon stand that already holds the same soldier class (an empty stand before a stand of another class), so one stand is filled with one class before the next. Off: the nearest stand, as in the game.");
		_bonus = Plugin.Cfg.Bind("Storage", "RackSameClassBonus", RackSortRules.DefaultSameClassBonus, new ConfigDescription("How many blocks of walking a stand of the same class is worth.", new AcceptableValueRange<float>(0f, 200f)));
	}

	internal static float Bonus(ToolRack rack, Ressource item)
	{
		if (_sameClass == null || !_sameClass.Value || rack == null || rack.recepteur == null || item == null)
		{
			return 0f;
		}
		int index = IndexOf(item);
		if (index < 0)
		{
			return 0f;
		}
		Recepteur recepteur = rack.recepteur;
		int same = 0;
		int other = 0;
		for (int i = 0; i < ToolRack.AllClasses.Count; i++)
		{
			List<Ressource> kit = ToolRack.AllClasses[i];
			int items = KitBundles.CountFor(recepteur, kit) * kit.Count;
			foreach (Ressource piece in kit)
			{
				items += recepteur.ContentDescription.Value(piece);
			}
			if (i == index)
			{
				same = items;
			}
			else
			{
				other += items;
			}
		}
		int capacity = recepteur.BaseCapacityWithExclusions.Value(item) * ToolRack.AllClasses[index].Count;
		return RackSortRules.Bonus(same, other, capacity, _bonus.Value);
	}

	private static int IndexOf(Ressource item)
	{
		Type type = item.GetType();
		if (ClassOf.TryGetValue(type, out int cached))
		{
			return cached;
		}
		int found = -1;
		KitBundles.Bundle bundle = KitBundles.Of(item);
		for (int i = 0; i < ToolRack.AllClasses.Count && found < 0; i++)
		{
			if (bundle != null)
			{
				if (bundle.Pieces == ToolRack.AllClasses[i])
				{
					found = i;
				}
				continue;
			}
			foreach (Ressource piece in ToolRack.AllClasses[i])
			{
				if (piece.GetType() == type)
				{
					found = i;
					break;
				}
			}
		}
		ClassOf[type] = found;
		return found;
	}
}
