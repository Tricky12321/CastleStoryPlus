#if UNITY6
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Engine;
using Brix.Engine.Nature;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Components.Volumes;
using Brix.Game.Locomotion;
using Brix.Lifecycle.Pooling;
using CastleStoryPlus.Core;
using CastleStoryPlus.Pathfinding;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Invasion;

// Enemies that cannot get to their raid's target dig their way there (#260). A player broke the ramp up to the base
// with a catapult, and the wave stood at the foot of the cliff and on the edge across the gap for good. The game's
// route search plans through placed blocks only (TerrainPathNode's Breaking branches are made for blocks, never for
// terrain), so with the ramp gone it finds no route and the raid's run (NavigateOrBreakYourWayTo) walks to the place
// nearest the target and falls back on the game's FindBestObstacle: it looks 150 places round the unit for a column
// beside them to break into (terrain only at or above its feet, never the smooth surface layer every cliff's top edge
// is made of) or to jump down (25 blocks at most). At a cliff over a deep gap, or below a cliff topped by its surface
// layer, it finds nothing, the run fails three times (PathExecutionFailed), the raid sends the same run again and the
// unit stands there for ever. None of the mod's pathing changes is in that fallback (NavMeshRoutes and NoGoZones leave
// the AI's searches alone, the enemies' forest permission still lets their searches break blocks).
// Now a wave unit that breaks its way (corruptron, biftron, minitron, magitron) and has come no closer to its raid's
// target for [EnemyDigThrough] StuckSeconds, outside the target's zone, while it stands where the players' workers
// cannot walk to the target from (ReachMap: no route by the workers' own rules either), has its way planned through the
// ground (DigPlanner: steps one block up or down, its body and head room dug free, terrain and breakable blocks) to the
// nearest place the players' workers can walk to round the target, or next to the target, and digs it block by block
// (the game's dig task, without drops). Then the raid's run takes over again, over the new steps. At most
// MaxDiggersPerRaid units of a raid dig at once; the others follow through their tunnel. Host only: the enemies' AI
// runs there, and the dug blocks reach every player as any dig does.
[Feature(Features.EnemyDigThrough, Features.EnemyDigThroughInfo)]
internal sealed class EnemyDigThrough : MonoBehaviour
{
	private const float CheckSeconds = 2f;

	private const float AdvanceSeconds = 0.5f;

	// A unit seen breaking something this recently still counts as breaking (between its swings it stands still).
	private const float BreakMemorySeconds = 3f * CheckSeconds;

	// A plan looks this many places at most and this far (blocks, each way) from the unit.
	private const int MaxSearch = 30000;

	private const int MaxReach = 64;

	// A plan's search is spread over frames: it may take this long a frame, in places looked at between checks of the
	// clock (30 000 places in one frame were a spike of tens of milliseconds on the main thread).
	private const double SearchMillisecondsPerFrame = 0.5;

	private const int SearchPlacesPerCheck = 200;

	// A finished plan is dropped when its unit has since moved this far (blocks, each way) from where it was planned.
	private const int SearchMovedBlocks = 2;

	// Units of one raid digging at once, and in all.
	private const int MaxDiggersPerRaid = 2;

	private const int MaxDiggers = 8;

	// A dig given up after this long; a block whose dig was sent this often without it going is given up.
	private const float DigSeconds = 240f;

	private const int MaxSends = 5;

	private const float ResendSeconds = 3f;

	// After a plan that found nothing or was given up, the unit is not planned for again from about the same place
	// (FailNear blocks) for this long.
	private const float FailSeconds = 60f;

	private const int FailNear = 2;

	// Around the target: a place this near it (across, and up or down) is reached.
	private const int TargetNear = 2;

	private const int TargetNearHeight = 3;

	internal static ConfigEntry<float> StuckSeconds;

	// For the DevTools: plans made, blocks dug, digs given up.
	internal static int Plans;

	internal static int BlocksDug;

	internal static int GaveUp;

	// Dig goals of this feature keep nothing: the blocks are broken without a drop.
	private sealed class NoDrops : IDigGoalResourceSetting
	{
		public GroundResource TypesToHarvest => GroundResource.None;
	}

	private static readonly NoDrops KeepNothing = new NoDrops();

	private sealed class Dig
	{
		public Labor Labor;

		public RaidProject2 Raid;

		public XYZ Start;

		public readonly List<XYZ> Blocks = new List<XYZ>();

		public int Next;

		public DigGoal Goal;

		public int Sends;

		public float LastSend;

		public float Until;
	}

	private sealed class Watch
	{
		public readonly EnemyStuckRules.ProgressClock Clock = new EnemyStuckRules.ProgressClock();

		public XYZ FailedAt;

		public float FailedUntil;

		public float LastBreak = float.MinValue;
	}

	private static readonly Dictionary<Labor, Dig> Digs = new Dictionary<Labor, Dig>();

	private static readonly Dictionary<Labor, Watch> Watched = new Dictionary<Labor, Watch>();

	private static readonly List<Labor> Gone = new List<Labor>();

	private static readonly List<Faction> GoalFactions = new List<Faction>();

	// The one plan being searched (over frames), and for whom.
	private sealed class Pending
	{
		public Labor Labor;

		public RaidProject2 Raid;

		public Watch Watch;

		public XYZ Start;

		public XYZ Beacon;

		public float Seconds;

		public DigPlanner.Search Search;
	}

	private static Pending _pending;

	private static readonly System.Diagnostics.Stopwatch SearchClock = new System.Diagnostics.Stopwatch();

	private float _nextCheck;

	private float _nextAdvance;

	private static void Enable()
	{
		StuckSeconds = Plugin.Cfg.Bind("EnemyDigThrough", "StuckSeconds", EnemyStuckRules.DefaultDigSeconds, new ConfigDescription("Seconds an enemy wave unit that breaks its way may come no closer to its raid's target (with no route there) before it digs its way there through the ground.", new AcceptableValueRange<float>(5f, 300f)));
		GameSession.OnLeave(Clear);
		Plugin.Root.AddComponent<EnemyDigThrough>();
	}

	private static void Disable()
	{
		Clear();
	}

	private static void Clear()
	{
		foreach (Dig dig in Digs.Values)
		{
			Release(dig);
		}
		Digs.Clear();
		Watched.Clear();
		_pending = null;
	}

	// Whether the unit digs its way to its raid's target now (EnemyStuckReset leaves it alone, DevTools).
	internal static bool IsDigging(Labor labor)
	{
		return labor != null && Digs.ContainsKey(labor);
	}

	private void Update()
	{
		if (!NetworkServer.active)
		{
			if (Digs.Count > 0 || Watched.Count > 0 || _pending != null)
			{
				Clear();
			}
			return;
		}
		float now = Time.time;
		if (now >= _nextAdvance)
		{
			_nextAdvance = now + AdvanceSeconds;
			Advance(now);
		}
		if (_pending != null)
		{
			try
			{
				RunPending(now);
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("EnemyDigThrough: " + ex.Message);
				_pending = null;
			}
		}
		if (now < _nextCheck)
		{
			return;
		}
		_nextCheck = now + CheckSeconds;
		bool planned = _pending != null;
		foreach (Labor labor in Live<Labor>.Active())
		{
			if (Digs.ContainsKey(labor) || !WaveRaiders.Is(labor, true, out RaidProject2 raid))
			{
				continue;
			}
			try
			{
				// One plan at a time: a plan can look at many places (spread over frames).
				if (Check(labor, raid, now, !planned))
				{
					planned = true;
				}
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("EnemyDigThrough: " + ex.Message);
			}
		}
		foreach (Labor labor in Watched.Keys)
		{
			if (labor.IsNullOrReleased() || !labor.gameObject.activeInHierarchy)
			{
				Gone.Add(labor);
			}
		}
		foreach (Labor labor in Gone)
		{
			Watched.Remove(labor);
		}
		Gone.Clear();
	}

	// True when a plan was made (or tried) for the unit.
	private static bool Check(Labor labor, RaidProject2 raid, float now, bool mayPlan)
	{
		if (!Watched.TryGetValue(labor, out Watch watch))
		{
			watch = new Watch();
			Watched[labor] = watch;
		}
		Vector3 at = labor.transform.position;
		XYZ beacon = raid.BalisePosition;
		float distance = Vector3.Distance(at, beacon.ToVector3());
		// In its target zone, or fighting: it is where it should be, or busy with an enemy.
		if (WaveRaiders.InZone(raid, at) || WaveRaiders.IsFighting(labor))
		{
			watch.Clock.Restart(distance, now);
			return false;
		}
		// Breaking something (a wall it sieges, the ground beside it) it is working its way, and is given longer; but
		// the game's own breaking out of a pit gets about a block up a minute, which must not hold the dig off for good.
		if (WaveRaiders.IsBusy(labor))
		{
			watch.LastBreak = now;
		}
		bool breaking = now - watch.LastBreak <= BreakMemorySeconds;
		float seconds = EnemyStuckRules.DigSeconds((StuckSeconds != null) ? StuckSeconds.Value : EnemyStuckRules.DefaultDigSeconds, breaking);
		if (!watch.Clock.Update(distance, now, seconds) || !mayPlan || Digs.Count >= MaxDiggers || DiggersOf(raid) >= MaxDiggersPerRaid)
		{
			return false;
		}
		XYZ start = (labor.presence != null) ? labor.presence.CurrentVoxel : XYZ.zero;
		if (start == XYZ.zero || labor.navigation == null || labor.navigation.Locomotion == null || labor.navigation.Locomotion.IsAirborne)
		{
			return false;
		}
		if (now < watch.FailedUntil && Near(start, watch.FailedAt, FailNear))
		{
			return false;
		}
		GoalFactionsNear(beacon);
		// Where the players' workers can walk to the target from, there is a route (by the workers' rules, and the
		// enemies may also break blocks): the game's run gets there.
		foreach (Faction faction in GoalFactions)
		{
			if (ReachMap.Contains(faction, start))
			{
				watch.Clock.Restart(distance, now);
				return false;
			}
		}
		// With no players' route map round the target (UnreachableTasks off) the plan can only end next to the target,
		// which no search reaches from farther than MaxReach.
		if (GoalFactions.Count == 0 && !Near(start, beacon, MaxReach - TargetNear))
		{
			watch.FailedAt = start;
			watch.FailedUntil = now + FailSeconds;
			watch.Clock.Restart(distance, now);
			return false;
		}
		Plans++;
		// The search's own copy of the factions: GoalFactions is filled again for other units while it runs.
		List<Faction> factions = new List<Faction>(GoalFactions);
		_pending = new Pending
		{
			Labor = labor,
			Raid = raid,
			Watch = watch,
			Start = start,
			Beacon = beacon,
			Seconds = seconds,
			Search = new DigPlanner.Search(Cell(start), Cell(beacon), c => IsGoal(c, beacon, factions), Solid, RoomAt, MaxSearch, MaxReach)
		};
		return true;
	}

	// Runs the pending plan's search for this frame's share of time; once it is done, starts the dig or notes the
	// failure.
	private static void RunPending(float now)
	{
		Pending pending = _pending;
		SearchClock.Restart();
		while (!pending.Search.Run(SearchPlacesPerCheck))
		{
			if (SearchClock.Elapsed.TotalMilliseconds >= SearchMillisecondsPerFrame)
			{
				return;
			}
		}
		_pending = null;
		Labor labor = pending.Labor;
		RaidProject2 raid = pending.Raid;
		if (labor.IsNullOrReleased() || !labor.gameObject.activeInHierarchy || raid.IsNullOrReleased() || labor.Project != raid || Digs.ContainsKey(labor))
		{
			return;
		}
		XYZ at = (labor.presence != null) ? labor.presence.CurrentVoxel : XYZ.zero;
		if (!Near(at, pending.Start, SearchMovedBlocks))
		{
			// It has moved on while the search ran: planned again if it gets stuck again.
			pending.Watch.Clock.Restart(Vector3.Distance(labor.transform.position, pending.Beacon.ToVector3()), now);
			return;
		}
		XYZ start = pending.Start;
		XYZ beacon = pending.Beacon;
		List<DigPlanner.Cell> path = pending.Search.Path;
		List<DigPlanner.Cell> blocks = pending.Search.Blocks;
		if (path == null || blocks.Count == 0)
		{
			pending.Watch.FailedAt = start;
			pending.Watch.FailedUntil = now + FailSeconds;
			pending.Watch.Clock.Restart(Vector3.Distance(labor.transform.position, beacon.ToVector3()), now);
			Plugin.Log.LogInfo("EnemyDigThrough: " + labor.name + " at " + start + " has come no closer to its raid's target " + beacon + " for " + Mathf.RoundToInt(pending.Seconds) + " s, " + ((path == null) ? "and no way to dig there was found (" + pending.Search.Searched + " places looked at)" : "but its way there needs no digging"));
			return;
		}
		if (Digs.Count >= MaxDiggers || DiggersOf(raid) >= MaxDiggersPerRaid)
		{
			return;
		}
		Dig dig = new Dig { Labor = labor, Raid = raid, Start = start, Until = now + DigSeconds };
		foreach (DigPlanner.Cell cell in blocks)
		{
			dig.Blocks.Add(new XYZ(cell.X, cell.Y, cell.Z));
		}
		Digs[labor] = dig;
		DigPlanner.Cell end = path[path.Count - 1];
		Plugin.Log.LogInfo("EnemyDigThrough: " + labor.name + " at " + start + " has come no closer to its raid's target " + beacon + " for " + Mathf.RoundToInt(pending.Seconds) + " s and has no route there: digging " + dig.Blocks.Count + " blocks to " + end);
	}

	private static int DiggersOf(RaidProject2 raid)
	{
		int count = 0;
		foreach (Dig dig in Digs.Values)
		{
			if (dig.Raid == raid)
			{
				count++;
			}
		}
		return count;
	}

	private static bool Near(XYZ a, XYZ b, int blocks)
	{
		return Mathf.Abs(a.x - b.x) <= blocks && Mathf.Abs(a.y - b.y) <= blocks && Mathf.Abs(a.z - b.z) <= blocks;
	}

	// The player factions whose workers can walk to the target (their route map has a place round it).
	private static void GoalFactionsNear(XYZ beacon)
	{
		GoalFactions.Clear();
		foreach (Faction faction in Faction.GetAllFactions())
		{
			if (faction != null && !faction.isAI && ReachMap.Has(faction) && ReachMap.Near(faction, beacon, TargetNear + 1, TargetNearHeight + 1, TargetNearHeight + 1))
			{
				GoalFactions.Add(faction);
			}
		}
	}

	private static bool IsGoal(DigPlanner.Cell cell, XYZ beacon, List<Faction> factions)
	{
		if (Mathf.Abs(cell.X - beacon.x) <= TargetNear && Mathf.Abs(cell.Z - beacon.z) <= TargetNear && Mathf.Abs(cell.Y - beacon.y) <= TargetNearHeight)
		{
			return true;
		}
		XYZ place = new XYZ(cell.X, cell.Y, cell.Z);
		foreach (Faction faction in factions)
		{
			if (ReachMap.Contains(faction, place))
			{
				return true;
			}
		}
		return false;
	}

	private static DigPlanner.Cell Cell(XYZ p)
	{
		return new DigPlanner.Cell(p.x, p.y, p.z);
	}

	private static bool Solid(DigPlanner.Cell cell)
	{
		XYZ p = new XYZ(cell.X, cell.Y, cell.Z);
		return InWorld(p) && !Voxel.IsEmpty(p);
	}

	// What the cell holds for the dig: buildings, doors and other obstacles, trees and rocks, and what cannot be broken
	// are walked round (the game's own route breaks obstacles that are in its way).
	private static DigPlanner.Room RoomAt(DigPlanner.Cell cell)
	{
		XYZ p = new XYZ(cell.X, cell.Y, cell.Z);
		if (!InWorld(p) || VolumeRegistry.HasVolumesWithPropertyAt(p, VProperty.obstacle) || NatureRegistry.HasNatureBlockerAt(p))
		{
			return DigPlanner.Room.Blocked;
		}
		if (Voxel.IsEmpty(p))
		{
			return DigPlanner.Room.Open;
		}
		return Diggable(p) ? DigPlanner.Room.Diggable : DigPlanner.Room.Blocked;
	}

	// Terrain, or a block the enemies may break (HitBrick.IsBreakable: not a treasure ruin's), and nothing that cannot
	// be broken.
	private static bool Diggable(XYZ p)
	{
		if (Voxel.IsInvincible(p))
		{
			return false;
		}
		if (Voxel.IsBlock(p))
		{
			return HitBrick.IsBreakable(p);
		}
		return Voxel.IsTerrain(p);
	}

	private static bool InWorld(XYZ p)
	{
		return p.y > 1 && p.y < 250;
	}

	// Gives each digging unit its next block once the last is gone.
	private static void Advance(float now)
	{
		if (Digs.Count == 0)
		{
			return;
		}
		List<Labor> done = null;
		foreach (Dig dig in Digs.Values)
		{
			bool over;
			try
			{
				over = Step(dig, now);
			}
			catch (System.Exception ex)
			{
				Plugin.Log.LogWarning("EnemyDigThrough: " + ex.Message);
				over = true;
			}
			if (over)
			{
				(done ?? (done = new List<Labor>())).Add(dig.Labor);
			}
		}
		if (done == null)
		{
			return;
		}
		foreach (Labor labor in done)
		{
			Finish(Digs[labor], now);
			Digs.Remove(labor);
		}
	}

	// True when the dig is over (its blocks all gone, given up, the unit gone or no longer in the raid).
	private static bool Step(Dig dig, float now)
	{
		Labor labor = dig.Labor;
		if (labor.IsNullOrReleased() || !labor.gameObject.activeInHierarchy || labor.Project != dig.Raid || now > dig.Until)
		{
			return true;
		}
		if (dig.Goal != null && !dig.Goal.IsNullOrReleased() && !Voxel.IsEmpty(dig.Goal.voxel.position))
		{
			// Still digging it; a unit taken off it (a fight, the raid's next run) is sent to it again.
			// One in a fight is left to it (not pulled out every few seconds); the dig's time limit still holds.
			Task task = labor.CurrentTask;
			if ((task == null || task.Target != dig.Goal.gameObject) && now - dig.LastSend >= ResendSeconds && !WaveRaiders.IsFighting(labor))
			{
				if (dig.Sends >= MaxSends)
				{
					return true;
				}
				Send(dig, now);
			}
			return false;
		}
		if (dig.Goal != null)
		{
			BlocksDug++;
		}
		Release(dig);
		while (dig.Next < dig.Blocks.Count && Voxel.IsEmpty(dig.Blocks[dig.Next]))
		{
			dig.Next++;
		}
		if (dig.Next >= dig.Blocks.Count)
		{
			return true;
		}
		XYZ block = dig.Blocks[dig.Next];
		if (!Diggable(block))
		{
			// Something that cannot be broken there now (a building put up since): given up, planned again later.
			return true;
		}
		if (!ObjectPoolSingleton.RequestComponent<DigGoal>(out DigGoal goal, Brix.External.Factories.Test.DigGoal, block.ToVector3(), Quaternion.identity) || goal == null)
		{
			return true;
		}
		goal.DestroyIfAbandonned = false;
		goal.EatGarnotteWhileWorking = false;
		goal.ResourceSetting = KeepNothing;
		goal.UseHeightAdjustment = false;
		goal.RebuildNode();
		dig.Goal = goal;
		dig.Sends = 0;
		Send(dig, now);
		return false;
	}

	private static void Send(Dig dig, float now)
	{
		dig.Sends++;
		dig.LastSend = now;
		dig.Goal.Instruction.Send(dig.Labor, dig.Goal.gameObject, Labor.DecisionSource.Project);
	}

	private static void Release(Dig dig)
	{
		if (dig.Goal != null && !dig.Goal.IsNullOrReleased())
		{
			ObjectPoolSingleton.Release(dig.Goal.gameObject);
		}
		dig.Goal = null;
	}

	private static void Finish(Dig dig, float now)
	{
		Labor labor = dig.Labor;
		// A unit still on the dig's task (given up) is taken off it, so the raid sends its run again from where it
		// stands; one that dug its last block ends the task by itself.
		bool onDig = !labor.IsNullOrReleased() && dig.Goal != null && !dig.Goal.IsNullOrReleased() && labor.CurrentTask != null && labor.CurrentTask.Target == dig.Goal.gameObject;
		Release(dig);
		if (labor.IsNullOrReleased())
		{
			return;
		}
		bool dug = dig.Next >= dig.Blocks.Count;
		if (Watched.TryGetValue(labor, out Watch watch))
		{
			Vector3 at = labor.transform.position;
			watch.Clock.Restart((dig.Raid != null && !dig.Raid.IsNullOrReleased()) ? Vector3.Distance(at, dig.Raid.BalisePosition.ToVector3()) : 0f, now);
			if (!dug)
			{
				watch.FailedAt = (labor.presence != null) ? labor.presence.CurrentVoxel : dig.Start;
				watch.FailedUntil = now + FailSeconds;
			}
		}
		if (!dug)
		{
			GaveUp++;
		}
		Plugin.Log.LogInfo("EnemyDigThrough: " + labor.name + (dug ? " dug its way (" + dig.Blocks.Count + " blocks)" : " gave up digging after " + dig.Next + " of " + dig.Blocks.Count + " blocks") + ", back to its raid");
		if (onDig)
		{
			labor.AbortWorkSignal.Invoke(TaskResult.ReceivedNewInstruction);
		}
	}
}
#endif
