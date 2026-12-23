#if UNITY6
using System.Collections;
using System.Collections.Generic;
using Brix.Engine;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.Components;
using Brix.Input;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Building;
using CastleStoryPlus.DevTools.Endpoints;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.Performance;
using UnityEngine;

namespace CastleStoryPlus.DevTools.Tests;

// Dozens of sentinel and healing wards made the frame time jump (#78, WardEffects): far from the camera a ward's aura,
// particles and light are switched off, and only the nearest few lights are lit. Not a parallel test: it moves the
// camera. Lanterns stay lit at night whatever the distance and the number of lights (#212, LanternsAlwaysLit).
internal static class WardEffectsTests
{
	private const int PerKind = 8;

	private static void Look(XYZ site, float distance)
	{
		Vector3 at = site.ToVector3();
		Quaternion rotation = Quaternion.Euler(55f, 0f, 0f);
		Vector3 position = at - rotation * Vector3.forward * distance;
		CameraScript.Instance.Positionner(position, rotation, distance);
		CameraHold.Set(true, position, rotation, distance);
	}

	[GameTest("Performance", "16 sentinel and healing wards: their effects and all but the nearest lights go out when the camera is far away, and come back near them (#78)", TimeoutSeconds = 120f)]
	private static IEnumerator FarWardsSwitchEffectsOff(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.FrameSavers) || !WardEffects.Enabled.Value)
		{
			t.Skip("WardEffects is off");
		}
		XYZ site = Scenario.Site(t, 36, 10, 4);
		BuildProject project = Scenario.BuildProject(t, site);
		// At night, when the game lights the wards (ActivateAtNight, once a second): the lights must stay lit near the
		// camera, not blink off and on against the mod.
		float hour = Journee.instance.Heure;
		Journee.instance.SetTime(0f);
		t.Cleanup(() => Journee.instance.SetTime(hour));
		HashSet<WardController> before = new HashSet<WardController>(WardEffects.Wards);
		List<Blueprint> blueprints = new List<Blueprint>();
		for (int i = 0; i < PerKind * 2; i++)
		{
			string key = i % 2 == 0 ? "SentinelWard" : "HealingWard";
			XYZ at = new XYZ(site.x - 16 + (i / 2) * 4, site.y, site.z - 2 + (i % 2) * 4);
			BlueprintPlacer.Result placed = BlueprintPlacer.Place(new Factory.AssetKey("Blueprints", key), at, 0, project, force: false);
			t.True(placed.Placed, key + " at " + at + ": " + placed.Outcome + " " + placed.Detail);
			blueprints.Add(placed.Blueprint);
		}
		InstantBuild.Complete(blueprints);
		List<WardController> mine = new List<WardController>();
		t.Cleanup(() =>
		{
			CameraHold.Set(false, Vector3.zero, Quaternion.identity, 0f);
			foreach (WardController ward in mine)
			{
				if (ward != null)
				{
					Scenario.Release(ward.gameObject);
				}
			}
		});
		yield return t.Until(() =>
		{
			mine.Clear();
			foreach (WardController ward in WardEffects.Wards)
			{
				if (!before.Contains(ward))
				{
					mine.Add(ward);
				}
			}
			return mine.Count == PerKind * 2;
		}, 10f, "the wards to be built");
		Look(site, 25f);
		int maxLights = WardEffects.ActiveMaxLights;
		yield return t.Until(() => mine.TrueForAll(w => WardEffects.EffectsShown(w)) && (maxLights == 0 || mine.FindAll(w => WardEffects.LightShown(w)).Count <= maxLights), 10f, "the wards' effects to be shown and no more than MaxLights lit with the camera near");
		yield return t.Seconds(3f);
		int litNear = mine.FindAll(w => WardEffects.LightShown(w)).Count;
		t.Record("litNear", litNear);
		t.True(litNear > 0, "No ward light is lit at night with the camera near");
		yield return t.Seconds(3f);
		t.Equal(litNear, mine.FindAll(w => WardEffects.LightShown(w)).Count, "Lit lights a few seconds later (blinking)");
		float far = WardEffects.ActiveEffectDistance;
		if (far <= 0f)
		{
			t.Skip("No distance limit (EffectDistance 0, or the highest quality level)");
		}
		Look(site, far + 150f);
		t.Record("cameraFar", Vector3.Distance(Camera.main.transform.position, site.ToVector3()));
		yield return t.Until(() => mine.TrueForAll(w => !WardEffects.EffectsShown(w)), 10f, "the wards' effects to go out with the camera far away");
		t.Record("litFar", mine.FindAll(w => WardEffects.LightShown(w)).Count);
		yield return t.Until(() => mine.TrueForAll(w => !WardEffects.LightShown(w)), 10f, "the wards' lights to go out with the camera far away");
		Look(site, 25f);
		yield return t.Until(() => mine.TrueForAll(w => WardEffects.EffectsShown(w)), 10f, "the wards' effects to come back with the camera near");
	}

	[GameTest("Performance", "Lantern wards stay lit at night beyond WardMaxLights and far from the camera, and do not take the other wards' lights (#212)", TimeoutSeconds = 120f)]
	private static IEnumerator LanternsStayLit(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.FrameSavers) || !WardEffects.Enabled.Value)
		{
			t.Skip("WardEffects is off");
		}
		if (!WardEffects.LanternsAlwaysLit.Value)
		{
			t.Skip("LanternsAlwaysLit is off");
		}
		int maxLights = WardEffects.ActiveMaxLights;
		// More lanterns than MaxLights (two rows of up to 8), and two sentinel wards behind them, further from the camera.
		if (maxLights + 2 > 16)
		{
			t.Skip("WardMaxLights " + maxLights + " leaves no room for more lanterns than that on the test's site");
		}
		int lanterns = Mathf.Max(maxLights + 2, 4);
		XYZ site = Scenario.Site(t, 36, 14, 4);
		BuildProject project = Scenario.BuildProject(t, site);
		float hour = Journee.instance.Heure;
		Journee.instance.SetTime(0f);
		t.Cleanup(() => Journee.instance.SetTime(hour));
		HashSet<WardController> before = new HashSet<WardController>(WardEffects.Wards);
		List<Blueprint> blueprints = new List<Blueprint>();
		for (int i = 0; i < lanterns + 2; i++)
		{
			bool lantern = i < lanterns;
			string key = lantern ? "LanternWard" : "SentinelWard";
			XYZ at = lantern ? new XYZ(site.x - 16 + (i % 8) * 4, site.y, site.z - 4 + (i / 8) * 4) : new XYZ(site.x - 4 + (i - lanterns) * 8, site.y, site.z + 5);
			BlueprintPlacer.Result placed = BlueprintPlacer.Place(new Factory.AssetKey("Blueprints", key), at, 0, project, force: false);
			t.True(placed.Placed, key + " at " + at + ": " + placed.Outcome + " " + placed.Detail);
			blueprints.Add(placed.Blueprint);
		}
		InstantBuild.Complete(blueprints);
		List<WardController> mine = new List<WardController>();
		t.Cleanup(() =>
		{
			CameraHold.Set(false, Vector3.zero, Quaternion.identity, 0f);
			foreach (WardController ward in mine)
			{
				if (ward != null)
				{
					Scenario.Release(ward.gameObject);
				}
			}
		});
		yield return t.Until(() =>
		{
			mine.Clear();
			foreach (WardController ward in WardEffects.Wards)
			{
				if (!before.Contains(ward))
				{
					mine.Add(ward);
				}
			}
			return mine.Count == lanterns + 2;
		}, 10f, "the wards to be built");
		List<WardController> lanternWards = mine.FindAll(w => WardEffects.IsLanternEntry(w));
		List<WardController> others = mine.FindAll(w => !WardEffects.IsLanternEntry(w));
		t.Equal(lanterns, lanternWards.Count, "Wards taken for lanterns");
		// The camera over the lanterns: every lantern lit (more than MaxLights), and the sentinel wards still get their
		// lights (the lanterns do not count toward MaxLights).
		Look(site, 25f);
		yield return t.Until(() => lanternWards.TrueForAll(w => WardEffects.LightShown(w)), 10f, "every lantern to be lit at night with the camera near");
		t.Record("lanternsLit", lanternWards.FindAll(w => WardEffects.LightShown(w)).Count);
		if (maxLights == 0 || maxLights >= others.Count)
		{
			yield return t.Until(() => others.TrueForAll(w => WardEffects.LightShown(w)), 10f, "the sentinel wards' lights to be shown next to the lanterns");
		}
		float far = WardEffects.ActiveEffectDistance;
		if (far <= 0f)
		{
			yield break;
		}
		// Far away: the sentinel wards' lights go out, the lanterns' stay.
		Look(site, far + 150f);
		yield return t.Until(() => others.TrueForAll(w => !WardEffects.LightShown(w)), 10f, "the sentinel wards' lights to go out with the camera far away");
		t.True(lanternWards.TrueForAll(w => WardEffects.LightShown(w)), "Every lantern still lit with the camera far away");
	}
}
#endif
