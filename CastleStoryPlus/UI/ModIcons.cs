using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CastleStoryPlus.UI;

// The mod's own icons (Assets/Icons/<24|32>/<name>.png): settings rows, storage sharing, the furnace fuel, ... Loaded
// from the plugin's folder like the build menu's icons (BuildIcons); a missing file gives null and the row has no icon.
internal static class ModIcons
{
	private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();

	internal static int SizeFor(int screenHeight)
	{
		return Horde.LobbyRowRules.IconSize(screenHeight);
	}

	internal static Sprite Get(string name, int size)
	{
		if (string.IsNullOrEmpty(name))
		{
			return null;
		}
		string key = size + "/" + name;
		if (Sprites.TryGetValue(key, out Sprite sprite))
		{
			return sprite;
		}
		string path = Path.Combine(Path.Combine(Path.Combine(Path.Combine(Plugin.Directory, "Assets"), "Icons"), size.ToString()), name + ".png");
		Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
		if (File.Exists(path) && texture.LoadImage(File.ReadAllBytes(path)))
		{
			texture.name = "Icon " + key;
			texture.filterMode = FilterMode.Point;
			texture.wrapMode = TextureWrapMode.Clamp;
			sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
			Object.DontDestroyOnLoad(texture);
		}
		else
		{
			Plugin.Log.LogWarning("ModIcons: " + path + " not found");
			Object.Destroy(texture);
			sprite = null;
		}
		Sprites[key] = sprite;
		return sprite;
	}
}
