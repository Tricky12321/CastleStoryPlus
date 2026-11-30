namespace CastleStoryPlus.Diagnostics;

// What the frozen-unit watchdog (FrozenUnitLog, issue #199) counts as a frozen bricktron, as plain functions with no
// call into the game or Unity, so they can be tested without the game (CastleStoryPlus.UnitTests). Log only: nothing
// here changes what a bricktron does.
internal static class FrozenUnitRules
{
	// Seconds between two looks at the players' bricktrons.
	public const float CheckSeconds = 2f;

	// Seconds a bricktron stays switched off, in a pool or in a task that is gone before it is reported (a move
	// between parents passes in a frame or two).
	public const float HierarchySeconds = 4f;

	// Seconds a bricktron stands without a task, an order or a reason to wait before it is reported (host only).
	public const float StallSeconds = 20f;

	// Metres a bricktron must move between two looks to count as moving.
	public const float MoveMetres = 0.3f;

	// Seconds between two lines about the same refused hire or ended-task command (the same bricktron and task).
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

		// Host: no task, no order, no movement, not in the idle group and not held, for StallSeconds.
		Stalled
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

		public bool Host;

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
		if (!facts.Host)
		{
			// The tasks run on the host; a client sees no task on any bricktron.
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

	// Whether a line about the same thing (a refused hire, an ended-task command) is written again: not within
	// RepeatSeconds of the last one.
	public static bool Repeat(float lastSeconds, float nowSeconds)
	{
		return nowSeconds - lastSeconds >= RepeatSeconds;
	}

	// Whether a parent's name marks a pool's container.
	public static bool IsPoolName(string name)
	{
		return name != null && name.IndexOf("pool", System.StringComparison.OrdinalIgnoreCase) >= 0;
	}
}
