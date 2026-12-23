using System;
using Newtonsoft.Json.Linq;

namespace CastleStoryPlus.Horde;

// The game settings kept with a world (a save), as pure decisions (no Unity, no game): the values, their file and how a
// file is read. A save made before the settings were kept has no file: it loads with the settings in force then (the host's
// config). Unit tests: CastleStoryPlus.UnitTests/Horde.
internal static class WorldSettingsRules
{
	// Beside the save's own files (the game's folder of the save), like the mod's other data of a save.
	internal const string FileName = "castlestoryplus_settings.json";

	// The layout of the file; a file of a layout this build does not know is not read.
	internal const int Format = 1;

	internal sealed class Values
	{
		internal bool CrystalsTogether;

		internal bool SharedStorage;

		internal bool SeparateColours;

		internal bool SharedBuildings;

		internal float StrengthMultiplier;

		internal float PerPlayerStrength;

		// Army size (#294), 1 to 3. A file without it was written before there was one: its world is x1.
		internal int ArmySize = HordeRules.LeastArmySize;

		internal Values Clamped()
		{
			return new Values
			{
				CrystalsTogether = CrystalsTogether,
				SharedStorage = SharedStorage,
				SeparateColours = SeparateColours,
				SharedBuildings = SharedBuildings,
				StrengthMultiplier = HordeRules.ClampStrength(StrengthMultiplier),
				PerPlayerStrength = HordeRules.ClampPerPlayer(PerPlayerStrength),
				ArmySize = HordeRules.ClampArmySize(ArmySize)
			};
		}
	}

	internal static string ToJson(Values values)
	{
		Values v = values.Clamped();
		JObject json = new JObject
		{
			["format"] = Format,
			["crystalsTogether"] = v.CrystalsTogether,
			["sharedStorage"] = v.SharedStorage,
			["separateColours"] = v.SeparateColours,
			["sharedBuildings"] = v.SharedBuildings,
			["strengthMultiplier"] = Math.Round(v.StrengthMultiplier, 3),
			["perPlayerStrength"] = Math.Round(v.PerPlayerStrength, 3),
			["armySize"] = v.ArmySize
		};
		return json.ToString(Newtonsoft.Json.Formatting.None);
	}

	// The values in a file; a value the file lacks (or holds of the wrong type) is the fallback's, one outside its range is
	// brought inside it. Null when the text is not a settings file of a layout this build reads.
	internal static Values FromJson(string text, Values fallback)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		JObject json;
		try
		{
			json = JObject.Parse(text);
		}
		catch (Exception)
		{
			return null;
		}
		JToken format = json["format"];
		if (format == null || format.Type != JTokenType.Integer || (int)format != Format)
		{
			return null;
		}
		Values result = new Values
		{
			CrystalsTogether = Bool(json["crystalsTogether"], fallback.CrystalsTogether),
			SharedStorage = Bool(json["sharedStorage"], fallback.SharedStorage),
			SeparateColours = Bool(json["separateColours"], fallback.SeparateColours),
			SharedBuildings = Bool(json["sharedBuildings"], fallback.SharedBuildings),
			StrengthMultiplier = Number(json["strengthMultiplier"], fallback.StrengthMultiplier),
			PerPlayerStrength = Number(json["perPlayerStrength"], fallback.PerPlayerStrength),
			ArmySize = Int(json["armySize"], HordeRules.LeastArmySize)
		};
		return result.Clamped();
	}

	private static int Int(JToken token, int fallback)
	{
		return (token != null && token.Type == JTokenType.Integer) ? (int)token : fallback;
	}

	private static bool Bool(JToken token, bool fallback)
	{
		return (token != null && token.Type == JTokenType.Boolean) ? (bool)token : fallback;
	}

	private static float Number(JToken token, float fallback)
	{
		return (token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer)) ? (float)token : fallback;
	}
}
