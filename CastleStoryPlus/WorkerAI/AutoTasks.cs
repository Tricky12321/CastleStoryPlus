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
using Brix.IO.Serialization.Contracts;
using Brix.Legacy;
using Brix.Lifecycle.Pooling;
using Brix.Utils;
using CastleStoryPlus.Core;
using HarmonyLib;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.WorkerAI;

// Work set up on its own for what the team lacks (the "Priorities" window's "set up work themselves", host only): a
// resource under its minimum, with its "auto" box on, that no task of the team yields gets a small harvest task at the
// nearest place that has it round the team's home crystal (logs: trees, plants, stones: boulders, raw iron: iron
// rocks, brimstone: pyrite), as the tree farm makes its own. Once the stock is at its goal the task is taken away
// again; a task of the player's is never touched. A task of these the player deleted leaves that resource alone for
// 10 minutes; one that ran out of things to gather (the game takes an empty task away, in co-op it stays) is set up
// again elsewhere. The tasks are marked in the save (AutoTasksSave), so they stay the targets' after a load. Coal and
// blue crystal need a quarry: not set up here.
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
internal sealed class AutoTasks : MonoBehaviour
{
	private const float Seconds = 10f;

	private const float SnoozeSeconds = 600f;

	// A task that ran out of things to gather: set up again (elsewhere) after this.
	private const float EmptySeconds = 30f;

	// No place round the home crystal has the kind: not looked for again for this long (the search goes through
	// thousands of columns).
	private const float NoneSeconds = 120f;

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

	// Per team and kind: the task made here, and the network id it had then (a task back in the pool and spawned again
	// for someone else has another).
	private static readonly Dictionary<KeyValuePair<Faction, int>, HarvestProject> Own = new Dictionary<KeyValuePair<Faction, int>, HarvestProject>();

	private static readonly Dictionary<KeyValuePair<Faction, int>, NetworkInstanceId> OwnIds = new Dictionary<KeyValuePair<Faction, int>, NetworkInstanceId>();

	// Tasks of ours a player deleted (UNetGroupe.CmdDelete), until Tend sees them gone.
	private static readonly HashSet<KeyValuePair<Faction, int>> Deleted = new HashSet<KeyValuePair<Faction, int>>();

	private static readonly Dictionary<KeyValuePair<Faction, int>, float> Snoozed = new Dictionary<KeyValuePair<Faction, int>, float>();

	private static readonly Dictionary<KeyValuePair<Faction, int>, float> NoneUntil = new Dictionary<KeyValuePair<Faction, int>, float>();

	// Harvest areas a save marks as ours, until they are taken back into Own.
	private static readonly HashSet<HarvestData> Loaded = new HashSet<HarvestData>();

	private static readonly List<HarvestData> LoadedGone = new List<HarvestData>();

	private static readonly List<Faction> Teams = new List<Faction>();

	private float _at;

	private static void Enable()
	{
		GameSession.OnLeave(() =>
		{
			Own.Clear();
			OwnIds.Clear();
			Deleted.Clear();
			Snoozed.Clear();
			NoneUntil.Clear();
			Loaded.Clear();
		});
		Plugin.Root.AddComponent<AutoTasks>();
	}

	// Whether the task is one made here (it is not the player's).
	internal static bool IsOwn(Project project)
	{
		HarvestProject task = project as HarvestProject;
		if (task == null)
		{
			return false;
		}
		foreach (KeyValuePair<KeyValuePair<Faction, int>, HarvestProject> entry in Own)
		{
			if (ReferenceEquals(entry.Value, task) && Holds(entry.Key, task))
			{
				return true;
			}
		}
		return false;
	}

	// A save's harvest area marked as ours.
	internal static void MarkLoaded(HarvestData data)
	{
		if (data != null)
		{
			Loaded.Add(data);
		}
	}

	// A task is deleted (UNetGroupe.CmdDelete, the player's or the game's own when an area is empty): one of ours with
	// work left was deleted by the player.
	internal static void Deleting(GameObject instance)
	{
		HarvestProject task = (instance != null) ? instance.GetComponent<HarvestProject>() : null;
		if (task == null || Empty(task))
		{
			return;
		}
		foreach (KeyValuePair<KeyValuePair<Faction, int>, HarvestProject> entry in Own)
		{
			if (ReferenceEquals(entry.Value, task) && Holds(entry.Key, task))
			{
				Deleted.Add(entry.Key);
				return;
			}
		}
	}

	private static NetworkInstanceId NetId(Component component)
	{
		NetworkIdentity identity = (component != null) ? component.GetComponent<NetworkIdentity>() : null;
		return (identity != null) ? identity.netId : NetworkInstanceId.Invalid;
	}

	// Whether the task is still the one made here for the team and kind (not gone, not reused for another task).
	private static bool Holds(KeyValuePair<Faction, int> key, HarvestProject task)
	{
		return task != null && task.IsStillAlive && task.faction == key.Key && OwnIds.TryGetValue(key, out NetworkInstanceId id) && id == NetId(task);
	}

	// Nothing left to gather in the task's area.
	private static bool Empty(HarvestProject task)
	{
		return task.GoalCounts() <= 0 && task.CrewCount() == 0;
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
			PruneLoaded();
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

	private static void PruneLoaded()
	{
		if (Loaded.Count == 0)
		{
			return;
		}
		LoadedGone.Clear();
		foreach (HarvestData data in Loaded)
		{
			HarvestProject task = (data != null) ? data.GetComponent<HarvestProject>() : null;
			if (task == null || !task.IsStillAlive)
			{
				LoadedGone.Add(data);
			}
		}
		foreach (HarvestData data in LoadedGone)
		{
			Loaded.Remove(data);
		}
		LoadedGone.Clear();
	}

	// A task of ours from the save, of the team and kind, is ours again.
	private static void Adopt(KeyValuePair<Faction, int> key, NatureType type)
	{
		if (Loaded.Count == 0 || Own.ContainsKey(key))
		{
			return;
		}
		foreach (HarvestData data in Loaded)
		{
			HarvestProject task = (data != null) ? data.GetComponent<HarvestProject>() : null;
			// Not before it is spawned: its network id is given then.
			if (task != null && task.IsStillAlive && task.faction == key.Key && (task.AcceptedTypes & type) != 0 && !NetId(task).IsEmpty())
			{
				Own[key] = task;
				OwnIds[key] = NetId(task);
				Loaded.Remove(data);
				return;
			}
		}
	}

	private static void Tend(Faction faction, int kind, NatureType type, ref HarvestProject[] tasks)
	{
		KeyValuePair<Faction, int> key = new KeyValuePair<Faction, int>(faction, kind);
		string name = ResourcePriority.Kinds[kind].Name;
		Adopt(key, type);
		// A task of ours that is gone without us: deleted by the player (then left alone for a while), taken away by the
		// game when it ran out of things to gather, or changed by the player (then it is theirs).
		if (Own.TryGetValue(key, out HarvestProject own) && !(Holds(key, own) && (own.AcceptedTypes & type) != 0))
		{
			Own.Remove(key);
			OwnIds.Remove(key);
			if (Deleted.Remove(key))
			{
				Snoozed[key] = Time.time + SnoozeSeconds;
				Plugin.Log.LogInfo("AutoTasks: " + faction.name + ": the player deleted the " + name + " task; not set up again for " + (int)(SnoozeSeconds / 60f) + " min");
			}
			else
			{
				// Taken away empty by the game (or changed into the player's): set up again elsewhere after a while,
				// not at once every round.
				Snoozed[key] = Time.time + EmptySeconds;
			}
			own = null;
		}
		Deleted.Remove(key);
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
			else if (Empty(own))
			{
				// In co-op the game leaves an empty task standing: it would hold the kind's place for good.
				Drop(key, own);
				Snoozed[key] = Time.time + EmptySeconds;
				Plugin.Log.LogInfo("AutoTasks: " + faction.name + ": the " + name + " task has nothing left to gather; set up again elsewhere");
			}
			return;
		}
		// Set up only under the minimum (between the two, the player's own tasks go on).
		if (!wanted || min <= 0 || stock >= min || (NoneUntil.TryGetValue(key, out float none) && Time.time < none))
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
			NoneUntil[key] = Time.time + NoneSeconds;
			return;
		}
		NoneUntil.Remove(key);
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
		OwnIds[key] = NetId(made);
		Plugin.Log.LogInfo("AutoTasks: " + faction.name + ": " + name + " at " + stock + " under its minimum " + min + ": a " + type + " task set up at " + at);
	}

	private static void Drop(KeyValuePair<Faction, int> key, HarvestProject task)
	{
		bool ours = Holds(key, task);
		Own.Remove(key);
		OwnIds.Remove(key);
		if (ours)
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

// A task of ours deleted: by the player, or by the game when its area is empty (AutoTasks.Deleting tells them apart).
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(UNetGroupe), nameof(UNetGroupe.CmdDelete))]
internal static class AutoTasksDeletePatch
{
	// Never in the way of the game's own delete. A delete an earlier prefix refused (BaseJobsNoDeletePatch: the base's
	// own jobs) deletes nothing, so the task stays automatic.
	private static void Prefix(GameObject instance, bool __runOriginal)
	{
		if (!__runOriginal)
		{
			return;
		}
		try
		{
			AutoTasks.Deleting(instance);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("AutoTasks: " + ex.Message);
		}
	}
}

// Saves: an extra "autoTask" property on the harvest area's data, only on the tasks set up by the targets.
[Feature(Features.ResourceTargets, Features.ResourceTargetsInfo)]
[HarmonyPatch(typeof(DefaultGameContractResolver), nameof(DefaultGameContractResolver.GenerateDefaultMonoBehaviourContract))]
internal static class AutoTasksSave
{
	private const string Property = "autoTask";

	private class Provider : IValueProvider
	{
		public object GetValue(object target)
		{
			return IsOwn(target);
		}

		public void SetValue(object target, object value)
		{
			if (System.Convert.ToBoolean(value))
			{
				AutoTasks.MarkLoaded(target as HarvestData);
			}
		}
	}

	private static bool IsOwn(object target)
	{
		HarvestData data = target as HarvestData;
		return data != null && AutoTasks.IsOwn(data.GetComponent<HarvestProject>());
	}

	private static void Postfix(Type objectType, JsonObjectContract __result)
	{
		if (objectType != typeof(HarvestData) || __result == null || __result.Properties.Contains(Property))
		{
			return;
		}
		__result.Properties.AddProperty(new JsonProperty
		{
			PropertyName = Property,
			UnderlyingName = Property,
			PropertyType = typeof(bool),
			DeclaringType = typeof(HarvestData),
			ValueProvider = new Provider(),
			ShouldSerialize = IsOwn,
			Readable = true,
			Writable = true
		});
	}
}
