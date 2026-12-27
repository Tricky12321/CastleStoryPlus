using System.Collections;
using Brix.Engine;
using Brix.Game.AI;
using Brix.Game.AI.KnowledgeSpace;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.WorkerAI;
using UnityEngine.Networking;

namespace CastleStoryPlus.DevTools.Tests;

// After a world is loaded the game's knowledge of what workers can reach is empty until the updater's first pass,
// some 16 game seconds on a big castle, and every worker stands idle until then. KnowledgeAtLoad maps it at once when
// the level is ready. A bricktron that has just arrived stands in for the loaded world: the game would only learn of
// it at its next pass.
internal static class KnowledgeAtLoadTests
{
	[GameTest("WorkerAI", "Mapping the workers' knowledge at once (as when a level is ready) knows a bricktron that has just arrived in the same frame, and the game's own passes carry on after it", TimeoutSeconds = 40f)]
	private static IEnumerator KnowledgeMappedAtOnce(TestContext t)
	{
		if (!NetworkServer.active)
		{
			t.Skip("The workers' knowledge is mapped on the host only");
		}
		if (!Plugin.IsEnabled(Features.WorkerAI))
		{
			t.Skip("WorkerAI is off");
		}
		Knowledge knowledge = Knowledge.Instance;
		t.NotNull(knowledge, "The game's knowledge");
		KnowledgeUpdater updater = knowledge.knowledgeUpdater;
		t.NotNull(updater, "The knowledge updater");
		yield return t.Until(() => updater.RegionsFinder != null, 10f, "the route graph to be ready");

		XYZ site = Scenario.Site(t, 6, 6);
		Labor bricktron = Scenario.Bricktron(t, Occupation.Type.Builder, site);
		yield return t.Frames(2);

		KnowledgeDisjointRegionsFinder before = updater.RegionsFinder;
		KnowledgeAtLoad.MapNow();
		t.True(updater.RegionsFinder != before, "The updater did not get the finder that mapped at once");
		t.True(updater.Regions.Count > 0, "Mapping at once found no regions");
		t.True(knowledge.KnowsAbout(bricktron.gameObject), "The bricktron that has just arrived is not in the knowledge mapped at once");

		// The updater carries on with the new finder: its next passes (every 4 s) still find regions.
		yield return t.Seconds(10f);
		t.True(updater.Regions.Count > 0, "The knowledge is empty after the game's next pass");
		t.True(knowledge.KnowsAbout(bricktron.gameObject), "The game's next pass lost the bricktron");
	}
}
