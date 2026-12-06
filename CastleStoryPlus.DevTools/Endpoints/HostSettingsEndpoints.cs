using System.Collections.Generic;
using BepInEx.Configuration;
using CastleStoryPlus.DevTools.Api;
using CastleStoryPlus.Multiplayer;
using static CastleStoryPlus.DevTools.Endpoints.Json;

namespace CastleStoryPlus.DevTools.Endpoints;

// The mod's settings as this player's game uses them now, and whose they are (HostSettings): on a client of a
// multiplayer game the game's values are the host's, the player's own stay in its config file.
internal static class HostSettingsEndpoints
{
	internal static void Add(List<Route> routes)
	{
		routes.Add(new Route("GET", "/api/hostsettings", "The mod's settings in use: whether this player plays by the host's (fromHost), how many values the host sent and how many entries hold them, the values that differ from this player's own (value in use, own value), and with a section its values (value in use, own value, personal or the game's, locked)", Get)
		{
			Parameters = "section (optional: list every value of this section of the config file)"
		});
		routes.Add(new Route("POST", "/api/hostsettings", "Sets one value of the mod's config as the settings page does (a client's change of a value set by the host is put back to the host's)", Set)
		{
			Parameters = "section, key, value (the config file's text form; all required)"
		});
	}

	private static object Get(ApiRequest request)
	{
		string section = request.String("section", string.Empty);
		List<object> differ = new List<object>();
		foreach (KeyValuePair<ConfigDefinition, object> pair in HostSettings.OwnValues)
		{
			ConfigEntryBase entry = CastleStoryPlus.Plugin.Cfg[pair.Key];
			string own = TomlTypeConverter.ConvertToString(pair.Value, entry.SettingType);
			string value = entry.GetSerializedValue();
			if (own != value)
			{
				differ.Add(Obj("section", pair.Key.Section, "key", pair.Key.Key, "value", value, "own", own));
			}
		}
		Dictionary<string, object> answer = Obj("fromHost", HostSettings.Active, "hostValues", HostSettings.HostValues, "overridden", HostSettings.Overridden, "differ", differ, "configFile", CastleStoryPlus.Plugin.Cfg.ConfigFilePath);
		if (section.Length > 0)
		{
			List<object> values = new List<object>();
			foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> pair in new List<KeyValuePair<ConfigDefinition, ConfigEntryBase>>(CastleStoryPlus.Plugin.Cfg))
			{
				if (pair.Key.Section != section)
				{
					continue;
				}
				string own = HostSettings.TryOwn(pair.Key, out object kept) ? TomlTypeConverter.ConvertToString(kept, pair.Value.SettingType) : pair.Value.GetSerializedValue();
				bool key = pair.Value.SettingType == typeof(UnityEngine.KeyCode) || pair.Value.SettingType == typeof(KeyboardShortcut);
				values.Add(Obj("key", pair.Key.Key, "value", pair.Value.GetSerializedValue(), "own", own, "personal", SettingScope.IsPersonal(pair.Key.Section, pair.Key.Key, key), "locked", HostSettings.Locked(pair.Key)));
			}
			answer["values"] = values;
		}
		return answer;
	}

	private static object Set(ApiRequest request)
	{
		ConfigDefinition definition = new ConfigDefinition(request.Required("section"), request.Required("key"));
		if (!((IDictionary<ConfigDefinition, ConfigEntryBase>)CastleStoryPlus.Plugin.Cfg).TryGetValue(definition, out ConfigEntryBase entry))
		{
			throw new ApiException(404, "No such value (or its feature is off): [" + definition.Section + "] " + definition.Key);
		}
		string wanted = request.Required("value");
		entry.SetSerializedValue(wanted);
		return Obj("section", definition.Section, "key", definition.Key, "wanted", wanted, "value", entry.GetSerializedValue(), "locked", HostSettings.Locked(definition));
	}
}
