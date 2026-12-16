using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.Damage;
using Brix.Network;
using CastleStoryPlus.Core;
using CastleStoryPlus.Horde;
using HarmonyLib;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Invasion;

// Horde strength (the host's choice in the lobby, HordeSettings.CurrentStrengthMultiplier, 0.5 to 3, 1 = the game's
// own, and for every player beyond the first a further share of it, HordeSettings.CurrentPerPlayerStrength: Effective =
// multiplier x (1 + share x (players - 1)), HordeStrengthRules.Effective): the Corruptron waves of an Invasion game and the attacks on the players' crystals in Conquest get more or fewer
// enemies, with more or less health, that hit harder or softer. Only those enemies count (HordeStrengthRules.IsHordeUnit:
// an Invasion wave, a Conquest attacker), not the crystals' defenders, not a treasure guard, nothing else the enemy
// faction owns. The sandbox has no enemies of this kind.
// - Conquest: the size of the attack squad (Raid.lua SendPlayerAttack) is scaled the same way, in aggro, with the same cap.
// - Wave size: the invasion script spends a budget on raid presets until none is affordable. The budget is scaled
//   (Lua patch), the enemy count follows. Above 1 it is capped at MaxWaveUnits enemies' worth: every enemy is an AI
//   unit with its own route searches, and the game's hardest preset reaches about 40 enemies in its last wave, so 150
//   keeps even a 3x horde of it (120) whole while a long game or a modded budget cannot grow a wave without limit.
// - Health: a wave enemy takes 1/multiplier of the damage it is dealt (as the treasure beasts' health does), before the
//   game decides the reaction, so a hit that no longer kills does not play the death reaction. The bars and the
//   enemy's own health stay as they are; a Healtron's healing is a share of the maximum, so it is worth the multiplier
//   times more against the stronger horde.
// - Damage: a wave enemy's hits do multiplier times the damage, to units, buildings and placed blocks alike.
// Attacks are resolved by the host, so these are the host's alone (a client sees the results through the synced health);
// the multiplier is the one every machine got from the host. With the switch off, or the multiplier at 1, the game's
// own numbers (the checks stop at once).
// Smarter horde (Flanking, only above 1): the wave comes from two sides. Every second raid preset of the wave
// spawns at a second spawn point, at least 60 blocks from the first one (and far from the players' blocks when
// SpawnDistance is on), so the defence cannot all face the arrow of WaveDirection (which shows the first spawn point
// only). The game sends each enemy to the crystal on its own, so the two groups meet at the base, not on the way. A
// wave of one preset, or a map with no second spawn point that far away, comes from one side as before.
[Feature(Features.HordeStrength, Features.HordeStrengthInfo)]
internal static class HordeStrength
{
	private static ConfigEntry<int> _maxWaveUnits;

	private static ConfigEntry<bool> _flanking;

	private static readonly System.Random Random = new System.Random();

	private static void Enable()
	{
		_maxWaveUnits = Plugin.Cfg.Bind("HordeStrength", "MaxWaveUnits", 150, new ConfigDescription("Most enemies a wave is made bigger to by a strength above 1 (a wave the game makes bigger by itself stays); enemies cost route searches and frame time.", new AcceptableValueRange<int>(20, 1000)));
		_flanking = Plugin.Cfg.Bind("HordeStrength", "Flanking", true, "With a strength chosen above 1 (the host's horde strength, not its growth per player) a wave comes from two sides: half of its raid presets spawn at a second spawn point, far from the first.");
		// CastleStoryPlus.HordeWaveBudget(budget): the budget of the wave about to be made.
		LuaInjection.AddFunction("HordeWaveBudget", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			if (args.Count < 1 || args[0].Type != DataType.Number)
			{
				return DynValue.Nil;
			}
			double budget = args[0].Number;
			float scaled = HordeStrengthRules.WaveBudget((float)budget, Effective, _maxWaveUnits.Value);
			if (scaled != (float)budget)
			{
				Plugin.Log.LogInfo("HordeStrength: wave budget " + budget.ToString("0.#") + " -> " + scaled.ToString("0.#") + " (strength " + Effective.ToString("0.##") + ")");
			}
			return DynValue.NewNumber(scaled);
		});
		// CastleStoryPlus.HordeRaidAggro(aggro): the size (in aggro) of the Conquest attack squad about to be put together.
		LuaInjection.AddFunction("HordeRaidAggro", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			if (args.Count < 1 || args[0].Type != DataType.Number || !SettingScope.Applies(SettingScopeRules.Setting.EnemyStrength))
			{
				return DynValue.Nil;
			}
			double aggro = args[0].Number;
			float scaled = HordeStrengthRules.RaidAggro((float)aggro, Effective, _maxWaveUnits.Value);
			if (scaled != (float)aggro)
			{
				Plugin.Log.LogInfo("HordeStrength: Conquest attack " + aggro.ToString("0.#") + " -> " + scaled.ToString("0.#") + " (strength " + Effective.ToString("0.##") + ")");
			}
			return DynValue.NewNumber(scaled);
		});
		// Conquest: the attack on a player's crystal (SendPlayerAttack). The crystals' defenders (SpawnDefenders) and the
		// corruptrons' own moves against neutral crystals stay as the game makes them.
		LuaInjection.AddPatch(Features.HordeStrength, "Gamemodes/conquest/Raid.lua", "local targetAggro = sv_Settings.baseCorruptronOffense + (Registry.currentLevel * sv_Settings.offenseIncreasePerLevel)\n", LuaInjection.Mode.InsertAfter,
			"    ---Castle Story Plus (HordeStrength): the size of the attack\n    targetAggro = CastleStoryPlus.HordeRaidAggro(targetAggro) or targetAggro\n");
		// CastleStoryPlus.HordeFlank({x1, z1, clear1, ...}, firstX, firstZ): a 1-based index of the second front's spawn
		// point, or nil for no second front.
		LuaInjection.AddFunction("HordeFlank", (ScriptExecutionContext context, CallbackArguments args) =>
		{
			if (!_flanking.Value || Multiplier <= 1f || args.Count < 3 || args[0].Type != DataType.Table)
			{
				return DynValue.Nil;
			}
			Table table = args[0].Table;
			List<float> points = new List<float>(table.Length);
			for (int i = 1; i <= table.Length; i++)
			{
				points.Add((float)table.Get(i).Number);
			}
			int index = HordeStrengthRules.PickFlank(points, (float)args[1].Number, (float)args[2].Number, Random.NextDouble());
			if (index < 0)
			{
				Plugin.Log.LogInfo("HordeStrength: no spawn point " + HordeStrengthRules.MinFlankSeparation + " blocks from the first for a second front");
				return DynValue.Nil;
			}
			Plugin.Log.LogInfo("HordeStrength: second front at spawn point " + (index + 1) + " (" + Mathf.RoundToInt(points[3 * index]) + "," + Mathf.RoundToInt(points[3 * index + 1]) + ")");
			return DynValue.NewNumber(index + 1);
		});
		// The helper, next to the wave script's own function.
		LuaInjection.AddPatch(Features.HordeStrength, "Gamemodes/invasion/invasion.lua", "function DoWaveSpawns()\n", LuaInjection.Mode.InsertBefore, @"---Castle Story Plus (HordeStrength): the position of the wave's second front, or nil (one side, as the game does)
function CastleStoryPlusFlank(spawns, first)
	if CastleStoryPlus.HordeFlank == nil or #spawns < 2 then return nil end
	local points = {}
	for i = 1, #spawns do
		local p = spawns[i].position
		points[#points + 1] = p.x
		points[#points + 1] = p.z
		points[#points + 1] = (CastleStoryPlus.SpawnClear == nil or CastleStoryPlus.SpawnClear(p.x, p.z)) and 1 or 0
	end
	local index = CastleStoryPlus.HordeFlank(points, first.x, first.z)
	if index == nil then return nil end
	return spawns[index].position
end

");
		// The wave's budget, scaled (the budget the game keeps for the next waves is not).
		LuaInjection.AddPatch(Features.HordeStrength, "Gamemodes/invasion/invasion.lua", "local budgetForWave = Registry.waveBudget / corruptronLevel\n", LuaInjection.Mode.InsertAfter,
			"\t\t---Castle Story Plus (HordeStrength): the horde's size\n\t\tbudgetForWave = CastleStoryPlus.HordeWaveBudget(budgetForWave) or budgetForWave\n");
		// The second front, picked after the first spawn point (which another feature may pick ahead).
		LuaInjection.AddPatch(Features.HordeStrength, "Gamemodes/invasion/invasion.lua", "while wasAffordingRaid do\n", LuaInjection.Mode.InsertBefore,
			"---Castle Story Plus (HordeStrength)\n\t\tlocal cspFlank = CastleStoryPlusFlank(spawns, spawnPosition)\n\t\tlocal cspPresets = 0\n\n\t\t");
		LuaInjection.AddPatch(Features.HordeStrength, "Gamemodes/invasion/invasion.lua", "budgetForWave = budgetForWave - RaidPresets.GetCostOf(preset)", LuaInjection.Mode.InsertAfter,
			"\n\n\t\t\t\t---Castle Story Plus (HordeStrength): every second preset spawns at the second front\n\t\t\t\tcspPresets = cspPresets + 1\n\t\t\t\tlocal cspSpawn = spawnPosition\n\t\t\t\tif cspFlank ~= nil and cspPresets % 2 == 0 then cspSpawn = cspFlank end");
		LuaInjection.AddPatch(Features.HordeStrength, "Gamemodes/invasion/invasion.lua", "Random.VoxelAround(spawnPosition))", LuaInjection.Mode.Replace, "Random.VoxelAround(cspSpawn))");
	}

	// The multiplier the host chose (every machine has it), kept in its range.
	internal static float Multiplier
	{
		get { return Mathf.Clamp(HordeSettings.CurrentStrengthMultiplier, 0.5f, 3f); }
	}

	private static float _effective = 1f;

	private static float _effectiveAt = -10f;

	// The strength in force now (every machine has the same multiplier and share from the host; the host's fights and
	// waves use it): the multiplier, grown by the share for every player beyond the first when the per-player setting
	// applies here (SettingScopeRules.PerPlayerStrength). Worked out once a second: a hit asks for it.
	internal static float Effective
	{
		get
		{
			if (Time.unscaledTime - _effectiveAt >= 1f || Time.unscaledTime < _effectiveAt)
			{
				_effectiveAt = Time.unscaledTime;
				bool perPlayer = SettingScope.Applies(SettingScopeRules.Setting.PerPlayerStrength);
				float share = perPlayer ? HordeRules.ClampPerPlayer(HordeSettings.CurrentPerPlayerStrength) : 0f;
				_effective = HordeStrengthRules.Effective(Multiplier, share, (share > 0f) ? PlayerCount() : 1);
			}
			return _effective;
		}
	}

	// The players of the game: the users that own a player faction (several share a colour past four players), in the
	// lobby, before the factions have owners, the players in the lobby's slots. Counting owners rather than factions is
	// the robust choice: a game of five players on four colours, or the vanilla co-op presets that put everyone in one
	// faction, still count every player, and a colour nobody plays counts none.
	internal static int PlayerCount()
	{
		List<int> owners = new List<int>();
		List<Faction> factions = Faction.GetAllFactions();
		for (int i = 0; i < factions.Count; i++)
		{
			Faction faction = factions[i];
			if (faction != null && !faction.isAI && !faction.IsSpectator && faction != Faction.DefaultNeutral)
			{
				owners.Add(faction.AllOwners.Count);
			}
		}
		int players = HordeStrengthRules.Players(owners);
		if (players <= 1 && UNetManager.instance != null && UNetManager.instance.lobbySlots != null)
		{
			int slots = 0;
			foreach (NetworkLobbyPlayer slot in UNetManager.instance.lobbySlots)
			{
				if (slot != null)
				{
					slots++;
				}
			}
			players = Mathf.Max(players, slots);
		}
		return players;
	}

	// Whether the unit is an enemy the strength applies to (HordeStrengthRules.IsHordeUnit): an Invasion wave, or a
	// Conquest raid on its way to a player's crystal, judged by the unit's raid as it is now (units change raids); not a
	// crystal's defender, not a treasure guard, and only in the game modes with such enemies (the sandbox has none).
	internal static bool IsHordeUnit(GameObject go)
	{
		return go != null && IsHordeUnit(go.GetComponent<Labor>());
	}

	internal static bool IsHordeUnit(Labor labor)
	{
		if (labor == null || labor.faction == null || !labor.faction.isAI)
		{
			return false;
		}
		RaidProject raid = labor.Project as RaidProject;
		if (raid == null || raid.data == null)
		{
			return false;
		}
		Faction target = (raid.AssignedCrystal != null) ? raid.AssignedCrystal.faction : null;
		bool attacksPlayer = target != null && target != Faction.DefaultNeutral && !target.isAI && !target.IsSpectator;
		return HordeStrengthRules.IsHordeUnit(true, Treasure.TreasureChests.IsGuardRaid(raid.gameObject), raid.data.WaveNumber, attacksPlayer) && SettingScope.Applies(SettingScopeRules.Setting.EnemyStrength);
	}
}

// A wave enemy's hits do the multiplier times the damage. Applied to the attack's value before the game decides the
// reaction (as Healtron's weak hits are), at the receivers that do the damage themselves. Host only.
[Feature(Features.HordeStrength, Features.HordeStrengthInfo)]
[HarmonyPatch]
internal static class HordeDamagePatch
{
	private static IEnumerable<MethodBase> TargetMethods()
	{
		yield return AccessTools.Method(typeof(BricktronDamageReceiver), nameof(BricktronDamageReceiver.ReceiveAttack));
		yield return AccessTools.Method(typeof(ObjectDamageReceiver), nameof(ObjectDamageReceiver.ReceiveAttack));
		yield return AccessTools.Method(typeof(PlacedBlockDamageReceiver), nameof(PlacedBlockDamageReceiver.ReceiveAttack));
	}

	private static void Prefix(ref float value, GameObject attacker)
	{
		if (value > 0f && attacker != null && NetworkServer.active && HordeStrength.Effective != 1f && HordeStrength.IsHordeUnit(attacker))
		{
			value *= HordeStrength.Effective;
		}
	}
}

// A wave enemy takes 1/multiplier of the damage it is dealt, i.e. it has the multiplier times the health. Host only.
[Feature(Features.HordeStrength, Features.HordeStrengthInfo)]
[HarmonyPatch(typeof(BricktronDamageReceiver), nameof(BricktronDamageReceiver.ReceiveAttack))]
internal static class HordeHealthPatch
{
	private static void Prefix(BricktronDamageReceiver __instance, ref float value)
	{
		if (value > 0f && NetworkServer.active && HordeStrength.Effective != 1f && HordeStrength.IsHordeUnit(__instance.Labor))
		{
			value /= HordeStrength.Effective;
		}
	}
}
