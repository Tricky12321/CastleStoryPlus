using Brix.NewUI.UserSettings_;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Rendering;

// The graphics options set the quality level first (Unity then takes the level's own shadows and shadow resolution)
// and then the player's shadow quality and resolution through CameraEffectsManager, whose setters only pass a value on
// when it differs from the one they hold. Options applied again with another quality level but the same shadow
// choices so kept the level's shadows (Low: none at all; Ultra: soft at very high resolution) instead of the ones the
// options show, until the next map loaded. After the game applied the options, the player's shadow quality and
// resolution are set again. The game has the same flaw on 5.6.
[Feature]
[HarmonyPatch(typeof(UserSettingManager), nameof(UserSettingManager.SetSettingIntoGame))]
internal static class ShadowSettingsFix
{
	private static void Postfix(UserSettings settings)
	{
		if (settings == null || settings.graphic == null)
		{
			return;
		}
		if (QualitySettings.shadows != settings.graphic.shadowQuality)
		{
			QualitySettings.shadows = settings.graphic.shadowQuality;
		}
		if (QualitySettings.shadowResolution != settings.graphic.shadowResolution)
		{
			QualitySettings.shadowResolution = settings.graphic.shadowResolution;
		}
	}
}
