using System;
using System.Collections.Generic;
using CastleStoryPlus.Core;

namespace CastleStoryPlus.Multiplayer;

// Which of the mod's settings are the game's and which are the player's own, as a pure function (docs/Configuration.md, "Multiplayer: the host's settings").
// In a multiplayer game the game's settings (balance, rules, what workers and enemies do, which features run) are the
// host's for every player (HostSettings); a player's own (graphics, sounds, keys, windows and what they show, camera,
// logs, what only this machine does at startup or for its frame rate) stay as that player set them.
// The rule is a whitelist of what is personal: a setting or feature nobody listed here is the game's, so a new one
// follows the host unless it is added here on purpose. Unit tests: CastleStoryPlus.UnitTests/Multiplayer.
internal static class SettingScope
{
	internal const string FeaturesSection = "Features";

	// Whole sections that are the player's own.
	private static readonly HashSet<string> PersonalSections = new HashSet<string>(StringComparer.Ordinal)
	{
		// Graphics and rendering.
		"Display", "Graphics", "RenderTuning", "OwnerTint", "TeamBodies", "WardAnimations", "WardRange",
		// What this machine does for its frame rate, its loading and its start.
		"Performance", "Loading", "Startup", "LuaUi",
		// Camera, keys and selections.
		"Camera", "GameSpeed",
		// Windows, lists and overlays, and what they remember.
		"Menus", "Minimap", "BaseRanges", "BuildShortage", "ResourceList", "ResourcePriority", "RouteOverlay", "UnreachableTasks", "Crafting",
		// Debug windows and logs.
		"Debug", "Logs",
		// The player's own saves, updates and world maker; each player's own crystal ("Auto spawn bricktrons").
		"Saving", "Updates", "RandomWorld", "Crystal"
	};

	// Single values of a section that is otherwise the game's ("Section.Key").
	private static readonly HashSet<string> PersonalKeys = new HashSet<string>(StringComparer.Ordinal)
	{
		// The player's chat box.
		"Multiplayer.Chat", "Multiplayer.ChatFadeSeconds",
		// What the market's window remembers.
		"Market.FavouriteTrades", "Market.RecentTrades",
		// Whether the player's own no-go zones are drawn all the time.
		"NoGoZones.AlwaysShow",
		// Bookkeeping: an old default of this config file was moved.
		"RangedReposition.MovedTo5", "Horde.DefaultsMovedToGame", "Workers.ScarcityBoostMovedToOff",
		"ResourcePriority.StartTargetsMovedToNone"
	};

	// Features that only change what this player sees, hears or presses, or how this machine starts, loads, saves and
	// keeps its frame rate: each player's own switch.
	private static readonly HashSet<string> PersonalFeatures = new HashSet<string>(StringComparer.Ordinal)
	{
		// Menus, start and exit, saving, updates.
		Features.SaveAndLeave, Features.FastQuit, Features.ContinueButton, Features.CsMenus, Features.PlusLogo, Features.FastStartup,
		Features.UpdateCheck, Features.AutoSave, Features.FastSave, Features.LauncherOptions, Features.MenuTextFields, Features.LobbyStart,
		Features.Achievements,
		// Loading, memory and frame rate.
		Features.FasterLoading, Features.GameLeakFixes, Features.LuaHeapShrink, Features.LuaStackShrink, Features.RenderTuning, Features.FrameSavers,
		// Input, camera, selections.
		Features.FocusInputGuard, Features.CameraMouseGuard, Features.Eyedropper, Features.SpeedKeys, Features.CameraZoomOut, Features.DragRelease,
		Features.EditorCameraSave,
		// What the player is shown or hears.
		Features.RespawnStatus, Features.ResourceList, Features.EnergyHint, Features.MinimapTerrain, Features.MinimapZoom,
		Features.WardRangeFade, Features.WardAnimations, Features.WaveWarning, Features.ItemHint, Features.BuildShortage, Features.BuildNeeds,
		Features.BuildBlocked, Features.WorldSearch, Features.StockpileTooltip, Features.RouteOverlay, Features.GuardianSounds, Features.GameChat,
		Features.OwnerTint, Features.TeamBodies, Features.BlueprintsVisible, Features.DeconstructColour,
		// Debug windows and logs.
		Features.SystemLog, Features.DebugMenu, Features.Performance, Features.IdleLog, Features.SessionLogs, Features.SignalLeakLog,
		// This machine leaving a game.
		Features.LeaveGameGuard,
		// How this player reaches the host: never switched under a running connection.
		Features.SteamRelay,
		// Whether this player takes the host's settings at all: a table cannot switch it off (that would drop the table
		// while it is being put in).
		Features.HostSettings
	};

	// Whether the value is the player's own. keyBinding: the value is a key (its type), whatever its name.
	internal static bool IsPersonal(string section, string key, bool keyBinding = false)
	{
		section = section ?? string.Empty;
		key = key ?? string.Empty;
		if (section == FeaturesSection)
		{
			return PersonalFeatures.Contains(key);
		}
		if (PersonalSections.Contains(section) || section.EndsWith(".Sounds", StringComparison.Ordinal))
		{
			return true;
		}
		if (keyBinding || IsKeyName(key) || IsSoundName(key))
		{
			return true;
		}
		return PersonalKeys.Contains(section + "." + key);
	}

	// The game's: the host's value counts for every player.
	internal static bool IsGameplay(string section, string key, bool keyBinding = false)
	{
		return !IsPersonal(section, key, keyBinding);
	}

	// "CopyKey", "Key", "FastSpeedKeys", and the key held with another ("Modifier").
	private static bool IsKeyName(string key)
	{
		return key.EndsWith("Key", StringComparison.Ordinal) || key.EndsWith("Keys", StringComparison.Ordinal) || key == "Modifier";
	}

	// "Volume", "MusicVolume", "Sound".
	private static bool IsSoundName(string key)
	{
		return key.EndsWith("Volume", StringComparison.Ordinal) || key == "Sound" || key.EndsWith("Sounds", StringComparison.Ordinal);
	}
}
