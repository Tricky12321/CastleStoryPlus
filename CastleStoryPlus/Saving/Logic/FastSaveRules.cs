using System;

namespace CastleStoryPlus.Saving;

// Which of the old save's files FastSave copies, and when (#242). The game's own save copies the whole old save into
// its temp folder first, so the mod's save hooks (Disk_Save postfixes) find their old file there and empty, rewrite or
// delete it. FastSave stages a save in an empty folder and copied the old save's other files only after writing, which
// brought back a mod file a hook had left out or deleted (erased no-go zones came back on load). Now the mod's own
// files beside the save are copied into the new folder before the save (as the game does), and never after it.
// Unit tests: CastleStoryPlus.UnitTests/Saving.
internal static class FastSaveRules
{
	// Every file the mod keeps beside a save starts with this (castlestoryplus_nogo.json, _moves, _demolitions, ...).
	internal const string ModFilePrefix = "castlestoryplus_";

	// A file of the mod's own in the save's folder (not in one of its sub-folders).
	internal static bool IsModFile(string fileName, bool topLevel)
	{
		return topLevel && !string.IsNullOrEmpty(fileName) && fileName.StartsWith(ModFilePrefix, StringComparison.OrdinalIgnoreCase);
	}

	// Copied from the old save into the new folder before the save hooks run: the mod's own files.
	internal static bool CopyBeforeSave(string fileName, bool topLevel)
	{
		return IsModFile(fileName, topLevel);
	}

	// Copied from the old save after the new save is written (when the new folder lacks it): the game's files only.
	// The mod's own were copied before the save; one missing now was deleted by its hook and must stay gone.
	internal static bool CopyAfterSave(string fileName, bool topLevel)
	{
		return !string.IsNullOrEmpty(fileName) && !IsModFile(fileName, topLevel);
	}
}
