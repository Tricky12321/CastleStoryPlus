using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Assets;
using Brix.Engine;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Economy;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Resource targets (the "Priorities" window): per team, a minimum and a maximum stock for each resource of
// ResourcePriority's table, and whether the workshops queue recipes on their own (WorkshopTargets) or are only
// weighed. Kept like the priorities themselves: the host holds them, saves them with the world (an extra
// "resourceTargets" property on the faction) and sends them to the players in a mod message of its own (ObjectExtras);
// a client sets its own team's at once and tells the host.
//
// What a target does, on the host (TargetRules): a resource under its minimum is wanted most (+2 priority steps),
// over its maximum it waits (-2 steps, never down to "never"). That moves
//   - the resource's own priority (ResourcePriority.Effective: which block, tree, loose item or ingredient), in place
//     of SmartDistribution's scarcity boost, which is off for a resource with a target;
//   - the priority of the task that yields it against the other tasks (TaskAdjust: a quarry and an ore mine by their
//     blocks, a harvest area by its trees, plants and rocks, a workshop by what its recipe makes), so two tasks of the
//     same priority are told apart by what the team lacks, not by which was made first.
// A resource without a target is as before.
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
internal static class ResourceTargets
{
	private const int SetHash = 1129595273;

	// ObjectExtras' channel.
	internal const byte Channel = 3;

	// In place of a kind in the client's message: the workshops' mode (min 1 = they queue on their own), all targets
	// cleared.
	private const int ModeKind = -1;

	private const int ResetKind = -2;

	// min: the kind, max 1: the workshops leave it to the player.
	private const int ManualKind = -3;

	private const float YieldSeconds = 5f;

	// The goals of a task looked at for what it yields (a quarry can have thousands).
	private const int MostGoals = 4000;

	private sealed class Team
	{
		public int[] Min = new int[ResourcePriority.Kinds.Length];

		public int[] Max = new int[ResourcePriority.Kinds.Length];

		public bool Auto;

		// The resources the workshops do not queue on their own (the window's "auto" box off).
		public bool[] Manual = new bool[ResourcePriority.Kinds.Length];

		// How many resources have a target (the cheap answer to "any?").
		public int Count;
	}

	private static readonly Dictionary<Faction, Team> Teams = new Dictionary<Faction, Team>();

	// Per task: when it was looked at and the kinds it yields, as bits.
	private static readonly Dictionary<Project, KeyValuePair<float, int[]>> Yields = new Dictionary<Project, KeyValuePair<float, int[]>>();

	private static readonly List<Goal> Goals = new List<Goal>();

	// The teams that had their start targets (or came with targets from a save): given once a game.
	private static readonly HashSet<Faction> Started = new HashSet<Faction>();

	private static ConfigEntry<string> _start;

	// The feature is on: the targets move priorities and tasks. Off, a save's targets are kept but do nothing.
	private static bool _on;

	// None by default: a team is as in the game until its player sets a target. An example of small stocks of the
	// basics: "wood:20-60,planks:20-60,stone:30-200,plants:20-80,rope:10-30,fabric:10-30,rawIron:10-60,iron:10-40,orange:10-60".
	private const string StartDefault = "";

	private const string OldStartDefault = "wood:20-60,planks:20-60,stone:30-200,plants:20-80,rope:10-30,fabric:10-30,rawIron:10-60,iron:10-40,orange:10-60";

	private const string OldStartDefaultNoMax = "wood:20-0,planks:20-0,bricks:20-0,stone:10-0,plants:20-0,rope:10-0,fabric:10-0,rawIron:10-0,iron:10-0,orange:10-0";

	internal static bool Enabled
	{
		get { return _on; }
	}

	private static void Enable()
	{
		_on = true;
		NetworkBehaviour.RegisterCommandDelegate(typeof(UNetProjectCmd), SetHash, InvokeSet);
		Multiplayer.ObjectExtras.Register(new Multiplayer.ObjectExtras.Channel
		{
			Id = Channel,
			All = Owners,
			Write = (NetworkBehaviour owner, NetworkWriter writer) => Write(owner as Faction, writer),
			Read = (GameObject go, NetworkReader reader) => Read(go.GetComponent<Faction>(), reader)
		});
		_start = Plugin.Cfg.Bind("ResourcePriority", "StartTargets", StartDefault, "The targets (minimum-maximum, 0 = none) each team starts a new game with, e.g. wood:20-60,stone:30-200; empty (the default): none. Only a new game gets them; a game loaded from a save keeps its own.");
		// The first defaults listed start targets (two versions of the list): a config still holding one gets none, once.
		ConfigEntry<bool> moved = Plugin.Cfg.Bind("ResourcePriority", "StartTargetsMovedToNone", false, "Set when StartTargets was moved from its first default list to none.");
		if (!moved.Value)
		{
			if (_start.Value == OldStartDefault || _start.Value == OldStartDefaultNoMax)
			{
				_start.Value = StartDefault;
			}
			moved.Value = true;
		}
		GameSession.OnLeave(() =>
		{
			Teams.Clear();
			Yields.Clear();
			Started.Clear();
		});
	}

	// The teams with targets (what a player who just came needs).
	private static IEnumerable<NetworkBehaviour> Owners()
	{
		List<NetworkBehaviour> owners = new List<NetworkBehaviour>();
		foreach (Faction faction in Teams.Keys)
		{
			if (faction != null)
			{
				owners.Add(faction);
			}
		}
		return owners;
	}

	// The switch turned off in a running game: the targets stay (and are saved) but move nothing; on again, they do.
	private static void Disable()
	{
		_on = false;
	}

	private static void Resume()
	{
		_on = true;
	}

	// Host: a player's team without targets of its own (a new game) gets the start targets, once.
	internal static void Start(Faction faction)
	{
		if (!_on || !NetworkServer.active || faction == null || faction.isAI || !Started.Add(faction) || Teams.ContainsKey(faction))
		{
			return;
		}
		// A loaded game keeps what it had, also a save from before the targets.
		Brix.Assets.Asset_Map map = GameParam.Map;
		if (map == null || !map.IsNewGame())
		{
			return;
		}
		string text = (_start != null) ? _start.Value : string.Empty;
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		bool auto = Auto(faction);
		Decode(faction, text);
		SetAuto(faction, auto);
		Plugin.Log.LogInfo("ResourceTargets: " + faction.name + " starts with " + text);
	}

	internal static IEnumerable<Faction> Factions
	{
		get { return Teams.Keys; }
	}

	internal static int Min(Faction faction, int kind)
	{
		return (faction != null && Teams.TryGetValue(faction, out Team team) && kind >= 0 && kind < team.Min.Length) ? team.Min[kind] : 0;
	}

	internal static int Max(Faction faction, int kind)
	{
		return (faction != null && Teams.TryGetValue(faction, out Team team) && kind >= 0 && kind < team.Max.Length) ? team.Max[kind] : 0;
	}

	// Whether the team's workshops queue recipes on their own.
	internal static bool Auto(Faction faction)
	{
		return faction != null && Teams.TryGetValue(faction, out Team team) && team.Auto;
	}

	internal static bool Has(Faction faction, int kind)
	{
		return _on && TargetRules.HasTarget(Min(faction, kind), Max(faction, kind));
	}

	internal static bool Any(Faction faction)
	{
		return _on && faction != null && Teams.TryGetValue(faction, out Team team) && team.Count > 0;
	}

	// What the team's storage holds of a kind (an ally's too with shared storage), a second old at most.
	internal static int Stock(Faction faction, int kind)
	{
		ResourcePriority.Kind[] kinds = ResourcePriority.Kinds;
		if (faction == null || kind < 0 || kind >= kinds.Length || kinds[kind].Items == null)
		{
			return 0;
		}
		int stock = 0;
		foreach (Ressource item in kinds[kind].Items)
		{
			stock += TeamStock.Count(faction, item, cached: true);
		}
		// Bricks are not dug: the stockpiles turn stones into them (the game's ResourceConverter, 20 to 1), so the
		// stones in store count as the bricks they become.
		if (kind == BricksKind)
		{
			stock += TeamStock.Count(faction, Adjectif.stones, cached: true) / StonesPerBrick;
		}
		return stock;
	}

	// The table's stone and bricks (ResourcePriority.Kinds).
	private const int StoneKind = 0;

	private const int BricksKind = 1;

	private const int StonesPerBrick = 20;

	// Priority steps the kind's target adds for the team: host only, players' teams only.
	internal static int Adjust(Faction faction, int kind)
	{
		if (!NetworkServer.active || !Has(faction, kind) || faction.isAI)
		{
			return 0;
		}
		return TargetRules.Adjust(Stock(faction, kind), Min(faction, kind), Max(faction, kind));
	}

	// Priority steps for a task, by the most wanted of what it yields.
	internal static int TaskAdjust(Labor labor, Project project)
	{
		Faction faction = (labor != null) ? labor.faction : null;
		if (!NetworkServer.active || !Any(faction) || !(project is MineProject || project is HarvestProject))
		{
			return 0;
		}
		return Best(faction, YieldOf(project));
	}

	// ... and for a workshop, by what the recipe it works on (or the first one queued) makes.
	internal static int TaskAdjust(Labor labor, CraftingStation station)
	{
		Faction faction = (labor != null) ? labor.faction : null;
		if (!NetworkServer.active || !Any(faction) || station.craftingLabor == null)
		{
			return 0;
		}
		Recipe current = station.CurrentRecipe;
		return Adjust(faction, ResourcePriority.KindOf(CraftLoopLimit.Product((current != null && current.Info != null) ? current.Info : station.FirstRecipe)));
	}

	// The steps of a task by what it mostly yields: each kind's steps weighed by how many of the task's goals yield it,
	// so a quarry on an iron vein (mostly iron, some stone) waits when iron is over its maximum, even though stone is
	// wanted, and a quarry of stone is wanted.
	private static int Best(Faction faction, int[] counts)
	{
		// Work that yields stones also yields the bricks they become: wanted when either is short.
		return TargetRules.Weighted(counts, (int kind) => (kind == StoneKind) ? Math.Max(Adjust(faction, StoneKind), Adjust(faction, BricksKind)) : Adjust(faction, kind));
	}

	// How many of a task's goals yield each kind; looked at every few seconds.
	private static int[] YieldOf(Project project)
	{
		if (Yields.TryGetValue(project, out KeyValuePair<float, int[]> entry) && Time.time - entry.Key < YieldSeconds)
		{
			return entry.Value;
		}
		int[] counts = new int[ResourcePriority.Kinds.Length];
		Goals.Clear();
		foreach (IGoalProvider provider in project.GetGoalProviders())
		{
			provider?.GetAll(Goals);
		}
		for (int i = 0; i < Goals.Count && i < MostGoals; i++)
		{
			Goal goal = Goals[i];
			int kind = (goal.IsNullOrReleased() || !ResourcePriority.Applies(goal)) ? -1 : ResourcePriority.KindOf(goal);
			if (kind >= 0 && kind < counts.Length)
			{
				counts[kind]++;
			}
		}
		Goals.Clear();
		Yields[project] = new KeyValuePair<float, int[]>(Time.time, counts);
		return counts;
	}

	// Tasks gone (deleted, or back in the pool for another task) or not asked about for a while are forgotten, so the
	// list does not grow with every task of a long game.
	internal static void Prune()
	{
		if (Yields.Count == 0)
		{
			return;
		}
		Stale.Clear();
		foreach (KeyValuePair<Project, KeyValuePair<float, int[]>> entry in Yields)
		{
			if (entry.Key == null || !entry.Key.IsStillAlive || Time.time - entry.Value.Key > YieldSeconds * 4f)
			{
				Stale.Add(entry.Key);
			}
		}
		foreach (Project project in Stale)
		{
			Yields.Remove(project);
		}
		Stale.Clear();
	}

	private static readonly List<Project> Stale = new List<Project>();

	internal static void Set(Faction faction, int kind, int min, int max)
	{
		if (faction == null || kind < 0 || kind >= ResourcePriority.Kinds.Length)
		{
			return;
		}
		TargetRules.Normalise(ref min, ref max);
		min = Math.Min(min, TargetRules.Highest);
		max = Math.Min(max, TargetRules.Highest);
		if (Min(faction, kind) == min && Max(faction, kind) == max)
		{
			return;
		}
		Team team = TeamOf(faction);
		team.Count += (TargetRules.HasTarget(min, max) ? 1 : 0) - (TargetRules.HasTarget(team.Min[kind], team.Max[kind]) ? 1 : 0);
		team.Min[kind] = min;
		team.Max[kind] = max;
		Changed(faction);
	}

	// Whether the workshops leave the kind to the player (no queueing of their own for it).
	internal static bool Manual(Faction faction, int kind)
	{
		return faction != null && Teams.TryGetValue(faction, out Team team) && kind >= 0 && kind < team.Manual.Length && team.Manual[kind];
	}

	internal static void SetManual(Faction faction, int kind, bool manual)
	{
		if (faction == null || kind < 0 || kind >= ResourcePriority.Kinds.Length || Manual(faction, kind) == manual)
		{
			return;
		}
		TeamOf(faction).Manual[kind] = manual;
		Changed(faction);
	}

	// The local player's team: shown at once, then sent to the host.
	internal static void ChangeManual(int kind, bool manual)
	{
		SetManual((User.LocalUser != null) ? User.LocalUser.faction : null, kind, manual);
		Send(ManualKind, kind, manual ? 1 : 0);
	}

	internal static void SetAuto(Faction faction, bool auto)
	{
		if (faction == null || Auto(faction) == auto)
		{
			return;
		}
		TeamOf(faction).Auto = auto;
		Changed(faction);
	}

	internal static void Reset(Faction faction)
	{
		for (int kind = 0; kind < ResourcePriority.Kinds.Length; kind++)
		{
			Set(faction, kind, 0, 0);
		}
	}

	private static Team TeamOf(Faction faction)
	{
		if (!Teams.TryGetValue(faction, out Team team))
		{
			team = new Team();
			Teams[faction] = team;
		}
		return team;
	}

	private static void Changed(Faction faction)
	{
		// The job board's memos of asks that came to nothing, as a changed priority does.
		JobBoard.RoutesChanged();
		Multiplayer.ObjectExtras.MarkDirty(Channel, faction);
	}

	// The local player's team: shown at once, then sent to the host.
	internal static void Change(int kind, int min, int max)
	{
		Faction faction = (User.LocalUser != null) ? User.LocalUser.faction : null;
		Set(faction, kind, min, max);
		Send(kind, min, max);
	}

	internal static void ChangeAuto(bool auto)
	{
		SetAuto((User.LocalUser != null) ? User.LocalUser.faction : null, auto);
		Send(ModeKind, auto ? 1 : 0, 0);
	}

	internal static void ChangeReset()
	{
		Reset((User.LocalUser != null) ? User.LocalUser.faction : null);
		Send(ResetKind, 0, 0);
	}

	private static void Send(int kind, int min, int max)
	{
		UNetProjectCmd cmd = (User.LocalUser != null) ? User.LocalUser.GetComponent<UNetProjectCmd>() : null;
		// An older host has no receiver for the command.
		if (cmd == null || cmd.isServer || !Multiplayer.PeerMessages.HostKnows(Multiplayer.ObjectExtras.Message))
		{
			return;
		}
		NetworkWriter writer = new NetworkWriter();
		writer.Write((short)0);
		writer.Write((short)5);
		writer.WritePackedUInt32((uint)SetHash);
		writer.Write(cmd.GetComponent<NetworkIdentity>().netId);
		writer.WritePackedUInt32(unchecked((uint)kind));
		writer.WritePackedUInt32((uint)Math.Max(0, min));
		writer.WritePackedUInt32((uint)Math.Max(0, max));
		cmd.SendCommandInternal(writer, 0, "CmdSetResourceTarget");
	}

	private static void InvokeSet(NetworkBehaviour obj, NetworkReader reader)
	{
		if (!NetworkServer.active)
		{
			return;
		}
		int kind = unchecked((int)reader.ReadPackedUInt32());
		int min = (int)reader.ReadPackedUInt32();
		int max = (int)reader.ReadPackedUInt32();
		User user = obj.GetComponent<User>();
		Faction faction = (user != null) ? user.faction : null;
		if (faction == null)
		{
			return;
		}
		if (kind == ModeKind)
		{
			SetAuto(faction, min != 0);
		}
		else if (kind == ResetKind)
		{
			Reset(faction);
		}
		else if (kind == ManualKind)
		{
			SetManual(faction, min, max != 0);
		}
		else
		{
			Set(faction, kind, min, max);
		}
		Plugin.Log.LogInfo("ResourceTargets: " + faction.name + " set by a client: " + Encode(faction));
	}

	private static string[] Ids()
	{
		ResourcePriority.Kind[] kinds = ResourcePriority.Kinds;
		string[] ids = new string[kinds.Length];
		for (int i = 0; i < kinds.Length; i++)
		{
			ids[i] = kinds[i].Id;
		}
		return ids;
	}

	// The save's text (TargetRules.Encode); empty for a team that set nothing.
	internal static string Encode(Faction faction)
	{
		return (faction != null && Teams.TryGetValue(faction, out Team team)) ? TargetRules.Encode(Ids(), team.Min, team.Max, team.Auto, team.Manual) : string.Empty;
	}

	internal static void Decode(Faction faction, string text)
	{
		if (faction == null)
		{
			return;
		}
		// A save's team: it keeps what it had, even nothing (no start targets).
		Started.Add(faction);
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		int[] min = new int[ResourcePriority.Kinds.Length];
		int[] max = new int[min.Length];
		bool[] manual = new bool[min.Length];
		SetAuto(faction, TargetRules.Decode(text, Ids(), min, max, manual));
		for (int kind = 0; kind < min.Length; kind++)
		{
			Set(faction, kind, min[kind], max[kind]);
			SetManual(faction, kind, manual[kind]);
		}
	}

	// Network, in a mod message of its own (ObjectExtras: the faction's sync data stays as a player of another release
	// reads it): the mode, the number of kinds, then each one's minimum and maximum.
	internal static void Write(Faction faction, NetworkWriter writer)
	{
		writer.Write(Auto(faction));
		int count = ResourcePriority.Kinds.Length;
		writer.WritePackedUInt32((uint)count);
		for (int kind = 0; kind < count; kind++)
		{
			writer.WritePackedUInt32((uint)Min(faction, kind));
			writer.WritePackedUInt32((uint)Max(faction, kind));
			writer.Write(Manual(faction, kind));
		}
	}

	internal static void Read(Faction faction, NetworkReader reader)
	{
		bool auto = reader.ReadBoolean();
		int count = (int)reader.ReadPackedUInt32();
		SetAuto(faction, auto);
		for (int kind = 0; kind < count; kind++)
		{
			int min = (int)reader.ReadPackedUInt32();
			int max = (int)reader.ReadPackedUInt32();
			bool manual = reader.ReadBoolean();
			Set(faction, kind, min, max);
			SetManual(faction, kind, manual);
		}
	}
}
