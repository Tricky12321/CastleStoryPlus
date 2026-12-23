using System.IO;
using CastleStoryPlus.LuaUi;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.LuaUi;

// The help pages' pictures from the mod's Assets folder ("Mod:Help/x.png"); the game's own paths are left alone.
[TestFixture]
public class ModAssetPathTests
{
	private const string Plugin = "/game/BepInEx/plugins/CastleStoryPlus";

	[Test]
	public void ModPathIsUnderTheAssetsFolder()
	{
		string expected = Path.Combine(Path.Combine(Path.Combine(Plugin, "Assets"), "Help"), "levels-nametag.png");
		Assert.That(ModAssetPath.Resolve("Mod:Help/levels-nametag.png", Plugin), Is.EqualTo(expected));
	}

	[Test]
	public void BackslashesCountAsFolders()
	{
		string expected = Path.Combine(Path.Combine(Path.Combine(Plugin, "Assets"), "Help"), "x.png");
		Assert.That(ModAssetPath.Resolve("Mod:Help\\x.png", Plugin), Is.EqualTo(expected));
	}

	[Test]
	public void GamePathsAreNotModPaths()
	{
		const string game = "Info/Lua/LUI/Data/Tutorial/Textures/09_FurnaceWithBricktron.jpg";
		Assert.That(ModAssetPath.IsModPath(game), Is.False);
		Assert.That(ModAssetPath.Resolve(game, Plugin), Is.Null);
		Assert.That(ModAssetPath.IsModPath(null), Is.False);
	}

	[Test]
	public void PrefixIsCaseSensitive()
	{
		Assert.That(ModAssetPath.IsModPath("mod:Help/x.png"), Is.False);
	}

	[TestCase("Mod:")]
	[TestCase("Mod:   ")]
	[TestCase("Mod:/etc/passwd")]
	[TestCase("Mod:../CastleStoryPlus.dll")]
	[TestCase("Mod:Help/../../x.png")]
	[TestCase("Mod:Help//x.png")]
	[TestCase("Mod:./x.png")]
	[TestCase("Mod:C:/x.png")]
	public void PathsLeavingTheAssetsFolderAreRefused(string path)
	{
		Assert.That(ModAssetPath.Resolve(path, Plugin), Is.Null);
	}

	[Test]
	public void NoPluginFolderGivesNothing()
	{
		Assert.That(ModAssetPath.Resolve("Mod:Help/x.png", null), Is.Null);
		Assert.That(ModAssetPath.Resolve("Mod:Help/x.png", string.Empty), Is.Null);
	}
}
