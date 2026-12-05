using System.Collections.Generic;
using CastleStoryPlus.UI;
using UnityEngine;

namespace CastleStoryPlus.Rendering;

// Copies of materials with their picture in a team colour (TextureRecolour), one per material, colour and strength,
// shared by everything drawn in it (TeamBodies, OwnerTint). Renderers keep their own materials to go back to.
internal static class TeamTint
{
	private static readonly Dictionary<Material, Dictionary<Color, Material>> Painted = new Dictionary<Material, Dictionary<Color, Material>>();

	// The team colour, saturated and at full value: the game's light blue on a yellow picture's brightness came out a
	// pale turquoise. The hue stays (blue stays blue, red red).
	internal static Color Deep(Color colour)
	{
		Color.RGBToHSV(colour, out float hue, out float saturation, out float value);
		return Color.HSVToRGB(hue, Mathf.Max(saturation, 0.85f), 1f);
	}

	// The material in the colour (colour already brightened as wanted), strength of the way; null if it has no
	// readable picture.
	internal static Material Copy(Material original, Color colour, float strength, bool hue = false)
	{
		if (original == null)
		{
			return null;
		}
		if (!Painted.TryGetValue(original, out Dictionary<Color, Material> copies))
		{
			copies = new Dictionary<Color, Material>();
			Painted[original] = copies;
		}
		// The strength goes in the alpha of the key: one copy per colour and strength.
		Color key = new Color(colour.r, colour.g, colour.b, hue ? -strength : strength);
		if (copies.TryGetValue(key, out Material made))
		{
			return made;
		}
		string property = TextureRecolour.TextureProperty(original);
		Texture2D picture = (property != null) ? TextureRecolour.Recoloured(original.GetTexture(property), colour, false, "team", strength, hue) : null;
		if (picture != null)
		{
			made = new Material(original)
			{
				name = original.name + " (team)"
			};
			made.SetTexture(property, picture);
		}
		copies[key] = made;
		return made;
	}

	// The renderer drawn with its own materials in the colour (originals: its materials before any tint).
	internal static void Apply(Renderer renderer, Material[] originals, Color colour, float strength, bool hue = false)
	{
		Material[] materials = new Material[originals.Length];
		for (int i = 0; i < originals.Length; i++)
		{
			materials[i] = Copy(originals[i], colour, strength, hue) ?? originals[i];
		}
		renderer.sharedMaterials = materials;
	}
}
