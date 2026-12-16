using System;
using System.Collections.Generic;
using Brix.Engine;
using Brix.Engine.Nature;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.UI;
using Brix.Game.Beacons;
using Brix.Game.Components;
using Brix.Game.Components.Volumes;
using Brix.Game.Network;
using Brix.Input;
using Brix.Legacy;
using Brix.Lifecycle.Pooling;
using Brix.Utils;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Work set up on its own for what the team lacks (the "Priorities" window's "set up work themselves", host only): a
// resource under its minimum, with its "auto" box on, that no task of the team yields gets a small harvest task at the
// nearest place that has it round the team's home crystal (logs: trees, plants, stones: boulders, raw iron: iron
// rocks, brimstone: pyrite), as the tree farm makes its own. Once the stock is at its goal the task is taken away
// again; a task of the player's is never touched. A task of these the player deleted leaves that resource alone for
// 10 minutes. Coal and blue crystal need a quarry: not set up here.
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
internal sealed class AutoTasks : MonoBehaviour
{
	private const float Seconds = 10f;

	private const float SnoozeSeconds = 600f;

	// How far from the home crystal a place is looked for, and the task's radius.
	private const int Reach = 80;

	private const int Radius = 8;

	// The kinds set up here (ResourcePriority's table ids) and what their harvest task gathers.
	private static readonly KeyValuePair<string, NatureType>[] Gathered =
	{
		new KeyValuePair<string, NatureType>("wood", NatureType.tree),
		new KeyValuePair<string, NatureType>("plants", NatureType.plant),
		new KeyValuePair<string, NatureType>("stone", NatureType.boulder),
		new KeyValuePair<string, NatureType>("rawIron", NatureType.iron),
		new KeyValuePair<string, NatureType>("orange", NatureType.pyrite)
	};

	// Per team and kind: the task made here.
	private static readonly Dictionary<KeyValuePair<Faction, int>, HarvestProject> Own = new Dictionary<KeyValuePair<Faction, int>, HarvestProject>();

	private static readonly Dictionary<KeyValuePair<Faction, int>, float> Snoozed = new Dictionary<KeyValuePair<Faction, int>, float>();

	private static readonly List<Faction> Teams = new List<Faction>();

	private float _at;

	private static void Enable()
	{
		GameSession.OnLeave(() =>
		{
			Own.Clear();
			Snoozed.Clear();
		});
		Plugin.Root.AddComponent<AutoTasks>();
	}

	// Whether the task is one made here (it is not the player's).
	internal static bool IsOwn(Project project)
	{
		return project != null && Own.ContainsValue(project as HarvestProject);
	}

	private void Update()
	{
		if (!NetworkServer.active || !ResourceTargets.Enabled || Time.time < _at)
		{
			return;
		}
		_at = Time.time + Seconds;
		try
		{
			Teams.Clear();
			Teams.AddRange(ResourceTargets.Factions);
			HarvestProject[] tasks = null;
			foreach (Faction faction in Teams)
			{
				if (faction == null || faction.isAI)
				{
					continue;
				}
				foreach (KeyValuePair<string, NatureType> gathered in Gathered)
				{
					int kind = ResourcePriority.IndexOf(gathered.Key);
					if (kind >= 0)
					{
						Tend(faction, kind, gathered.Value, ref tasks);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("AutoTasks: " + ex.Message);
		}
	}

	private static void Tend(Faction faction, int kind, NatureType type, ref HarvestProject[] tasks)
	{
		KeyValuePair<Faction, int> key = new KeyValuePair<Faction, int>(faction, kind);
		string name = ResourcePriority.Kinds[kind].Name;
		// A task of ours that is gone without us: the player deleted it.
		if (Own.TryGetValue(key, out HarvestProject own) && (own == null || !own.IsStillAlive))
		{
			Own.Remove(key);
			Snoozed[key] = Time.time + SnoozeSeconds;
			Plugin.Log.LogInfo("AutoTasks: " + faction.name + ": the player deleted the " + name + " task; not set up again for " + (int)(SnoozeSeconds / 60f) + " min");
			own = null;
		}
		int min = ResourceTargets.Min(faction, kind);
		int max = ResourceTargets.Max(faction, kind);
		int stock = ResourceTargets.Stock(faction, kind);
		bool wanted = ResourceTargets.Auto(faction) && !ResourceTargets.Manual(faction, kind) && TargetRules.Filling(own != null, stock, min, max) && !(Snoozed.TryGetValue(key, out float until) && Time.time < until);
		if (own != null)
		{
			if (!wanted)
			{
				Drop(key, own);
				Plugin.Log.LogInfo("AutoTasks: " + faction.name + ": " + name + " at " + stock + " (target " + min + " to " + max + "): its task taken away");
			}
			return;
		}
		// Set up only under the minimum (between the two, the player's own tasks go on).
		if (!wanted || min <= 0 || stock >= min)
		{
			return;
		}
		tasks = tasks ?? UnityEngine.Object.FindObjectsOfType<HarvestProject>();
		foreach (HarvestProject task in tasks)
		{
			if (task != null && task.IsStillAlive && task.faction == faction && (task.AcceptedTypes & type) != 0)
			{
				return;
			}
		}
		FireflyNest home = HomeCrystal.Of(faction);
		User user = UserOf(faction);
		if (home == null || user == null)
		{
			return;
		}
		XYZ from = XYZ.FromVector3(home.transform.position);
		if (!Nearest(type, from, out XYZ at))
		{
			return;
		}
		UNetGroupe groupe = user.GetComponent<UNetGroupe>();
		GameObject go = groupe.CreateGroup(Groupes.Harvest, at.ToVector3(), spawnSelected: false);
		go.GetComponent<HarvestData>().Set((int)type);
		NetworkServer.Spawn(go, go.GetComponent<AssetKeyHolder>().AssetKey.AssetId);
		HarvestProject made = go.GetComponent<HarvestProject>();
		if (made == null)
		{
			return;
		}
		made.Commit();
		BeaconDriver driver = made.GetComponent<BeaconDriver>();
		if (driver != null)
		{
			driver.NetworkNetworkRadius = Radius;
			if (driver.Beacon != null)
			{
				driver.Beacon.radius = Radius;
			}
		}
		Own[key] = made;
		Plugin.Log.LogInfo("AutoTasks: " + faction.name + ": " + name + " at " + stock + " under its minimum " + min + ": a " + type + " task set up at " + at);
	}

	private static void Drop(KeyValuePair<Faction, int> key, HarvestProject task)
	{
		Own.Remove(key);
		if (task != null && task.IsStillAlive)
		{
			NetworkServer.UnSpawn(task.gameObject);
			ObjectPoolSingleton.Release(task.gameObject);
		}
	}

	// The nearest place round 'from' (within Reach) that has the kind of nature: trees from the tree registry, the
	// rest column by column, ring by ring.
	private static bool Nearest(NatureType type, XYZ from, out XYZ at)
	{
		at = from;
		if (type == NatureType.tree)
		{
			TreeRegistry registry = TreeRegistry.Instance;
			if (registry == null)
			{
				return false;
			}
			int best = int.MaxValue;
			foreach (XYZ tree in registry._treeData.Keys)
			{
				int dx = tree.x - from.x;
				int dz = tree.z - from.z;
				int distance = dx * dx + dz * dz;
				if (distance < best && distance <= Reach * Reach)
				{
					best = distance;
					at = tree;
				}
			}
			return best != int.MaxValue;
		}
		for (int ring = 0; ring <= Reach; ring++)
		{
			for (int dx = -ring; dx <= ring; dx++)
			{
				for (int dz = -ring; dz <= ring; dz++)
				{
					if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring)
					{
						continue;
					}
					NatureData nature = NatureRegistry.NatureAt(from.x + dx, from.z + dz);
					if (nature != null && nature.IsValid && (nature.Type & type) != 0)
					{
						at = new XYZ(from.x + dx, from.y, from.z + dz);
						return true;
					}
				}
			}
		}
		return false;
	}

	private static User UserOf(Faction faction)
	{
		if (User.LocalUser != null && User.LocalUser.faction == faction)
		{
			return User.LocalUser;
		}
		foreach (User user in FindObjectsOfType<User>())
		{
			if (user != null && user.faction == faction)
			{
				return user;
			}
		}
		return null;
	}
}
