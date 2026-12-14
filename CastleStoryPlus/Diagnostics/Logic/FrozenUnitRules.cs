namespace CastleStoryPlus.Diagnostics;

// What the frozen-unit watchdog (FrozenUnitLog, issue #199) counts as a frozen bricktron, as plain functions with no
// call into the game or Unity, so they can be tested without the game (CastleStoryPlus.UnitTests). Log only: nothing
// here changes what a bricktron does.
internal static class FrozenUnitRules
{
	// Seconds between two looks at the players' bricktrons.
	public const float CheckSeconds = 2f;

	// Seconds a bricktron stays out of place (switched off, in a pool, in a task that is gone, without a task group or
	// outside its group's crew holder) before it is reported: a move between parents passes in a frame or two.
	public const float HierarchySeconds = 4f;

	// Seconds a bricktron stands without a task, an order or a reason to wait before it is reported (host only, and
	// only with [Debug] FrozenUnitStallLog on: a worker in a task with nothing to do stands so too).
	public const float StallSeconds = 20f;

	// Seconds a bricktron waits for a player's order that is gone (#274) before it is reported: an order is picked up
	// within a tick or two of being given.
	public const float LostOrderSeconds = 4f;

	// Metres a bricktron must move between two looks to count as moving.
	public const float MoveMetres = 0.3f;

	// Seconds between two lines about the same refused hire, ended-task command or error.
	public const float RepeatSeconds = 30f;

	public enum Kind
	{
		None,

		// The game object is switched off (not active in the hierarchy), though the bricktron is not dead or pooled.
		Inactive,

		// The game object sits under a pool's container.
		InPool,

		// The game object sits under a task (or other game component) that was released to the pool.
		InReleasedTask,

		// Active, but its task group is missing or gone.
		NoGroup,

		// Active, but its game object is not in its task group's crew holder (another task's, or none).
		WrongHolder,

		// Host, [Debug] FrozenUnitStallLog: no task, no order, no movement, not in the idle group and not held, for
		// StallSeconds.
		Stalled,

		// Host: its behaviour (the game's behaviour tree) no longer runs: switched off by an error or ended on a failure
		// that nothing caught (#274). It takes no order, no task and no reset.
		Stopped,

		// Host: it waits for a player's order (the hourglass over a builder's name) that it no longer has: no task, no
		// next task and nothing queued, so the wait never ends and it takes no task (#274).
		LostOrder
	}

	// What a look at one bricktron found.
	public struct Facts
	{
		public bool Released;

		public bool PhasedOut;

		public bool Dead;

		public bool Players;

		public bool ActiveInHierarchy;

		public bool UnderPool;

		public bool UnderReleased;

		// Its task group is there (not missing, not released).
		public bool HasGroup;

		// The nearest task above its game object is its own task group.
		public bool InOwnHolder;

		// The stall watch is on (the host, with [Debug] FrozenUnitStallLog).
		public bool WatchStall;

		// A current or pending task, or orders queued.
		public bool HasWork;

		// In its team's idle group (the free workers).
		public bool InIdleGroup;

		// Holding position or waiting for an order (the player's own choice).
		public bool HoldsPosition;

		// HoldAfterOrder holds it, a player's order waits or runs, or AssignNow watches it start.
		public bool Held;

		public bool Fighting;

		// Sitting (the game's chilling, its own way to wait).
		public bool Chilling;

		public bool Moved;

		// Host: its behaviour tree no longer runs (StoppedBehaviour).
		public bool BehaviourStopped;

		// Host: it waits for a player's order with no task, no next task and nothing queued.
		public bool WaitsForLostOrder;
	}

	// Whether a peer watches a bricktron: the host watches every player's, a client only its own player's (#255). A
	// client is not sent the other players' task groups, so their bricktrons always sit there without one (in the
	// scene's loose objects), and their behaviour runs on the host only: their copies looked frozen on every client.
	public static bool Watches(bool host, bool ownTeam)
	{
		return host || ownTeam;
	}

	public static Kind Classify(Facts facts)
	{
		if (facts.Released || facts.PhasedOut || facts.Dead || !facts.Players)
		{
			return Kind.None;
		}
		if (facts.UnderReleased)
		{
			return Kind.InReleasedTask;
		}
		if (facts.UnderPool)
		{
			return Kind.InPool;
		}
		if (!facts.ActiveInHierarchy)
		{
			return Kind.Inactive;
		}
		if (!facts.HasGroup)
		{
			return Kind.NoGroup;
		}
		if (!facts.InOwnHolder)
		{
			return Kind.WrongHolder;
		}
		if (facts.BehaviourStopped)
		{
			return Kind.Stopped;
		}
		if (facts.WaitsForLostOrder)
		{
			return Kind.LostOrder;
		}
		if (!facts.WatchStall)
		{
			return Kind.None;
		}
		if (facts.HasWork || facts.InIdleGroup || facts.HoldsPosition || facts.Held || facts.Fighting || facts.Chilling || facts.Moved)
		{
			return Kind.None;
		}
		return Kind.Stalled;
	}

	// Seconds a kind has to last before it is reported.
	public static float ReportAfter(Kind kind)
	{
		switch (kind)
		{
			case Kind.None:
				return float.MaxValue;
			case Kind.Stalled:
				return StallSeconds;
			case Kind.LostOrder:
				return LostOrderSeconds;
			default:
				return HierarchySeconds;
		}
	}

	// Whether an episode (a kind that has lasted since sinceSeconds) is reported now: once, when it has lasted long
	// enough and was not reported yet.
	public static bool Report(Kind kind, float sinceSeconds, float nowSeconds, bool reported)
	{
		return kind != Kind.None && !reported && nowSeconds - sinceSeconds >= ReportAfter(kind);
	}

	// Whether a kind is a real anomaly (a warning); a stall may be a worker with nothing to do (information).
	public static bool IsAnomaly(Kind kind)
	{
		return kind != Kind.None && kind != Kind.Stalled;
	}

	// Whether a line about the same thing (a refused hire, an ended-task command, an error) is written again: not
	// within RepeatSeconds of the last one.
	public static bool Repeat(float lastSeconds, float nowSeconds)
	{
		return nowSeconds - lastSeconds >= RepeatSeconds;
	}
}
