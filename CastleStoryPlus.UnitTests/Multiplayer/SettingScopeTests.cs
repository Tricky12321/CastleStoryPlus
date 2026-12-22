using CastleStoryPlus.Core;
using CastleStoryPlus.Multiplayer;
using NUnit.Framework;

namespace CastleStoryPlus.UnitTests.Multiplayer;

[TestFixture]
public class SettingScopeTests
{
	[TestCase("Economy", "EnergyMultiplier")]
	[TestCase("GiantBricktron", "Speed")]
	[TestCase("Progression", "KillXp")]
	[TestCase("Horde", "StrengthMultiplier")]
	[TestCase("Market", "Fee")]
	[TestCase("Metallurgy", "DefaultFuel")]
	[TestCase("Pathfinding", "ClimbCost")]
	[TestCase("Rain", "DaysBetween")]
	[TestCase("Multiplayer", "ClientsCanPause")]
	[TestCase("Storage.Consolidation", "MinLead")]
	[TestCase("Treasure.Ironhorn", "Health")]
	[TestCase("Building", "CombineBuildTasks")]
	[TestCase("Sprint", "SpeedBonus")]
	[TestCase("RangedReposition", "MaxDistance")]
	public void BalanceAndRulesAreTheGames(string section, string key)
	{
		Assert.That(SettingScope.IsGameplay(section, key), Is.True);
		Assert.That(SettingScope.IsPersonal(section, key), Is.False);
	}

	[TestCase("Graphics", "Renderer")]
	[TestCase("RenderTuning", "ShadowDistance")]
	[TestCase("Display", "RefreshRate")]
	[TestCase("Camera", "MaxZoomOut")]
	[TestCase("Debug", "DebugMode")]
	[TestCase("Performance", "MenuFpsCap")]
	[TestCase("Minimap", "Zoom")]
	[TestCase("LuaUi", "CsBars")]
	[TestCase("Saving", "AutosaveMinutes")]
	[TestCase("Updates", "SkippedVersion")]
	[TestCase("Crystal", "AutoSpawn")]
	[TestCase("Treasure.Sounds", "Volume")]
	public void PersonalSectionsStayThePlayers(string section, string key)
	{
		Assert.That(SettingScope.IsPersonal(section, key), Is.True);
	}

	[TestCase("Building", "CopyKey")]
	[TestCase("Sprint", "Key")]
	[TestCase("NoGoZones", "ToolKey")]
	[TestCase("SharedPause", "Key")]
	[TestCase("Rain", "Sound")]
	[TestCase("Anything", "MusicVolume")]
	[TestCase("Multiplayer", "Chat")]
	[TestCase("Multiplayer", "ChatFadeSeconds")]
	[TestCase("Market", "RecentTrades")]
	[TestCase("Market", "FavouriteTrades")]
	[TestCase("RangedReposition", "MovedTo5")]
	public void KeysSoundsAndListedValuesOfAGameSectionArePersonal(string section, string key)
	{
		Assert.That(SettingScope.IsPersonal(section, key), Is.True);
	}

	[Test]
	public void AKeyByItsTypeIsPersonalWhateverItsName()
	{
		Assert.That(SettingScope.IsPersonal("Sprint", "Trigger"), Is.False);
		Assert.That(SettingScope.IsPersonal("Sprint", "Trigger", keyBinding: true), Is.True);
	}

	[Test]
	public void ANewSectionNobodyListedIsTheGames()
	{
		Assert.That(SettingScope.IsGameplay("SomethingNew", "Amount"), Is.True);
		Assert.That(SettingScope.IsGameplay(null, null), Is.True);
	}

	[TestCase(Features.Economy)]
	[TestCase(Features.Metallurgy)]
	[TestCase(Features.Market)]
	[TestCase(Features.Upgrades)]
	[TestCase(Features.WorkerAI)]
	[TestCase(Features.CheatGuard)]
	[TestCase(Features.HordeLobby)]
	[TestCase("AFeatureAddedLater")]
	public void FeatureSwitchesOfTheGameFollowTheHost(string feature)
	{
		Assert.That(SettingScope.IsGameplay(SettingScope.FeaturesSection, feature), Is.True);
	}

	[TestCase(Features.RenderTuning)]
	[TestCase(Features.DebugMenu)]
	[TestCase(Features.MinimapZoom)]
	[TestCase(Features.CameraZoomOut)]
	[TestCase(Features.UpdateCheck)]
	[TestCase(Features.GuardianSounds)]
	[TestCase(Features.SteamRelay)]
	[TestCase(Features.SessionLogs)]
	[TestCase(Features.SignalLeakLog)]
	[TestCase(Features.LeaveGameGuard)]
	[TestCase(Features.EditorCameraSave)]
	[TestCase(Features.HostSettings)]
	public void FeaturesOfThePlayersOwnViewAndMachineArePersonal(string feature)
	{
		Assert.That(SettingScope.IsPersonal(SettingScope.FeaturesSection, feature), Is.True);
	}

	[Test]
	public void AFeatureSwitchIsNotJudgedByTheKeyAndSoundNames()
	{
		// "SpeedKeys" ends like a key's name: as a feature it is personal because it is listed, not for its name.
		Assert.That(SettingScope.IsPersonal(SettingScope.FeaturesSection, "SomethingKey"), Is.False);
		Assert.That(SettingScope.IsPersonal(SettingScope.FeaturesSection, "SomethingVolume"), Is.False);
	}
}
