using System;
using System.Collections.Generic;
using UnityEngine;

namespace CastleStoryPlus.Rendering;

// Readable copies of the game's pictures (they cannot be read directly), drawn through a render texture, for the
// textures the mod makes from them (LongStoneTexture, TextureRecolour, CoalVeins). Two things kept them from being as
// sharp as the game's own:
// - Each mip level is read from the picture's own level (the render texture at that level's size samples exactly that
//   level), so a copy keeps the game's own mipmaps (made with its own filtering, an atlas cell by cell) instead of
//   Unity's box filter over the whole picture, which blurred and let atlas cells bleed into each other at a distance.
// - A quality level with a texture limit (Very Low leaves the top level off the graphics card) gives a read-back of
//   the level below, upscaled: a copy made then was blurred for good, also after the player went back to a higher
//   level. Such a copy is remembered (Later) and made again, into the same texture, once the full picture is back.
internal static class TextureReadBack
{
	private sealed class Pending
	{
		internal Texture Source;

		internal int Reduction;

		internal Action Rebuild;
	}

	private static readonly List<Pending> Waiting = new List<Pending>();

	// How many of the picture's top mip levels are not on the graphics card now (the quality level's texture limit).
	internal static int Reduction(Texture texture)
	{
		Texture2D texture2D = texture as Texture2D;
		if (texture2D == null || texture2D.mipmapCount <= 1)
		{
			return 0;
		}
#if UNITY6
		return texture2D.activeMipmapLimit;
#else
		return QualitySettings.masterTextureLimit;
#endif
	}

	// A readable RGBA32 copy of the picture at its full size. mipmaps: with a mip chain, each level read from the
	// picture's own level where it has one; the copy then needs no Apply(true) (Complete says whether it does).
	internal static Texture2D Read(Texture texture, bool linear, bool mipmaps)
	{
		if (texture == null)
		{
			return null;
		}
		int width = texture.width;
		int height = texture.height;
		Texture2D copy = new Texture2D(width, height, TextureFormat.RGBA32, mipmaps, linear);
		int levels = mipmaps ? Mathf.Min(copy.mipmapCount, Levels(texture)) : 1;
		// The picture's own bias would move the sampled level off the one wanted.
		float bias = texture.mipMapBias;
		texture.mipMapBias = 0f;
		RenderTexture previous = RenderTexture.active;
		Texture2D level = null;
		try
		{
			for (int m = 0; m < levels; m++)
			{
				int w = Mathf.Max(1, width >> m);
				int h = Mathf.Max(1, height >> m);
				RenderTexture target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.Default);
				try
				{
					Graphics.Blit(texture, target);
					RenderTexture.active = target;
					if (m == 0)
					{
						copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
					}
					else
					{
						if (level == null || level.width != w || level.height != h)
						{
							if (level != null)
							{
								UnityEngine.Object.Destroy(level);
							}
							level = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
						}
						level.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
						copy.SetPixels32(level.GetPixels32(), m);
					}
				}
				finally
				{
					RenderTexture.active = previous;
					RenderTexture.ReleaseTemporary(target);
				}
			}
		}
		finally
		{
			texture.mipMapBias = bias;
			if (level != null)
			{
				UnityEngine.Object.Destroy(level);
			}
		}
		copy.Apply(false);
		return copy;
	}

	// Whether every mip level of the copy came from the picture (else Apply(true) has to make them from level 0).
	internal static bool Complete(Texture source, Texture2D copy)
	{
		return copy.mipmapCount <= 1 || Levels(source) >= copy.mipmapCount;
	}

	private static int Levels(Texture texture)
	{
		Texture2D texture2D = texture as Texture2D;
		return (texture2D != null) ? texture2D.mipmapCount : 1;
	}

	// A copy just made from the picture while it was not at full size: rebuild runs (once) when it is again. The same
	// picture and rebuild waiting already is not added twice.
	internal static void Later(Texture source, int reduction, Action rebuild)
	{
		if (source == null || reduction <= 0 || rebuild == null)
		{
			return;
		}
		foreach (Pending waiting in Waiting)
		{
			if (waiting.Source == source && waiting.Rebuild == rebuild)
			{
				waiting.Reduction = Mathf.Min(waiting.Reduction, reduction);
				return;
			}
		}
		if (Waiting.Count == 0)
		{
			Plugin.Log.LogInfo("TextureReadBack: " + source.name + " read at a lower resolution (quality level's texture limit); made again at full resolution when the quality level allows");
		}
		Waiting.Add(new Pending { Source = source, Reduction = reduction, Rebuild = rebuild });
		if (Plugin.Root != null && Plugin.Root.GetComponent<TextureReadBackWatch>() == null)
		{
			Plugin.Root.AddComponent<TextureReadBackWatch>();
		}
	}

	internal static bool AnyWaiting => Waiting.Count > 0;

	// The copies whose picture is sharper now than when they were made, made again.
	internal static void Check()
	{
		List<Pending> ready = null;
		for (int i = Waiting.Count - 1; i >= 0; i--)
		{
			Pending pending = Waiting[i];
			if (pending.Source == null)
			{
				Waiting.RemoveAt(i);
				continue;
			}
			if (Reduction(pending.Source) < pending.Reduction)
			{
				Waiting.RemoveAt(i);
				ready = ready ?? new List<Pending>();
				ready.Add(pending);
			}
		}
		if (ready == null)
		{
			return;
		}
		foreach (Pending pending in ready)
		{
			try
			{
				// Registers itself again if the picture is still not at full size.
				pending.Rebuild();
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("TextureReadBack: could not make " + pending.Source.name + " again: " + ex.Message);
			}
		}
		Plugin.Log.LogInfo("TextureReadBack: " + ready.Count + " texture(s) made again at the new quality level's resolution");
	}
}

// Looks every second whether the quality level now gives the full pictures of copies made at a lower resolution
// (only while there are such copies).
internal sealed class TextureReadBackWatch : MonoBehaviour
{
	private float _next;

	private void Update()
	{
		if (!TextureReadBack.AnyWaiting)
		{
			return;
		}
		float now = Time.unscaledTime;
		if (now < _next)
		{
			return;
		}
		_next = now + 1f;
		TextureReadBack.Check();
	}
}
