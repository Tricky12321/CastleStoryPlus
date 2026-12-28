using System.Collections.Generic;
using CastleStoryPlus.Horde;
using NUnit.Framework;
using static CastleStoryPlus.Horde.SettingScopeRules;

namespace CastleStoryPlus.UnitTests.Horde;

public class SharedBuildingRulesTests
{
	[Test]
	public void AnAllySeesTheBlueprintsWhenOn()
	{
		Assert.That(SharedBuildingRules.Sees(true, false, true, true), Is.True);
	}

	[Test]
	public void OffOwnNonPlayerOrEnemyIsLeftToTheGame()
	{
		Assert.That(SharedBuildingRules.Sees(false, false, true, true), Is.False);
		Assert.That(SharedBuildingRules.Sees(true, true, true, true), Is.False);
		Assert.That(SharedBuildingRules.Sees(true, false, false, true), Is.False);
		Assert.That(SharedBuildingRules.Sees(true, false, true, false), Is.False);
	}

	[TestCase(true, false, true, false, true)]
	[TestCase(true, false, false, true, true)]
	[TestCase(true, false, false, false, false)]
	[TestCase(false, false, true, true, false)]
	[TestCase(false, true, false, true, true)]
	public void ABlueprintShowsLikeOnesOwn(bool shared, bool own, bool holdsMaterial, bool goalsVisible, bool shown)
	{
		Assert.That(SharedBuildingRules.ShowBlueprint(shared, own, holdsMaterial, goalsVisible), Is.EqualTo(shown));
	}

	[Test]
	public void TheLobbyRowIsWhereSharedStorageIs()
	{
		foreach (string mode in new[] { "invasion", "conquest", "sandbox", "grabthegems", "tutorial" })
		{
			foreach (bool multiplayer in new[] { true, false })
			{
				foreach (bool several in new[] { true, false })
				{
					Assert.That(Applies(Setting.SharedBuildings, mode, multiplayer, several), Is.EqualTo(Applies(Setting.SharedStorage, mode, multiplayer, several)), mode + " " + multiplayer + " " + several);
				}
			}
		}
		Assert.That(GroupOf(Setting.SharedBuildings), Is.EqualTo(Group.Game));
	}

	[Test]
	public void ThePayloadCarriesBothSwitchesInOneField()
	{
		foreach (bool storage in new[] { true, false })
		{
			foreach (bool buildings in new[] { true, false })
			{
				int[] payload = HordeRules.Pack(true, storage, 1f, true, 0.5f, new[] { 4 }, buildings);
				Assert.That(HordeRules.Unpack(payload, out _, out bool s, out _, out _, out _, out int[] ids, out bool b), Is.True);
				Assert.That(s, Is.EqualTo(storage));
				Assert.That(b, Is.EqualTo(buildings));
				Assert.That(ids, Is.EqualTo(new[] { 4 }));
			}
		}
	}

	[Test]
	public void AnOlderHostMeansNoSharedBuildings()
	{
		int[] older = HordeRules.Pack(true, true, 1f, true, 0.5f, null);
		older[2] = 1;
		Assert.That(HordeRules.Unpack(older, out _, out bool storage, out _, out _, out _, out _, out bool buildings), Is.True);
		Assert.That(storage, Is.True);
		Assert.That(buildings, Is.False);
	}

	[Test]
	public void TheSaveKeepsIt()
	{
		var on = new WorldSettingsRules.Values { SharedBuildings = true, StrengthMultiplier = 1f, PerPlayerStrength = 0.5f };
		WorldSettingsRules.Values back = WorldSettingsRules.FromJson(WorldSettingsRules.ToJson(on), new WorldSettingsRules.Values());
		Assert.That(back.SharedBuildings, Is.True);
		WorldSettingsRules.Values old = WorldSettingsRules.FromJson("{\"format\":1}", new WorldSettingsRules.Values { SharedBuildings = false });
		Assert.That(old.SharedBuildings, Is.False);
	}

	private sealed class F
	{
		public bool Player = true;

		public int Team;
	}

	private static List<F> Links(bool enabled, F own, params F[] all)
	{
		var into = new List<F> { new F() };
		SharedBuildingRules.LinkFactions(enabled, own, all, f => f.Player, (a, b) => a.Team == b.Team, into);
		return into;
	}

	[Test]
	public void APylonLinksToTheTeamsPlayersWhenOn()
	{
		F own = new F { Team = 1 };
		F mate = new F { Team = 1 };
		F enemy = new F { Team = 2 };
		F ai = new F { Team = 1, Player = false };
		Assert.That(Links(true, own, own, mate, enemy, ai, null), Is.EqualTo(new[] { own, mate }));
	}

	[Test]
	public void OffOrAloneAPylonLinksToItsOwnFactionOnly()
	{
		F own = new F { Team = 1 };
		F mate = new F { Team = 1 };
		Assert.That(Links(false, own, own, mate), Is.EqualTo(new[] { own }));
		Assert.That(Links(true, own, own), Is.EqualTo(new[] { own }));
		Assert.That(Links(true, own, null), Is.EqualTo(new[] { own }));
		Assert.That(Links(true, new F { Team = 1, Player = false }, mate), Has.Count.EqualTo(1));
	}
}
