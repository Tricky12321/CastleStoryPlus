using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Lifecycle.Pooling;
using UnityEngine;

namespace CastleStoryPlus.Invasion;

// The units of an enemy wave's raid, for EnemyDigThrough (#260) and EnemyStuckReset (#213).
internal static class WaveRaiders
{
	// A unit of an enemy wave's raid (not a defending raid's, not a treasure guard, not a beast); breaks: only one that
	// breaks its way (corruptron, biftron, minitron, magitron).
	internal static bool Is(Labor labor, bool breaks, out RaidProject2 raid)
	{
		raid = null;
		if (labor.IsNullOrReleased() || labor.faction == null || !labor.faction.isAI || labor.Profession == null || !labor.gameObject.activeInHierarchy)
		{
			return false;
		}
		if (breaks && !labor.Profession.CanMakeWay())
		{
			return false;
		}
#if !ESSENTIALS
		if (Treasure.Beasts.KindOf(labor) != null)
		{
			return false;
		}
#endif
		raid = labor.Project as RaidProject2;
		if (raid == null || raid.IsNullOrReleased() || (raid is RaidProject defending && defending.IsDefensive))
		{
			return false;
		}
#if !ESSENTIALS
		if (Treasure.TreasureChests.IsGuardRaid(raid.gameObject))
		{
			return false;
		}
#endif
		return true;
	}

	// Whether the unit stands in its raid's target zone (where the raid only waits, patrols or fights).
	internal static bool InZone(RaidProject2 raid, Vector3 at)
	{
		return Vector3.Distance(raid.BalisePosition.ToVector3(), at) < raid.BaliseRadius;
	}
}
