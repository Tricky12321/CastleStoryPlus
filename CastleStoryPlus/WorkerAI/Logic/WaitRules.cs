namespace CastleStoryPlus.WorkerAI;

// The decisions of WaitTimes (shorter fixed waits in the game's work routines, #256) as plain functions, with no call
// into the game or Unity, so they can be tested without the game (CastleStoryPlus.UnitTests). WaitTimes holds the
// settings and the game side. A tick is one of the AI's fixed updates: 50 a game second (20 ms) at full frame rate.
internal static class WaitRules
{
	// The game's wait after a worker turned to face its work (Navigation.TurnTo).
	public const int GameTurnTicks = 20;

	// The default of [WorkerAI] TurnWaitTicks.
	public const int TurnTicks = 4;

	// The game's waits of a worker whose way another bricktron blocked (Navigation.GetTransferDelay): the shorter one,
	// and the longer one of the worker whose name sorts after the blocker's, so the two do not move off together.
	public const int GameBlockedTicks = 200;

	public const int GameBlockedTicksLonger = 300;

	// The default of [WorkerAI] BlockedWaitTicks.
	public const int BlockedTicks = 50;

	// The wait after a turn (gameTicks: the game's wait; setting: [WorkerAI] TurnWaitTicks). A player's worker at work
	// waits the setting; a fight (an archer turning to aim) and the enemies keep the game's wait, and the setting never
	// makes it longer.
	public static int TurnWait(int gameTicks, int setting, bool players, bool fighting)
	{
		if (!players || fighting || setting < 0 || setting >= gameTicks)
		{
			return gameTicks;
		}
		return setting;
	}

	// The wait of a blocked worker before it looks for another way (gameTicks: the game's 200 or 300; setting:
	// [WorkerAI] BlockedWaitTicks, the longer wait half as much again). A player's worker only; any other wait of the
	// game is left as it is, and the setting never makes it longer.
	public static int BlockedWait(int gameTicks, int setting, bool players)
	{
		if (!players || setting < 0)
		{
			return gameTicks;
		}
		int wait;
		if (gameTicks == GameBlockedTicks)
		{
			wait = setting;
		}
		else if (gameTicks == GameBlockedTicksLonger)
		{
			wait = setting + setting / 2;
		}
		else
		{
			return gameTicks;
		}
		return (wait < gameTicks) ? wait : gameTicks;
	}
}
