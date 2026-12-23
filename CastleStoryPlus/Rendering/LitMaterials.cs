using System.Collections.Generic;
using UnityEngine;

namespace CastleStoryPlus.Rendering;

// Lit materials for what the mod draws itself as solid things of the world (worn armour, the owner banners, coal
// deposits): colour or picture, metalness, smoothness and glow. On Unity's Standard shader when the player has it.
// Without it (a player built without Standard: Shader.Find gives null), not Legacy Diffuse, which is flat and matte
// next to the game's shading, but a copy of one of the game's own lit materials (its buildings' and tools' "Castle
// Story/Wood and Metal" or a Shader Forge falloff shader: diffuse picture, normals, specular, gloss and the game's rim
// light) with the colour as its picture, a flat normal map and an even shine; Legacy Diffuse only when no such
// material is loaded. Which one is used is logged once.
internal static class LitMaterials
{
	// The game's lit shaders that read a diffuse picture, best first.
	private static readonly string[] GameShaders = new string[]
	{
		"Castle Story/Wood and Metal",
		"Shader Forge/FalloffBumpDiffuseSpecular",
		"Shader Forge/FalloffBumpDiffuse"
	};

	private static Shader _standard;

	private static Material _template;

	// The shaders already logged.
	private static readonly HashSet<string> Logged = new HashSet<string>();

	private static Texture2D _flatNormals;

	private static readonly Dictionary<Color, Texture2D> Plain = new Dictionary<Color, Texture2D>();

	private static readonly Dictionary<float, Texture2D> Shines = new Dictionary<float, Texture2D>();

	// Whether the materials are on the Standard shader (its _Metallic, _Glossiness and emission apply).
	internal static bool Standard
	{
		get
		{
			Look();
			return _standard != null;
		}
	}

	// Until a shader or game material is found, looked for at every material made (the main menu has no game
	// material loaded yet; the callers keep what they make, so that is a few times).
	private static void Look()
	{
		if (_standard != null || _template != null)
		{
			return;
		}
		Shader standard = Shader.Find("Standard");
		_standard = (standard != null && standard.isSupported) ? standard : null;
		if (_standard == null && _template == null)
		{
			_template = GameTemplate();
		}
	}

	// A loaded game material on one of the game's lit shaders (an opaque one with a diffuse picture).
	private static Material GameTemplate()
	{
		Material best = null;
		int bestRank = int.MaxValue;
		foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
		{
			if (material == null || material.shader == null || material.renderQueue >= 2450 || !material.HasProperty("_Diffuse"))
			{
				continue;
			}
			int rank = System.Array.IndexOf(GameShaders, material.shader.name);
			if (rank >= 0 && rank < bestRank)
			{
				best = material;
				bestRank = rank;
			}
		}
		return best;
	}

	// A material of the colour (times the picture, if any), with the shine and glow asked for.
	internal static Material Make(string name, Color colour, float metallic, float smoothness, Color emission, Texture2D picture)
	{
		Look();
		Material material;
		if (_standard != null)
		{
			material = new Material(_standard);
			material.SetColor("_Color", colour);
			if (picture != null)
			{
				material.SetTexture("_MainTex", picture);
			}
			material.SetFloat("_Metallic", metallic);
			material.SetFloat("_Glossiness", smoothness);
			if (emission.maxColorComponent > 0f)
			{
				material.EnableKeyword("_EMISSION");
				material.SetColor("_EmissionColor", emission);
				material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
			}
			Log(material);
		}
		else if (_template != null)
		{
			material = new Material(_template);
			// The game's shaders have no colour: the colour is the picture (or the picture is tinted when made).
			material.SetTexture("_Diffuse", (picture != null) ? picture : PlainTexture(colour));
			material.SetTextureScale("_Diffuse", Vector2.one);
			material.SetTextureOffset("_Diffuse", Vector2.zero);
			if (material.HasProperty("_Normals"))
			{
				material.SetTexture("_Normals", FlatNormals());
				material.SetTextureScale("_Normals", Vector2.one);
				material.SetTextureOffset("_Normals", Vector2.zero);
			}
			if (material.HasProperty("_Specular"))
			{
				material.SetTexture("_Specular", Shine(Mathf.Lerp(0.06f, 0.45f, metallic) * Mathf.Lerp(0.5f, 1f, smoothness)));
				material.SetTextureScale("_Specular", Vector2.one);
				material.SetTextureOffset("_Specular", Vector2.zero);
			}
			if (material.HasProperty("_Gloss"))
			{
				material.SetFloat("_Gloss", Mathf.Clamp01(smoothness));
			}
			Log(material);
		}
		else
		{
			Shader shader = Shader.Find("Legacy Shaders/Specular") ?? Shader.Find("Legacy Shaders/Diffuse") ?? Shader.Find("Diffuse");
			if (shader == null)
			{
				return null;
			}
			material = new Material(shader);
			if (material.HasProperty("_Color"))
			{
				material.SetColor("_Color", colour);
			}
			if (picture != null && material.HasProperty("_MainTex"))
			{
				material.SetTexture("_MainTex", picture);
			}
			if (material.HasProperty("_SpecColor"))
			{
				material.SetColor("_SpecColor", Color.Lerp(new Color(0.1f, 0.1f, 0.1f), Color.white, metallic * smoothness));
			}
			if (material.HasProperty("_Shininess"))
			{
				material.SetFloat("_Shininess", Mathf.Lerp(0.6f, 0.08f, smoothness));
			}
			Log(material);
		}
		material.name = name;
		return material;
	}

	private static void Log(Material material)
	{
		string shader = (material.shader != null) ? material.shader.name : "no shader";
		if (!Logged.Add(shader))
		{
			return;
		}
		if (_standard != null)
		{
			Plugin.Log.LogInfo("LitMaterials: the mod's armour, banners and deposits are drawn with " + shader);
		}
		else
		{
			Plugin.Log.LogWarning("LitMaterials: the player has no Standard shader; the mod's armour, banners and deposits are drawn with " + shader + ((_template != null) ? " (a copy of the game's " + _template.name + ")" : " (no game material loaded to copy)"));
		}
	}

	private static Texture2D PlainTexture(Color colour)
	{
		colour.a = 1f;
		if (!Plain.TryGetValue(colour, out Texture2D texture) || texture == null)
		{
			texture = Filled("CastleStoryPlus colour", colour, linear: false);
			Plain[colour] = texture;
		}
		return texture;
	}

	private static Texture2D Shine(float value)
	{
		value = Mathf.Round(value * 100f) / 100f;
		if (!Shines.TryGetValue(value, out Texture2D texture) || texture == null)
		{
			texture = Filled("CastleStoryPlus shine " + value, new Color(value, value, value, value), linear: true);
			Shines[value] = texture;
		}
		return texture;
	}

	// Straight-up normal in both encodings Unity unpacks (RGB, and DXT5nm's alpha and green).
	private static Texture2D FlatNormals()
	{
		if (_flatNormals == null)
		{
			_flatNormals = Filled("CastleStoryPlus flat normals", new Color(0.5f, 0.5f, 1f, 0.5f), linear: true);
		}
		return _flatNormals;
	}

	private static Texture2D Filled(string name, Color colour, bool linear)
	{
		Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, linear)
		{
			name = name,
			wrapMode = TextureWrapMode.Repeat
		};
		Color[] pixels = new Color[16];
		for (int i = 0; i < pixels.Length; i++)
		{
			pixels[i] = colour;
		}
		texture.SetPixels(pixels);
		texture.Apply(false, true);
		return texture;
	}
}
