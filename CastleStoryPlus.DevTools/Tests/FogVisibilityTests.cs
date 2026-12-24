using System.Collections;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using UnityEngine.Networking;

namespace CastleStoryPlus.DevTools.Tests;

// The mod's effects drawn at a unit (a Healtron's ring and beam, a critical hit's text and light, sprint dust, a
// beast's health bar...) show only where the local player sees the unit (FogVisibility.SeenLocally): drawn at an enemy
// hidden in the fog of war they gave its place away. Marks for the player's own side only (priority and unreachable
// rings) ask FogVisibility.OwnOrAllied.
[ParallelTests("Combat")]
internal static class FogVisibilityTests
{
	[GameTest("Combat", "An enemy next to the player's bricktron counts as seen for the mod's effects, one hidden from the player's faction in the fog of war does not; own units are own, enemies are not", TimeoutSeconds = 40f)]
	private static IEnumerator EnemyInFogIsNotSeen(TestContext t)
	{
		if (!NetworkServer.active || !LocalFactionVision.IsEnabled())
		{
			t.Skip("The fog of war is off in this game (or this is no host)");
		}
		XYZ site = Scenario.Site(t, 8, 8);
		Labor corruptron = Scenario.Corruptron(t, new XYZ(site.x + 2, site.y, site.z));
		Labor bricktron = Scenario.Bricktron(t, Occupation.Type.Builder, new XYZ(site.x - 2, site.y, site.z));
		LocalFactionVision vision = corruptron.GetComponent<LocalFactionVision>();
		t.NotNull(vision, "The corruptron's fog of war vision");
		// Neither is held: the corruptron goes for the bricktron and the bricktron runs from it (WorkerFear), neither
		// takes orders. The checks take a moment, and both stay well inside the bricktron's sight (40 blocks or more).

		t.True(FogVisibility.OwnOrAllied(bricktron.gameObject), "The player's own bricktron is not counted as the player's side");
		t.True(!FogVisibility.OwnOrAllied(corruptron.gameObject), "The enemy corruptron is counted as the player's side");
		t.True(FogVisibility.SeenLocally(bricktron), "The player's own bricktron is not seen");

		// Four blocks from the player's bricktron: in its sight once the game's vision has looked (every 0.2 s).
		yield return t.Until(() => FogVisibility.SeenLocally(corruptron), 10f, "the corruptron next to the player's bricktron to be seen");
		t.True(vision.IsVisibleForFaction(Scenario.Player), "The game's own rule does not see the corruptron the mod counts as seen");

		// Hidden from every faction not allied to it, as one far out in the fog is: the game's rule says no, and so
		// must the mod (its ring, text or dust would show where it is).
		bool hidden = vision.AlwaysInvisibleForNonAllied;
		t.Cleanup(() => vision.AlwaysInvisibleForNonAllied = hidden);
		vision.AlwaysInvisibleForNonAllied = true;
		yield return t.Frames(2);
		t.True(!vision.IsVisibleForFaction(Scenario.Player), "The game still sees the corruptron hidden from the player's faction");
		t.True(!FogVisibility.SeenLocally(corruptron), "The corruptron hidden in the fog of war counts as seen for the mod's effects");

		// Back in sight, it is seen again (checked every frame, not only when it changes).
		vision.AlwaysInvisibleForNonAllied = hidden;
		yield return t.Until(() => FogVisibility.SeenLocally(corruptron), 5f, "the corruptron to be seen again");
	}
}
