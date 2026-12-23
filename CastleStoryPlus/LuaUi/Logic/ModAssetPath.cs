using System;
using System.IO;

namespace CastleStoryPlus.LuaUi;

// A picture path in an article that points at the mod's own files instead of the game folder: "Mod:Help/x.png" is
// BepInEx/plugins/CastleStoryPlus/Assets/Help/x.png. The game's own paths (Info/Lua/LUI/Data/Tutorial/Textures/...)
// do not start with the prefix and are left alone. A mod path stays inside the Assets folder: rooted paths and ".."
// parts are refused.
internal static class ModAssetPath
{
	internal const string Prefix = "Mod:";

	internal static bool IsModPath(string path)
	{
		return path != null && path.StartsWith(Prefix, StringComparison.Ordinal);
	}

	// The file a mod path names under the plugin folder, or null for a game path or a path that is not allowed.
	internal static string Resolve(string path, string pluginDirectory)
	{
		if (!IsModPath(path) || string.IsNullOrEmpty(pluginDirectory))
		{
			return null;
		}
		string relative = path.Substring(Prefix.Length).Replace('\\', '/').Trim();
		if (relative.Length == 0 || relative.StartsWith("/", StringComparison.Ordinal) || relative.IndexOf(':') >= 0)
		{
			return null;
		}
		string[] parts = relative.Split('/');
		string result = Path.Combine(pluginDirectory, "Assets");
		foreach (string part in parts)
		{
			if (part.Length == 0 || part == "." || part == "..")
			{
				return null;
			}
			result = Path.Combine(result, part);
		}
		return result;
	}
}
