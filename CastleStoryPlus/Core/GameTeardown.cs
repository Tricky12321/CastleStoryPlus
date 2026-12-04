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
// game is left (or the game scene is destroyed, or the application quits) until the next level is ready.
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

[Feature]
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

[Feature]
[HarmonyPatch(typeof(Architecte), "OnDestroy")]
internal static class GameTeardownDestroyPatch
{
	private static void Prefix()
	{
		GameTeardown.Begin("game scene destroyed");
	}
}

// An icon (name tag, task beacon) shown or hidden after it was destroyed, or while the game is being left, threw from
// the middle of an OnDestroy chain, so the rest of that object's clean-up never ran ("destroyed but not released").
[Feature]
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
