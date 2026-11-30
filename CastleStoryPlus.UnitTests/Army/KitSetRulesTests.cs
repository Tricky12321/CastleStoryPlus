using System.Collections.Generic;
using CastleStoryPlus.Army;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Army;

[TestFixture]
public class KitSetRulesTests
{
	[Test]
	public void WholeKitsAreMadeOfOnePieceOfEveryKind()
	{
		List<List<int>> sets = KitSetRules.Group(new[] { 2, 2, 2 }, out int[] leftover);
		Assert.That(sets.Count, Is.EqualTo(2));
		Assert.That(sets[0], Is.EqualTo(new[] { 0, 1, 2 }));
		Assert.That(sets[1], Is.EqualTo(new[] { 0, 1, 2 }));
		Assert.That(leftover, Is.EqualTo(new[] { 0, 0, 0 }));
		Assert.That(KitSetRules.Granted(sets, 3), Is.EqualTo(0));
	}

	[Test]
	public void PiecesSplitOverStandsArePooledIntoOneKit()
	{
		// A sword and a shield on one stand, the helmet on another: counted together, one kit.
		List<List<int>> sets = KitSetRules.Group(new[] { 1, 1, 1 }, out int[] leftover);
		Assert.That(sets.Count, Is.EqualTo(1));
		Assert.That(leftover, Is.EqualTo(new[] { 0, 0, 0 }));
	}

	[Test]
	public void TwoOfThreeLeftOverMakeAKitWithTheMissingPieceGranted()
	{
		List<List<int>> sets = KitSetRules.Group(new[] { 2, 2, 1 }, out int[] leftover);
		Assert.That(sets.Count, Is.EqualTo(2));
		Assert.That(sets[0], Is.EqualTo(new[] { 0, 1, 2 }));
		Assert.That(sets[1], Is.EqualTo(new[] { 0, 1 }));
		Assert.That(leftover, Is.EqualTo(new[] { 0, 0, 0 }));
		Assert.That(KitSetRules.Granted(sets, 3), Is.EqualTo(1));
	}

	[Test]
	public void OneOfThreeLeftOverIsLeftAsItIs()
	{
		List<List<int>> sets = KitSetRules.Group(new[] { 2, 1, 1 }, out int[] leftover);
		Assert.That(sets.Count, Is.EqualTo(1));
		Assert.That(leftover, Is.EqualTo(new[] { 1, 0, 0 }));
	}

	[Test]
	public void ASinglePieceMakesNoKit()
	{
		List<List<int>> sets = KitSetRules.Group(new[] { 0, 0, 1 }, out int[] leftover);
		Assert.That(sets, Is.Empty);
		Assert.That(leftover, Is.EqualTo(new[] { 0, 0, 1 }));
	}

	[Test]
	public void EveryPairOfTwoKindsLeftOverMakesAKit()
	{
		// Three swords and three shields with one helmet: one whole kit, then two kits of a sword and a shield.
		List<List<int>> sets = KitSetRules.Group(new[] { 3, 3, 1 }, out int[] leftover);
		Assert.That(sets.Count, Is.EqualTo(3));
		Assert.That(KitSetRules.Granted(sets, 3), Is.EqualTo(2));
		Assert.That(leftover, Is.EqualTo(new[] { 0, 0, 0 }));
	}

	[Test]
	public void ATwoPieceKitNeedsBothPieces()
	{
		// One of two is less than two thirds of the kit.
		List<List<int>> sets = KitSetRules.Group(new[] { 2, 1 }, out int[] leftover);
		Assert.That(sets.Count, Is.EqualTo(1));
		Assert.That(leftover, Is.EqualTo(new[] { 1, 0 }));
	}

	[Test]
	public void NoPiecesMakeNoKit()
	{
		Assert.That(KitSetRules.Group(new[] { 0, 0, 0 }, out _), Is.Empty);
		Assert.That(KitSetRules.Group(null, out int[] leftover), Is.Empty);
		Assert.That(leftover, Is.Empty);
	}

	[TestCase(3, 3, true)]
	[TestCase(2, 3, true)]
	[TestCase(1, 3, false)]
	[TestCase(0, 3, false)]
	[TestCase(2, 2, true)]
	[TestCase(1, 2, false)]
	[TestCase(3, 4, true)]
	[TestCase(2, 4, false)]
	[TestCase(1, 0, false)]
	public void TwoThirdsOfTheKindsMakeAKit(int present, int kinds, bool expected)
	{
		Assert.That(KitSetRules.MakesSet(present, kinds), Is.EqualTo(expected));
	}
}
