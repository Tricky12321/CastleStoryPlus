using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Brix.Network;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Multiplayer;

// In a multiplayer game the game's settings are the host's for every player. Each player's game read the mod's
// settings from its own config file, so a player with other values (a feature off, another multiplier) played by other
// rules than the host: a recipe the host's game has was missing in theirs. Now a client asks the host for its settings
// (message 221) as soon as the host has said it answers that (a marker in the host's message 207, EditionCheck), and
// the host sends the text of every value that is the game's (SettingScope: everything but a whitelist of personal
// sections, keys and features; the [Features] switches among them), cut into messages of a packet each
// (SettingsPacket), and again whenever the host changes one while the game runs. A client that has no whole table some
// seconds after asking (a piece was lost) asks again (SettingsRetry). The [Features] HostSettings switch itself is each
// player's own. A host that switches it off leaves the marker out of its message 207, and its clients go back to their
// own values; switched on again, the marker is back and they ask again.
// The client puts the host's values into its config entries in memory, so every feature reads them as its own and a
// feature the host has off is switched off (FeatureToggle), and keeps its own values aside. They are never written to
// the client's config file: while the host's values are in, a save of the file writes the client's own (HostSettingsSave),
// and a personal setting changed meanwhile is still saved. A game's value changed on a client by anything is put back
// to the host's. When the client leaves, its own values are back, for single player and the games it hosts.
// A host of an older version, or with this feature off, sends no marker: nothing is asked and the client plays by its
// own file, as before.
[Feature(Features.HostSettings, Features.HostSettingsInfo)]
internal static class HostSettings
{
	// Client to host: "send me the settings" (no table). Host to client: one piece of the table.
	internal const short Message = 221;

	internal const string Note = "set by the host";

	// Pieces sent in one frame, so a table never fills the channel's queue of waiting packets.
	private const int SendsPerFrame = 4;

	// A change on the host is sent after this long without another (a value stepped several times goes once).
	private const float ChangeDelay = 0.5f;

	private sealed class SettingsNetMessage : MessageBase
	{
		public uint Revision;

		public int Index;

		// 0: a client's request.
		public int Count;

		public byte[] Bytes = new byte[0];

		public override void Serialize(NetworkWriter writer)
		{
			writer.WritePackedUInt32(Revision);
			writer.WritePackedUInt32((uint)Index);
			writer.WritePackedUInt32((uint)Count);
			writer.WriteBytesAndSize(Bytes, Bytes.Length);
		}

		public override void Deserialize(NetworkReader reader)
		{
			Revision = reader.ReadPackedUInt32();
			Index = (int)reader.ReadPackedUInt32();
			Count = (int)reader.ReadPackedUInt32();
			Bytes = reader.ReadBytesAndSize() ?? new byte[0];
		}
	}

	private struct Outgoing
	{
		public int Connection;

		public SettingsNetMessage Message;
	}

	// ---- client

	private static NetworkClient _client;

	private static bool _asked;

	// The host's values by "Section\nKey", or null (not a client, or nothing received yet).
	private static Dictionary<string, string> _host;

	// This player's own value of every entry that holds the host's now.
	private static readonly Dictionary<ConfigDefinition, object> Own = new Dictionary<ConfigDefinition, object>();

	private static readonly SettingsAssembler Assembler = new SettingsAssembler();

	private static bool _applying;

	private static int _bound;

	private static bool _warnedLayout;

	private static float _nextRefusalLog;

	private static bool _saveSkipped;

	// When the client last asked and last got a piece of a table, and how often it asked again (SettingsRetry).
	private static float _askedAt;

	private static float _pieceAt;

	private static int _retries;

	// ---- host

	private static bool _serverHandler;

	private static readonly HashSet<int> Subscribers = new HashSet<int>();

	private static readonly Queue<Outgoing> Outbox = new Queue<Outgoing>();

	private static uint _revision;

	private static bool _dirty;

	private static float _dirtyAt;

	private static int _hostBound;

	private static bool _hooked;

	// Goes up whenever the host's values come into use, change or go: the settings windows build their rows again.
	internal static int Revision { get; private set; }

	// A client playing by the host's settings now.
	internal static bool Active => _host != null;

	internal static int HostValues => (_host != null) ? _host.Count : 0;

	internal static int Overridden => Own.Count;

	private static void Enable()
	{
		Plugin.Root.AddComponent<HostSettingsDriver>();
		if (!_hooked)
		{
			_hooked = true;
			Plugin.Cfg.SettingChanged += Changed;
		}
	}

	// Switched off, or the mod's reload (ModReload): this copy's state goes, so the player's own values go back first.
	private static void Disable()
	{
		Plugin.Cfg.SettingChanged -= Changed;
		_hooked = false;
		Leave();
		HostOff();
		CheatGuard.SendSoon();
	}

	// Switched on again in the session: Enable() does not run again, so the change hook Disable() took off is put back
	// (without it the host's changes would never be sent, and a client's would not be put back to the host's).
	private static void Resume()
	{
		if (!_hooked)
		{
			_hooked = true;
			Plugin.Cfg.SettingChanged += Changed;
		}
		// Nothing was sent while off: the players that asked before get the whole table again, and message 207 says at
		// once that this host sends its settings again.
		MarkDirty();
		CheatGuard.SendSoon();
	}

	// Whether the value is the host's to set now: a client in a game whose host sent its settings, and a value that is
	// the game's. The settings windows show it read-only.
	internal static bool Locked(ConfigDefinition definition)
	{
		return _host != null && definition != null && !Personal(definition, Find(definition));
	}

	// This player's own value (what its config file holds) of an entry that has the host's now.
	internal static bool TryOwn(ConfigDefinition definition, out object own)
	{
		return Own.TryGetValue(definition, out own);
	}

	internal static IEnumerable<KeyValuePair<ConfigDefinition, object>> OwnValues => Own;

	private static ConfigEntryBase Find(ConfigDefinition definition)
	{
		return ((IDictionary<ConfigDefinition, ConfigEntryBase>)Plugin.Cfg).TryGetValue(definition, out ConfigEntryBase entry) ? entry : null;
	}

	private static bool Personal(ConfigDefinition definition, ConfigEntryBase entry)
	{
		bool keyBinding = entry != null && (entry.SettingType == typeof(KeyCode) || entry.SettingType == typeof(KeyboardShortcut));
		return SettingScope.IsPersonal(definition.Section, definition.Key, keyBinding);
	}

	private static string Id(ConfigDefinition definition)
	{
		return definition.Section + "\n" + definition.Key;
	}

	private static List<KeyValuePair<ConfigDefinition, ConfigEntryBase>> Entries()
	{
		return new List<KeyValuePair<ConfigDefinition, ConfigEntryBase>>(Plugin.Cfg);
	}

	internal static void Update()
	{
		// Switched off: nothing is asked or answered, and a client plays by its own values. The host keeps who asked, so
		// switched on again it sends them the table (Resume).
		if (!Plugin.IsEnabled(Features.HostSettings))
		{
			if (_client != null || _host != null || Own.Count > 0)
			{
				Leave();
			}
			HostOff();
			return;
		}
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null || NetworkServer.active)
		{
			// Single player, the host, or no game (any more): the player's own values.
			if (_client != null || _host != null || Own.Count > 0)
			{
				Leave();
			}
		}
		else
		{
			if (client != _client)
			{
				Leave();
				_client = client;
				if (client.handlers.ContainsKey(Message))
				{
					client.UnregisterHandler(Message);
				}
				client.RegisterHandler(Message, ModMessages.Guard("HostSettings", Received));
			}
			// The host's message 207 no longer says it sends its settings (it switched the feature off): this player's own
			// values are back, and the table is asked for again once the host says it sends it.
			if ((_asked || _host != null) && !EditionCheck.HostSendsSettings)
			{
				Plugin.Log.LogInfo("HostSettings: the host no longer sends its settings");
				Leave();
			}
			// Only a host that said it answers: an older one has no handler for the request.
			else if (!_asked && client.isConnected && EditionCheck.HostSendsSettings)
			{
				_asked = true;
				_askedAt = Time.unscaledTime;
				client.Send(Message, new SettingsNetMessage());
				Plugin.Log.LogInfo("HostSettings: asked the host for the game's settings");
			}
			// A piece of the table was lost: no whole table came in time, so the client asks again.
			else if (_asked && !_warnedLayout && client.isConnected && SettingsRetry.AskAgain(_host != null, Assembler.Waiting, Time.unscaledTime - _askedAt, Time.unscaledTime - _pieceAt, _retries))
			{
				_retries++;
				_askedAt = Time.unscaledTime;
				Assembler.Reset();
				client.Send(Message, new SettingsNetMessage());
				Plugin.Log.LogInfo("HostSettings: no whole table of the host's settings came; asked again (" + _retries + ")");
			}
			// A feature that started since bound its values: they take the host's too.
			if (_host != null && Plugin.Cfg.Count != _bound)
			{
				Apply();
			}
		}
		HostUpdate();
	}

	// ---- client

	private static void Received(NetworkMessage netMsg)
	{
		SettingsNetMessage message = netMsg.ReadMessage<SettingsNetMessage>();
		if (NetworkServer.active || message.Count == 0 || !Plugin.IsEnabled(Features.HostSettings))
		{
			return;
		}
		_pieceAt = Time.unscaledTime;
		if (!Assembler.Add(message.Revision, message.Index, message.Count, message.Bytes, out byte[] bytes))
		{
			return;
		}
		if (!SettingsPacket.Unpack(bytes, out List<SettingValue> values))
		{
			if (!_warnedLayout)
			{
				_warnedLayout = true;
				Plugin.Log.LogWarning("HostSettings: the host's settings are of another version of the mod and are ignored (this is " + Plugin.Version + "); every player needs the same version");
			}
			return;
		}
		bool first = _host == null;
		_host = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (SettingValue value in values)
		{
			_host[value.Section + "\n" + value.Key] = value.Value;
		}
		List<string> changed = Apply();
		if (first || changed.Count > 0)
		{
			string list = string.Join(", ", changed.GetRange(0, Math.Min(changed.Count, 40)).ToArray()) + ((changed.Count > 40) ? ", ..." : string.Empty);
			Plugin.Log.LogInfo("HostSettings: playing by the host's settings (" + values.Count + " values); " + changed.Count + " changed here" + ((changed.Count > 0) ? ": " + list : string.Empty) + ". This player's own values stay in its config file.");
		}
	}

	// Puts the host's values into this player's entries; the names of those that changed.
	private static List<string> Apply()
	{
		List<string> changed = new List<string>();
		bool was = _applying;
		_applying = true;
		try
		{
			// The switches first: a feature switched on binds its values, which then take the host's as well.
			Apply(true, changed);
			Apply(false, changed);
		}
		finally
		{
			_applying = was;
		}
		_bound = Plugin.Cfg.Count;
		Revision++;
		return changed;
	}

	private static void Apply(bool switches, List<string> changed)
	{
		foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> pair in Entries())
		{
			// A switch put in may have made this player leave the host's values (and dropped the table).
			if (_host == null)
			{
				return;
			}
			ConfigDefinition definition = pair.Key;
			ConfigEntryBase entry = pair.Value;
			if ((definition.Section == SettingScope.FeaturesSection) != switches || Personal(definition, entry) || !_host.TryGetValue(Id(definition), out string text))
			{
				continue;
			}
			try
			{
				if (!Own.ContainsKey(definition))
				{
					Own[definition] = entry.BoxedValue;
				}
				if (entry.GetSerializedValue() != text)
				{
					entry.SetSerializedValue(text);
					changed.Add("[" + definition.Section + "] " + definition.Key + " = " + entry.GetSerializedValue());
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("HostSettings: [" + definition.Section + "] " + definition.Key + ": " + ex.Message);
			}
		}
	}

	// The player's own values back in every entry; nothing of the host's stays.
	private static void Leave()
	{
		_client = null;
		_asked = false;
		_retries = 0;
		_warnedLayout = false;
		Assembler.Reset();
		bool had = _host != null || Own.Count > 0;
		_host = null;
		if (Own.Count > 0)
		{
			List<KeyValuePair<ConfigDefinition, object>> own = new List<KeyValuePair<ConfigDefinition, object>>(Own);
			Own.Clear();
			_applying = true;
			try
			{
				foreach (KeyValuePair<ConfigDefinition, object> pair in own)
				{
					ConfigEntryBase entry = Find(pair.Key);
					try
					{
						if (entry != null && !Equals(entry.BoxedValue, pair.Value))
						{
							entry.BoxedValue = pair.Value;
						}
					}
					catch (Exception ex)
					{
						Plugin.Log.LogWarning("HostSettings: [" + pair.Key.Section + "] " + pair.Key.Key + ": " + ex.Message);
					}
				}
			}
			finally
			{
				_applying = false;
			}
			Plugin.Log.LogInfo("HostSettings: left the host's game; this player's own settings are back (" + own.Count + " values)");
		}
		if (_saveSkipped)
		{
			_saveSkipped = false;
			Plugin.Cfg.Save();
		}
		if (had)
		{
			Revision++;
		}
	}

	// Any change of a setting. A client: a game's value changed here goes back to the host's. The host: the change is
	// sent to the players.
	private static void Changed(object sender, SettingChangedEventArgs args)
	{
		ConfigEntryBase entry = (args != null) ? args.ChangedSetting : null;
		if (_applying || entry == null)
		{
			return;
		}
		if (_host != null)
		{
			if (Own.ContainsKey(entry.Definition) && _host.TryGetValue(Id(entry.Definition), out string text) && entry.GetSerializedValue() != text)
			{
				_applying = true;
				try
				{
					entry.SetSerializedValue(text);
				}
				finally
				{
					_applying = false;
				}
				if (Time.unscaledTime >= _nextRefusalLog)
				{
					_nextRefusalLog = Time.unscaledTime + 5f;
					Plugin.Log.LogInfo("HostSettings: [" + entry.Definition.Section + "] " + entry.Definition.Key + " is " + Note + " in this game; it stays " + text);
				}
			}
			return;
		}
		if (NetworkServer.active && Subscribers.Count > 0 && !Personal(entry.Definition, entry))
		{
			MarkDirty();
		}
	}

	// While the host's values are in the entries, the config file is written with this player's own: they are put in
	// for the time of the write (no change event), and the host's back after it. False: this BepInEx keeps the value
	// somewhere else, and the file is not written at all until the player leaves (HostSettingsSave).
	internal static bool BeginSave(out List<KeyValuePair<ConfigEntryBase, object>> swapped)
	{
		swapped = null;
		if (Own.Count == 0)
		{
			return true;
		}
		swapped = new List<KeyValuePair<ConfigEntryBase, object>>();
		foreach (KeyValuePair<ConfigDefinition, object> pair in Own)
		{
			ConfigEntryBase entry = Find(pair.Key);
			if (entry == null)
			{
				continue;
			}
			object current = entry.BoxedValue;
			if (Equals(current, pair.Value))
			{
				continue;
			}
			if (!SetQuietly(entry, pair.Value))
			{
				EndSave(swapped);
				swapped = null;
				_saveSkipped = true;
				return false;
			}
			swapped.Add(new KeyValuePair<ConfigEntryBase, object>(entry, current));
		}
		return true;
	}

	internal static void EndSave(List<KeyValuePair<ConfigEntryBase, object>> swapped)
	{
		if (swapped == null)
		{
			return;
		}
		foreach (KeyValuePair<ConfigEntryBase, object> pair in swapped)
		{
			SetQuietly(pair.Key, pair.Value);
		}
	}

	// The entry's value without its change event and without a save (ConfigEntry<T>'s own field).
	private static bool SetQuietly(ConfigEntryBase entry, object value)
	{
		FieldInfo field = entry.GetType().GetField("_typedValue", BindingFlags.Instance | BindingFlags.NonPublic);
		if (field == null)
		{
			return false;
		}
		field.SetValue(entry, value);
		return true;
	}

	// ---- host

	private static void MarkDirty()
	{
		_dirty = true;
		_dirtyAt = Time.unscaledTime + ChangeDelay;
	}

	// The host stops sending: nobody gets a table or a change (the handler stays, so a request still finds one). Who
	// asked is kept while the server runs, so the table goes to them again when the feature is switched back on; when
	// the server stops, it goes, and the handler with it (a new server has none).
	private static void HostOff()
	{
		_dirty = false;
		Outbox.Clear();
		if (!NetworkServer.active)
		{
			_serverHandler = false;
			Subscribers.Clear();
		}
		else if (Subscribers.Count > 0)
		{
			Subscribers.RemoveWhere((int id) => Connection(id) == null);
		}
	}

	private static void HostUpdate()
	{
		if (!NetworkServer.active)
		{
			HostOff();
			return;
		}
		if (!_serverHandler)
		{
			_serverHandler = true;
			NetworkServer.RegisterHandler(Message, ModMessages.Guard("HostSettings", Asked));
		}
		if (Subscribers.Count > 0)
		{
			Subscribers.RemoveWhere((int id) => Connection(id) == null);
			// A feature switched on bound new values.
			if (Plugin.Cfg.Count != _hostBound)
			{
				_hostBound = Plugin.Cfg.Count;
				MarkDirty();
			}
			if (_dirty && Time.unscaledTime >= _dirtyAt)
			{
				_dirty = false;
				SendTable(new List<int>(Subscribers));
			}
		}
		for (int sent = 0; sent < SendsPerFrame && Outbox.Count > 0;)
		{
			Outgoing next = Outbox.Dequeue();
			NetworkConnection connection = Connection(next.Connection);
			if (connection != null)
			{
				connection.Send(Message, next.Message);
				sent++;
			}
		}
	}

	// A client asked: it gets the table now and every change from here on.
	private static void Asked(NetworkMessage netMsg)
	{
		SettingsNetMessage message = netMsg.ReadMessage<SettingsNetMessage>();
		if (message.Count != 0 || netMsg.conn == null || !Plugin.IsEnabled(Features.HostSettings))
		{
			return;
		}
		int id = netMsg.conn.connectionId;
		if (Subscribers.Add(id))
		{
			_hostBound = Plugin.Cfg.Count;
		}
		SendTable(new List<int> { id });
		Plugin.Log.LogInfo("HostSettings: sending the game's settings to player " + id);
	}

	// The host's table as it is now, for these players; what was still waiting for them is of an older table and goes.
	private static void SendTable(List<int> connections)
	{
		List<SettingValue> values = new List<SettingValue>();
		foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> pair in Entries())
		{
			if (!Personal(pair.Key, pair.Value))
			{
				values.Add(new SettingValue(pair.Key.Section, pair.Key.Key, pair.Value.GetSerializedValue()));
			}
		}
		List<byte[]> chunks = SettingsPacket.Split(SettingsPacket.Pack(values));
		uint revision = ++_revision;
		if (Outbox.Count > 0)
		{
			Outgoing[] waiting = Outbox.ToArray();
			Outbox.Clear();
			foreach (Outgoing outgoing in waiting)
			{
				if (!connections.Contains(outgoing.Connection))
				{
					Outbox.Enqueue(outgoing);
				}
			}
		}
		foreach (int connection in connections)
		{
			for (int i = 0; i < chunks.Count; i++)
			{
				Outbox.Enqueue(new Outgoing { Connection = connection, Message = new SettingsNetMessage { Revision = revision, Index = i, Count = chunks.Count, Bytes = chunks[i] } });
			}
		}
	}

	private static NetworkConnection Connection(int id)
	{
		foreach (NetworkConnection connection in NetworkServer.connections)
		{
			if (connection != null && connection.connectionId == id && connection.isConnected)
			{
				return connection;
			}
		}
		return null;
	}
}

// A save of the mod's config file while the host's values are in its entries writes this player's own values.
[Feature(Features.HostSettings, Features.HostSettingsInfo)]
[HarmonyPatch(typeof(ConfigFile), nameof(ConfigFile.Save))]
internal static class HostSettingsSave
{
	private static bool Prefix(ConfigFile __instance, out List<KeyValuePair<ConfigEntryBase, object>> __state)
	{
		__state = null;
		if (__instance != Plugin.Cfg)
		{
			return true;
		}
		// Not swappable: no write now; the file still holds the player's own values, and is written after leaving.
		return HostSettings.BeginSave(out __state);
	}

	private static void Finalizer(List<KeyValuePair<ConfigEntryBase, object>> __state)
	{
		HostSettings.EndSave(__state);
	}
}

internal sealed class HostSettingsDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			HostSettings.Update();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("HostSettings: " + ex.Message);
		}
	}
}
