using System.Collections.Generic;
using Brix.Audio;
using Brix.Components;
using Brix.External.Factories;
using Brix.Game;
using Brix.Game.AI;
using Brix.Game.AI.InstructionType;
using Brix.Game.AI.Nodes;
using Brix.Game.Components;
using Brix.Game.Network;
using Brix.Game.Semantique;
using Brix.Lifecycle.Pooling;
using CastleStoryPlus.Core;
using HarmonyLib;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using Motus.Behavior;
using UnityEngine;
using UnityEngine.Networking;

namespace CastleStoryPlus.Army;

// Back to Work (#246): every bricktron goes back to work on its own, as soon as its own gear is away.
// - The game sent the order only to the soldiers. Builders a call to arms had sent for a kit (or to the crystal, with no
//   kit left for them) kept on: they waited at the stands for the kits the soldiers were bringing back, armed
//   themselves and ran to the rally point. The order now also goes to the player's builders in the idle group (where a
//   call to arms puts them), and the host carries it out for a builder only while it is on such a run: it stops and
//   goes back to work. Builders at work are not touched.
// - A soldier that has put its kit away became InstinctOnly and looked for work only 3 seconds later. Each one now takes
//   up work the moment it is a builder again (FreeAgent), whatever the others are still doing.
// - A soldier that found no weapon stand with room failed the order and stayed armed, standing about. It now looks
//   again twice, 2 seconds apart, then puts its kit down by the nearest stand (a whole kit lands as one bundle, the
//   idle workers store it once there is room) and goes back to work. With no stand of its own at all it stays armed,
//   as before.
// Host only for the last two (the tasks run on the host; a client's order arrives as the game's command). Part of
// WorkerAI (both editions).
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
internal static class BackToWork
{
	// Client: the player's Back to Work (button, hotkey, the game's Lua menu).
	internal static void Send()
	{
		SoundEngine.Play("Back_To_Work");
		if (UIGameObserver.bricktrons == null || User.LocalUser == null)
		{
			return;
		}
		UNetProjectCmd cmd = User.LocalUser.GetComponent<UNetProjectCmd>();
		// The builders only with WorkerAI on: without it the host does not filter the order (BackToWorkOrderPatch) and
		// would break off whatever the idle group's builders were told to do.
		bool recallBuilders = cmd != null && Plugin.IsEnabled(Features.WorkerAI);
		foreach (Labor labor in UIGameObserver.bricktrons.CheckCreation())
		{
			if (labor == null || labor.Profession == null)
			{
				continue;
			}
			bool builder = labor.Profession.OccupationType == Occupation.Type.Builder;
			bool idle = recallBuilders && (labor.Project == null || labor.Project is IdleProject);
			if (!BackToWorkRules.SendOrder(builder, idle))
			{
				continue;
			}
			if (builder)
			{
				// Already in the idle group: no reassignment, only the order (the host decides whether it applies).
				cmd.CallCmdAddBackToWorkGoal(labor.gameObject);
			}
			else
			{
				DirectOrderProject.AddBackToworkGoal(labor);
			}
		}
	}

	// Host: the bricktron is on a call to arms' run for a kit or to the crystal (the game's or the mod's).
	internal static bool OnCallToArmsRun(Labor labor)
	{
		Task task = (labor != null) ? labor.CurrentTask : null;
		object package = (task != null) ? task.InitialPackage : null;
		if (package is OrderPackage<Labor, GameObject> regroup && regroup.InstructionValue == Order.AboutTools.FindWeponAndRegroup)
		{
			return true;
		}
#if !ESSENTIALS
		if (package is OrderPackage<Labor, CallToArms.Orders> rally && rally.InstructionValue == CallToArms.EquipAndRally)
		{
			return true;
		}
#endif
		return false;
	}

	// Host: the bricktron is putting its gear away on the player's Back to Work.
	internal static bool OnBackToWorkOrder(Labor labor)
	{
		Task task = (labor != null) ? labor.CurrentTask : null;
		OrderPackage<Labor> package = (task != null) ? task.InitialPackage as OrderPackage<Labor> : null;
		return package != null && package.Instruction == Order.AboutTools.StoreWeapons && package.DecisionSource == Labor.DecisionSource.User;
	}

	// Host: the class changed; a soldier that is a builder again on Back to Work takes up work at once.
	internal static void OccupationChanged(Labor labor)
	{
		if (labor.IsNullOrReleased() || labor.Occupation == null)
		{
			return;
		}
		bool players = labor.faction != null && !labor.faction.isAI;
		bool builder = labor.Occupation.CurrentOccupation == Occupation.Type.Builder;
		if (BackToWorkRules.ResumeAtOnce(NetworkServer.active, players, builder && OnBackToWorkOrder(labor), builder))
		{
			labor.Autonomy = AutonomyStatus.FreeAgent;
		}
	}

	// Host: no stand had room for the soldier's kit on its attempt-th look.
	internal static Node NoRoom(Labor labor, int attempt)
	{
		GameObject stand = NearestStand(labor);
		switch (BackToWorkRules.WhenNoRoom(attempt, stand != null))
		{
			case BackToWorkRules.NoRoom.Retry:
				return (StaticNode)Node.Sequence.Do((Labor l) => Wait(BackToWorkRules.StoreRetrySeconds), labor).Do((Labor l, int a) => LookAgain(l, a), labor, attempt + 1);
			case BackToWorkRules.NoRoom.DropAtStand:
				return DropAt(labor, stand);
			default:
				return Node.Fail(SharedWorkException<Exceptions.CouldNotFindStorageForInventory>.Get);
		}
	}

	private static Node Wait(float seconds)
	{
		return Node.WaitFor.Condition((float until) => Time.time >= until, Time.time + seconds);
	}

	private static Node LookAgain(Labor labor, int attempt)
	{
		BackToWorkStorePatch.NextAttempt = attempt;
		return labor.GoStoreTools(Adjectif.accessoire);
	}

	private static Node DropAt(Labor labor, GameObject stand)
	{
		StaticNode walk = Node.Catcher.Do(labor.RunToward(Location.Of(stand), precise: false, aggressive: false)).Catch((FailException e) => Node.Empty);
		return (StaticNode)Node.Sequence.Do(walk).Do((Labor l) =>
		{
			Plugin.Log.LogInfo("BackToWork: " + l.name + " found no weapon stand with room and puts its kit down by one");
			l.DropAllTools();
		}, labor);
	}

	// The faction's nearest weapon stand, room or not.
	private static GameObject NearestStand(Labor labor)
	{
		HashSet<GameObject> racks = BrixSingleton<AutoList>.Instance?.GetInstances(ObjetsDynamiques.Toolrack);
		if (racks == null || labor.faction == null)
		{
			return null;
		}
		GameObject best = null;
		float bestDistance = float.MaxValue;
		foreach (GameObject go in racks)
		{
			if (go == null || !go.activeInHierarchy || !labor.faction.IsSame(go) || go.GetComponent<ToolRack>() == null)
			{
				continue;
			}
			float distance = (go.transform.position - labor.transform.position).sqrMagnitude;
			if (distance < bestDistance)
			{
				best = go;
				bestDistance = distance;
			}
		}
		return best;
	}
}

// Host: a builder gets the order only while it is on a call to arms' run (BackToWorkRules.Accept).
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(UNetProjectCmd), nameof(UNetProjectCmd.CmdAddBackToWorkGoal))]
internal static class BackToWorkOrderPatch
{
	private static bool Prefix(GameObject laborGO)
	{
		Labor labor = (laborGO != null) ? laborGO.GetComponent<Labor>() : null;
		if (labor == null || labor.Occupation == null)
		{
			return true;
		}
		bool builder = labor.Occupation.CurrentOccupation == Occupation.Type.Builder;
		return BackToWorkRules.Accept(builder, builder && BackToWork.OnCallToArmsRun(labor));
	}
}

// Host: a soldier whose kit is away on Back to Work looks for work at once.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(Labor), nameof(Labor.OnOccupationChange))]
internal static class BackToWorkResumePatch
{
	private static void Postfix(Labor __instance)
	{
		BackToWork.OccupationChanged(__instance);
	}
}

// Host: putting the gear away does not end with the soldier armed when no stand has room (BackToWork.NoRoom).
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(ToolNode), nameof(ToolNode.GoStoreTools))]
internal static class BackToWorkStorePatch
{
	// The look the next GoStoreTools is (set by BackToWork.LookAgain just before it builds the node).
	internal static int NextAttempt;

	private static void Postfix(Labor labor, ref StaticNode __result)
	{
		int attempt = NextAttempt;
		NextAttempt = 0;
		if (labor == null || labor.Occupation == null || labor.Occupation.CurrentOccupation == Occupation.Type.Builder)
		{
			return;
		}
		__result = Node.Catcher.Do(__result).Catch((Exceptions.CouldNotFindStorageForInventory e, Labor l, int a) => BackToWork.NoRoom(l, a), labor, attempt);
	}
}

// The game's Lua menu's Back to Work does the same.
[Feature(Features.WorkerAI, Features.WorkerAIInfo)]
[HarmonyPatch(typeof(UIGameObserver), "lua_BackToWork")]
internal static class BackToWorkLuaPatch
{
	private static bool Prefix(ref DynValue __result)
	{
		BackToWork.Send();
		__result = DynValue.Void;
		return false;
	}
}
