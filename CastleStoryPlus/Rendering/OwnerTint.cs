using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Components;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.Components;
using Brix.Game.AI;
using Brix.Game.Semantique;
using Brix.Game.Storage;
using Brix.Lifecycle.Pooling;
using CastleStoryPlus.Core;
using UnityEngine;

namespace CastleStoryPlus.Rendering;

// Stockpiles, warehouses, weapon racks and workshops take their owner's colour ([OwnerTint] Strength): the wood takes the
// colour's hue and keeps its brightness and grain (a blend in RGB turned brown and blue grey), so with several players
// everyone sees whose storage is whose: a red player's pallet is reddish, a blue one's bluish. Only the storage
// itself: the items on it keep their look. Every machine tints its own view, a few storages a frame: a storage is
// looked at again when its owner's colour changes, or after a while (a warehouse is built up part by part).
[Feature(Features.OwnerTint, Features.OwnerTintInfo)]
internal sealed class OwnerTint : MonoBehaviour
{
	private const int PerFrame = 8;

	private const float RecheckSeconds = 20f;

	private static ConfigEntry<float> _strength;

	private static ConfigEntry<bool> _banner;

	private static ConfigEntry<bool> _wood;

	private sealed class Tinted
	{
		public Color Colour;

		public float At;

		public readonly List<KeyValuePair<Renderer, Material[]>> Renderers = new List<KeyValuePair<Renderer, Material[]>>();
	}

	private static readonly Dictionary<GameObject, Tinted> Done = new Dictionary<GameObject, Tinted>();

	private readonly List<GameObject> _queue = new List<GameObject>();

	private readonly List<GameObject> _gone = new List<GameObject>();

	private readonly List<Renderer> _renderers = new List<Renderer>();

	private readonly HashSet<Transform> _contents = new HashSet<Transform>();

	private readonly List<Recepteur> _stations = new List<Recepteur>();

	private int _next;

	// A new round of every storage once a second at most (one storage or none walked every frame or two before).
	private const float RoundSeconds = 1f;

	private float _roundAt;

	private static void Enable()
	{
		_strength = Plugin.Cfg.Bind("OwnerTint", "Strength", 0.5f, new ConfigDescription("How far a stockpile, warehouse or weapon rack goes towards its owner's colour (0.5: half way).", new AcceptableValueRange<float>(0.05f, 1f)));
		_banner = Plugin.Cfg.Bind("OwnerTint", "Banner", true, "A small banner in the owner's colour on a corner of every storage and workshop.");
		_wood = Plugin.Cfg.Bind("OwnerTint", "TintWood", false, "Also tint the building's own wood towards the owner's colour (Strength).");
		Plugin.Root.AddComponent<OwnerTint>();
		GameSession.OnLeave(() => Done.Clear());
	}

	// Switched off: the storages get their own look back and lose their banners (the component is switched off too).
	private static void Disable()
	{
		foreach (KeyValuePair<GameObject, Tinted> entry in Done)
		{
			if (entry.Key == null)
			{
				continue;
			}
			foreach (KeyValuePair<Renderer, Material[]> renderer in entry.Value.Renderers)
			{
				if (renderer.Key != null)
				{
					renderer.Key.sharedMaterials = renderer.Value;
				}
			}
			OwnerBanner.Remove(entry.Key);
		}
		Done.Clear();
	}

	private void Update()
	{
		if (_next >= _queue.Count)
		{
			if (Time.unscaledTime >= _roundAt)
			{
				_roundAt = Time.unscaledTime + RoundSeconds;
				Refill();
			}
			return;
		}
		for (int n = 0; n < PerFrame && _next < _queue.Count; n++, _next++)
		{
			GameObject go = _queue[_next];
			if (go != null && go.activeInHierarchy)
			{
				Look(go);
			}
		}
	}

	// Every storage of the game, to go through a few a frame.
	private void Refill()
	{
		_queue.Clear();
		_next = 0;
		// Storages destroyed since the last round (a dictionary key that is a destroyed object compares equal to null).
		_gone.Clear();
		foreach (GameObject key in Done.Keys)
		{
			if (key == null)
			{
				_gone.Add(key);
			}
		}
		foreach (GameObject key in _gone)
		{
			Done.Remove(key);
		}
		_gone.Clear();
		AutoList list = BrixSingleton<AutoList>.Instance;
		if (list == null)
		{
			return;
		}
		foreach (Factory.AssetKey kind in Economy.TeamStock.StorageKinds())
		{
			HashSet<GameObject> instances = list.GetInstances(kind);
			if (instances != null)
			{
				_queue.AddRange(instances);
			}
		}
		// Workshops too (workbench, forge, smithy, armoury...): they are recepteurs with a crafting station.
		Live<Recepteur>.Active(_stations);
		foreach (Recepteur recepteur in _stations)
		{
			// Not a sapling: a mod "building" of one block in the ground, planted by the dozen.
			if (recepteur.GetComponent<CraftingStation>() != null && !recepteur.name.StartsWith("Sapling", System.StringComparison.Ordinal))
			{
				_queue.Add(recepteur.gameObject);
			}
		}
		_stations.Clear();
	}

	private void Look(GameObject go)
	{
		Faction owner = Faction.GetFaction(go);
		if (owner == null || owner.isAI)
		{
			return;
		}
		Color colour = TeamTint.Deep(owner.FactionColor);
		if (Done.TryGetValue(go, out Tinted tinted) && tinted.Colour == colour && Time.time - tinted.At < RecheckSeconds)
		{
			return;
		}
		if (tinted == null)
		{
			tinted = new Tinted();
			Done[go] = tinted;
		}
		tinted.Colour = colour;
		tinted.At = Time.time;
		// Its own renderers: not those of an item on it (an item has a body of its own).
		go.GetComponentsInChildren(true, _renderers);
		Contents(go);
		bool any = false;
		Bounds bounds = default;
		foreach (Renderer renderer in _renderers)
		{
			if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer || IsItem(renderer.transform, go.transform, _contents))
			{
				continue;
			}
			if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
			{
				continue;
			}
			if (!any)
			{
				bounds = renderer.bounds;
				any = true;
			}
			else
			{
				bounds.Encapsulate(renderer.bounds);
			}
			if (!_wood.Value)
			{
				continue;
			}
			int index = tinted.Renderers.FindIndex((KeyValuePair<Renderer, Material[]> r) => r.Key == renderer);
			if (index < 0)
			{
				tinted.Renderers.Add(new KeyValuePair<Renderer, Material[]>(renderer, renderer.sharedMaterials));
				index = tinted.Renderers.Count - 1;
			}
			TeamTint.Apply(renderer, tinted.Renderers[index].Value, colour, _strength.Value, hue: true);
		}
		if (any && _banner.Value)
		{
			OwnerBanner.Place(go, bounds, colour);
		}
		_renderers.Clear();
		_contents.Clear();
		tinted.Renderers.RemoveAll((KeyValuePair<Renderer, Material[]> r) => r.Key == null);
	}

	// What the storage shows of its content: the display elements that appear when it holds a resource (the stacked
	// planks, rope coils, cloth rolls...). The mod's own content drawings are named CSP_ (IsItem).
	private void Contents(GameObject go)
	{
		foreach (RecepteurDisplay display in go.GetComponentsInChildren<RecepteurDisplay>(true))
		{
			foreach (RecepteurDisplay.DisplayElement element in display.displayElements)
			{
				if (!Building.MixedStockpileDisplayPatch.ShowsResource(element))
				{
					continue;
				}
				if (element.targetObject is GameObject shown)
				{
					_contents.Add(shown.transform);
				}
				else if (element.targetObject is Component part)
				{
					_contents.Add(part.transform);
				}
			}
		}
	}

	// Whether the renderer draws what is stored rather than the storage: a stockpile draws its content under "Content"
	// and "Blocks" (RecepteurDisplay, next to its own "Base"), and a stored item with a body or a game component of its
	// own (a kit on a rack) is not the storage either.
	private static bool IsItem(Transform transform, Transform storage, HashSet<Transform> contents)
	{
		for (Transform t = transform; t != null && t != storage; t = t.parent)
		{
			if (contents.Contains(t) || t.name.StartsWith("CSP_") || t.name == "Content" || t.name == "Blocks" || t.GetComponent<Rigidbody>() != null)
			{
				return true;
			}
			GameComponent component = t.GetComponent<GameComponent>();
			if (component != null && !(component is RecepteurDisplay))
			{
				return true;
			}
		}
		return false;
	}
}
