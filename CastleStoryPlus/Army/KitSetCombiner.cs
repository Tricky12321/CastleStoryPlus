using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Components;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Game.Semantique;
using Brix.Lifecycle.Pooling;
using CastleStoryPlus.Core;
using CastleStoryPlus.Saving;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Army;

// Server: loose kit pieces split over several weapon stands are combined into kit bundles when a game is loaded
// (#226). Each piece of a kit was made, carried and stored on its own (the game's recipes, saves from before the
// bundles or with KitBundles off), each to the nearest stand with room for it, so a kit's helmet could end up on
// another stand than its sword and shield. A stand only hands out a whole kit, and KitBundlePacker only packs a whole
// kit lying on one stand, so such pieces were never used, and a bricktron has no room in its hands for a loose piece
// to carry it to the other stand. Now, a few seconds after a level is ready, the pieces of every kit on all the
// stands of a faction are pooled and grouped into kits (KitSetRules): each kit becomes one bundle on the stand that
// held the most of its pieces (else another stand with room, else on the ground in front of that stand, where the
// cleanup carries it to a stand), and the pieces used are taken off their stands. Left over at the end, two of the
// three pieces of a kit (at least two thirds of its kinds) still make a whole kit, the missing piece granted; one of
// three is left as it is. Bricktrons on their way to a piece that is taken away stop that task, and the kit
// reservations on the stands involved end. Part of KitBundles; [Army] CombineSplitSetsOnLoad switches it off.
[Feature(Features.KitBundles, Features.KitBundlesInfo)]
internal class KitSetCombiner : MonoBehaviour
{
	// After the level is ready: the stands have counted what they hold and packed their whole kits.
	private const float DelaySeconds = 3f;

	private static ConfigEntry<bool> _combine;

	// When the next pass runs (Time.time), or below 0 when none is due.
	private static float _runAt = -1f;

	// One kit to make: its bundle, the pieces it takes, the stands they came from (most pieces first).
	internal sealed class Plan
	{
		public Faction Faction;

		public KitBundles.Bundle Bundle;

		public List<GameObject> Pieces = new List<GameObject>();

		public List<ToolRack> Sources = new List<ToolRack>();

		public int Granted;

		public Vector3 At;
	}

	private static void Enable()
	{
		_combine = Plugin.Cfg.Bind("Army", "CombineSplitSetsOnLoad", true, "When a game is loaded (host), loose kit pieces on all the weapon stands of a faction are combined into kit bundles: a kit split over several stands becomes one bundle, and 2 of the 3 pieces of a kit also make one (the missing piece is granted). Part of KitBundles.");
		Plugin.Root.AddComponent<KitSetCombiner>();
		GameSession.OnLevelReady(() => _runAt = Time.time + DelaySeconds);
		GameSession.OnLeave(() => _runAt = -1f);
	}

	internal static bool Enabled => _combine != null && _combine.Value && Plugin.IsEnabled(Features.KitBundles);

	private void Update()
	{
		if (_runAt < 0f || Time.time < _runAt)
		{
			return;
		}
		if (!NetworkServer.active || !Enabled)
		{
			_runAt = -1f;
			return;
		}
		// Never while a save is being written: it is tried again next frame.
		if (SaveSlicer.Busy)
		{
			return;
		}
		_runAt = -1f;
		Run(null);
	}

	// The whole pass, in one frame (a save never sees the pieces gone and the bundles not yet made): plans the kits,
	// then for each takes its pieces away and puts its bundle on a stand, as KitBundles.PackLoose does. Only the given
	// stands are looked at when stands is given (the in-game test), else every stand. Returns the bundles made.
	internal static int Run(ICollection<ToolRack> stands)
	{
		List<Plan> plans;
		try
		{
			plans = PlanAll(stands);
			ReleaseWorkers(plans);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("KitBundles: combining split kits failed: " + ex);
			return 0;
		}
		int made = 0;
		foreach (Plan plan in plans)
		{
			try
			{
				KitBundles.TakeOff(null, plan.Pieces);
				Log(plan);
				if (Place(plan))
				{
					made++;
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("KitBundles: combining a " + plan.Bundle.DisplayName + " failed: " + ex);
			}
		}
		if (plans.Count > 0)
		{
			Plugin.Log.LogInfo("KitBundles: combined split kit pieces into " + made + " kit bundle(s)");
		}
		return made;
	}

	// The kits to make of the loose pieces on every stand, faction by faction.
	internal static List<Plan> PlanAll(ICollection<ToolRack> stands)
	{
		List<Plan> plans = new List<Plan>();
		Dictionary<Faction, List<ToolRack>> byFaction = new Dictionary<Faction, List<ToolRack>>();
		HashSet<GameObject> racks = BrixSingleton<AutoList>.Instance.GetInstances(ObjetsDynamiques.Toolrack);
		if (racks == null)
		{
			return plans;
		}
		foreach (GameObject go in racks)
		{
			ToolRack rack = (go != null && go.activeInHierarchy) ? go.GetComponent<ToolRack>() : null;
			if (rack == null || rack.recepteur == null || rack.faction == null || (stands != null && !stands.Contains(rack)))
			{
				continue;
			}
			if (!byFaction.TryGetValue(rack.faction, out List<ToolRack> list))
			{
				list = new List<ToolRack>();
				byFaction[rack.faction] = list;
			}
			list.Add(rack);
		}
		foreach (KeyValuePair<Faction, List<ToolRack>> pair in byFaction)
		{
			foreach (KitBundles.Bundle bundle in KitBundles.All)
			{
				PlanKit(pair.Key, pair.Value, bundle, plans);
			}
		}
		return plans;
	}

	// The kits of one class of the faction's loose pieces.
	private static void PlanKit(Faction faction, List<ToolRack> racks, KitBundles.Bundle bundle, List<Plan> plans)
	{
		int kinds = bundle.Pieces.Count;
		// The loose pieces of every kind, with the stand each lies on.
		List<KeyValuePair<GameObject, ToolRack>>[] pieces = new List<KeyValuePair<GameObject, ToolRack>>[kinds];
		int[] counts = new int[kinds];
		for (int i = 0; i < kinds; i++)
		{
			pieces[i] = new List<KeyValuePair<GameObject, ToolRack>>();
		}
		foreach (ToolRack rack in racks)
		{
			foreach (IDescriptor stored in rack.recepteur.StoredItems)
			{
				GameObject go = (stored != null) ? stored.GameObject : null;
				if (go == null || KitBundles.IsMagical(go))
				{
					continue;
				}
				for (int i = 0; i < kinds; i++)
				{
					if (Apparence.Is(go, bundle.Pieces[i]))
					{
						pieces[i].Add(new KeyValuePair<GameObject, ToolRack>(go, rack));
						counts[i]++;
						break;
					}
				}
			}
		}
		List<List<int>> sets = KitSetRules.Group(counts, out _);
		foreach (List<int> set in sets)
		{
			plans.Add(Pick(faction, bundle, set, pieces));
		}
	}

	// The pieces of one kit: from the stand holding the most of its kinds, the rest from the other stands.
	private static Plan Pick(Faction faction, KitBundles.Bundle bundle, List<int> set, List<KeyValuePair<GameObject, ToolRack>>[] pieces)
	{
		Dictionary<ToolRack, int> kindsOn = new Dictionary<ToolRack, int>();
		foreach (int kind in set)
		{
			HashSet<ToolRack> seen = new HashSet<ToolRack>();
			foreach (KeyValuePair<GameObject, ToolRack> piece in pieces[kind])
			{
				if (seen.Add(piece.Value))
				{
					kindsOn.TryGetValue(piece.Value, out int n);
					kindsOn[piece.Value] = n + 1;
				}
			}
		}
		ToolRack anchor = null;
		int most = 0;
		foreach (KeyValuePair<ToolRack, int> pair in kindsOn)
		{
			if (pair.Value > most)
			{
				anchor = pair.Key;
				most = pair.Value;
			}
		}
		Plan plan = new Plan
		{
			Faction = faction,
			Bundle = bundle,
			Granted = bundle.Pieces.Count - set.Count
		};
		Dictionary<ToolRack, int> from = new Dictionary<ToolRack, int>();
		foreach (int kind in set)
		{
			int index = pieces[kind].FindIndex((KeyValuePair<GameObject, ToolRack> p) => p.Value == anchor);
			if (index < 0)
			{
				index = 0;
			}
			KeyValuePair<GameObject, ToolRack> piece = pieces[kind][index];
			pieces[kind].RemoveAt(index);
			plan.Pieces.Add(piece.Key);
			from.TryGetValue(piece.Value, out int n);
			from[piece.Value] = n + 1;
		}
		List<KeyValuePair<ToolRack, int>> order = new List<KeyValuePair<ToolRack, int>>(from);
		order.Sort((KeyValuePair<ToolRack, int> a, KeyValuePair<ToolRack, int> b) => b.Value.CompareTo(a.Value));
		foreach (KeyValuePair<ToolRack, int> pair in order)
		{
			plan.Sources.Add(pair.Key);
		}
		plan.At = plan.Sources[0].transform.position;
		return plan;
	}

	// Stops every bricktron on its way to one of the planned pieces and ends the kit reservations on the stands they
	// lie on.
	private static void ReleaseWorkers(List<Plan> plans)
	{
		HashSet<GameObject> taken = new HashSet<GameObject>();
		HashSet<ToolRack> stands = new HashSet<ToolRack>();
		foreach (Plan plan in plans)
		{
			taken.UnionWith(plan.Pieces);
			stands.UnionWith(plan.Sources);
		}
		int stopped = 0;
		foreach (Labor labor in Live<Labor>.Active())
		{
			Task task = (labor != null) ? labor.CurrentTask : null;
			if (task == null || !((task.Target != null && taken.Contains(task.Target)) || (task.Giver != null && taken.Contains(task.Giver))))
			{
				continue;
			}
			labor.AbortWorkSignal.Invoke(TaskResult.ProjectCancelledTask);
			stopped++;
		}
		List<Labor> released = new List<Labor>();
		foreach (ToolRack rack in stands)
		{
			KitReservation.ReleaseRack(rack.gameObject, released);
		}
		if (stopped > 0 || released.Count > 0)
		{
			Plugin.Log.LogInfo("KitBundles: " + stopped + " bricktron(s) on their way to a combined piece stopped, " + released.Count + " kit reservation(s) ended");
		}
	}

	private static void Log(Plan plan)
	{
		string sources = string.Empty;
		foreach (ToolRack rack in plan.Sources)
		{
			sources += ((sources.Length > 0) ? ", " : string.Empty) + rack.name;
		}
		Plugin.Log.LogInfo("KitBundles: faction " + FactionName(plan.Faction) + ": " + plan.Bundle.DisplayName + " combined of " + plan.Pieces.Count + " loose piece(s) from " + sources + (plan.Granted > 0 ? (", " + plan.Granted + " missing piece(s) granted") : string.Empty));
	}

	// The bundle on the stand that held the most of its pieces, else on another of its stands or any stand of the
	// faction with room for it, else on the ground in front of the first stand. False when it could not be made.
	private static bool Place(Plan plan)
	{
		ToolRack target = null;
		foreach (ToolRack rack in plan.Sources)
		{
			if (HasRoom(rack, plan.Bundle))
			{
				target = rack;
				break;
			}
		}
		if (target == null)
		{
			HashSet<GameObject> racks = BrixSingleton<AutoList>.Instance.GetInstances(ObjetsDynamiques.Toolrack);
			float best = float.MaxValue;
			if (racks != null)
			{
				foreach (GameObject go in racks)
				{
					ToolRack rack = (go != null && go.activeInHierarchy) ? go.GetComponent<ToolRack>() : null;
					if (rack == null || rack.faction != plan.Faction || !HasRoom(rack, plan.Bundle))
					{
						continue;
					}
					float distance = (go.transform.position - plan.At).sqrMagnitude;
					if (distance < best)
					{
						best = distance;
						target = rack;
					}
				}
			}
		}
		ToolRack owner = (plan.Sources.Count > 0 && plan.Sources[0] != null && !plan.Sources[0].IsNullOrReleased()) ? plan.Sources[0] : target;
		if (target != null)
		{
			GameObject go = KitBundles.Spawn(plan.Bundle.Key, target, target.transform.position);
			if (go == null)
			{
				return false;
			}
			target.recepteur.AddObject(go);
			Plugin.Log.LogInfo("KitBundles: faction " + FactionName(plan.Faction) + ": " + plan.Bundle.DisplayName + " put on " + target.name);
			return true;
		}
		GameObject dropped = KitBundles.Spawn(plan.Bundle.Key, owner, plan.At + Vector3.up * 1.5f);
		if (dropped == null)
		{
			return false;
		}
		Plugin.Log.LogWarning("KitBundles: faction " + FactionName(plan.Faction) + ": no weapon stand has room for a " + plan.Bundle.DisplayName + ", left on the ground at " + plan.At);
		return true;
	}

	private static bool HasRoom(ToolRack rack, KitBundles.Bundle bundle)
	{
		return rack != null && !rack.IsNullOrReleased() && rack.recepteur != null && rack.recepteur.HasRoomFor(bundle.Key);
	}

	private static string FactionName(Faction faction)
	{
		return (faction != null) ? faction.name : "none";
	}
}
