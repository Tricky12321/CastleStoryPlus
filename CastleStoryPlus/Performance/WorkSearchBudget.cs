using BepInEx.Configuration;
using Brix.Game.AI;
using CastleStoryPlus.Core;
using HarmonyLib;
using Motus.Behavior;
using UnityEngine;

namespace CastleStoryPlus.Performance;

// An idle worker looks for work every few AI ticks (Labor.CheckProjectForWork): it lists the tasks it may work for,
// sorts them by priority and asks them one by one. One such search is cheap on its own, but the idle workers fall
// into step (a task finishing or a new one placed wakes them all at once), and 20 or 30 searches in one tick made a
// frame of 15-20 ms where the others take 12. At most [Performance] WorkSearchesPerTick (4) workers now search in one
// tick; the others are put off to their next round (two ticks later) and are served first then, in the order they
// were put off, so no worker waits for ever when there are more idle workers than slots. An idle worker finds its
// next task a few ticks later at most; a worker with a task is not touched. 0: as the game, no limit. A put-off worker
// that stops looking (gets a task another way, an order, a fight) leaves the queue after a second (WorkSearchQueue):
// it used to keep its slot for good, and a few such workers left no slot for anyone (every idle worker stood still).
// CSP_WORKSEARCH_LOG=1 logs every 5 s how many searches ran, how many were put off and the most in one tick.
[Feature(Features.FrameSavers, Features.FrameSaversInfo)]
[HarmonyPatch(typeof(Labor), "CheckProjectForWork")]
internal static class WorkSearchBudget
{
	private const int DefaultPerTick = 4;

	private static ConfigEntry<int> _perTick;

	// Workers put off, oldest first; a worker that stopped looking leaves it (WorkSearchQueue).
	private static readonly WorkSearchQueue<Labor> Queue = new WorkSearchQueue<Labor>((Labor labor) => labor == null || !labor.isActiveAndEnabled);

	private static readonly bool Log = System.Environment.GetEnvironmentVariable("CSP_WORKSEARCH_LOG") == "1";

	private static int _searches;

	private static int _putOff;

	private static int _mostInTick;

	private static float _nextLog;

	private static void Enable()
	{
		_perTick = Plugin.Cfg.Bind("Performance", "WorkSearchesPerTick", DefaultPerTick, new ConfigDescription("Most idle workers that look for a task in one AI tick; the others are put off to their next round and served first then. Many workers searching in the same tick made single slow frames. 0: no limit, as the game.", new AcceptableValueRange<int>(0, 64)));
		GameSession.OnLeave(() =>
		{
			Queue.Clear();
		});
	}

	private static void Disable()
	{
		Queue.Clear();
	}

	private static bool Prefix(Labor __instance, ref Node __result, bool __runOriginal)
	{
		if (!__runOriginal)
		{
			// Another patch (IdleSearchBackoff) already skipped this round: it is no search to count or put off, and a
			// worker put off earlier gives up its place in the queue (and its reserved slot).
			Queue.Leave(__instance);
			return false;
		}
		int budget = _perTick != null ? _perTick.Value : DefaultPerTick;
		if (budget <= 0)
		{
			return true;
		}
		if (Queue.Ask(__instance, Time.fixedTime, budget))
		{
			_searches++;
			_mostInTick = Mathf.Max(_mostInTick, Queue.ServedLastTick);
			LogNow();
			return true;
		}
		_putOff++;
		LogNow();
		__result = Node.Empty;
		return false;
	}

	private static void LogNow()
	{
		if (!Log || Time.time < _nextLog)
		{
			return;
		}
		_nextLog = Time.time + 5f;
		Plugin.Log.LogInfo("WorkSearchBudget: " + _searches + " searches, " + _putOff + " put off, most in one tick " + _mostInTick + ", " + Queue.Waiting + " waiting");
		_searches = 0;
		_putOff = 0;
		_mostInTick = 0;
	}
}
