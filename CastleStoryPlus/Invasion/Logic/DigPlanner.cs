using System;
using System.Collections.Generic;

namespace CastleStoryPlus.Invasion;

// The way an enemy digs towards its raid's target when no route leads there (EnemyDigThrough, #260), as pure logic (no
// Unity, no game): an A* over the places a unit's feet can be, where each step goes one block to a side and at most one
// block up or down, onto solid ground, with the unit's body (two blocks) and its head room free, or dug free. A step
// through open air costs StepCost (one more up or down), each block dug on it DigCost more, so open ground is walked
// where it leads somewhere and the way is dug where it does not. The answer is the walk's places and the blocks to dig, in
// the order they are dug (each from the place before it, top down). Unit tests: CastleStoryPlus.UnitTests/Invasion.
internal static class DigPlanner
{
	internal const int StepCost = 1;

	// One block dug costs this many steps walked: a detour longer than this per block is dug through.
	internal const int DigCost = 6;

	internal struct Cell : IEquatable<Cell>
	{
		public readonly int X;

		public readonly int Y;

		public readonly int Z;

		public Cell(int x, int y, int z)
		{
			X = x;
			Y = y;
			Z = z;
		}

		public Cell Up(int dy)
		{
			return new Cell(X, Y + dy, Z);
		}

		public bool Equals(Cell other)
		{
			return X == other.X && Y == other.Y && Z == other.Z;
		}

		public override bool Equals(object obj)
		{
			return obj is Cell other && Equals(other);
		}

		public override int GetHashCode()
		{
			return (X * 73856093) ^ (Y * 19349663) ^ (Z * 83492791);
		}

		public override string ToString()
		{
			return "(" + X + ", " + Y + ", " + Z + ")";
		}
	}

	// What a cell holds for the walk: open air, a block the unit can dig away, or something it can neither walk
	// through nor dig (a building, a door, what cannot be broken).
	internal enum Room
	{
		Open,
		Diggable,
		Blocked
	}

	private static readonly int[] SideX = { 1, -1, 0, 0 };

	private static readonly int[] SideZ = { 0, 0, 1, -1 };

	// The plan from start to the first place where isGoal holds: the places walked (start not included) and, in blocks,
	// the blocks to dig in order. Null when no place where isGoal holds is found within maxSearch places and maxReach
	// blocks (each way) of start. solid: whether a cell is ground a unit can stand on; room: what a cell holds.
	// The search heads for target (its distance is the A*'s estimate).
	internal static List<Cell> Plan(Cell start, Cell target, Func<Cell, bool> isGoal, Func<Cell, bool> solid, Func<Cell, Room> room, int maxSearch, int maxReach, List<Cell> blocks)
	{
		blocks.Clear();
		Dictionary<Cell, int> cost = new Dictionary<Cell, int>();
		Dictionary<Cell, Cell> from = new Dictionary<Cell, Cell>();
		HashSet<Cell> closed = new HashSet<Cell>();
		Heap open = new Heap();
		cost[start] = 0;
		open.Push(Estimate(start, target), start);
		int searched = 0;
		while (open.Count > 0 && searched < maxSearch)
		{
			Cell cell = open.Pop();
			if (!closed.Add(cell))
			{
				continue;
			}
			searched++;
			if (isGoal(cell))
			{
				List<Cell> path = Path(start, cell, from);
				Blocks(start, path, room, blocks);
				return path;
			}
			int here = cost[cell];
			for (int side = 0; side < 4; side++)
			{
				for (int dy = -1; dy <= 1; dy++)
				{
					Cell next = new Cell(cell.X + SideX[side], cell.Y + dy, cell.Z + SideZ[side]);
					if (closed.Contains(next) || Math.Abs(next.X - start.X) > maxReach || Math.Abs(next.Y - start.Y) > maxReach || Math.Abs(next.Z - start.Z) > maxReach)
					{
						continue;
					}
					int step = Step(cell, next, dy, solid, room);
					if (step < 0)
					{
						continue;
					}
					int total = here + step;
					if (cost.TryGetValue(next, out int known) && known <= total)
					{
						continue;
					}
					cost[next] = total;
					from[next] = cell;
					open.Push(total + Estimate(next, target), next);
				}
			}
		}
		return null;
	}

	// The cost of the step from cell to next (dy up or down), or -1 when it cannot be made: there is no ground under
	// next, or a cell the unit passes through can neither be walked through nor dug.
	internal static int Step(Cell cell, Cell next, int dy, Func<Cell, bool> solid, Func<Cell, Room> room)
	{
		if (!solid(next.Up(-1)))
		{
			return -1;
		}
		int total = StepCost + ((dy != 0) ? 1 : 0);
		foreach (Cell c in StepRoom(cell, next, dy))
		{
			switch (room(c))
			{
				case Room.Open:
					break;
				case Room.Diggable:
					total += DigCost;
					break;
				default:
					return -1;
			}
		}
		return total;
	}

	// The cells a unit passes through on the step, in the order they are dug (top down, so nothing is dug from under
	// what is dug next): the head room it needs to go up or down, then its body (two high) where it ends up.
	internal static IEnumerable<Cell> StepRoom(Cell cell, Cell next, int dy)
	{
		if (dy == 1)
		{
			yield return cell.Up(2);
		}
		else if (dy == -1)
		{
			yield return next.Up(2);
		}
		yield return next.Up(1);
		yield return next;
	}

	// The A*'s estimate of what is left: each step moves one block to a side and at most one up or down.
	internal static int Estimate(Cell cell, Cell target)
	{
		int across = Math.Abs(cell.X - target.X) + Math.Abs(cell.Z - target.Z);
		return Math.Max(across, Math.Abs(cell.Y - target.Y)) * StepCost;
	}

	private static List<Cell> Path(Cell start, Cell end, Dictionary<Cell, Cell> from)
	{
		List<Cell> path = new List<Cell>();
		Cell at = end;
		while (!at.Equals(start))
		{
			path.Add(at);
			at = from[at];
		}
		path.Reverse();
		return path;
	}

	private static void Blocks(Cell start, List<Cell> path, Func<Cell, Room> room, List<Cell> blocks)
	{
		Cell previous = start;
		foreach (Cell cell in path)
		{
			foreach (Cell c in StepRoom(previous, cell, cell.Y - previous.Y))
			{
				if (room(c) == Room.Diggable && !blocks.Contains(c))
				{
					blocks.Add(c);
				}
			}
			previous = cell;
		}
	}

	// A binary min-heap of cells by priority (ties: the one pushed first).
	private sealed class Heap
	{
		private readonly List<long> _keys = new List<long>();

		private readonly List<Cell> _cells = new List<Cell>();

		private long _order;

		public int Count => _cells.Count;

		public void Push(int priority, Cell cell)
		{
			long key = ((long)priority << 32) | (_order++ & 0xffffffffL);
			_keys.Add(key);
			_cells.Add(cell);
			int i = _cells.Count - 1;
			while (i > 0)
			{
				int parent = (i - 1) / 2;
				if (_keys[parent] <= _keys[i])
				{
					break;
				}
				Swap(i, parent);
				i = parent;
			}
		}

		public Cell Pop()
		{
			Cell top = _cells[0];
			int last = _cells.Count - 1;
			Swap(0, last);
			_keys.RemoveAt(last);
			_cells.RemoveAt(last);
			int i = 0;
			while (true)
			{
				int left = 2 * i + 1;
				int right = left + 1;
				int smallest = i;
				if (left < _cells.Count && _keys[left] < _keys[smallest])
				{
					smallest = left;
				}
				if (right < _cells.Count && _keys[right] < _keys[smallest])
				{
					smallest = right;
				}
				if (smallest == i)
				{
					break;
				}
				Swap(i, smallest);
				i = smallest;
			}
			return top;
		}

		private void Swap(int a, int b)
		{
			long key = _keys[a];
			_keys[a] = _keys[b];
			_keys[b] = key;
			Cell cell = _cells[a];
			_cells[a] = _cells[b];
			_cells[b] = cell;
		}
	}
}
