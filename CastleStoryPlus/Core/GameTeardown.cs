using System;
using Brix.Engine;
using Brix.NewUI.OverheadDisplay;
using HarmonyLib;
using UnityEngine;

namespace CastleStoryPlus.Core;

// Leaving a game (to the menu, or quitting) destroys every object of the game scene. Game and mod code run from the
// OnDestroy and pool resets of those objects then worked on objects already destroyed: unselecting a task showed its
// beacon on a destroyed icon, sending a task's crew to the free workers started network transactions with the network
// already gone, and the game crashed in native code (exit to menu after a two-hour co-op game). The game's own
// Architecte.termine does not cover this: the signal it reads is cleared with the scene. Active from the moment the
// game is left (or the game scene is destroyed, or the application quits) until the next game scene starts (or its level is ready).
internal static class GameTeardown
{
	private static bool _active;

	internal static bool Active => _active || Architecte.termine;

	internal static void Begin(string why)
	{
		if (_active)
		{
			return;
		}
		_active = true;
		Plugin.Log.LogInfo("Leaving the game (" + why + "): game logic on destroyed objects is skipped until the next level");
	}

	internal static void End()
	{
		_active = false;
	}
}

[Feature(Features.LeaveGameGuard, Features.LeaveGameGuardInfo)]
[HarmonyPatch(typeof(Architecte), "LeaveGame")]
internal static class GameTeardownLeavePatch
{
	private static void Enable()
	{
		GameSession.OnLevelReady(GameTeardown.End);
		Application.quitting += () => GameTeardown.Begin("quit");
	}

	private static void Prefix()
	{
		GameTeardown.Begin("left the game");
	}
}

[Feature(Features.LeaveGameGuard, Features.LeaveGameGuardInfo)]
[HarmonyPatch(typeof(Architecte), "OnDestroy")]
internal static class GameTeardownDestroyPatch
{
	private static void Prefix()
	{
		GameTeardown.Begin("game scene destroyed");
	}
}

// The next game's scene starting ends the teardown, not only its level being ready: LevelReady comes at the very end of
// loading (after the save's objects exist and, on a host, after every player reported), and until then every overhead icon
// the game shows or hides while loading would be dropped by OverheadShowGuard. The old scene is not cut short by this:
// with a single-scene load Unity destroys the old scene's objects (Architecte.OnDestroy, which begins the teardown, and the
// OnDestroy of everything else in it) before any Awake of the new scene runs, so this Awake comes after all of it. If a
// scene is ever loaded beside the old one, the old OnDestroy may come after this and begins the teardown again; then
// LevelReady ends it as before.
[Feature(Features.LeaveGameGuard, Features.LeaveGameGuardInfo)]
[HarmonyPatch(typeof(Architecte), "Awake")]
internal static class GameTeardownNewGamePatch
{
	private static void Prefix()
	{
		GameTeardown.End();
	}
}

// An icon (name tag, task beacon) shown or hidden after it was destroyed, or while the game is being left, threw from
// the middle of an OnDestroy chain, so the rest of that object's clean-up never ran ("destroyed but not released").
[Feature(Features.LeaveGameGuard, Features.LeaveGameGuardInfo)]
[HarmonyPatch(typeof(OverheadDisplay), "Show")]
internal static class OverheadShowGuard
{
	private static int _swallowed;

	[HarmonyPriority(Priority.First)]
	private static bool Prefix(OverheadDisplay __instance)
	{
		return __instance != null && !GameTeardown.Active;
	}

	private static Exception Finalizer(Exception __exception)
	{
		if (__exception == null || !GameTeardown.Active)
		{
			return __exception;
		}
		if (_swallowed++ < 3)
		{
			Plugin.Log.LogWarning("Overhead icon while leaving the game: " + __exception.GetType().Name + " ignored");
		}
		return null;
	}
}
