using System.Collections.Generic;
using CastleStoryPlus.Invasion;
using NUnit.Framework;
using Cell = CastleStoryPlus.Invasion.DigPlanner.Cell;

namespace CastleStoryPlus.UnitTests.Invasion;

[TestFixture]
public class DigPlannerTests
{
	// A world of terrain: ground up to (and with) height(x, z), air above; walls lists cells that cannot be dug.
	private sealed class World
	{
		public readonly Dictionary<long, int> Heights = new Dictionary<long, int>();

		public readonly HashSet<Cell> Dug = new HashSet<Cell>();

		public readonly HashSet<Cell> Walls = new HashSet<Cell>();

		public int Ground = 10;

		public void Column(int x, int z, int height)
		{
			Heights[Key(x, z)] = height;
		}

		public int Height(int x, int z)
		{
			return Heights.TryGetValue(Key(x, z), out int h) ? h : Ground;
		}

		public bool Solid(Cell c)
		{
			return !Dug.Contains(c) && (Walls.Contains(c) || c.Y <= Height(c.X, c.Z));
		}

		public DigPlanner.Room Room(Cell c)
		{
			if (Walls.Contains(c))
			{
				return DigPlanner.Room.Blocked;
			}
			return Solid(c) ? DigPlanner.Room.Diggable : DigPlanner.Room.Open;
		}

		private static long Key(int x, int z)
		{
			return ((long)x << 32) ^ (uint)z;
		}
	}

	private static List<Cell> Plan(World world, Cell start, Cell target, List<Cell> blocks)
	{
		return DigPlanner.Plan(start, target, c => c.X == target.X && c.Z == target.Z && System.Math.Abs(c.Y - target.Y) <= 1, world.Solid, world.Room, 20000, 40, blocks);
	}

	[Test]
	public void OpenGroundNeedsNoDigging()
	{
		World world = new World();
		List<Cell> blocks = new List<Cell>();
		List<Cell> path = Plan(world, new Cell(0, 11, 0), new Cell(8, 11, 0), blocks);
		Assert.That(path, Is.Not.Null);
		Assert.That(blocks, Is.Empty);
		Assert.That(path[path.Count - 1], Is.EqualTo(new Cell(8, 11, 0)));
	}

	// A cliff 6 high from x = 3 on: the unit at its foot digs a stair up it, one step up per block across.
	[Test]
	public void ACliffIsDugAsAStairUp()
	{
		World world = new World();
		for (int x = 3; x <= 20; x++)
		{
			for (int z = -5; z <= 5; z++)
			{
				world.Column(x, z, 16);
			}
		}
		List<Cell> blocks = new List<Cell>();
		List<Cell> path = Plan(world, new Cell(0, 11, 0), new Cell(12, 17, 0), blocks);
		Assert.That(path, Is.Not.Null);
		Assert.That(blocks, Is.Not.Empty);
		Cell previous = new Cell(0, 11, 0);
		foreach (Cell cell in path)
		{
			Assert.That(System.Math.Abs(cell.Y - previous.Y), Is.LessThanOrEqualTo(1), "A step of more than one block from " + previous + " to " + cell);
			Assert.That(System.Math.Abs(cell.X - previous.X) + System.Math.Abs(cell.Z - previous.Z), Is.EqualTo(1));
			previous = cell;
		}
		// Digging the blocks in order opens the whole walk.
		foreach (Cell block in blocks)
		{
			world.Dug.Add(block);
		}
		previous = new Cell(0, 11, 0);
		foreach (Cell cell in path)
		{
			Assert.That(DigPlanner.Step(previous, cell, cell.Y - previous.Y, world.Solid, world.Room), Is.EqualTo(DigPlanner.StepCost + ((cell.Y != previous.Y) ? 1 : 0)), "The step to " + cell + " still needs digging");
			previous = cell;
		}
	}

	// A search run a few places at a time (as the game spreads it over frames) finds the same plan as one run in one go.
	[Test]
	public void ASearchRunInSlicesFindsTheSamePlan()
	{
		World world = new World();
		for (int x = 3; x <= 20; x++)
		{
			for (int z = -5; z <= 5; z++)
			{
				world.Column(x, z, 16);
			}
		}
		Cell start = new Cell(0, 11, 0);
		Cell target = new Cell(12, 17, 0);
		List<Cell> blocks = new List<Cell>();
		List<Cell> path = Plan(world, start, target, blocks);
		DigPlanner.Search search = new DigPlanner.Search(start, target, c => c.X == target.X && c.Z == target.Z && System.Math.Abs(c.Y - target.Y) <= 1, world.Solid, world.Room, 20000, 40);
		int slices = 0;
		while (!search.Run(7))
		{
			slices++;
		}
		Assert.That(slices, Is.GreaterThan(1));
		Assert.That(search.Path, Is.EqualTo(path));
		Assert.That(search.Blocks, Is.EqualTo(blocks));
	}

	// A search that runs out of places is done, with no plan.
	[Test]
	public void ASearchOutOfPlacesEndsWithNoPlan()
	{
		World world = new World();
		DigPlanner.Search search = new DigPlanner.Search(new Cell(0, 11, 0), new Cell(30, 11, 0), c => false, world.Solid, world.Room, 50, 40);
		Assert.That(search.Run(int.MaxValue), Is.True);
		Assert.That(search.Done, Is.True);
		Assert.That(search.Path, Is.Null);
		Assert.That(search.Searched, Is.EqualTo(50));
	}

	// The blocks of one step are dug top down: the head room first, the feet last.
	[Test]
	public void AStepUpDigsTheHeadRoomFirst()
	{
		List<Cell> room = new List<Cell>(DigPlanner.StepRoom(new Cell(0, 11, 0), new Cell(1, 12, 0), 1));
		Assert.That(room, Is.EqualTo(new List<Cell> { new Cell(0, 13, 0), new Cell(1, 13, 0), new Cell(1, 12, 0) }));
	}

	// An open way round a short wall is walked rather than the wall dug, a long way round is dug through.
	[Test]
	public void AShortDetourIsWalkedALongOneIsDug()
	{
		World shortWall = new World();
		for (int z = -1; z <= 1; z++)
		{
			shortWall.Column(4, z, 14);
		}
		List<Cell> blocks = new List<Cell>();
		Assert.That(Plan(shortWall, new Cell(0, 11, 0), new Cell(8, 11, 0), blocks), Is.Not.Null);
		Assert.That(blocks, Is.Empty, "The wall 3 wide was dug through instead of walked round");

		World longWall = new World();
		for (int z = -30; z <= 30; z++)
		{
			longWall.Column(4, z, 14);
		}
		Assert.That(Plan(longWall, new Cell(0, 11, 0), new Cell(8, 11, 0), blocks), Is.Not.Null);
		Assert.That(blocks, Is.Not.Empty, "The wall 61 wide was walked round instead of dug through");
	}

	// What cannot be dug is dug round; when it shuts the target off there is no plan.
	[Test]
	public void WhatCannotBeDugIsGoneRound()
	{
		World world = new World();
		for (int z = -40; z <= 40; z++)
		{
			for (int y = 11; y <= 30; y++)
			{
				world.Walls.Add(new Cell(4, y, z));
			}
		}
		List<Cell> blocks = new List<Cell>();
		List<Cell> path = Plan(world, new Cell(0, 11, 0), new Cell(8, 11, 0), blocks);
		if (path != null)
		{
			foreach (Cell block in blocks)
			{
				Assert.That(world.Walls.Contains(block), Is.False, "Planned to dig the wall at " + block);
			}
		}
	}

	[Test]
	public void NoPlanBeyondTheReach()
	{
		World world = new World();
		List<Cell> blocks = new List<Cell>();
		Assert.That(DigPlanner.Plan(new Cell(0, 11, 0), new Cell(100, 11, 0), c => c.X == 100, world.Solid, world.Room, 20000, 40, blocks), Is.Null);
	}

	[Test]
	public void TheEstimateCountsStepsAcrossOrUp()
	{
		Assert.That(DigPlanner.Estimate(new Cell(0, 0, 0), new Cell(3, 1, 4)), Is.EqualTo(7));
		Assert.That(DigPlanner.Estimate(new Cell(0, 0, 0), new Cell(1, 9, 0)), Is.EqualTo(9));
	}
}
