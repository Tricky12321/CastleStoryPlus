using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.InstructionType;
using Brix.Game.Components;
using Brix.Game.Rules;
using Brix.Legacy;
using Brix.Lifecycle.Pooling;
using CastleStoryPlus.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Army;

// Drop kit (#257): selected soldiers drop their kit on the ground where they stand and become builders, so a player
// whose weapon stands were all destroyed still gets builders to rebuild them (Back to Work needs a stand to put the
// kits on, or at least one to put them down by).
// The game has this order already, never shown: the "UnequipTools" button in the soldiers' action wheels (over the
// ground; the archer's over anything else too, the artificer's one wheel) only shows while GeneralRules.AllowToDropTools,
// which nothing sets. Its order (UNetContextualCmd.CmdUnequipAllTools, so a client's order is carried out by the host)
// stops what the soldier does and drops every piece of its gear (Toolbag.DropAllTools), the same drop Back to Work's
// fallback uses: with KitBundles a whole kit lands as one bundle, pieces stay pieces, and the workers pick them up and
// store them on a stand later like any loose gear. The mod shows the button for the player's own soldiers, calls it
// "Drop kit" with its own tooltip, and a bricktron that is a builder again on this order takes up work at once.
[Feature(Features.DropKit, Features.DropKitInfo)]
internal static class DropKit
{
	private const string Condition = "Condition_CanUnequipTools";

	// Client: the button shows (and works) while one of the selected bricktrons is the player's own soldier.
	internal static void Register()
	{
		if (Instructions.conditions != null)
		{
			Instructions.conditions[Condition] = () => GeneralRules.AllowToDropTools || AnyOwnSoldierSelected();
		}
	}

	// The feature switched on (at start or while the game runs; the wheels may already be built).
	private static void Enable()
	{
		Register();
	}

	private static void Resume()
	{
		Register();
	}

	// The game's condition again (the feature switched off while the game runs).
	private static void Disable()
	{
		if (Instructions.conditions != null)
		{
			Instructions.conditions[Condition] = () => GeneralRules.AllowToDropTools;
		}
	}

	internal static bool AnyOwnSoldierSelected()
	{
		if (Instructions.sujets == null)
		{
			return false;
		}
		foreach (MonoBehaviour subject in Instructions.sujets)
		{
			Labor labor = (subject != null) ? subject.GetComponent<Labor>() : null;
			if (labor == null || labor.Occupation == null)
			{
				continue;
			}
			bool builder = labor.Occupation.CurrentOccupation == Occupation.Type.Builder;
			if (DropKitRules.CanDrop(Affiliation.BelongsToMe(labor.gameObject), builder))
			{
				return true;
			}
		}
		return false;
	}

	// Host: the bricktron is dropping its gear on the player's order.
	internal static bool OnDropKitOrder(Labor labor)
	{
		Task task = (labor != null) ? labor.CurrentTask : null;
		OrderPackage<Labor> package = (task != null) ? task.InitialPackage as OrderPackage<Labor> : null;
		return package != null && package.Instruction == Order.AboutTools.UnequipTool && package.DecisionSource == Labor.DecisionSource.User;
	}

	// Host: the class changed; a soldier that is a builder again on Drop kit takes up work at once.
	internal static void OccupationChanged(Labor labor)
	{
		if (labor.IsNullOrReleased() || labor.Occupation == null)
		{
			return;
		}
		bool players = labor.faction != null && !labor.faction.isAI;
		bool builder = labor.Occupation.CurrentOccupation == Occupation.Type.Builder;
		if (DropKitRules.ResumeAtOnce(NetworkServer.active, players, builder && OnDropKitOrder(labor), builder))
		{
			Plugin.Log.LogInfo("DropKit: " + labor.name + " dropped its kit and goes back to work");
			labor.Autonomy = AutonomyStatus.FreeAgent;
		}
	}
}

// The game's button in the buttons file of the action wheels becomes "Drop kit" (the wheel files, Info/Livre, as they
// are read).
[Feature(Features.DropKit, Features.DropKitInfo)]
[HarmonyPatch(typeof(Livre), nameof(Livre.Split))]
internal static class DropKitWheelPatch
{
	private static void Prefix(ref string contenu)
	{
		DropKit.Register();
		contenu = DropKitRules.Relabel(contenu);
	}
}

// The wheel's conditions are (re)built by the game's Instructions.Batire.
[Feature(Features.DropKit, Features.DropKitInfo)]
[HarmonyPatch(typeof(Instructions), nameof(Instructions.Batire))]
internal static class DropKitConditionPatch
{
	private static void Postfix()
	{
		DropKit.Register();
	}
}

// Host: a soldier whose kit is on the ground after Drop kit looks for work at once.
[Feature(Features.DropKit, Features.DropKitInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.OnOccupationChange))]
internal static class DropKitResumePatch
{
	private static void Postfix(Labor __instance)
	{
		DropKit.OccupationChanged(__instance);
	}
}
