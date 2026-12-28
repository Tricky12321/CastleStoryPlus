using System.Collections;
using System.Collections.Generic;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Multiplayer;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// A teammate's lantern wards lit the fog of war only for some players (#306): the fog's list of what lights it
// (FogOfWarRenderer) was decided when a thing appeared and when its faction changed, and in a client's game a thing
// appears before its faction arrives. AllyFogLight puts the list right twice a second. Here a thing missing from the
// list (as on a client) is put back, an allied faction's unit lights the fog and one that is no longer allied does
// not. Not a parallel test: it changes the Green faction's relation to the player's.
internal static class AllyFogLightTests
{
	[GameTest("Multiplayer", "The fog of war is lit around the player's and an allied faction's units even when the game left them out, and not around a faction that is no longer allied (#306)", TimeoutSeconds = 40f)]
	private static IEnumerator AlliedUnitsLightTheFog(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.AllyFogLight))
		{
			t.Skip("AllyFogLight is off");
		}
		FogOfWarRenderer renderer = Object.FindObjectOfType<FogOfWarRenderer>();
		if (renderer == null || renderer.faction == null)
		{
			t.Skip("No fog of war renderer in this game");
		}
		Faction blue = Scenario.Player;
		Faction green = Faction.FindByName("Green");
		if (green == null || green == blue)
		{
			t.Skip("No Green faction in this game");
		}
		XYZ site = Scenario.Site(t, 8, 6);
		Labor ours = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 2, site.y, site.z));
		Labor theirs = Scenario.Spawn(t, Test.Bricktron, green, Occupation.Type.Builder, new XYZ(site.x + 2, site.y, site.z));
		LocalFactionVision ourVision = ours.GetComponent<LocalFactionVision>();
		LocalFactionVision theirVision = theirs.GetComponent<LocalFactionVision>();
		t.NotNull(ourVision, "The player's bricktron's fog of war vision");
		t.NotNull(theirVision, "The Green bricktron's fog of war vision");
		t.True(ourVision.LineOfSightRange > 0, "The player's bricktron sees nothing (line of sight " + ourVision.LineOfSightRange + ")");
		HashSet<LocalFactionVision> lit = renderer._allVisions;

		// Left out of the list, as a client's game leaves out what the host spawned before its faction arrived: the
		// mod's check (every half second, after the game's own update) puts it back.
		lit.Remove(ourVision);
		yield return t.Until(() => lit.Contains(ourVision), 5f, "the player's bricktron to light the fog again");

		// A teammate: Green allied both ways, as the lobby sets a team.
		SetRelation(t, blue, green, Affiliation.Relation.Allied);
		lit.Remove(theirVision);
		AllyFogLight.Refresh(renderer);
		t.True(lit.Contains(theirVision), "The allied Green bricktron does not light the fog");

		// No longer allied (the relation changed after the unit appeared, which the game never looks at again).
		blue.SetFactionRelation(green, Affiliation.Relation.Neutral);
		green.SetFactionRelation(blue, Affiliation.Relation.Neutral);
		AllyFogLight.Refresh(renderer);
		t.True(!lit.Contains(theirVision), "The Green bricktron still lights the fog when Green is no longer allied");
		t.True(lit.Contains(ourVision), "The player's own bricktron no longer lights the fog");
	}

	// Both ways; put back as they were by the clean-up.
	private static void SetRelation(TestContext t, Faction a, Faction b, Affiliation.Relation relation)
	{
		bool aKnew = a.AffiliationMap.TryGetValue(b, out Affiliation.Relation aBefore);
		bool bKnew = b.AffiliationMap.TryGetValue(a, out Affiliation.Relation bBefore);
		a.SetFactionRelation(b, relation);
		b.SetFactionRelation(a, relation);
		t.Cleanup(() =>
		{
			Restore(a, b, aKnew, aBefore);
			Restore(b, a, bKnew, bBefore);
		});
	}

	private static void Restore(Faction faction, Faction other, bool known, Affiliation.Relation before)
	{
		faction.SetFactionRelation(other, known ? before : Affiliation.Relation.Undefined);
		if (!known)
		{
			faction.AffiliationMap.Remove(other);
		}
	}
}
