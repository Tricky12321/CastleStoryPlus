using System;
using System.Diagnostics;
using Brix.Game.AI.KnowledgeSpace;
using CastleStoryPlus.Core;
using CastleStoryPlus.Performance;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Workers only fetch, store and build with what the game knows they can reach: the knowledge map of which buildings
// and items each region of the map can reach (KnowledgeUpdater). After a world is loaded that map is empty. The
// updater waits 200 ticks (4 game seconds) between passes, its first pass only starts after one such wait once the
// route graph exists, and a pass is spread over many ticks (a budget of route nodes per tick). On a big castle the
// first map was there some 16 game seconds after loading, and until then every worker stood idle: no resource could
// be fetched, nothing could be stored, so builds, harvests and tunnels all turned the workers down.
// When the level is ready, the first map is now worked out at once (on a fresh finder, so the updater's own pass,
// which may be half way, is left alone) and handed to the workers' knowledge. The updater then carries on with that
// finder, every 4 s as before. Host only (the workers' AI runs there).
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
internal static class KnowledgeAtLoad
{
	private static void Enable()
	{
		GameSession.OnLevelReady(MapNow);
	}

	internal static void MapNow()
	{
		if (!NetworkServer.active)
		{
			return;
		}
		Knowledge knowledge = Knowledge.Instance;
		KnowledgeUpdater updater = knowledge == null ? null : knowledge.knowledgeUpdater;
		if (updater == null)
		{
			return;
		}
		if (updater.RegionsFinder == null)
		{
			Plugin.Log.LogInfo("KnowledgeAtLoad: the route graph is not ready when the level is, the workers' knowledge is left to the game");
			return;
		}
		Stopwatch watch = Stopwatch.StartNew();
		try
		{
			// The updater's tree may be stepping its finder: that pass finishes on its own and is dropped, the next
			// passes use this one.
			KnowledgeDisjointRegionsFinder finder = new KnowledgeDisjointRegionsFinder();
			finder.ComputeDisjointRegions();
			updater.RegionsFinder = finder;
			KnowledgeRegionsSpread.UpdateNow(updater);
			Plugin.Log.LogInfo("KnowledgeAtLoad: mapped what the workers can reach in " + watch.ElapsedMilliseconds + " ms (" + updater.Regions.Count + " regions, " + updater.RegionsOf.Count + " objects)");
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("KnowledgeAtLoad: mapping at load failed, the game maps it in its own time: " + ex);
		}
	}
}
