using System.Collections;
using Brix.Engine;
using Brix.External.Factories;
using CastleStoryPlus.Core;
using CastleStoryPlus.DevTools.Testing;
using CastleStoryPlus.WorkerAI;
using UnityEngine;
using FactoryBlocks = Brix.External.Factories.Blocks;

namespace CastleStoryPlus.DevTools.Tests;

// A loose item that lies still on a workshop, where no worker can walk to it (#259), is put on open ground beside it.
internal static class StrandedItemTests
{
	[GameTest("Buildings", "A plank lying on top of a workbench is moved to open ground next to it", TimeoutSeconds = 120f)]
	private static IEnumerator PlankOnWorkbenchMovedToGround(TestContext t)
	{
		if (!Plugin.IsEnabled(Features.StrandedItems))
		{
			t.Skip("StrandedItems is switched off");
		}
		XYZ site = Scenario.Site(t, 10, 8);
		GameObject workbench = null;
		yield return Scenario.Building(t, Blueprints.Workbench, site, Scenario.BuildProject(t, site), go => workbench = go);
		t.NotNull(workbench, "The workbench built for the test");
		Bounds bounds = default(Bounds);
		bool found = false;
		foreach (Collider collider in workbench.GetComponentsInChildren<Collider>())
		{
			if (collider.isTrigger || !collider.enabled)
			{
				continue;
			}
			if (!found)
			{
				bounds = collider.bounds;
				found = true;
			}
			else
			{
				bounds.Encapsulate(collider.bounds);
			}
		}
		t.True(found, "The workbench has no colliders");
		t.Record("workbench", bounds.ToString());
		Vector3 top = new Vector3(bounds.center.x, bounds.max.y + 0.3f, bounds.center.z);
		GameObject plank = Scenario.Items(t, FactoryBlocks.Wood_DoublePlank_AA, 1, top)[0];
		// Held where it is, as if it had come to rest there.
		Rigidbody body = plank.GetComponent<Rigidbody>();
		t.NotNull(body, "The plank's body");
		body.useGravity = false;
		body.velocity = Vector3.zero;
		body.angularVelocity = Vector3.zero;
		plank.transform.position = top;
		yield return t.Frames(3);
		t.True(StrandedItems.ItemsOn(workbench).Contains(plank), "The plank is not seen on the workbench");
		int moved = StrandedItems.Moved;
		// Moved beside the workbench (not by its height: it is put a little over the ground and drops onto it, a voxel
		// higher on ground whose top voxel is not full, as on Test Island's grass).
		yield return t.Until(() => StrandedItems.Moved > moved && Beside(plank.transform.position, bounds), 30f, "the plank to be moved off the workbench");
		body.useGravity = true;
		// Still there a second later: the item's synced position did not pull it back onto the workbench.
		float settle = Time.time + 1f;
		yield return t.UntilGame(() => Time.time >= settle, 10f, "a second to pass");
		Vector3 p = plank.transform.position;
		t.Record("movedTo", p.ToString());
		t.False(StrandedItems.ItemsOn(workbench).Contains(plank), "The plank is still on the workbench");
		t.True(Beside(p, bounds), "The plank was put " + p + ", not beside the workbench " + bounds);
		t.True(p.y < bounds.min.y + 1.5f, "The plank was put " + p + ", not on the ground beside the workbench " + bounds);
	}

	private static bool Beside(Vector3 p, Bounds bounds)
	{
		return p.x < bounds.min.x - 0.2f || p.x > bounds.max.x + 0.2f || p.z < bounds.min.z - 0.2f || p.z > bounds.max.z + 0.2f;
	}
}
