namespace CastleStoryPlus.WorkerAI;

// The decisions of HoldAfterOrder (a bricktron waits for the player's next order after one of the player's orders) as
// plain functions, with no call into the game or Unity, so they can be tested without the game
// (CastleStoryPlus.UnitTests). HoldAfterOrder holds the state and the game side.
internal static class HoldRules
{
	// After an order that leaves it carrying something (pick up a pylon, take from a stockpile).
	public const float CarrySeconds = 15f;

	// After a dig order, carrying something or not.
	public const float DigSeconds = 10f;

	// The default of [WorkerAI] MoveHoldSeconds: after a move order (issue #211). It was 60 s; a minute of standing about
	// after every move was felt as a long wait (#256), and 15 s is still time enough to give the next order.
	public const float MoveSeconds = 15f;

	// The default of [WorkerAI] MoveHoldSeconds before #256; a config still holding it is moved to MoveSeconds.
	public const float OldMoveSeconds = 60f;

	// Why a bricktron waits after an order, if it does.
	public enum Kind
	{
		None,
		Carry,
		Dig,
		Move,
	}

	// What a player's order that ended leaves the bricktron waiting for. host: the decision runs on the host; players:
	// a bricktron of a player (not of the enemies); userOrder: the ended task was the player's order; nextOrder: another
	// order already waits (it takes over by itself); cancelled: the task was broken off by its task area or by a reset
	// (the player put it on a task, the reset of all bricktrons), not by the order's end; dig / move: the order was a
	// dig or a move order; carrying: something is in its hands; onTask: the player put it on a task (not the idle group)
	// while the order ran (it goes to that task's work, no wait).
	public static Kind Decide(bool host, bool players, bool userOrder, bool nextOrder, bool cancelled, bool dig, bool move, bool carrying, bool onTask)
	{
		if (!host || !players || !userOrder || nextOrder || cancelled)
		{
			return Kind.None;
		}
		if (dig)
		{
			return Kind.Dig;
		}
		if (move)
		{
			return onTask ? Kind.None : Kind.Move;
		}
		return carrying ? Kind.Carry : Kind.None;
	}

	// Whether a wait ends when the bricktron's player makes a new task or raises a task's priority: the wait after a move
	// does (the player has given work, and a bricktron moved next to it is the first to want), the short ones after a
	// carry or a dig are about what the bricktron holds or digs next and run out by themselves.
	public static bool EndsWithTaskOrder(Kind kind)
	{
		return kind == Kind.Move;
	}

	// The game time the wait ends at (moveSeconds: [WorkerAI] MoveHoldSeconds; 0 or less waits until the next order).
	public static float Until(Kind kind, float now, float moveSeconds)
	{
		switch (kind)
		{
			case Kind.Carry:
				return now + CarrySeconds;
			case Kind.Dig:
				return now + DigSeconds;
			case Kind.Move:
				return (moveSeconds > 0f) ? now + moveSeconds : float.PositiveInfinity;
			default:
				return now;
		}
	}

	// Whether a held bricktron still waits: until its time is up, and after a carry until its hands are empty (it put
	// the item down). A dig or move order's wait does not depend on what it carries.
	public static bool StillHeld(Kind kind, float now, float until, bool handsEmpty)
	{
		if (kind == Kind.None || now > until)
		{
			return false;
		}
		return kind != Kind.Carry || !handsEmpty;
	}
}
