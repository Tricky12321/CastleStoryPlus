using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using Brix.Assets;
using Brix.Engine;
using Brix.Game;
using Brix.Game.Network;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Multiplayer;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Pathfinding;

// No-go zones for routes (#200, point 2): rectangles of voxel columns a player draws on the map (NoGoZonesTool) that
// the units of his faction route round, without any wall. A zone changes the route's price, not where a unit can go: a
// unit walks right beside it, and one whose goal or start is inside, or that has no other way, still goes in.
//   Zones: per faction, as rectangles that do not overlap (NoGoRules.Add, Erase), every height of the columns. A zone
//   belongs to the faction of the player who drew it, and only that faction's units heed it and only its players see
//   it (players who share a faction, a co-op team, share its zones as they share its units). Other factions, allied or
//   not, enemies and the AI ignore it (#221: the game's default relation between players is allied in co-op modes,
//   which made every player's zones every player's).
//   Routes (Unity 6 port): the game's route search (SearchPathRequest's coarse-to-fine A*) pays NoGoRules.StepPenalty
//   for every step into and inside a zone (NoGoZonesSearchPatch); the navigation mesh has the zones as areas of their
//   own that cost a unit of the zone's faction NoGoRules.MeshCost per metre (NavMeshExperiment, NavMeshRoutes); a
//   straight line pulled across open ground does not cut into a zone the route kept out of (StraightPaths).
//   Saved beside the world's save (castlestoryplus_nogo.json, by faction name) by the host; zones of a saved faction
//   that is not in the loaded game go to the host's faction instead of being lost. Multiplayer: the host decides and
//   computes the routes; a client's drawing goes to the host as a command (its own faction's zones only), and the host
//   sends each player his own faction's zones (no one else's) when they change and every few seconds (players who
//   join get them then). A client that never heard from the host (the host without the feature) keeps no zone and is
//   told so, instead of showing a zone no route heeds.
[Feature(Features.NoGoZones, Features.NoGoZonesInfo)]
internal sealed class NoGoZones : MonoBehaviour
{
	private const string SaveFile = "castlestoryplus_nogo.json";

	// The game's own messages end at 63; Castle Story Plus uses 200-218 (ModMessages).
	private const short ZonesMessage = 216;

	private const int EditHash = 1129595281;

	private const float BroadcastSeconds = 5f;

	// A faction's zones as a map are made again this often (a safety net; a change of the zones makes them again at once).
	private const float MapSeconds = 5f;

	internal const byte OpAdd = 1;

	internal const byte OpErase = 2;

	internal const byte OpClear = 3;

	internal static ConfigEntry<int> Strength;

	// The host's strength on a client (null on the host and in single player), so routes weigh zones alike.
	private static int? _hostStrength;

	// Every faction's zones (rectangles that do not overlap).
	private static readonly Dictionary<Faction, List<NoGoRect>> Zones = new Dictionary<Faction, List<NoGoRect>>();

	// Factions in the order their first zone came (their navigation mesh area, NavMeshArea).
	private static readonly List<Faction> Owners = new List<Faction>();

	// The zones of each faction as a map, and when each was made.
	private static readonly Dictionary<Faction, NoGoMap> Maps = new Dictionary<Faction, NoGoMap>();

	private static readonly Dictionary<Faction, int> MapVersions = new Dictionary<Faction, int>();

	private static readonly Dictionary<Faction, float> MapTimes = new Dictionary<Faction, float>();

	private static int _version;

	private static bool _changed;

	private static float _nextBroadcast;

	private static NetworkClient _client;

	// A client: whether the host has sent its zones since the level loaded here (it does every few seconds when it has
	// the feature on), whether the level loaded here, and since when the client is in the game (the host ready too; -1
	// before). The client's own level is ready before the host's (it waits for the host and the other players), so
	// the host's silence only counts from the moment both are.
	private static bool _heardHost;

	private static bool _levelReady;

	private static float _inGameSince = -1f;

	// How long a client in the game waits for the host's zones before it takes the host to be without the feature
	// (three of the host's sends).
	private const float HostSilentSeconds = 3f * BroadcastSeconds;

	// Something to say when a drawing was refused (too many rectangles), for the tool.
	internal static string LastRefusal;

	// The zones changed (version), for the tool's drawing and the navigation mesh.
	internal static int Version => _version;

	internal static event Action<NoGoRect> Changed;

	private sealed class ZonesNetMessage : MessageBase
	{
		public int Strength;

		public readonly List<string> Names = new List<string>();

		public readonly List<List<NoGoRect>> Rects = new List<List<NoGoRect>>();

		public override void Serialize(NetworkWriter writer)
		{
			writer.WritePackedUInt32((uint)Strength);
			writer.WritePackedUInt32((uint)Names.Count);
			for (int i = 0; i < Names.Count; i++)
			{
				writer.Write(Names[i]);
				writer.WritePackedUInt32((uint)Rects[i].Count);
				foreach (NoGoRect rect in Rects[i])
				{
					writer.Write(rect.MinX);
					writer.Write(rect.MinZ);
					writer.Write(rect.MaxX);
					writer.Write(rect.MaxZ);
				}
			}
		}

		public override void Deserialize(NetworkReader reader)
		{
			Strength = (int)reader.ReadPackedUInt32();
			int count = (int)reader.ReadPackedUInt32();
			for (int i = 0; i < count; i++)
			{
				Names.Add(reader.ReadString());
				int rects = (int)reader.ReadPackedUInt32();
				List<NoGoRect> list = new List<NoGoRect>(rects);
				for (int j = 0; j < rects; j++)
				{
					int minX = reader.ReadInt32();
					int minZ = reader.ReadInt32();
					int maxX = reader.ReadInt32();
					int maxZ = reader.ReadInt32();
					list.Add(new NoGoRect(minX, minZ, maxX, maxZ));
				}
				Rects.Add(list);
			}
		}
	}

	private static void Enable()
	{
		Strength = Plugin.Cfg.Bind("NoGoZones", "Strength", NoGoRules.DefaultStrength, new ConfigDescription("About how many blocks longer a route may get to keep out of a no-go zone; a zone is never closed, only dear. In multiplayer the host's value counts.", new AcceptableValueRange<int>(NoGoRules.MinStrength, NoGoRules.MaxStrength)));
		Strength.SettingChanged += (object sender, EventArgs args) =>
		{
			// Routes read it at every search; the other players get it with the zones.
			_changed = true;
			_version++;
		};
		NetworkBehaviour.RegisterCommandDelegate(typeof(UNetProjectCmd), EditHash, InvokeEdit);
		GameSession.OnLevelReady(LevelReady);
		GameSession.OnLeave(Clear);
		Plugin.Root.AddComponent<NoGoZones>();
	}

	// On while the feature is (FeatureToggle switches this component with it).
	internal static bool Active => _on;

	private static bool _on;

	private void OnEnable()
	{
		_on = true;
		_version++;
	}

	private void OnDisable()
	{
		_on = false;
		_version++;
	}

	// The strength routes use: the host's on a client.
	internal static int CurrentStrength => NoGoRules.ClampStrength(_hostStrength ?? ((Strength != null) ? Strength.Value : NoGoRules.DefaultStrength));

	private static void Clear()
	{
		Zones.Clear();
		Owners.Clear();
		Maps.Clear();
		MapVersions.Clear();
		MapTimes.Clear();
		_hostStrength = null;
		_changed = false;
		_client = null;
		_heardHost = false;
		_levelReady = false;
		_inGameSince = -1f;
		LastRefusal = null;
		_version++;
	}

	private static void LevelReady()
	{
		Clear();
		_levelReady = true;
		Asset_Map map = GameParam.Map;
		if (!NetworkServer.active || map == null || map.IsNewGame() || string.IsNullOrEmpty(map.path))
		{
			return;
		}
		string file = Path.Combine(map.path, SaveFile);
		if (!File.Exists(file))
		{
			return;
		}
		try
		{
			Dictionary<string, List<NoGoRect>> saved = NoGoRules.FromJson(JObject.Parse(File.ReadAllText(file)));
			Faction host = (User.LocalUser != null) ? User.LocalUser.faction : null;
			if (host != null && (host.isAI || host.IsSpectator))
			{
				host = null;
			}
			Dictionary<Faction, List<NoGoRect>> owned = new Dictionary<Faction, List<NoGoRect>>();
			List<List<NoGoRect>> orphans = new List<List<NoGoRect>>();
			foreach (KeyValuePair<string, List<NoGoRect>> entry in saved)
			{
				// A faction the loaded game does not have (renamed, or a save made in another mode): its zones are the
				// host's, so they are not lost and still belong to one faction only. Added after the factions found,
				// so the host's own zones come first within the rectangle limit.
				Faction faction = Faction.FindByName(entry.Key);
				if (faction == null || faction.isAI || faction.IsSpectator)
				{
					if (host == null)
					{
						Plugin.Log.LogWarning("NoGoZones: the save's faction " + entry.Key + " is not in this game; its zones are left out");
						continue;
					}
					Plugin.Log.LogInfo("NoGoZones: the save's faction " + entry.Key + " is not in this game; its zones go to " + host.name);
					orphans.Add(entry.Value);
					continue;
				}
				AddSaved(owned, faction, entry.Value);
			}
			foreach (List<NoGoRect> rects in orphans)
			{
				AddSaved(owned, host, rects);
			}
			int count = 0;
			foreach (KeyValuePair<Faction, List<NoGoRect>> entry in owned)
			{
				Set(entry.Key, entry.Value);
				count += entry.Value.Count;
			}
			Plugin.Log.LogInfo("NoGoZones: " + count + " zone rectangles from the save");
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("NoGoZones: could not read the zones: " + ex.Message);
		}
	}

	private static void AddSaved(Dictionary<Faction, List<NoGoRect>> owned, Faction faction, List<NoGoRect> rects)
	{
		if (!owned.TryGetValue(faction, out List<NoGoRect> list))
		{
			list = new List<NoGoRect>();
			owned[faction] = list;
		}
		foreach (NoGoRect rect in rects)
		{
			if (list.Count < NoGoRules.MaxRects)
			{
				NoGoRules.Add(list, rect);
			}
		}
	}

	// Host: called when the game has written a save into its folder. A world without zones gets no file (one left from
	// before is deleted, so zones all erased stay erased, #242).
	internal static void Write(string folder)
	{
		string file = Path.Combine(folder, SaveFile);
		try
		{
			if (Zones.Count == 0)
			{
				if (File.Exists(file))
				{
					File.Delete(file);
				}
				return;
			}
			List<KeyValuePair<string, List<NoGoRect>>> named = new List<KeyValuePair<string, List<NoGoRect>>>();
			foreach (KeyValuePair<Faction, List<NoGoRect>> entry in Zones)
			{
				if (entry.Key != null)
				{
					named.Add(new KeyValuePair<string, List<NoGoRect>>(entry.Key.name, entry.Value));
				}
			}
			File.WriteAllText(file, NoGoRules.ToJson(named).ToString(Newtonsoft.Json.Formatting.None));
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("NoGoZones: could not save the zones: " + ex.Message);
		}
	}

	// ---- the zones

	internal static IEnumerable<KeyValuePair<Faction, List<NoGoRect>>> All => Zones;

	internal static bool Any => Zones.Count > 0;

	internal static List<NoGoRect> Of(Faction faction)
	{
		return (faction != null && Zones.TryGetValue(faction, out List<NoGoRect> list)) ? list : null;
	}

	// The navigation mesh area slot (0 to NavMeshAreas - 1) of a faction's zones; factions after the first few share.
	internal static int Slot(Faction faction, int slots)
	{
		int index = Owners.IndexOf(faction);
		return (index < 0 || slots <= 0) ? 0 : index % slots;
	}

	// Whether a unit of this faction heeds the zones in the slot (its own faction's are there). The mesh has only a few
	// zone areas (NavMeshExperiment.ZoneAreas): from the fifth faction with zones on, factions share a slot, and on the
	// mesh a unit then also pays for the zones of the other factions in its slot (the A*, NoGoZonesSearchPatch, and
	// the view take only its own).
	internal static bool HeedsSlot(Faction unit, int slot, int slots)
	{
		if (unit == null || unit.isAI)
		{
			return false;
		}
		for (int i = 0; i < Owners.Count; i++)
		{
			if (i % slots == slot && Heeds(unit, Owners[i]))
			{
				return true;
			}
		}
		return false;
	}

	// Whether a unit of the faction heeds the owner's zones, and a player of it sees them: its own faction's only. Not an
	// ally's: in co-op modes the game counts every player as allied (GeneralRules.PlayerRelations), which gave every
	// player's zones to all (#221).
	internal static bool Heeds(Faction unit, Faction owner)
	{
		if (unit == null || owner == null || unit.isAI)
		{
			return false;
		}
		return unit == owner;
	}

	// The zones a unit of the faction routes round (its own faction's), or null when there are none.
	internal static NoGoMap MapFor(Faction faction)
	{
		if (Zones.Count == 0 || faction == null || faction.isAI || !Active)
		{
			return null;
		}
		if (Maps.TryGetValue(faction, out NoGoMap cached) && MapVersions.TryGetValue(faction, out int version) && version == _version && MapTimes.TryGetValue(faction, out float at) && Time.time - at < MapSeconds)
		{
			return cached;
		}
		NoGoMap map = new NoGoMap();
		foreach (KeyValuePair<Faction, List<NoGoRect>> entry in Zones)
		{
			if (!Heeds(faction, entry.Key))
			{
				continue;
			}
			foreach (NoGoRect rect in entry.Value)
			{
				map.Add(rect);
			}
		}
		if (map.IsEmpty)
		{
			map = null;
		}
		Maps[faction] = map;
		MapVersions[faction] = _version;
		MapTimes[faction] = Time.time;
		return map;
	}

	// The faction's zones replaced (the save, the host's message).
	private static void Set(Faction faction, List<NoGoRect> rects)
	{
		List<NoGoRect> before = Of(faction);
		if (before != null)
		{
			foreach (NoGoRect rect in before)
			{
				Touch(rect);
			}
		}
		if (rects == null || rects.Count == 0)
		{
			Zones.Remove(faction);
		}
		else
		{
			Zones[faction] = new List<NoGoRect>(rects);
			if (!Owners.Contains(faction))
			{
				Owners.Add(faction);
			}
			foreach (NoGoRect rect in rects)
			{
				Touch(rect);
			}
		}
	}

	private static void Touch(NoGoRect rect)
	{
		_version++;
		try
		{
			Changed?.Invoke(rect);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("NoGoZones: " + ex.Message);
		}
	}

	// Host (or single player): a change to the faction's zones. False when nothing changed or it was refused.
	internal static bool Apply(Faction faction, byte op, NoGoRect rect)
	{
		if (faction == null || faction.isAI || faction.IsSpectator)
		{
			return false;
		}
		List<NoGoRect> list = Of(faction);
		bool changed;
		switch (op)
		{
			case OpAdd:
				if (list == null)
				{
					list = new List<NoGoRect>();
				}
				changed = NoGoRules.Add(list, rect);
				if (!changed)
				{
					LastRefusal = "Too many no-go zones (at most " + NoGoRules.MaxRects + " rectangles); erase some first";
					return false;
				}
				Zones[faction] = list;
				if (!Owners.Contains(faction))
				{
					Owners.Add(faction);
				}
				Touch(rect);
				break;
			case OpErase:
				if (list == null || !NoGoRules.Erase(list, rect))
				{
					return false;
				}
				if (list.Count == 0)
				{
					Zones.Remove(faction);
				}
				Touch(rect);
				break;
			case OpClear:
				if (list == null)
				{
					return false;
				}
				Set(faction, null);
				break;
			default:
				return false;
		}
		LastRefusal = null;
		if (NetworkServer.active)
		{
			_changed = true;
		}
		return true;
	}

	// The local player: draws or erases a zone of his faction, here (host, single player) or on the host (client).
	internal static void Request(byte op, NoGoRect rect)
	{
		Faction faction = (User.LocalUser != null) ? User.LocalUser.faction : null;
		if (faction == null)
		{
			return;
		}
		UNetProjectCmd cmd = User.LocalUser.GetComponent<UNetProjectCmd>();
		if (NetworkServer.active || cmd == null || cmd.isServer)
		{
			Apply(faction, op, rect);
			return;
		}
		// The host computes the routes: without its zones (it never sent any in the game, so it does not have the
		// feature on) a zone shown here would be heeded by nobody. Only once the client has been in the game (its
		// level and the host ready) longer than three of the host's sends, never while loading or just after.
		if (!_heardHost && _inGameSince >= 0f && Time.unscaledTime - _inGameSince > HostSilentSeconds)
		{
			LastRefusal = "The host does not use no-go zones (the feature is off there), so they cannot be drawn in this game";
			return;
		}
		LastRefusal = null;
		// Shown at once; the host's answer replaces it.
		ApplyLocally(faction, op, rect);
		NetworkWriter writer = new NetworkWriter();
		writer.Write((short)0);
		writer.Write((short)5);
		writer.WritePackedUInt32((uint)EditHash);
		writer.Write(cmd.GetComponent<NetworkIdentity>().netId);
		writer.Write(op);
		writer.Write(rect.MinX);
		writer.Write(rect.MinZ);
		writer.Write(rect.MaxX);
		writer.Write(rect.MaxZ);
		cmd.SendCommandInternal(writer, 0, "CmdNoGoZoneEdit");
	}

	private static void ApplyLocally(Faction faction, byte op, NoGoRect rect)
	{
		List<NoGoRect> list = new List<NoGoRect>(Of(faction) ?? new List<NoGoRect>());
		if (op == OpAdd)
		{
			NoGoRules.Add(list, rect);
		}
		else if (op == OpErase)
		{
			NoGoRules.Erase(list, rect);
		}
		else if (op == OpClear)
		{
			list.Clear();
		}
		Set(faction, list);
	}

	// Host: a client's drawing, for his own faction only.
	private static void InvokeEdit(NetworkBehaviour obj, NetworkReader reader)
	{
		if (!NetworkServer.active || !Active)
		{
			return;
		}
		byte op = reader.ReadByte();
		int x0 = reader.ReadInt32();
		int z0 = reader.ReadInt32();
		int x1 = reader.ReadInt32();
		int z1 = reader.ReadInt32();
		User user = obj.GetComponent<User>();
		Faction faction = (user != null) ? user.faction : null;
		if (faction == null)
		{
			return;
		}
		if (!Apply(faction, op, NoGoRules.Drawn(x0, z0, x1, z1)))
		{
			// The client showed it already: it gets the host's zones back.
			_changed = true;
		}
	}

	// ---- the host's zones to the other players

	private void Update()
	{
		try
		{
			Sync();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("NoGoZones: " + ex.Message);
		}
	}

	private static void Sync()
	{
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client != null && client != _client)
		{
			_client = client;
			if (client.handlers.ContainsKey(ZonesMessage))
			{
				client.UnregisterHandler(ZonesMessage);
			}
			client.RegisterHandler(ZonesMessage, Multiplayer.ModMessages.Guard("NoGoZones", Received));
		}
		// A client: in the game once its level is loaded and the host is ready (it waited for the host and the other
		// players); the host's silence counts from then.
		if (!NetworkServer.active && _levelReady && _inGameSince < 0f && GameParam.instance != null && GameParam.instance.HostReady)
		{
			_inGameSince = Time.unscaledTime;
		}
		if (!NetworkServer.active || !Neo.multiplayer)
		{
			return;
		}
		if (!_changed && Time.unscaledTime < _nextBroadcast)
		{
			return;
		}
		_changed = false;
		_nextBroadcast = Time.unscaledTime + BroadcastSeconds;
		// Each player gets his own faction's zones only: no one else sees them (#221). A player without a faction
		// yet gets none, which still tells him the host has the feature.
		int strength = CurrentStrength;
		foreach (NetworkConnection connection in NetworkServer.connections)
		{
			if (connection == null || !connection.isReady)
			{
				continue;
			}
			ZonesNetMessage message = new ZonesNetMessage { Strength = strength };
			Faction faction = ConnectionTeams.TeamOf(connection);
			List<NoGoRect> rects = Of(faction);
			if (rects != null)
			{
				message.Names.Add(faction.name);
				message.Rects.Add(rects);
			}
			connection.Send(ZonesMessage, message);
		}
	}

	// A client: the host's zones (its own faction's) replace what it had.
	private static void Received(NetworkMessage netMsg)
	{
		if (NetworkServer.active)
		{
			return;
		}
		ZonesNetMessage message = netMsg.ReadMessage<ZonesNetMessage>();
		_heardHost = true;
		int strength = NoGoRules.ClampStrength(message.Strength);
		if (_hostStrength != strength)
		{
			_hostStrength = strength;
			_version++;
		}
		HashSet<Faction> seen = new HashSet<Faction>();
		for (int i = 0; i < message.Names.Count; i++)
		{
			Faction faction = Faction.FindByName(message.Names[i]);
			if (faction == null)
			{
				continue;
			}
			seen.Add(faction);
			List<NoGoRect> now = Of(faction);
			if (now == null || !Same(now, message.Rects[i]))
			{
				Set(faction, message.Rects[i]);
			}
		}
		foreach (Faction faction in new List<Faction>(Zones.Keys))
		{
			if (!seen.Contains(faction))
			{
				Set(faction, null);
			}
		}
	}

	private static bool Same(List<NoGoRect> a, List<NoGoRect> b)
	{
		if (a.Count != b.Count)
		{
			return false;
		}
		for (int i = 0; i < a.Count; i++)
		{
			if (!a[i].Equals(b[i]))
			{
				return false;
			}
		}
		return true;
	}
}

// Saves the zones with the game.
[Feature(Features.NoGoZones, Features.NoGoZonesInfo)]
[HarmonyPatch(typeof(Asset_Map), "Disk_Save")]
internal static class NoGoZonesSavePatch
{
	private static void Postfix(Asset_Map __instance)
	{
		if (NetworkServer.active && !string.IsNullOrEmpty(__instance.path))
		{
			NoGoZones.Write(__instance.path);
		}
	}
}
