using System.Collections.Generic;
using BepInEx.Configuration;
using CastleStoryPlus.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace CastleStoryPlus.Rendering;

// More frames per second for the same picture. The camera already leaves out what is outside the screen, but the
// sun's shadow maps were drawn out to the shadow distance and drew every tree and piece of terrain in that range
// again, most of them far outside the screen (at 2560 x 1440 that was about half of all vertices drawn).
// - [RenderTuning] ShadowDistance and MaxShadowCascades are limits on the quality level's own shadow distance and
//   cascades, never raised above them: the player's quality level decides (Ultra: 150 blocks in 4 cascades, Very High
//   70 in 2, lower levels less), and a lower limit trades sharpness for speed. ShadowDistance 150 is Ultra's own; the
//   cascades are the level's own by default (they were held at 2 before, also on Ultra, so shadows near the camera
//   were blurrier than the level's; the old key ShadowCascades is not read any more). Kept while the game runs, also
//   after the graphics options change the quality level. 0 leaves the game's own value.
// - OffscreenShadows: a tree or piece of terrain only casts a shadow when the shadow can land on the screen: its
//   bounds, stretched along the sun's light as far as its shadow reaches (its height over the sun's slope, at least
//   ShadowReach blocks, at most the shadow distance) and grown by Margin, touch the main camera's view. Checked every
//   frame against bounds read every ReachSeconds (trees and terrain stand still, and reading a renderer's bounds is a
//   call into Unity); new renderers (rebuilt terrain) are looked up every RescanSeconds.
[Feature(Features.RenderTuning, Features.RenderTuningInfo)]
internal class RenderTuning : MonoBehaviour
{
	private static readonly string[] CasterLayers = new string[2] { "Nature", "Terrain" };

	private const float RescanSeconds = 10f;

	private const float LightSeconds = 5f;

	// How often the stretched bounds follow the sun (it moves slowly over the day).
	private const float ReachSeconds = 2f;

	// The view the casters were last tested against, and whether their stretched bounds changed since.
	private Matrix4x4 _lastView;

	private bool _reachChanged;

	internal static ConfigEntry<float> ShadowDistance;

	internal static ConfigEntry<int> MaxShadowCascades;

	// The quality level's own shadow distance and cascades, and what this set last: a value this did not set is the
	// level's (the game set the level since).
	private float _levelDistance = -1f;

	private float _setDistance = -1f;

	private int _levelCascades = -1;

	private int _setCascades = -1;

	internal static ConfigEntry<bool> OffscreenShadows;

	internal static ConfigEntry<float> ShadowReach;

	internal static ConfigEntry<float> Margin;

	private sealed class Caster
	{
		internal Renderer Renderer;

		// The shadow casting it had before.
		internal ShadowCastingMode Original;

		// Its bounds stretched along the sun's light and grown by the margin.
		internal Vector3 Center;

		internal Vector3 Extents;

		internal bool Off;
	}

	private static readonly List<Caster> Casters = new List<Caster>();

	private static readonly HashSet<Renderer> Known = new HashSet<Renderer>();

	private static readonly Plane[] Planes = new Plane[6];

	// Where the trees and terrain were found, looked through again for new ones.
	private static readonly HashSet<Transform> Folders = new HashSet<Transform>();

	private static readonly List<Renderer> Found = new List<Renderer>();

	internal static int Managed => Casters.Count;

	// Of the managed renderers, how many cast no shadow last frame.
	internal static int CastersOff { get; private set; }

	private Light _sun;

	// The light used for the sun's direction, for the developer API.
	internal static Light Sun { get; private set; }

	private float _nextRescan;

	private float _nextLight;

	private float _nextReach;

	private int _layerMask;

	private static void Enable()
	{
		ShadowDistance = Plugin.Cfg.Bind("RenderTuning", "ShadowDistance", 150f, new ConfigDescription("At most this far from the camera shadows are drawn, in blocks; never further than the quality level's own distance (Ultra 150, Very High 70, lower levels less). 0 keeps the quality level's value.", new AcceptableValueRange<float>(0f, 1000f)));
		MaxShadowCascades = Plugin.Cfg.Bind("RenderTuning", "MaxShadowCascades", 0, new ConfigDescription("At most this many shadow cascades: 1 (none), 2 or 4; never more than the quality level's own (Ultra 4, High and Very High 2). More is sharper near the camera and costs a drawing of the shadow casters each. 0 keeps the quality level's value.", new AcceptableValueList<int>(0, 1, 2, 4)));
		OffscreenShadows = Plugin.Cfg.Bind("RenderTuning", "OffscreenShadows", true, "Trees and terrain only cast a shadow when it can land on the screen, instead of every one within the shadow distance being drawn into the shadow maps.");
		ShadowReach = Plugin.Cfg.Bind("RenderTuning", "ShadowReach", 40f, new ConfigDescription("How far at least, in blocks along the sun's light, a tree or piece of terrain outside the screen may be and still cast a shadow onto it (further when its own height and a low sun make its shadow longer, up to the shadow distance).", new AcceptableValueRange<float>(0f, 400f)));
		Margin = Plugin.Cfg.Bind("RenderTuning", "Margin", 4f, new ConfigDescription("Extra blocks round each tree and piece of terrain for that test, so shadows do not pop in when the camera turns fast.", new AcceptableValueRange<float>(0f, 50f)));
		OffscreenShadows.SettingChanged += (sender, args) =>
		{
			if (!OffscreenShadows.Value)
			{
				RestoreAll();
			}
		};
		Plugin.Root.AddComponent<RenderTuning>();
	}

	private void Update()
	{
		float distance = QualitySettings.shadowDistance;
		if (_levelDistance < 0f || !Mathf.Approximately(distance, _setDistance))
		{
			_levelDistance = distance;
		}
		float wantedDistance = (ShadowDistance.Value > 0f) ? Mathf.Min(ShadowDistance.Value, _levelDistance) : _levelDistance;
		if (!Mathf.Approximately(distance, wantedDistance))
		{
			QualitySettings.shadowDistance = wantedDistance;
		}
		_setDistance = wantedDistance;
		int cascades = QualitySettings.shadowCascades;
		if (_levelCascades < 0 || cascades != _setCascades)
		{
			_levelCascades = cascades;
		}
		int wantedCascades = (MaxShadowCascades.Value > 0) ? Mathf.Min(MaxShadowCascades.Value, _levelCascades) : _levelCascades;
		if (cascades != wantedCascades)
		{
			QualitySettings.shadowCascades = wantedCascades;
		}
		_setCascades = wantedCascades;
	}

	private void LateUpdate()
	{
		if (!OffscreenShadows.Value)
		{
			_reachChanged = true;
			return;
		}
		Camera camera = Camera.main;
		if (camera == null || QualitySettings.shadows == ShadowQuality.Disable)
		{
			RestoreAll();
			_reachChanged = true;
			return;
		}
		float now = Time.realtimeSinceStartup;
		if (now >= _nextLight)
		{
			_nextLight = now + LightSeconds;
			Light sun = FindSun();
			if (sun != _sun)
			{
				// The stretched bounds follow the new light at once.
				_nextReach = 0f;
			}
			_sun = sun;
			Sun = sun;
		}
		if (_sun == null)
		{
			// At night no light casts a shadow, so no shadow map is drawn: nothing to leave out.
			return;
		}
		bool rescan = now >= _nextRescan;
		if (rescan)
		{
			_nextRescan = now + RescanSeconds;
			Rescan();
		}
		if (rescan || now >= _nextReach)
		{
			_nextReach = now + ReachSeconds;
			UpdateReach();
			_reachChanged = true;
		}
		Matrix4x4 view = camera.projectionMatrix * camera.worldToCameraMatrix;
		// The casters' bounds are kept from the last scan: with the camera still and nothing new, nothing changes.
		if (!rescan && view == _lastView && !_reachChanged)
		{
			return;
		}
		_lastView = view;
		_reachChanged = false;
		SetPlanes(view);
		int off = 0;
		bool gone = false;
		for (int i = 0; i < Casters.Count; i++)
		{
			Caster caster = Casters[i];
			bool cast = InView(caster.Center, caster.Extents);
			if (cast == caster.Off)
			{
				if (caster.Renderer == null)
				{
					gone = true;
					continue;
				}
				caster.Off = !cast;
				caster.Renderer.shadowCastingMode = cast ? caster.Original : ShadowCastingMode.Off;
			}
			if (caster.Off)
			{
				off++;
			}
		}
		CastersOff = off;
		if (gone)
		{
			RemoveGone();
		}
	}

	// The view's six planes, facing inwards, from the camera's view-projection matrix (Gribb and Hartmann); Unity 5.6
	// only has a version that makes a new array every call.
	private static void SetPlanes(Matrix4x4 m)
	{
		SetPlane(0, m.m30 + m.m00, m.m31 + m.m01, m.m32 + m.m02, m.m33 + m.m03);
		SetPlane(1, m.m30 - m.m00, m.m31 - m.m01, m.m32 - m.m02, m.m33 - m.m03);
		SetPlane(2, m.m30 + m.m10, m.m31 + m.m11, m.m32 + m.m12, m.m33 + m.m13);
		SetPlane(3, m.m30 - m.m10, m.m31 - m.m11, m.m32 - m.m12, m.m33 - m.m13);
		SetPlane(4, m.m30 + m.m20, m.m31 + m.m21, m.m32 + m.m22, m.m33 + m.m23);
		SetPlane(5, m.m30 - m.m20, m.m31 - m.m21, m.m32 - m.m22, m.m33 - m.m23);
	}

	private static void SetPlane(int i, float x, float y, float z, float w)
	{
		float length = Mathf.Sqrt(x * x + y * y + z * z);
		Planes[i].normal = new Vector3(x, y, z) / length;
		Planes[i].distance = w / length;
	}

	// A box touches the view unless it lies wholly behind one of its planes (the planes face inwards).
	private static bool InView(Vector3 center, Vector3 extents)
	{
		for (int i = 0; i < Planes.Length; i++)
		{
			Vector3 n = Planes[i].normal;
			float r = extents.x * Mathf.Abs(n.x) + extents.y * Mathf.Abs(n.y) + extents.z * Mathf.Abs(n.z);
			if (n.x * center.x + n.y * center.y + n.z * center.z + Planes[i].distance + r < 0f)
			{
				return false;
			}
		}
		return true;
	}

	// Trees and terrain stand still: their bounds are read here, not every frame. Each is stretched along the light as
	// far as its shadow reaches down to its own foot (its height over the sun's slope: a low sun's long shadows were cut
	// off at ShadowReach blocks before), at least ShadowReach (a shadow falling further down, off a cliff) and at most
	// the shadow distance (no shadow is drawn beyond it).
	private void UpdateReach()
	{
		Vector3 direction = (_sun != null) ? _sun.transform.forward : Vector3.zero;
		float slope = Mathf.Max(0.05f, -direction.y);
		float longest = Mathf.Max(ShadowReach.Value, QualitySettings.shadowDistance);
		float grow = Margin.Value * 2f;
		bool gone = false;
		for (int i = 0; i < Casters.Count; i++)
		{
			Caster caster = Casters[i];
			if (caster.Renderer == null)
			{
				gone = true;
				continue;
			}
			Bounds bounds = caster.Renderer.bounds;
			float length = Mathf.Min(longest, Mathf.Max(ShadowReach.Value, bounds.size.y / slope));
			Bounds reach = bounds;
			reach.Encapsulate(new Bounds(bounds.center + direction * length, bounds.size));
			reach.Expand(grow);
			caster.Center = reach.center;
			caster.Extents = reach.extents;
		}
		if (gone)
		{
			RemoveGone();
		}
	}

	// The directional light with shadows, the brightest if there are several.
	private static Light FindSun()
	{
		Light best = null;
		foreach (Light light in FindObjectsOfType<Light>())
		{
			if (light.type == LightType.Directional && light.shadows != LightShadows.None && light.isActiveAndEnabled && (best == null || light.intensity > best.intensity))
			{
				best = light;
			}
		}
		return best;
	}

	private void Rescan()
	{
		if (_layerMask == 0)
		{
			foreach (string name in CasterLayers)
			{
				int layer = LayerMask.NameToLayer(name);
				if (layer >= 0)
				{
					_layerMask |= 1 << layer;
				}
			}
		}
		// Looking through every object of the scene takes 25 ms, a stutter: once one is found, only the folders the
		// trees and terrain were found in are looked through again (the game keeps them under Jeu/MegaVoxels).
		if (Folders.Count == 0)
		{
			foreach (Renderer renderer in FindObjectsOfType<Renderer>())
			{
				if (Take(renderer))
				{
					Folders.Add(Folder(renderer.transform));
				}
			}
			return;
		}
		Folders.RemoveWhere((Transform folder) => folder == null);
		foreach (Transform folder in Folders)
		{
			folder.GetComponentsInChildren(false, Found);
			foreach (Renderer renderer in Found)
			{
				Take(renderer);
			}
			Found.Clear();
		}
	}

	// Manages a tree or piece of terrain that casts a shadow and is not managed yet.
	private bool Take(Renderer renderer)
	{
		if ((_layerMask & (1 << renderer.gameObject.layer)) == 0 || Known.Contains(renderer))
		{
			return false;
		}
		ShadowCastingMode mode = renderer.shadowCastingMode;
		if (mode != ShadowCastingMode.On && mode != ShadowCastingMode.TwoSided)
		{
			return false;
		}
		Known.Add(renderer);
		Casters.Add(new Caster { Renderer = renderer, Original = mode });
		return true;
	}

	// The child of the scene's top object that holds it (Jeu/MegaVoxels), or the object itself at the top.
	private static Transform Folder(Transform t)
	{
		while (t.parent != null && t.parent.parent != null)
		{
			t = t.parent;
		}
		return t;
	}

	private static void RemoveGone()
	{
		Casters.RemoveAll((Caster caster) => caster.Renderer == null);
		Known.RemoveWhere((Renderer renderer) => renderer == null);
	}

	private static void RestoreAll()
	{
		foreach (Caster caster in Casters)
		{
			if (caster.Off && caster.Renderer != null)
			{
				caster.Renderer.shadowCastingMode = caster.Original;
			}
		}
		Casters.Clear();
		Known.Clear();
		Folders.Clear();
		CastersOff = 0;
	}
}
