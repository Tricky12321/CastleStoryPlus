using System.Collections.Generic;
using CastleStoryPlus.Treasure;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Treasure;

[TestFixture]
public class TreasureRulesTests
{
	[Test]
	public void TheRuinAndTheGuardiansGroundAreKeptOut()
	{
		// The chest itself, the ruin's wall (4 out), its rubble (up to 8) and where the guardians roam (up to 9).
		Assert.That(TreasureRules.InKeepOut(10f, 5f, 10f, 10f, 5f, 10f), Is.True);
		Assert.That(TreasureRules.InKeepOut(14f, 6f, 10f, 10f, 5f, 10f), Is.True);
		Assert.That(TreasureRules.InKeepOut(18f, 5f, 10f, 10f, 5f, 10f), Is.True);
		Assert.That(TreasureRules.InKeepOut(10f, 5f, 19f, 10f, 5f, 10f), Is.True);
	}

	[Test]
	public void TheEdgeOfTheClearingIsStillIn()
	{
		Assert.That(TreasureRules.InKeepOut(10f + TreasureRules.KeepOutRadius, 5f, 10f, 10f, 5f, 10f), Is.True);
		Assert.That(TreasureRules.InKeepOut(10f + TreasureRules.KeepOutRadius + 0.1f, 5f, 10f, 10f, 5f, 10f), Is.False);
	}

	[Test]
	public void TheDistanceIsMeasuredAcrossNotAlongTheAxes()
	{
		// 9 and 9 across is 12.7 away: out, although each axis alone is within 12.
		Assert.That(TreasureRules.InKeepOut(19f, 5f, 19f, 10f, 5f, 10f), Is.False);
		Assert.That(TreasureRules.InKeepOut(18f, 5f, 18f, 10f, 5f, 10f), Is.True);
	}

	[Test]
	public void FarAboveOrBelowIsNotInTheRuin()
	{
		Assert.That(TreasureRules.InKeepOut(10f, 5f + TreasureRules.KeepOutHeight, 10f, 10f, 5f, 10f), Is.True);
		Assert.That(TreasureRules.InKeepOut(10f, 5f + TreasureRules.KeepOutHeight + 1f, 10f, 10f, 5f, 10f), Is.False);
		Assert.That(TreasureRules.InKeepOut(10f, 5f - TreasureRules.KeepOutHeight - 1f, 10f, 10f, 5f, 10f), Is.False);
	}

	[Test]
	public void AnyGuardedChestCounts()
	{
		List<float> guarded = new List<float> { 0f, 0f, 0f, 100f, 20f, 100f };
		Assert.That(TreasureRules.InAnyKeepOut(3f, 0f, 3f, guarded), Is.True);
		Assert.That(TreasureRules.InAnyKeepOut(105f, 21f, 95f, guarded), Is.True);
		Assert.That(TreasureRules.InAnyKeepOut(50f, 10f, 50f, guarded), Is.False);
	}

	[Test]
	public void NoGuardedChestKeepsNothingOut()
	{
		Assert.That(TreasureRules.InAnyKeepOut(0f, 0f, 0f, new List<float>()), Is.False);
		// A list cut short (not three by three) reads only its whole chests.
		Assert.That(TreasureRules.InAnyKeepOut(0f, 0f, 0f, new List<float> { 0f, 0f }), Is.False);
	}

	[Test]
	public void OnlyAnUnopenedGuardedChestKeepsOut()
	{
		Assert.That(TreasureRules.KeepsOut(opened: false, guarded: true), Is.True);
		Assert.That(TreasureRules.KeepsOut(opened: false, guarded: false), Is.False);
		Assert.That(TreasureRules.KeepsOut(opened: true, guarded: true), Is.False);
		Assert.That(TreasureRules.KeepsOut(opened: true, guarded: false), Is.False);
	}


	[Test]
	public void AnOwnWalkIntoAGuardedRuinIsTurnedAway()
	{
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: false, movesAway: false, playerOrder: false, fighting: false), Is.True);
		// From outside, a walk that ends further from the chest than the walker stands is still a walk in.
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: false, movesAway: true, playerOrder: false, fighting: false), Is.True);
	}

	[Test]
	public void AWalkElsewhereIsNotTurnedAway()
	{
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: false, walkerKeptOut: false, movesAway: false, playerOrder: false, fighting: false), Is.False);
		// Walking out of a ruin, or on past it, is never held up.
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: false, walkerKeptOut: true, movesAway: false, playerOrder: false, fighting: false), Is.False);
	}

	[Test]
	public void APlayersOrderStillSendsABricktronIn()
	{
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: false, movesAway: false, playerOrder: true, fighting: false), Is.False);
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: true, movesAway: false, playerOrder: true, fighting: false), Is.False);
	}

	[Test]
	public void ABricktronInTheRuinIsNotLetWalkDeeperInOfItsOwnAccord()
	{
		// #245: a bricktron already inside (sent there, or there when the guardians came back) went on to the chest.
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: true, movesAway: false, playerOrder: false, fighting: false), Is.True);
	}

	[Test]
	public void ABricktronInTheRuinMayWalkAwayFromTheChest()
	{
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: true, movesAway: true, playerOrder: false, fighting: false), Is.False);
	}

	[Test]
	public void FightingIsNoErrand()
	{
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: false, movesAway: false, playerOrder: false, fighting: true), Is.False);
		Assert.That(TreasureRules.TurnsWalkAway(destinationKeptOut: true, walkerKeptOut: true, movesAway: false, playerOrder: false, fighting: true), Is.False);
	}

	[Test]
	public void AWalkAwayIsOneThatEndsFurtherFromTheChest()
	{
		Assert.That(TreasureRules.MovesAway(4f, 0f, 8f, 0f, 0f, 0f), Is.True);
		Assert.That(TreasureRules.MovesAway(4f, 0f, 2f, 0f, 0f, 0f), Is.False);
		// The same distance (round the chest) is no walk away; height is not counted.
		Assert.That(TreasureRules.MovesAway(4f, 0f, 0f, 4f, 0f, 0f), Is.False);
		Assert.That(TreasureRules.MovesAway(4f, 0f, -5f, 0f, 0f, 0f), Is.True);
	}

	[Test]
	public void OwnPackGuardsItsChestWhereverItRoams()
	{
		// #245: a pack lured 40 blocks off (beyond the old 22 and the leash) still guards its chest.
		Assert.That(TreasureRules.GuardsChest(linked: true, linkDx: 0f, linkDz: 0f, gx: 40f, gy: 0f, gz: 0f), Is.True);
		Assert.That(TreasureRules.GuardsChest(linked: true, linkDx: 1f, linkDz: -1f, gx: 2f, gy: 0f, gz: 2f), Is.True);
		Assert.That(TreasureRules.GuardsChest(linked: true, linkDx: TreasureRules.LinkReach, linkDz: 0f, gx: 0f, gy: 0f, gz: 0f), Is.True);
	}

	[Test]
	public void AnotherChestsPackDoesNotGuardIt()
	{
		Assert.That(TreasureRules.GuardsChest(linked: true, linkDx: 35f, linkDz: 0f, gx: 5f, gy: 0f, gz: 0f), Is.False);
		Assert.That(TreasureRules.GuardsChest(linked: true, linkDx: TreasureRules.LinkReach + 0.1f, linkDz: 0f, gx: 0f, gy: 0f, gz: 0f), Is.False);
	}

	[Test]
	public void AGuardianWithoutAPackGuardsWithinTheLeash()
	{
		Assert.That(TreasureRules.GuardsChest(linked: false, linkDx: 0f, linkDz: 0f, gx: 25f, gy: 0f, gz: 0f), Is.True);
		Assert.That(TreasureRules.GuardsChest(linked: false, linkDx: 0f, linkDz: 0f, gx: TreasureRules.LeashRadius, gy: 0f, gz: 0f), Is.True);
		Assert.That(TreasureRules.GuardsChest(linked: false, linkDx: 0f, linkDz: 0f, gx: TreasureRules.LeashRadius + 0.1f, gy: 0f, gz: 0f), Is.False);
		Assert.That(TreasureRules.GuardsChest(linked: false, linkDx: 0f, linkDz: 0f, gx: 20f, gy: 20f, gz: 20f), Is.False);
	}

	[Test]
	public void EveryChestIsGuardedWhileTheWorldSettles()
	{
		Assert.That(TreasureRules.Guarded(guardianGuards: false, now: 10f, settledAt: 10f + TreasureRules.SettleSeconds), Is.True);
		Assert.That(TreasureRules.Guarded(guardianGuards: false, now: 15f, settledAt: 15f), Is.False);
		Assert.That(TreasureRules.Guarded(guardianGuards: true, now: 100f, settledAt: 0f), Is.True);
		Assert.That(TreasureRules.Guarded(guardianGuards: false, now: 100f, settledAt: 0f), Is.False);
	}

	[Test]
	public void OnlyRealSoldiersAreFighters()
	{
		Assert.That(TreasureRules.IsSoldierJob("Knight"), Is.True);
		Assert.That(TreasureRules.IsSoldierJob("Archer"), Is.True);
		Assert.That(TreasureRules.IsSoldierJob("Halberdier"), Is.True);
		Assert.That(TreasureRules.IsSoldierJob("Arbalist"), Is.True);
		Assert.That(TreasureRules.IsSoldierJob("Builder"), Is.False);
		Assert.That(TreasureRules.IsSoldierJob("Alchemist"), Is.False);
		Assert.That(TreasureRules.IsSoldierJob("Artificer"), Is.False);
		Assert.That(TreasureRules.IsSoldierJob(null), Is.False);
	}

	[Test]
	public void TheOrdersThatGoOnToErrandsOfTheirOwn()
	{
		Assert.That(TreasureRules.ChainsErrands("CleanUp"), Is.True);
		Assert.That(TreasureRules.ChainsErrands("PickUpAround"), Is.True);
		Assert.That(TreasureRules.ChainsErrands("SmartTransfer"), Is.True);
		Assert.That(TreasureRules.ChainsErrands("GoStoreInto"), Is.True);
		Assert.That(TreasureRules.ChainsErrands("WalkToward"), Is.False);
		Assert.That(TreasureRules.ChainsErrands(string.Empty), Is.False);
		Assert.That(TreasureRules.ChainsErrands(null), Is.False);
	}

	[Test]
	public void APlainOrderCoversItsWholeTask()
	{
		Assert.That(TreasureRules.PlayerOrderCovers(justOrdered: true, ordersTask: false, chains: false, pickKeptOut: false), Is.True);
		Assert.That(TreasureRules.PlayerOrderCovers(justOrdered: false, ordersTask: true, chains: false, pickKeptOut: false), Is.True);
		Assert.That(TreasureRules.PlayerOrderCovers(justOrdered: false, ordersTask: false, chains: false, pickKeptOut: true), Is.False);
	}

	[Test]
	public void AChainingOrderCoversTheRuinOnlyWhenThePlayerPickedThere()
	{
		// #245: an area cleanup or pick up beside the ruin no longer sends the bricktron on into it.
		Assert.That(TreasureRules.PlayerOrderCovers(justOrdered: true, ordersTask: true, chains: true, pickKeptOut: false), Is.False);
		Assert.That(TreasureRules.PlayerOrderCovers(justOrdered: false, ordersTask: true, chains: true, pickKeptOut: false), Is.False);
		Assert.That(TreasureRules.PlayerOrderCovers(justOrdered: false, ordersTask: true, chains: true, pickKeptOut: true), Is.True);
		Assert.That(TreasureRules.PlayerOrderCovers(justOrdered: false, ordersTask: false, chains: true, pickKeptOut: true), Is.False);
	}

	[Test]
	public void ABricktronAboutItsOwnWorkInTheRuinIsSteeredOut()
	{
		Assert.That(TreasureRules.SteersOut(inKeepOut: true, playerOrder: false, fighting: false, ownWork: true, now: 50f, steeredAt: -1000f), Is.True);
		Assert.That(TreasureRules.SteersOut(inKeepOut: false, playerOrder: false, fighting: false, ownWork: true, now: 50f, steeredAt: -1000f), Is.False);
		Assert.That(TreasureRules.SteersOut(inKeepOut: true, playerOrder: true, fighting: false, ownWork: true, now: 50f, steeredAt: -1000f), Is.False);
		Assert.That(TreasureRules.SteersOut(inKeepOut: true, playerOrder: false, fighting: true, ownWork: true, now: 50f, steeredAt: -1000f), Is.False);
		// An idle one (the player may have put it there) stays.
		Assert.That(TreasureRules.SteersOut(inKeepOut: true, playerOrder: false, fighting: false, ownWork: false, now: 50f, steeredAt: -1000f), Is.False);
	}

	[Test]
	public void ABricktronIsNotSteeredAgainAtOnce()
	{
		Assert.That(TreasureRules.SteersOut(inKeepOut: true, playerOrder: false, fighting: false, ownWork: true, now: 50f, steeredAt: 50f - TreasureRules.SteerSeconds + 0.5f), Is.False);
		Assert.That(TreasureRules.SteersOut(inKeepOut: true, playerOrder: false, fighting: false, ownWork: true, now: 50f, steeredAt: 50f - TreasureRules.SteerSeconds), Is.True);
	}

	[Test]
	public void TheWayOutLeadsStraightAwayBeyondTheKeepOut()
	{
		TreasureRules.WayOut(13f, 10f, 10f, 10f, out float ox, out float oz);
		Assert.That(ox, Is.EqualTo(10f + TreasureRules.KeepOutRadius + TreasureRules.WayOutMargin).Within(0.001f));
		Assert.That(oz, Is.EqualTo(10f).Within(0.001f));
		TreasureRules.WayOut(10f, 6f, 10f, 10f, out ox, out oz);
		Assert.That(ox, Is.EqualTo(10f).Within(0.001f));
		Assert.That(oz, Is.EqualTo(10f - TreasureRules.KeepOutRadius - TreasureRules.WayOutMargin).Within(0.001f));
		Assert.That(TreasureRules.InKeepOut(ox, 0f, oz, 10f, 0f, 10f), Is.False);
	}

	[Test]
	public void OnTheChestTheWayOutStillLeadsOut()
	{
		TreasureRules.WayOut(10f, 10f, 10f, 10f, out float ox, out float oz);
		Assert.That(float.IsNaN(ox) || float.IsNaN(oz), Is.False);
		Assert.That(TreasureRules.InKeepOut(ox, 0f, oz, 10f, 0f, 10f), Is.False);
	}

	[Test]
	public void OnlyABricktronWhoseWalkEndsAtTheChestIsHeadingForIt()
	{
		Assert.That(TreasureRules.HeadsForChest(walking: true, tx: 11f, tz: 11f, cx: 10f, cz: 10f), Is.True);
		Assert.That(TreasureRules.HeadsForChest(walking: true, tx: 10f + TreasureRules.HintReach, tz: 10f, cx: 10f, cz: 10f), Is.True);
		// A walk through the ruin to beyond it is passing by.
		Assert.That(TreasureRules.HeadsForChest(walking: true, tx: 30f, tz: 10f, cx: 10f, cz: 10f), Is.False);
		Assert.That(TreasureRules.HeadsForChest(walking: false, tx: 10f, tz: 10f, cx: 10f, cz: 10f), Is.False);
	}

	[Test]
	public void TheChestWhoseKeepOutHoldsAPlace()
	{
		List<float> guarded = new List<float> { 0f, 0f, 0f, 100f, 20f, 100f };
		Assert.That(TreasureRules.KeptOutBy(3f, 0f, 3f, guarded), Is.EqualTo(0));
		Assert.That(TreasureRules.KeptOutBy(105f, 21f, 95f, guarded), Is.EqualTo(1));
		Assert.That(TreasureRules.KeptOutBy(50f, 10f, 50f, guarded), Is.EqualTo(-1));
		Assert.That(TreasureRules.KeptOutBy(0f, 0f, 0f, new List<float> { 0f, 0f }), Is.EqualTo(-1));
	}

	[Test]
	public void ARouteStepPaysForAPlaceThatReachesIntoAGuardedRuin()
	{
		List<float> guarded = new List<float> { 100f, 10f, 100f };
		// One column: in by its middle, also just beyond the keep-out's edge (RouteMargin), out further.
		Assert.That(TreasureRules.RuinCoverage(100, 100, 1, guarded), Is.EqualTo(1f));
		Assert.That(TreasureRules.RuinCoverage(112, 100, 1, guarded), Is.EqualTo(1f));
		Assert.That(TreasureRules.RuinCoverage(113, 100, 1, guarded), Is.EqualTo(1f));
		Assert.That(TreasureRules.RuinCoverage(114, 100, 1, guarded), Is.EqualTo(0f));
		// A coarse place of 4 x 4 wholly in it, one wholly out, and one across the ruin's edge counts whole: its route is
		// unrolled to voxels without the route's weights.
		Assert.That(TreasureRules.RuinCoverage(98, 98, 4, guarded), Is.EqualTo(1f));
		Assert.That(TreasureRules.RuinCoverage(120, 120, 4, guarded), Is.EqualTo(0f));
		Assert.That(TreasureRules.RuinCoverage(112, 98, 4, guarded), Is.EqualTo(1f));
		Assert.That(TreasureRules.RuinCoverage(114, 98, 4, guarded), Is.EqualTo(0f));
		// A place bigger than the ruin round it, and one whose corner only just reaches in.
		Assert.That(TreasureRules.RuinCoverage(68, 68, 64, guarded), Is.EqualTo(1f));
		Assert.That(TreasureRules.RuinCoverage(109, 109, 16, guarded), Is.EqualTo(1f));
		Assert.That(TreasureRules.RuinCoverage(110, 110, 16, guarded), Is.EqualTo(0f));
	}

	[Test]
	public void NoGuardedChestMeansNoRuinOnTheRoute()
	{
		Assert.That(TreasureRules.RuinCoverage(100, 100, 1, new List<float>()), Is.EqualTo(0f));
		Assert.That(TreasureRules.RuinCoverage(100, 100, 8, null), Is.EqualTo(0f));
	}

	// A straight route along z = 100 from x = from to x = to, one column a step.
	private static List<int[]> Line(int from, int to)
	{
		List<int[]> route = new List<int[]>();
		int step = (to >= from) ? 1 : -1;
		for (int x = from; x != to + step; x += step)
		{
			route.Add(new[] { x, 100 });
		}
		return route;
	}

	private static bool Crosses(List<int[]> route, List<float> guarded)
	{
		return TreasureRules.RouteCrossesRuin(route, (int[] c) => c[0], (int[] c) => c[1], guarded);
	}

	[Test]
	public void ARouteThroughARuinCrossesIt()
	{
		List<float> guarded = new List<float> { 100f, 10f, 100f };
		Assert.That(Crosses(Line(60, 140), guarded), Is.True);
		Assert.That(Crosses(Line(60, 80), guarded), Is.False);
	}

	[Test]
	public void ARouteOutOfOrIntoItsOwnRuinDoesNotCrossIt()
	{
		List<float> guarded = new List<float> { 100f, 10f, 100f };
		Assert.That(Crosses(Line(100, 60), guarded), Is.False);
		Assert.That(Crosses(Line(60, 100), guarded), Is.False);
		// Within the one ruin.
		Assert.That(Crosses(Line(95, 105), guarded), Is.False);
	}

	[Test]
	public void ARouteFromOneRuinThroughAnotherCrossesTheOther()
	{
		// Ruin A round x = 100, ruin B round x = 160: a start in A does not let the route through B.
		List<float> guarded = new List<float> { 100f, 10f, 100f, 160f, 10f, 100f };
		Assert.That(Crosses(Line(100, 200), guarded), Is.True);
		Assert.That(Crosses(Line(200, 100), guarded), Is.True);
		// From A into B: both ends' ruins, nothing in between.
		Assert.That(Crosses(Line(100, 160), guarded), Is.False);
		// From A out, past nothing.
		Assert.That(Crosses(Line(100, 130), guarded), Is.False);
	}

	[Test]
	public void ARouteThatLeavesItsRuinAndComesBackCrossesIt()
	{
		List<float> guarded = new List<float> { 100f, 10f, 100f };
		List<int[]> route = Line(100, 120);
		route.AddRange(Line(119, 80));
		Assert.That(Crosses(route, guarded), Is.True);
	}

	[Test]
	public void SameRuinNeedsOneChestForBoth()
	{
		List<float> guarded = new List<float> { 100f, 10f, 100f, 160f, 10f, 100f };
		Assert.That(TreasureRules.SameRuin(95, 100, 105, 100, guarded), Is.True);
		Assert.That(TreasureRules.SameRuin(100, 100, 160, 100, guarded), Is.False);
		Assert.That(TreasureRules.SameRuin(100, 100, 130, 100, guarded), Is.False);
		Assert.That(TreasureRules.SameRuin(100, 100, 100, 100, null), Is.False);
	}
}
