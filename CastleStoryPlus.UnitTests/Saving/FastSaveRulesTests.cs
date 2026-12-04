using CastleStoryPlus.Saving;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Saving;

[TestFixture]
public class FastSaveRulesTests
{
	// Every file the mod writes beside a save in a Disk_Save hook: copied in before the save, never after it (#242).
	[TestCase("castlestoryplus_nogo.json")]
	[TestCase("castlestoryplus_moves.json")]
	[TestCase("castlestoryplus_demolitions.json")]
	[TestCase("castlestoryplus_weather.json")]
	[TestCase("castlestoryplus_treasure.json")]
	[TestCase("castlestoryplus_paths.json")]
	[TestCase("castlestoryplus_teams.json")]
	[TestCase("CastleStoryPlus_NoGo.json")]
	public void ModFilesAreCopiedBeforeTheSaveAndNotAfter(string name)
	{
		Assert.That(FastSaveRules.IsModFile(name, topLevel: true), Is.True);
		Assert.That(FastSaveRules.CopyBeforeSave(name, topLevel: true), Is.True);
		Assert.That(FastSaveRules.CopyAfterSave(name, topLevel: true), Is.False);
	}

	[TestCase("gameobjects.json")]
	[TestCase("meta.json")]
	[TestCase("PlacedBlocks.json")]
	[TestCase("thumbnail.png")]
	[TestCase("csp_world.txt")]
	[TestCase("castlestoryplus.json")]
	[TestCase("my_castlestoryplus_nogo.json")]
	public void GameFilesAreCopiedAfterTheSaveOnly(string name)
	{
		Assert.That(FastSaveRules.IsModFile(name, topLevel: true), Is.False);
		Assert.That(FastSaveRules.CopyBeforeSave(name, topLevel: true), Is.False);
		Assert.That(FastSaveRules.CopyAfterSave(name, topLevel: true), Is.True);
	}

	[Test]
	public void ModFileNameInASubFolderIsTheGames()
	{
		Assert.That(FastSaveRules.IsModFile("castlestoryplus_nogo.json", topLevel: false), Is.False);
		Assert.That(FastSaveRules.CopyBeforeSave("castlestoryplus_nogo.json", topLevel: false), Is.False);
		Assert.That(FastSaveRules.CopyAfterSave("castlestoryplus_nogo.json", topLevel: false), Is.True);
	}

	[TestCase(null)]
	[TestCase("")]
	public void NoNameIsNeverCopied(string name)
	{
		Assert.That(FastSaveRules.IsModFile(name, topLevel: true), Is.False);
		Assert.That(FastSaveRules.CopyBeforeSave(name, topLevel: true), Is.False);
		Assert.That(FastSaveRules.CopyAfterSave(name, topLevel: true), Is.False);
	}

	[Test]
	public void PrefixIsTheOneTheModFilesUse()
	{
		Assert.That(FastSaveRules.ModFilePrefix, Is.EqualTo("castlestoryplus_"));
	}
}
