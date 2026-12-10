using System;
using System.IO;
using Brix.Assets;
using Brix.Game.Network;
using Brix.Input;
using CastleStoryPlus.Core;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.UI;

// The editor camera (the in-game settings' "Editor camera") is saved with the world (#230): the game always loaded a
// save with the normal camera. When a game is saved with the editor camera on, the host writes
// castlestoryplus_camera.json beside the save; a save loaded with that file turns the editor camera back on once the
// camera is running. A save made with the normal camera has no file (one left from before is deleted), so older saves
// and saves without it load with the normal camera, as before. The camera is the saving player's own: single player
// and the host of a multiplayer game; a client's camera is never changed.
[Feature(Features.EditorCameraSave, Features.EditorCameraSaveInfo)]
internal sealed class EditorCameraSave : MonoBehaviour
{
	private const string SaveFile = "castlestoryplus_camera.json";

	// Seconds after the level is ready before the camera is switched (the game sets up its camera and input modes then).
	private const float RestoreDelay = 0.5f;

	// A loaded save asked for the editor camera; switched on in Update once the camera runs.
	private static bool _pending;

	private static float _restoreAt;

	private static void Enable()
	{
		GameSession.OnLevelReady(LevelReady);
		GameSession.OnLeave(() => _pending = false);
		Plugin.Root.AddComponent<EditorCameraSave>();
	}

	private static void LevelReady()
	{
		_pending = false;
		Asset_Map map = GameParam.Map;
		if (!NetworkServer.active || map == null || map.IsNewGame() || string.IsNullOrEmpty(map.path))
		{
			return;
		}
		string file = Path.Combine(map.path, SaveFile);
		if (!File.Exists(file))
		{
			return;
		}
		try
		{
			JObject saved = JObject.Parse(File.ReadAllText(file));
			JToken editor = saved["editorCamera"];
			if (editor != null && editor.Type == JTokenType.Boolean && (bool)editor)
			{
				_pending = true;
				_restoreAt = Time.unscaledTime + RestoreDelay;
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("EditorCameraSave: could not read the camera mode: " + ex.Message);
		}
	}

	private void Update()
	{
		if (!_pending || Time.unscaledTime < _restoreAt)
		{
			return;
		}
		CameraScript camera = CameraScript.Instance;
		if (camera == null || !camera.isActiveAndEnabled)
		{
			return;
		}
		_pending = false;
		if (!camera.editorCamera)
		{
			camera.ToggleEditorCamera(true);
			Plugin.Log.LogInfo("EditorCameraSave: editor camera on, as the save was");
		}
	}

	// Host: called when the game has written a save into its folder.
	internal static void Write(string folder)
	{
		string file = Path.Combine(folder, SaveFile);
		CameraScript camera = CameraScript.Instance;
		bool editor = camera != null && camera.editorCamera;
		try
		{
			if (!editor)
			{
				if (File.Exists(file))
				{
					File.Delete(file);
				}
				return;
			}
			JObject saved = new JObject { ["editorCamera"] = true };
			File.WriteAllText(file, saved.ToString());
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("EditorCameraSave: could not save the camera mode: " + ex.Message);
		}
	}
}

// Saves the camera mode with the game.
[Feature(Features.EditorCameraSave, Features.EditorCameraSaveInfo)]
[HarmonyPatch(typeof(Asset_Map), "Disk_Save")]
internal static class EditorCameraSavePatch
{
	private static void Postfix(Asset_Map __instance)
	{
		// Saved games only: a map saved in the world editor (whose editor camera is always on) gets no file.
		if (NetworkServer.active && !string.IsNullOrEmpty(__instance.path) && __instance.mapType != Asset_Map.MapType.Map)
		{
			EditorCameraSave.Write(__instance.path);
		}
	}
}
