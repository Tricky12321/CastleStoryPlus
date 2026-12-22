using System;
using System.Collections.Generic;
using System.IO;
using Brix.Assets;
using Brix.Engine;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Multiplayer;
using HarmonyLib;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Presets;

// The Invasion preset's wave settings in the lobby (#283): the starting workers, knights and archers, the first wave's
// extra time, the time between waves, the first wave's size, its growth per wave, the growth's multiplier and randomness.
// Each row starts at the value of the preset picked (WaveSettingsRows), so a new game is the preset's until the host (or
// a single player) picks another value; picking another preset starts again from that preset's values. The choices go
// into the game mode's settings (sv_Settings) on the host right after the preset's own, for a new world only: a saved
// world keeps the settings it was saved with (the game saves them). "Save as preset" writes a preset file of the
// game's own layout into the game's folder for players' presets (Info/UGC/GMPresets, which the game reads as it reads
// its own; nothing of the game's own files is touched) and picks it.
// Multiplayer: the host sends the values in force to the other players (message 226), only to players whose release
// reads it (PeerMessages), when they change and every few seconds; a client shows them and cannot change them. A client
// of a host without the feature shows no rows. With this feature on, "Waves every" (WaveInterval) is this list's row.
[Feature(Features.WaveSettings, Features.WaveSettingsInfo)]
internal static class WaveSettings
{
	internal const short Message = 226;

	private const float BroadcastSeconds = 3f;

	// The player's choices over the preset's values, and the preset they were made for.
	private static readonly Dictionary<string, double> Choices = new Dictionary<string, double>();

	private static string _choicesFor;

	// The preset the rows last showed (the lobby's), the one the host's values are sent for.
	private static Asset_GamemodePreset _rowsPreset;

	private static Asset_GamemodePreset _sentPreset;

	private static bool _dirty = true;

	private const string WaveDuration = "waveDuration";

	private static NetworkClient _client;

	private static float _nextBroadcast;

	private static string _sent = string.Empty;

	// A client's copy of the host's values (null before the host sent any).
	internal static Dictionary<string, double> HostValues { get; private set; }

	internal static bool On => Plugin.IsEnabled(Features.WaveSettings);

	private sealed class ValuesNetMessage : MessageBase
	{
		public string Text = string.Empty;

		public override void Serialize(NetworkWriter writer)
		{
			writer.Write(Text ?? string.Empty);
		}

		public override void Deserialize(NetworkReader reader)
		{
			Text = reader.ReadString();
		}
	}

	private static void Enable()
	{
		Plugin.Root.AddComponent<WaveSettingsDriver>();
		// A started game keeps what it was set up with; the next lobby starts from its preset again.
		GameSession.OnLevelReady(() =>
		{
			Choices.Clear();
			_choicesFor = null;
			_rowsPreset = null;
			_sentPreset = null;
			_dirty = true;
		});
	}

	// A client of a multiplayer game: it shows the host's values.
	internal static bool IsClient => !NetworkServer.active && UNetManager.instance != null && UNetManager.instance.LocalNetworkClient != null;

	// The choices made so far start again when another preset is picked.
	internal static void Follow(Asset_GamemodePreset preset)
	{
		_rowsPreset = preset;
		string codename = (preset != null) ? preset.codename : null;
		if (codename != _choicesFor)
		{
			_choicesFor = codename;
			Choices.Clear();
			_dirty = true;
		}
	}

	// "Waves every" picked on WaveInterval's row in this session (before this feature was on, or with it off for a while):
	// it stays the wave time until the waves row is changed.
	private static bool WaveIntervalTime(out double seconds)
	{
		seconds = Menus.WaveInterval.Chosen * 60;
		return Menus.WaveInterval.ChosenByPlayer;
	}

	// The choices in force for the preset: the player's, and the time WaveInterval's row picked. Null for none.
	private static Dictionary<string, double> InForce(Asset_GamemodePreset preset)
	{
		Dictionary<string, double> choices = ChoicesFor(preset);
		if (!WaveIntervalTime(out double seconds) || (choices != null && choices.ContainsKey(WaveDuration)))
		{
			return choices;
		}
		Dictionary<string, double> result = (choices != null) ? new Dictionary<string, double>(choices) : new Dictionary<string, double>();
		result[WaveDuration] = seconds;
		return result;
	}

	// The values in force for the preset, made safe to start a world with (WaveSettingsRules.Sanitize).
	internal static Dictionary<string, double> Values(Asset_GamemodePreset preset)
	{
		Dictionary<string, double> values = WaveSettingsRules.Effective(SettingsOf(preset), InForce(preset));
		WaveSettingsRules.Sanitize(values);
		return values;
	}

	internal static IDictionary<string, object> SettingsOf(Asset_GamemodePreset preset)
	{
		try
		{
			return (preset != null) ? preset.settings : null;
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("WaveSettings: could not read the preset " + preset.codename + ": " + ex.Message);
			return null;
		}
	}

	// The value a row shows: the host's (on a client), the player's choice, or the preset's.
	internal static double Current(WaveSettingsRules.Setting setting, Asset_GamemodePreset preset)
	{
		if (IsClient)
		{
			return (HostValues != null && HostValues.TryGetValue(setting.Key, out double host)) ? host : WaveSettingsRules.PresetValue(setting, SettingsOf(preset));
		}
		Follow(preset);
		if (Choices.TryGetValue(setting.Key, out double chosen))
		{
			return chosen;
		}
		if (setting.Key == WaveDuration && WaveIntervalTime(out double seconds))
		{
			return seconds;
		}
		return WaveSettingsRules.PresetValue(setting, SettingsOf(preset));
	}

	internal static void Choose(WaveSettingsRules.Setting setting, Asset_GamemodePreset preset, double value)
	{
		Follow(preset);
		double presetValue = WaveSettingsRules.PresetValue(setting, SettingsOf(preset));
		if (Math.Abs(presetValue - value) < 0.0001)
		{
			Choices.Remove(setting.Key);
		}
		else
		{
			Choices[setting.Key] = value;
		}
		if (setting.Key == WaveDuration)
		{
			// The waves row has the wave time from now on.
			Menus.WaveInterval.ChosenByPlayer = false;
		}
		_dirty = true;
		Plugin.Log.LogInfo("WaveSettings: " + setting.Key + " " + value + " (preset " + presetValue + ")");
	}

	internal static bool HasChoices => Choices.Count > 0;

	// The choices made for the preset, or none (they were made for another one).
	private static Dictionary<string, double> ChoicesFor(Asset_GamemodePreset preset)
	{
		return (preset != null && preset.codename == _choicesFor) ? Choices : null;
	}

	internal static bool IsInvasion(Asset_Gamemode mode)
	{
		return mode != null && (mode.codename == WaveSettingsRules.Gamemode || mode.shortCodename == WaveSettingsRules.Gamemode);
	}

	// Host or single player, as the game mode's script is loaded: the choices over the preset's values, for a new Invasion
	// world with the preset they were made for.
	internal static void ApplyTo(Table settings, Asset_GamemodePreset preset)
	{
		if (settings == null || preset == null)
		{
			return;
		}
		Dictionary<string, double> choices = InForce(preset);
		Dictionary<string, double> values = WaveSettingsRules.Effective(SettingsOf(preset), choices);
		List<string> changed = WaveSettingsRules.Sanitize(values);
		if ((choices == null || choices.Count == 0) && changed.Count == 0)
		{
			return;
		}
		foreach (KeyValuePair<string, double> value in values)
		{
			if ((choices != null && choices.ContainsKey(value.Key)) || changed.Contains(value.Key))
			{
				settings[value.Key] = value.Value;
			}
		}
		if (changed.Count > 0)
		{
			Plugin.Log.LogWarning("WaveSettings: made safe to start with: " + string.Join(", ", changed.ToArray()) + " (at least one starting bricktron, randomness at most the growth)");
		}
		Plugin.Log.LogInfo("WaveSettings: the new world starts with " + WaveSettingsRules.Pack(values));
	}

	// Saves the values in force as a new preset of the players' own and returns it (null when it could not be written).
	internal static Asset_GamemodePreset SaveAsPreset(Asset_GamemodePreset basePreset)
	{
		if (basePreset == null)
		{
			return null;
		}
		IDictionary<string, object> baseSettings = SettingsOf(basePreset);
		Dictionary<string, double> values = Values(basePreset);
		List<string> taken = new List<string>();
		foreach (Asset_GamemodePreset preset in AssetDispensary.presets.SendQuery(WaveSettingsRules.Gamemode))
		{
			taken.Add(preset.displayName);
		}
		string name = WaveSettingsRules.NextName(basePreset.displayName, taken);
		string id = Guid.NewGuid().ToString();
		string folder = AssetDispensary.presets.ugcPath;
		string path = Path.Combine(folder, WaveSettingsRules.FileName(name, id));
		try
		{
			Directory.CreateDirectory(folder);
			File.WriteAllText(path, WaveSettingsRules.PresetJson(name, id, (int)basePreset.playableContext, baseSettings, values));
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("WaveSettings: could not save the preset to " + path + ": " + ex.Message);
			return null;
		}
		AssetDispensary.presets.RefreshCache();
		string codename = WaveSettingsRules.Gamemode + "_custom_" + id;
		foreach (Asset_GamemodePreset preset in AssetDispensary.presets.SendQuery(WaveSettingsRules.Gamemode))
		{
			if (preset.codename == codename)
			{
				Plugin.Log.LogInfo("WaveSettings: saved the preset \"" + name + "\" to " + path);
				return preset;
			}
		}
		Plugin.Log.LogWarning("WaveSettings: saved " + path + ", but the game's preset list does not show it");
		return null;
	}

	internal static void Update()
	{
		NetworkClient client = (UNetManager.instance != null) ? UNetManager.instance.LocalNetworkClient : null;
		if (client == null)
		{
			_client = null;
			HostValues = null;
		}
		else if (client != _client)
		{
			_client = client;
			HostValues = null;
			if (client.handlers.ContainsKey(Message))
			{
				client.UnregisterHandler(Message);
			}
			client.RegisterHandler(Message, Received);
		}
		if (!NetworkServer.active || !Neo.IsMultiplayer)
		{
			return;
		}
		// The lobby only: a started game keeps the settings it was set up with.
		if (GameParam.instance == null || GameSignals.Count(GameSignals.LevelReady) > 0 || !IsInvasion(GameParam.Gamemode))
		{
			return;
		}
		// The preset the rows show (the lobby's own, GameParam.Preset, before the rows were ever shown).
		Asset_GamemodePreset preset = _rowsPreset ?? GameParam.Preset;
		float now = Time.unscaledTime;
		if (!_dirty && preset == _sentPreset && now < _nextBroadcast)
		{
			return;
		}
		_dirty = false;
		_sentPreset = preset;
		_nextBroadcast = now + BroadcastSeconds;
		_sent = WaveSettingsRules.Pack(Values(preset));
		PeerMessages.SendToAll(Message, new ValuesNetMessage { Text = _sent });
	}

	private static void Received(NetworkMessage netMsg)
	{
		ValuesNetMessage message = netMsg.ReadMessage<ValuesNetMessage>();
		if (NetworkServer.active)
		{
			return;
		}
		if (WaveSettingsRules.Unpack(message.Text, out Dictionary<string, double> values))
		{
			HostValues = values;
		}
	}
}

// The choices go into the game mode's settings after the preset's (host or single player, a new Invasion world).
[Feature(Features.WaveSettings, Features.WaveSettingsInfo)]
[HarmonyPatch(typeof(Asset_Gamemode), "ApplyPresetSettingsToScript")]
internal static class WaveSettingsApplyPatch
{
	private static void Postfix(Asset_Gamemode __instance, Script script, Asset_GamemodePreset preset)
	{
		try
		{
			if (!NetworkServer.active || !WaveSettings.IsInvasion(__instance) || script == null)
			{
				return;
			}
			Asset_Map map = GameParam.Map;
			if (map != null && !map.IsNewGame())
			{
				return;
			}
			WaveSettings.ApplyTo(script.Globals["sv_Settings"] as Table, preset);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("WaveSettings: could not apply the lobby's wave settings: " + ex.Message);
		}
	}
}

internal sealed class WaveSettingsDriver : MonoBehaviour
{
	private void Update()
	{
		try
		{
			WaveSettings.Update();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("WaveSettings: " + ex.Message);
		}
	}
}
