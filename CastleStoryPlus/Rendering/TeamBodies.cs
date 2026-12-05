using System.Collections.Generic;
using BepInEx.Configuration;
using Brix.Game.AI;
using Brix.Game.Components;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Rendering;

// Whose bricktrons are whose, with the bricktrons kept yellow: the scarf in the team colour, as the game has it, a
// cloth band round the head in the same colour ([TeamBodies] Band; hidden under a helmet). The body itself can be
// tinted in the team colour too ([TeamBodies] Bodies, off: players wanted their yellow bricktrons), saturated so the
// game's light blue does not turn turquoise, and the scarf can go off-white then ([TeamBodies] NeutralScarves). Done
// where the game colours the scarf (when a bricktron gets or changes team), on every machine; materials are shared by
// every bricktron of the colour.
[Feature(Features.TeamBodies, Features.TeamBodiesInfo)]
[HarmonyPatch(typeof(ScarfFactionColoring), nameof(ScarfFactionColoring.UpdateColor))]
internal static class TeamBodies
{
	private static ConfigEntry<float> _boost;

	private static ConfigEntry<float> _strength;

	private static ConfigEntry<bool> _neutralScarves;

	private static ConfigEntry<bool> _bodies;

	private static ConfigEntry<bool> _band;

	private static readonly Dictionary<Color, Material> Cloths = new Dictionary<Color, Material>();

	private static readonly Color Neutral = new Color(0.93f, 0.92f, 0.88f, 1f);

	// The body's own materials, before any team colour.
	private static readonly Dictionary<Renderer, Material[]> Originals = new Dictionary<Renderer, Material[]>();

	private static void Enable()
	{
		_boost = Plugin.Cfg.Bind("TeamBodies", "Boost", 1.35f, new ConfigDescription("How bright the team colour is painted on the body (1: the picture's own brightness).", new AcceptableValueRange<float>(0.5f, 2.5f)));
		_strength = Plugin.Cfg.Bind("TeamBodies", "Strength", 1f, new ConfigDescription("How far the body goes towards the team colour (1: fully painted, lower keeps more of the bricktron's own look).", new AcceptableValueRange<float>(0.2f, 1f)));
		_bodies = Plugin.Cfg.Bind("TeamBodies", "Bodies", false, "Tint the bricktrons' bodies in the team colour (off: yellow, as in the game).");
		_band = Plugin.Cfg.Bind("TeamBodies", "Band", true, "A cloth band round the head in the team colour (hidden under a helmet).");
		_neutralScarves = Plugin.Cfg.Bind("TeamBodies", "NeutralScarves", false, "Scarves in a neutral off-white instead of the team colour (for tinted bodies).");
		// Bricktrons of the next map are other renderers (the painted materials stay: they are per picture).
		GameSession.OnLeave(() => Originals.Clear());
	}

	// The scarf takes the neutral colour; the team colour is kept for the body.
	private static void Prefix(ref Color newColor, out Color __state)
	{
		__state = newColor;
		if (_neutralScarves != null && _neutralScarves.Value && _bodies.Value)
		{
			newColor = Neutral;
		}
	}

	private static void Postfix(ScarfFactionColoring __instance, Color __state)
	{
		Color newColor = __state;
		Labor labor = (__instance != null) ? __instance.GetComponentInParent<Labor>() : null;
		if (labor == null)
		{
			return;
		}
		// The body only (armour, tools and the scarf keep their own colours).
		SkinnedMeshRenderer body = Upgrades.ArmourModels.BodyOf(labor);
		if (body != null && body != __instance.scarfRenderer)
		{
			if (_bodies.Value)
			{
				Paint(body, newColor);
			}
			else if (Originals.TryGetValue(body, out Material[] originals))
			{
				body.sharedMaterials = originals;
			}
		}
		if (__instance.baseMaterial != null && _band.Value)
		{
			Upgrades.ArmourModels.TeamBand(labor, Cloth(__instance.baseMaterial, newColor));
		}
	}

	// The scarf's cloth in the colour, as the game makes the scarf's.
	private static Material Cloth(Material scarf, Color colour)
	{
		if (!Cloths.TryGetValue(colour, out Material cloth))
		{
			cloth = new Material(scarf)
			{
				name = scarf.name + " (team band)"
			};
			cloth.SetColor("_Color", colour);
			Cloths[colour] = cloth;
		}
		return cloth;
	}

	private static void Paint(Renderer body, Color colour)
	{
		if (!Originals.TryGetValue(body, out Material[] originals))
		{
			originals = body.sharedMaterials;
			Originals[body] = originals;
		}
		TeamTint.Apply(body, originals, TeamTint.Deep(colour) * _boost.Value, _strength.Value);
	}
}
