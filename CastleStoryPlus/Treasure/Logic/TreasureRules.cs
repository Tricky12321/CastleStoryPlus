using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Treasure;

// The treasure's keep-out rule as plain functions of numbers, with no call into the game or Unity, so it can be tested
// without the game (CastleStoryPlus.UnitTests). TreasureChests holds the state and the game side.
internal static class TreasureRules
{
	// How far round a guarded chest (across, in blocks) the players' workers take no work of their own: the ruin, its
	// rubble and the ground its guardians roam (up to 9 from the chest), up to the edge of its clearing.
	public const float KeepOutRadius = 12f;

	// How far above or below the chest the keep-out reaches (a ruin is low; a cliff's foot or top nearby is not in it).
	public const float KeepOutHeight = 8f;

	// How far a guardian may go from its chest before it is sent back (TreasureChests' leash). A guardian with no link to
	// a chest (its guard raid lost, or not loaded yet) guards every chest within this reach (#245).
	public const float LeashRadius = 30f;

	// How far a guard raid's beacon may lie from a chest (across) and still be that chest's: the beacon is put on the
	// chest's spot, rounded to a block.
	public const float LinkReach = 3f;

	// How long after a world is loaded or placed no chest opens and every unopened one counts as guarded: the guardians'
	// kind (their saved variant) and raid may not be back in the first moments, and the chests were open until the
	// first look at them (#245).
	public const float SettleSeconds = 5f;

	// How near the chest (across) a bricktron's walk must end for the bricktron to be on its way to the chest: only such a
	// bricktron gets the "defeat the guardians" hint, not one passing by (#245).
	public const float HintReach = 3f;

	// How far beyond the keep-out (across) a bricktron steered out of a guarded ruin is sent.
	public const float WayOutMargin = 2f;

	// How long after a bricktron was steered out of a guarded ruin it is not steered again.
	public const float SteerSeconds = 10f;

	// The orders of the player that go on to errands of their own (the game's area cleanup, the mod's pick up around,
	// the game's smart transfer and store into): their task picks further places itself after the player's pick (#245).
	private static readonly HashSet<string> ChainingOrders = new HashSet<string> { "CleanUp", "PickUpAround", "SmartTransfer", "GoStoreInto" };

	// The real soldiers' jobs (Occupation.Job's names): their walks are fights, not errands. The alchemist and the
	// artificer are crafters (#245).
	private static readonly HashSet<string> SoldierJobs = new HashSet<string> { "Halberdier", "Knight", "Archer", "Arbalist" };

	// Whether a place (x, y, z) lies in the keep-out of a chest at (cx, cy, cz).
	public static bool InKeepOut(float x, float y, float z, float cx, float cy, float cz)
	{
		float dx = x - cx;
		float dz = z - cz;
		float dy = y - cy;
		return dx * dx + dz * dz <= KeepOutRadius * KeepOutRadius && dy <= KeepOutHeight && dy >= -KeepOutHeight;
	}

	// Whether a place lies in the keep-out of any of the guarded chests (x, y, z three by three).
	public static bool InAnyKeepOut(float x, float y, float z, List<float> guarded)
	{
		return KeptOutBy(x, y, z, guarded) >= 0;
	}

	// The index (counted in chests, not in floats) of the first guarded chest whose keep-out holds the place, or -1.
	public static int KeptOutBy(float x, float y, float z, List<float> guarded)
	{
		for (int i = 0; i + 2 < guarded.Count; i += 3)
		{
			if (InKeepOut(x, y, z, guarded[i], guarded[i + 1], guarded[i + 2]))
			{
				return i / 3;
			}
		}
		return -1;
	}

	// Whether a chest keeps the players' workers out: one not opened yet while it is guarded.
	public static bool KeepsOut(bool opened, bool guarded)
	{
		return !opened && guarded;
	}

	// Whether a living guardian guards a chest (#245): one of the chest's own pack (its guard raid's beacon at the
	// chest, linkDx/linkDz from it) wherever it is, one of another chest's pack never, and one with no pack when it is
	// within LeashRadius (gx, gy, gz from the chest). A pack lured away from its chest still guards it.
	public static bool GuardsChest(bool linked, float linkDx, float linkDz, float gx, float gy, float gz)
	{
		if (linked)
		{
			return linkDx * linkDx + linkDz * linkDz <= LinkReach * LinkReach;
		}
		return gx * gx + gy * gy + gz * gz <= LeashRadius * LeashRadius;
	}

	// Whether a chest counts as guarded now: a guardian guards it, or the world was loaded or placed too short a while
	// ago to tell (now before settledAt).
	public static bool Guarded(bool guardianGuards, float now, float settledAt)
	{
		return guardianGuards || now < settledAt;
	}

	// Whether the job (Occupation.Job's name) is a soldier's.
	public static bool IsSoldierJob(string job)
	{
		return job != null && SoldierJobs.Contains(job);
	}

	// Whether the order (its task's description) goes on to errands of its own.
	public static bool ChainsErrands(string description)
	{
		return description != null && ChainingOrders.Contains(description);
	}

	// Whether a walk counts as the player's order (#245): a walk just after the order, or one of the task the player
	// gave. An order that goes on to errands of its own covers its walks into a guarded ruin only when the player picked
	// a place or thing in that ruin: an area cleanup or a pick up beside a ruin no longer sends a bricktron on into it.
	public static bool PlayerOrderCovers(bool justOrdered, bool ordersTask, bool chains, bool pickKeptOut)
	{
		if (!justOrdered && !ordersTask)
		{
			return false;
		}
		return !chains || pickKeptOut;
	}

	// Whether a walk leads away from a chest (across): it ends further from the chest than the walker stands now.
	public static bool MovesAway(float wx, float wz, float tx, float tz, float cx, float cz)
	{
		float wdx = wx - cx;
		float wdz = wz - cz;
		float tdx = tx - cx;
		float tdz = tz - cz;
		return tdx * tdx + tdz * tdz > wdx * wdx + wdz * wdz;
	}

	// Whether a walk of a player's bricktron is turned away (#197, #245): one into the keep-out of a guarded chest of
	// the bricktron's own accord, also from inside the ruin (a bricktron in the ruin, sent there by the player or there
	// when the guardians came back, took up work there and went to the chest). A player's order still sends it there, a
	// bricktron inside may walk on away from the chest (out of the ruin), and fighting is no errand: a soldier, a member
	// of the player's raid (sent to kill the guardians) and a walk after an enemy are never held up.
	public static bool TurnsWalkAway(bool destinationKeptOut, bool walkerKeptOut, bool movesAway, bool playerOrder, bool fighting)
	{
		if (!destinationKeptOut || playerOrder || fighting)
		{
			return false;
		}
		return !(walkerKeptOut && movesAway);
	}

	// Whether a bricktron standing in a guarded ruin is steered out of it (#245): one about work of its own (a task not
	// the player's), not fighting, and not steered a short while ago.
	public static bool SteersOut(bool inKeepOut, bool playerOrder, bool fighting, bool ownWork, float now, float steeredAt)
	{
		return inKeepOut && !playerOrder && !fighting && ownWork && now - steeredAt >= SteerSeconds;
	}

	// Where a bricktron at (x, z) in the keep-out of a chest at (cx, cz) is steered to: straight away from the chest,
	// WayOutMargin beyond the keep-out (one standing on the chest goes along +x).
	public static void WayOut(float x, float z, float cx, float cz, out float ox, out float oz)
	{
		float dx = x - cx;
		float dz = z - cz;
		float length = (float)Math.Sqrt(dx * dx + dz * dz);
		if (length < 0.001f)
		{
			dx = 1f;
			dz = 0f;
			length = 1f;
		}
		float reach = KeepOutRadius + WayOutMargin;
		ox = cx + dx / length * reach;
		oz = cz + dz / length * reach;
	}

	// About how many blocks longer a route of a bricktron's own may get to go round the ruin of a guarded chest instead
	// of through it (#273): the same price as a no-go zone of the default strength (NoGoRules.StepPenalty).
	public const int RouteStrength = 60;

	// How far beyond the keep-out (across) a route of a bricktron's own pays for a guarded ruin, so that the line it
	// walks between two places of the route never cuts the keep-out's edge.
	public const float RouteMargin = 1f;

	// The share (0 or 1) of the square of size x size voxel columns from column (x, z) a route step into that place
	// pays for (#273): all of it as soon as the middle of any of its columns lies in the keep-out of one of the guarded
	// chests (x, y, z three by three), with RouteMargin, across only. A coarse place of the route graph that only
	// touches the ruin counts whole: the voxels of a coarse route are unrolled later without the route's weights, so a
	// place that paid only for its share let the walked route cut the ruin's edge. A column's middle is at its whole
	// coordinates.
	public static float RuinCoverage(int x, int z, int size, List<float> guarded)
	{
		if (guarded == null || guarded.Count < 3)
		{
			return 0f;
		}
		if (size < 1)
		{
			size = 1;
		}
		float r2 = (KeepOutRadius + RouteMargin) * (KeepOutRadius + RouteMargin);
		for (int i = 0; i + 2 < guarded.Count; i += 3)
		{
			float cx = guarded[i];
			float cz = guarded[i + 2];
			// The middle of the square's column nearest the chest.
			float dx = Math.Max(x, Math.Min(cx, x + size - 1)) - cx;
			float dz = Math.Max(z, Math.Min(cz, z + size - 1)) - cz;
			if (dx * dx + dz * dz <= r2)
			{
				return 1f;
			}
		}
		return 0f;
	}

	// Whether one column (its middle at whole coordinates) lies in the route keep-out of the guarded chest at index (a
	// multiple of 3 in guarded), as RuinCoverage counts a column.
	private static bool InRuin(int x, int z, List<float> guarded, int index)
	{
		float r = KeepOutRadius + RouteMargin;
		float dx = x - guarded[index];
		float dz = z - guarded[index + 2];
		return dx * dx + dz * dz <= r * r;
	}

	// Whether two columns lie in the route keep-out of one and the same guarded chest.
	public static bool SameRuin(int x1, int z1, int x2, int z2, List<float> guarded)
	{
		if (guarded == null)
		{
			return false;
		}
		for (int i = 0; i + 2 < guarded.Count; i += 3)
		{
			if (InRuin(x1, z1, guarded, i) && InRuin(x2, z2, guarded, i))
			{
				return true;
			}
		}
		return false;
	}

	// Whether a route (its columns from start to end, read through x and z) leads through a guarded ruin it should go
	// round (NavMeshRoutes, #273). A route that starts in a ruin may walk out of that ruin, and one that ends in a ruin
	// may walk into it, as the weighted search's would; any other column of the route in a ruin (another ruin on the
	// way, or the start's ruin entered again) is a crossing.
	public static bool RouteCrossesRuin<T>(List<T> route, Func<T, int> x, Func<T, int> z, List<float> guarded)
	{
		if (route == null || route.Count < 3 || guarded == null || guarded.Count < 3)
		{
			return false;
		}
		int sx = x(route[0]);
		int sz = z(route[0]);
		int ex = x(route[route.Count - 1]);
		int ez = z(route[route.Count - 1]);
		int lo = 1;
		while (lo < route.Count - 1 && SameRuin(sx, sz, x(route[lo]), z(route[lo]), guarded))
		{
			lo++;
		}
		int hi = route.Count - 2;
		while (hi >= lo && SameRuin(ex, ez, x(route[hi]), z(route[hi]), guarded))
		{
			hi--;
		}
		for (int i = lo; i <= hi; i++)
		{
			if (RuinCoverage(x(route[i]), z(route[i]), 1, guarded) > 0f)
			{
				return true;
			}
		}
		return false;
	}

	// Whether a bricktron by a guarded chest is on its way to it: its walk ends within HintReach of the chest (across).
	public static bool HeadsForChest(bool walking, float tx, float tz, float cx, float cz)
	{
		float dx = tx - cx;
		float dz = tz - cz;
		return walking && dx * dx + dz * dz <= HintReach * HintReach;
	}
}
