using System.Collections.Generic;
using CastleStoryPlus.Rendering;
using UnityEngine;

namespace CastleStoryPlus.UI;

// Recoloured copies of the game's pictures. The game's own shaders mostly have no colour property (_Color), so a
// tint has to be painted into the picture itself: each pixel takes the colour at its own brightness. Metal only
// recolours the grey, unsaturated pixels (blades, rims, helmets) and leaves coloured ones (wood, leather, cloth, team
// colours); otherwise every pixel is recoloured. Pictures cannot be read directly, so they are read back through the
// graphics card, every mip level from the picture's own (TextureReadBack), uncompressed and with the picture's own
// filtering; read below full resolution (a quality level with a texture limit), a copy is made again once the full
// picture is back. One copy per picture, colour and kind, shared by everything that uses it; null when the picture
// cannot be read.
internal static class TextureRecolour
{
	private static readonly string[] TextureProperties = new string[] { "_Diffuse", "_MainTex" };

	private static readonly Dictionary<Texture, Dictionary<string, Texture2D>> Copies = new Dictionary<Texture, Dictionary<string, Texture2D>>();

	// The material's picture property (with a picture), or null.
	internal static string TextureProperty(Material material)
	{
		if (material == null)
		{
			return null;
		}
		foreach (string name in TextureProperties)
		{
			if (material.HasProperty(name) && material.GetTexture(name) != null)
			{
				return name;
			}
		}
		return null;
	}

	// strength: how far each pixel goes towards the colour (1: all the way, 0.7: a tint that keeps some of the picture).
	// hue: instead, each pixel takes the colour's hue and goes strength of the way to its saturation, its brightness
	// kept: wood stays wood with its grain, in the colour (mixing brown with blue in RGB turns it grey).
	internal static Texture2D Recoloured(Texture source, Color colour, bool metalOnly, string label, float strength = 1f, bool hue = false)
	{
		if (source == null)
		{
			return null;
		}
		string key = colour.r.ToString("0.000") + "," + colour.g.ToString("0.000") + "," + colour.b.ToString("0.000") + (metalOnly ? " metal" : " all") + (strength < 1f ? " " + strength.ToString("0.00") : string.Empty) + (hue ? " hue" : string.Empty);
		if (!Copies.TryGetValue(source, out Dictionary<string, Texture2D> copies))
		{
			copies = new Dictionary<string, Texture2D>();
			Copies[source] = copies;
		}
		if (copies.TryGetValue(key, out Texture2D made))
		{
			return made;
		}
		Texture2D texture = null;
		try
		{
			texture = Make(source, colour, metalOnly, strength, hue, null);
			if (texture != null)
			{
				texture.name = source.name + " (" + label + ")";
				Texture2D recoloured = texture;
				TextureReadBack.Later(source, TextureReadBack.Reduction(source), () => Again(source, colour, metalOnly, strength, hue, recoloured));
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Log.LogWarning("TextureRecolour: could not recolour " + source.name + ": " + ex.Message);
			texture = null;
		}
		// Kept also when it failed, so a picture that cannot be read is not read again.
		copies[key] = texture;
		return texture;
	}

	// The recoloured picture: every mip level from the picture's own (its own mipmaps, as sharp as the game's), into
	// the texture made before for the same picture and colour, or a new one.
	private static Texture2D Make(Texture source, Color colour, bool metalOnly, float strength, bool hue, Texture2D into)
	{
		Texture2D copy = TextureReadBack.Read(source, linear: false, mipmaps: true);
		if (copy == null)
		{
			return null;
		}
		Texture2D texture = into;
		if (texture == null)
		{
			texture = new Texture2D(copy.width, copy.height, TextureFormat.RGBA32, true, false)
			{
				wrapMode = source.wrapMode,
				filterMode = source.filterMode,
				anisoLevel = source.anisoLevel,
				mipMapBias = source.mipMapBias
			};
		}
		bool complete = TextureReadBack.Complete(source, copy);
		int levels = complete ? Mathf.Min(copy.mipmapCount, texture.mipmapCount) : 1;
		for (int level = 0; level < levels; level++)
		{
			Color32[] pixels = copy.GetPixels32(level);
			Recolour(pixels, colour, metalOnly, strength, hue);
			texture.SetPixels32(pixels, level);
		}
		texture.Apply(!complete);
		Object.Destroy(copy);
		return texture;
	}

	// Made again into the same texture once the picture is at full resolution (TextureReadBack).
	private static void Again(Texture source, Color colour, bool metalOnly, float strength, bool hue, Texture2D into)
	{
		if (source == null || into == null)
		{
			return;
		}
		Make(source, colour, metalOnly, strength, hue, into);
		TextureReadBack.Later(source, TextureReadBack.Reduction(source), () => Again(source, colour, metalOnly, strength, hue, into));
	}

	private static void Recolour(Color32[] pixels, Color colour, bool metalOnly, float strength, bool hue)
	{
		float weightAll = Mathf.Clamp01(strength);
		Color.RGBToHSV(colour, out float toHue, out float toSaturation, out float unused);
		for (int i = 0; i < pixels.Length; i++)
		{
			Color pixel = pixels[i];
			float weight = weightAll;
			if (metalOnly)
			{
				float max = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
				float min = Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b));
				float saturation = (max > 0.001f) ? (max - min) / max : 0f;
				weight *= Mathf.Clamp01(1f - saturation * 4f);
				if (weight <= 0f)
				{
					continue;
				}
			}
			if (hue)
			{
				Color.RGBToHSV(pixel, out float h, out float s, out float v);
				Color tinted = Color.HSVToRGB(toHue, Mathf.Lerp(s, toSaturation, weight), v);
				tinted.a = pixel.a;
				pixels[i] = tinted;
				continue;
			}
			float brightness = pixel.r * 0.3f + pixel.g * 0.59f + pixel.b * 0.11f;
			Color target = new Color(Mathf.Clamp01(brightness * colour.r), Mathf.Clamp01(brightness * colour.g), Mathf.Clamp01(brightness * colour.b), pixel.a);
			pixels[i] = Color.Lerp(pixel, target, weight);
		}
	}
}
