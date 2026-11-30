using System.Collections;
using System.Collections.Generic;
using Brix.Components;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Lifecycle.Pooling;
using Brix.Transactions;
using CastleStoryPlus.Army;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// Kit pieces split over weapon stands (#226) are combined into kit bundles by the host's pass after a load
// (KitSetCombiner): a sword and a shield on one stand and the helmet on another become one knight kit bundle on the
// first stand, and a sword and a shield alone (2 of 3) still become a whole kit.
internal static class KitSetCombinerTests
{
	private static readonly Factory.AssetKey Toolrack = new Factory.AssetKey("Blueprints", "Toolrack");

	[GameTest("KitBundles", "Knight kit pieces split over two weapon stands are combined into one kit bundle; 2 of 3 pieces make a kit too", TimeoutSeconds = 90f)]
	private static IEnumerator CombinesSplitPieces(TestContext t)
	{
		if (!KitSetCombiner.Enabled)
		{
			t.Skip("KitBundles or [Army] CombineSplitSetsOnLoad is switched off");
		}
		KitBundles.Bundle knight = KitBundles.All[0];
		// Two empty stands of the test's own, apart from each other.
		ToolRack first = null;
		ToolRack second = null;
		XYZ firstSite = Scenario.Site(t, 4, 4);
		yield return Scenario.Building(t, Toolrack, firstSite, Scenario.BuildProject(t, firstSite), go => first = go.GetComponent<ToolRack>());
		t.NotNull(first, "The first weapon stand built for the test");
		XYZ secondSite = Scenario.Site(t, 4, 4, accept: at => Mathf.Abs(at.x - firstSite.x) + Mathf.Abs(at.z - firstSite.z) >= 6);
		yield return Scenario.Building(t, Toolrack, secondSite, Scenario.BuildProject(t, secondSite), go => second = go.GetComponent<ToolRack>());
		t.NotNull(second, "The second weapon stand built for the test");
		yield return t.Frames(5);
		if (LoosePieces(first.faction, knight) > 0)
		{
			t.Skip("The player's stands already hold loose knight pieces, which the pass would combine too");
		}
		List<GameObject> made = new List<GameObject>();
		t.Cleanup(() =>
		{
			foreach (GameObject go in made)
			{
				if (!go.IsNullOrReleased())
				{
					go.SafeNetworkDestroy();
				}
			}
			foreach (ToolRack rack in new[] { first, second })
			{
				while (rack != null && !rack.IsNullOrReleased() && rack.recepteur.FirstObjectOf(knight.Resource, out GameObject bundle))
				{
					bundle.SafeNetworkDestroy();
				}
			}
		});

		// A sword and a shield on the first stand, the helmet on the second.
		GameObject sword = Put(t, first, knight.PieceRecipes[0].Creates, made);
		GameObject shield = Put(t, first, knight.PieceRecipes[1].Creates, made);
		GameObject helmet = Put(t, second, knight.PieceRecipes[2].Creates, made);
		yield return t.Frames(5);
		t.Equal(0, first.recepteur.ContentDescription.Value(knight.Resource), "Knight kit bundles on the first stand before the pass");
		int made1 = -1;
		yield return KitSetCombiner.Run(n => made1 = n);
		yield return t.Frames(5);
		t.Equal(1, made1, "Kit bundles made by the pass");
		t.True(sword.IsNullOrReleased() && shield.IsNullOrReleased() && helmet.IsNullOrReleased(), "The pieces combined are still there");
		t.Equal(1, first.recepteur.ContentDescription.Value(knight.Resource), "Knight kit bundles on the first stand (most of the pieces) after the pass");
		t.Equal(0, second.recepteur.ContentDescription.Value(knight.Resource), "Knight kit bundles on the second stand after the pass");
		t.Equal(0, second.recepteur.ContentDescription.Value(Adjectif.helmet), "Helmets left on the second stand");

		// 2 of 3: a sword on the first stand and a shield on the second still make a whole kit.
		GameObject sword2 = Put(t, first, knight.PieceRecipes[0].Creates, made);
		GameObject shield2 = Put(t, second, knight.PieceRecipes[1].Creates, made);
		yield return t.Frames(5);
		int made2 = -1;
		yield return KitSetCombiner.Run(n => made2 = n);
		yield return t.Frames(5);
		t.Equal(1, made2, "Kit bundles made of 2 of 3 pieces");
		t.True(sword2.IsNullOrReleased() && shield2.IsNullOrReleased(), "The 2 pieces combined are still there");
		t.Equal(2, first.recepteur.ContentDescription.Value(knight.Resource) + second.recepteur.ContentDescription.Value(knight.Resource), "Knight kit bundles on the two stands after the second pass");

		// 1 of 3 is left as it is.
		GameObject helmet2 = Put(t, second, knight.PieceRecipes[2].Creates, made);
		yield return t.Frames(5);
		int made3 = -1;
		yield return KitSetCombiner.Run(n => made3 = n);
		yield return t.Frames(5);
		t.Equal(0, made3, "Kit bundles made of a single piece");
		t.True(!helmet2.IsNullOrReleased(), "A single helmet was taken away");
	}

	private static GameObject Put(TestContext t, ToolRack rack, Factory.AssetKey key, List<GameObject> made)
	{
		t.True(rack.recepteur.HasRoomFor(key), rack.name + " has no room for " + key);
		GameObject go = Transactor.SpawnUNet(key, rack.faction, rack.transform.position, Quaternion.identity);
		t.NotNull(go, key.ToString());
		made.Add(go);
		rack.recepteur.AddObject(go);
		return go;
	}

	// Loose pieces of the kit on the faction's stands.
	private static int LoosePieces(Faction faction, KitBundles.Bundle bundle)
	{
		int count = 0;
		HashSet<GameObject> racks = BrixSingleton<AutoList>.Instance.GetInstances(ObjetsDynamiques.Toolrack);
		if (racks == null)
		{
			return 0;
		}
		foreach (GameObject go in racks)
		{
			ToolRack rack = (go != null && go.activeInHierarchy) ? go.GetComponent<ToolRack>() : null;
			if (rack == null || rack.recepteur == null || rack.faction != faction)
			{
				continue;
			}
			foreach (Ressource piece in bundle.Pieces)
			{
				count += rack.recepteur.ContentDescription.Value(piece);
			}
		}
		return count;
	}
}
