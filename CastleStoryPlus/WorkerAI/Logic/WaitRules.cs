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
}
