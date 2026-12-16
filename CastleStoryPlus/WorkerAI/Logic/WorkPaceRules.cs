namespace CastleStoryPlus.WorkerAI;

// The pace of a bricktron's search for work (FasterWorkers) as plain numbers, with no call into the game or Unity, so
// they can be tested without the game (CastleStoryPlus.UnitTests).
internal static class WorkPaceRules
{
	// The game's pace: the search runs every 10 ticks, and waits 10 ticks after it handed out an order.
	public const int GameInterval = 10;

	public const int GameWait = 10;

	// Ours: every 2 ticks, and 2 ticks after an order for work.
	public const int Interval = 2;

	public const int WorkWait = 2;

	// The wait after the instinct's order to fight. A fight order takes some ticks to start and to mark the bricktron as
	// fighting, and until then the instinct sends the next one, which throws the first out: at our pace the orders
	// came faster than one could start, and an archer stood for half a minute without a shot. So the instinct keeps
	// the game's pace, its wait and the search's interval together, whatever the interval is now.
	public static int FightWait(int interval)
	{
		int wait = GameWait + GameInterval - interval;
		return (wait < GameWait) ? GameWait : wait;
	}

	// The waits in the search, in the order they stand in it: the first follows the fight order, the rest follow work.
	public static int Wait(int index, int interval)
	{
		return (index == 0) ? FightWait(interval) : WorkWait;
	}
}
