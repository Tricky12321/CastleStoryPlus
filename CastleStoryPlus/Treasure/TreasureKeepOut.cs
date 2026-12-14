using System.Collections.Generic;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using CastleStoryPlus.Core;
using HarmonyLib;
using Motus.Behavior;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Treasure;

// The players' bricktrons take no walk of their own into the ruin of a chest its guardians still guard (#197). The
// keep-out of #58 (TreasureChests.InGuardedRuin) was put on the searches known to send a worker there (material, the
// idle cleanup and repair) and #181 kept those searches to the base, but a bricktron still ran out to a guarded ruin
// now and then, paused and ran back: every other way a worker picks a place (a store, the idle walk, a task's next
// goal, the mod's own task shortcuts) could still pick one there. The keep-out is now kept where every walk starts:
// the game's Navigation.NavigateTo. A walk of a player's bricktron into a guarded ruin from outside it fails at once
// (as a walk with no way there: the task fails and the worker looks for other work), unless
// - it belongs to a player's order (a direct order, or the task it started), which still sends a bricktron there; an
//   order that goes on to errands of its own (area cleanup, pick up around, smart transfer, store into) only when the
//   player picked a place or thing in the ruin (#245);
// - the bricktron stands in the ruin and walks on away from the chest (out of it); a walk of its own deeper in or to
//   the chest is turned away also from inside (#245);
// - it is a fight: a soldier's walk (knight, archer, halberdier, arbalist; not the alchemist or artificer), a walk of a
//   member of the player's raid (sent to kill the guardians), a walk after an enemy: no errand to the ruin.
// A bricktron that stands in a guarded ruin about work of its own is steered out of it (SteerOut, #245), and only a
// bricktron whose walk went to the chest gets the "defeat the guardians" hint there (HeadsFor), not one passing by.
// A walk of its own to a place beyond the ruin is routed round it (TreasureRoutes, #273), so it does not pass the chest.
// The first time a bricktron is turned away for an errand, the errand (task, target, task group, autonomy) is written
// to the BepInEx log and BepInEx/idle.log, so a report shows what sent it. Host only: the workers' walks are made
// there; in multiplayer the host's Treasure switch decides.
internal static class TreasureKeepOut
{
	// How long after a player's order a walk still counts as that order's (before its task is the bricktron's own).
	private const float OrderGraceSeconds = 2f;

	// The player's last order to each bricktron: its task, when, and what the player picked (a place or a thing).
	private static readonly Dictionary<Labor, Task> PlayerTasks = new Dictionary<Labor, Task>();

	private static readonly Dictionary<Labor, float> PlayerOrderAt = new Dictionary<Labor, float>();

	private static readonly Dictionary<Labor, Vector3> PlayerPicks = new Dictionary<Labor, Vector3>();

	// How long after a walk of a bricktron was let through that walk still counts as the one it is on (SteerOut).
	private const float WalkSeconds = 60f;

	// Where the last walk let through of each bricktron goes (HeadsFor, SteerOut), and when it was let through.
	private static readonly Dictionary<Labor, Vector3> Heading = new Dictionary<Labor, Vector3>();

	private static readonly Dictionary<Labor, float> HeadingAt = new Dictionary<Labor, float>();

	// When each bricktron was last steered out of a guarded ruin (Time.time).
	private static readonly Dictionary<Labor, float> SteeredAt = new Dictionary<Labor, float>();

	// The errand each bricktron was last turned away for (logged once until it changes).
	private static readonly Dictionary<Labor, string> Logged = new Dictionary<Labor, string>();

	// For the DevTools' tests: how many walks were turned away in this game.
	internal static int TurnedAway { get; private set; }

	// For the DevTools' tests: how many times a bricktron was steered out of a guarded ruin in this game.
	internal static int SteeredOut { get; private set; }

	internal static void PlayerOrder(Labor labor, Task task)
	{
		if (labor == null)
		{
			return;
		}
		PlayerTasks[labor] = task;
		PlayerOrderAt[labor] = Time.time;
		if (Pick(task, out Vector3 pick))
		{
			PlayerPicks[labor] = pick;
		}
		else
		{
			PlayerPicks.Remove(labor);
		}
	}

	// The place or thing the player picked for the order: its target, or the place, thing or component it was given.
	private static bool Pick(Task task, out Vector3 pick)
	{
		pick = Vector3.zero;
		if (task == null)
		{
			return false;
		}
		try
		{
			if (task.Target != null)
			{
				pick = task.Target.transform.position;
				return true;
			}
			object value = (task.InitialPackage is IOrderPackageValue package) ? package.value : null;
			if (value is Location location && !location.IsEmpty)
			{
				pick = location.Position;
				return true;
			}
			if (value is GameObject go && go != null)
			{
				pick = go.transform.position;
				return true;
			}
			if (value is Component component && component != null)
			{
				pick = component.transform.position;
				return true;
			}
		}
		catch (System.Exception)
		{
		}
		return false;
	}

	internal static void Clear()
	{
		PlayerTasks.Clear();
		PlayerOrderAt.Clear();
		PlayerPicks.Clear();
		Heading.Clear();
		HeadingAt.Clear();
		SteeredAt.Clear();
		Logged.Clear();
#if UNITY6
		TreasureRoutes.Clear();
#endif
		TurnedAway = 0;
		SteeredOut = 0;
	}

	// A living bricktron of a player (not an AI faction, not a guardian).
	private static bool PlayersBricktron(Labor labor)
	{
		if (labor == null)
		{
			return false;
		}
		Faction faction = labor.faction;
		return faction != null && !faction.isAI && !faction.IsSpectator && Beasts.KindOf(labor) == null;
	}

	// Whether the walk of the bricktron to the place is turned away.
	internal static bool TurnsAway(Labor labor, Location location)
	{
		if (labor == null || location == null || location.IsEmpty || !TreasureChests.Active || !PlayersBricktron(labor))
		{
			return false;
		}
		Vector3 to;
		try
		{
			to = location.Position;
		}
		catch (System.Exception)
		{
			return false;
		}
		if (!TreasureChests.GuardedChestAt(to, out Vector3 chest))
		{
			Head(labor, to);
			return false;
		}
		Vector3 from = labor.transform.position;
		bool movesAway = TreasureRules.MovesAway(from.x, from.z, to.x, to.z, chest.x, chest.z);
		bool turned = TreasureRules.TurnsWalkAway(true, TreasureChests.InGuardedRuin(from), movesAway, PlayersWalk(labor), Fighting(labor, location));
		if (turned)
		{
			Heading.Remove(labor);
			HeadingAt.Remove(labor);
		}
		else
		{
			Head(labor, to);
		}
		return turned;
	}

	private static void Head(Labor labor, Vector3 to)
	{
		Heading[labor] = to;
		HeadingAt[labor] = Time.time;
	}

	// Whether the bricktron is on a walk out of every guarded ruin: one let through a short while ago that ends outside
	// them (a bricktron passing through a ruin on its way elsewhere, or one already sent out).
	private static bool WalksOut(Labor labor, float now)
	{
		return Heading.TryGetValue(labor, out Vector3 to) && HeadingAt.TryGetValue(labor, out float at) && now - at < WalkSeconds && !TreasureChests.InGuardedRuin(to);
	}

	// Whether the bricktron's last walk let into a guarded ruin goes to the chest at the place (only such a bricktron
	// gets the hint there).
	internal static bool HeadsFor(Labor labor, Vector3 chest)
	{
		bool walking = Heading.TryGetValue(labor, out Vector3 to);
		return TreasureRules.HeadsForChest(walking, to.x, to.z, chest.x, chest.z);
	}

	// A soldier (knight, archer, halberdier, arbalist), a member of a raid (the player's raid sent to kill the
	// guardians), a unit in a fight, or a walk after an enemy (a guardian).
	private static bool Fighting(Labor labor, Location location)
	{
		if (labor.Activity == Activity.Fighting || labor.Project is RaidProject2)
		{
			return true;
		}
		if (labor.Occupation != null && TreasureRules.IsSoldierJob(labor.Occupation.CurrentJob.ToString()))
		{
			return true;
		}
		GameObject target = (location != null) ? location.Object : null;
		if (target == null || target == labor.gameObject)
		{
			return false;
		}
		Labor other = target.GetComponent<Labor>();
		return other != null && (other.faction != labor.faction || Beasts.KindOf(other) != null);
	}

	// Whether the player's last order still directs the bricktron: given a moment ago, or its task still running.
	private static bool PlayerOrdered(Labor labor, out bool justOrdered, out Task task)
	{
		justOrdered = PlayerOrderAt.TryGetValue(labor, out float at) && Time.time - at < OrderGraceSeconds;
		if (!PlayerTasks.TryGetValue(labor, out task))
		{
			return false;
		}
		bool ordersTask = task != null && (labor.CurrentTask == task || labor.PendingTask == task);
		if (!ordersTask && !justOrdered)
		{
			PlayerTasks.Remove(labor);
			PlayerOrderAt.Remove(labor);
			PlayerPicks.Remove(labor);
		}
		return ordersTask;
	}

	// Whether a walk into a guarded ruin is the player's: an order that goes on to errands of its own only when the
	// player picked a place or thing in a guarded ruin.
	private static bool PlayersWalk(Labor labor)
	{
		bool ordersTask = PlayerOrdered(labor, out bool justOrdered, out Task task);
		bool chains = task != null && TreasureRules.ChainsErrands(task.Description);
		bool pickKeptOut = chains && PlayerPicks.TryGetValue(labor, out Vector3 pick) && TreasureChests.InGuardedRuin(pick);
		return TreasureRules.PlayerOrderCovers(justOrdered, ordersTask, chains, pickKeptOut);
	}

	// Whether a route of the bricktron to the place (null: not known) goes round the guarded ruins (TreasureRoutes,
	// #273): a player's bricktron's walk of its own while a chest is guarded. A player's order and a fight (as for
	// TurnsAway: a soldier, a raid, a walk after an enemy or a guardian) take the straight way, as they may go in.
	internal static bool RoutesRound(Labor labor, Location location)
	{
		if (labor == null || !TreasureChests.Active || TreasureChests.GuardedPlaces.Count == 0 || !PlayersBricktron(labor))
		{
			return false;
		}
		return !Fighting(labor, location) && !PlayersWalk(labor);
	}

	// Host, every second (TreasureChests.Check): a player's bricktron standing in a guarded ruin about work of its own is
	// sent out of it, straight away from the chest (a bricktron there when the guardians came back, or one the player
	// sent there that then took up work of its own). One the player still directs, one fighting, an idle one (the
	// player may have put it there) and one on a walk out of the ruin (passing through) are left where they are.
	internal static void SteerOut(List<Labor> units)
	{
		float now = Time.time;
		foreach (Labor labor in units)
		{
			if (!PlayersBricktron(labor) || !labor.gameObject.activeInHierarchy || !Giant.GiantBricktron.IsAlive(labor))
			{
				continue;
			}
			Vector3 at = labor.transform.position;
			if (!TreasureChests.GuardedChestAt(at, out Vector3 chest))
			{
				continue;
			}
			// A bricktron passing through on its way elsewhere is already leaving: sent out, it would turn back to its
			// way and be sent out again.
			if (WalksOut(labor, now))
			{
				continue;
			}
			Task task = labor.CurrentTask;
			bool ownWork = task != null && task.CanInterrupt;
			bool directed = PlayerOrdered(labor, out bool justOrdered, out Task unused) || justOrdered;
			float steered = SteeredAt.TryGetValue(labor, out float was) ? was : -1000f;
			if (!TreasureRules.SteersOut(true, directed, Fighting(labor, null), ownWork, now, steered))
			{
				continue;
			}
			TreasureRules.WayOut(at.x, at.z, chest.x, chest.z, out float ox, out float oz);
			int x = Mathf.RoundToInt(ox);
			int z = Mathf.RoundToInt(oz);
			XYZ to = new XYZ(x, TreasureChests.GroundAbove(x, z, Mathf.RoundToInt(at.y)), z);
			SteeredAt[labor] = now;
			SteeredOut++;
			Plugin.Log.LogInfo("Treasure: " + labor.name + " was about work of its own in the ruin of a guarded chest (" + Place(chest) + "), sent out to " + to.x + "," + to.y + "," + to.z
				+ " | task " + (!string.IsNullOrEmpty(task.Description) ? task.Description : "(task)"));
			Order.Move.WalkToward.Send(labor, Location.Of(to), Labor.DecisionSource.Character);
		}
	}

	// The errand turned away, once per bricktron and errand.
	internal static void Note(Labor labor, Location location)
	{
		TurnedAway++;
		Task task = labor.CurrentTask ?? labor.PendingTask;
		GameObject goal = (task != null) ? (task.Target ?? task.Giver) : null;
		GameObject target = location.Object;
		string errand = ((task != null) ? task.Description : "-") + "|" + ((goal != null) ? goal.name : "-") + "|" + ((target != null) ? target.name : "-");
		if (Logged.TryGetValue(labor, out string was) && was == errand)
		{
			return;
		}
		Logged[labor] = errand;
		Vector3 to = location.Position;
		string line = "Treasure: " + labor.name + " was not let walk into the ruin of a guarded chest (" + Place(to) + ") of its own accord"
			+ " | at " + Place(labor.transform.position)
			+ " | task " + ((task != null && !string.IsNullOrEmpty(task.Description)) ? task.Description : (task != null ? "(task)" : "none"))
			+ ((goal != null) ? " | goal " + goal.name + " at " + Place(goal.transform.position) : string.Empty)
			+ ((target != null) ? " | walking to " + target.name : string.Empty)
			+ " | job " + ((labor.Project != null) ? labor.Project.GetType().Name + " " + labor.Project.name : "none")
			+ " | activity " + labor.Activity
			+ " | autonomy " + ((labor.Autonomy != null) ? labor.Autonomy.Description : "-")
			+ " | carrying " + (labor.recepteur.IsEmpty() ? "nothing" : "a load");
		Plugin.Log.LogInfo(line);
		Diagnostics.IdleLog.Line("[treasure] " + line);
	}

	private static string Place(Vector3 at)
	{
		return Mathf.FloorToInt(at.x) + "," + Mathf.FloorToInt(at.y) + "," + Mathf.FloorToInt(at.z);
	}
}

// Every walk of a unit starts here (NavigationNodes' walks and runs, a task's way to its goal, the idle walk, a
// store): a walk of a player's bricktron into a guarded ruin of its own accord fails as a walk with no way there.
[Feature(Features.Treasure, Features.TreasureInfo)]
[HarmonyPatch(typeof(Navigation), nameof(Navigation.NavigateTo))]
internal static class TreasureKeepOutWalkPatch
{
	private static bool Prefix(Navigation __instance, Location location, ref Node __result)
	{
		if (!NetworkServer.active || __instance == null)
		{
			return true;
		}
		Labor labor = __instance.Labor;
		if (!TreasureKeepOut.TurnsAway(labor, location))
		{
			return true;
		}
		TreasureKeepOut.Note(labor, location);
		__result = Node.FailPathTo<Exceptions.PathInvalid>(location);
		return false;
	}
}

// The player's orders, so a bricktron the player sends into a guarded ruin still goes.
[Feature(Features.Treasure, Features.TreasureInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.SendOrder), new System.Type[] { typeof(Task), typeof(Labor.DecisionSource) })]
internal static class TreasureKeepOutOrderPatch
{
	private static void Prefix(Labor __instance, Task task, Labor.DecisionSource source)
	{
		if (source == Labor.DecisionSource.User && NetworkServer.active)
		{
			TreasureKeepOut.PlayerOrder(__instance, task);
		}
	}
}
