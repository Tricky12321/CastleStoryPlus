using System.Collections.Generic;
using CastleStoryPlus.Upgrades;
using UnityEngine;

namespace CastleStoryPlus.Rendering;

// A small banner in the owner's colour on a corner of a storage or workshop (OwnerTint): the building keeps its own
// look and the flag shows whose it is, as the coloured flags and trims of a strategy game. A pole of dark wood with a
// gold tip and a cloth flag; one mesh for all, one flag material per colour. Named CSP_ so the tint leaves it alone.
internal static class OwnerBanner
{
	private const string Name = "CSP_OwnerBanner";

	private static Mesh _mesh;

	private static readonly Dictionary<Color, Material> Flags = new Dictionary<Color, Material>();

	// Puts the banner on (or moves and recolours it): at the corner of the building's bounds (world), standing on
	// their bottom.
	internal static void Place(GameObject go, Bounds bounds, Color colour)
	{
		Transform existing = go.transform.Find(Name);
		GameObject banner = (existing != null) ? existing.gameObject : null;
		if (banner == null)
		{
			banner = new GameObject(Name);
			banner.layer = go.layer;
			banner.AddComponent<MeshFilter>().sharedMesh = Mesh();
			banner.AddComponent<MeshRenderer>();
			banner.transform.SetParent(go.transform, worldPositionStays: false);
		}
		// From just under the roof: a workshop's banner rises over its roof, so workshops set side by side do not hide
		// it; a stockpile's low base keeps its banner over the stacked content.
		Vector3 corner = new Vector3(bounds.max.x - 0.12f, Mathf.Max(bounds.min.y, bounds.max.y - 0.4f), bounds.max.z - 0.12f);
		banner.transform.SetPositionAndRotation(corner, Quaternion.identity);
		banner.transform.localScale = new Vector3(1f / Mathf.Max(0.001f, go.transform.lossyScale.x), 1f / Mathf.Max(0.001f, go.transform.lossyScale.y), 1f / Mathf.Max(0.001f, go.transform.lossyScale.z));
		banner.GetComponent<MeshRenderer>().sharedMaterials = new Material[] { ArmourMaterials.Get(ArmourMaterials.WoodDark, 1), ArmourMaterials.Get(ArmourMaterials.Gold, 1), Flag(colour) };
	}

	// Takes the banner off the building (OwnerTint switched off).
	internal static void Remove(GameObject go)
	{
		Transform existing = (go != null) ? go.transform.Find(Name) : null;
		if (existing != null)
		{
			Object.Destroy(existing.gameObject);
		}
	}

	private static Material Flag(Color colour)
	{
		if (!Flags.TryGetValue(colour, out Material flag))
		{
			// Cloth's shine, in the colour (also when the lit materials are copies of the game's, which have no colour).
			flag = LitMaterials.Make("CastleStoryPlus owner banner", colour, 0f, 0.25f, Color.black, null);
			Flags[colour] = flag;
		}
		return flag;
	}

	// In world units (a block is one): a pole 2 high (above a full stockpile), a gold tip, a flag 0.6 by 0.38 hanging from its top.
	private static Mesh Mesh()
	{
		if (_mesh != null)
		{
			return _mesh;
		}
		ArmourMesh mesh = new ArmourMesh();
		Material wood = ArmourMaterials.Get(ArmourMaterials.WoodDark, 1);
		Material gold = ArmourMaterials.Get(ArmourMaterials.Gold, 1);
		Material cloth = ArmourMaterials.Get(ArmourMaterials.Cloth, 1);
		Matrix4x4 place = Matrix4x4.identity;
		mesh.Cylinder(wood, place, 0.035f, 0.045f, 2f, 8, new Vector3(0f, 1f, 0f));
		mesh.Octahedron(gold, place, 0.07f, new Vector3(0f, 2.05f, 0f));
		mesh.Box(cloth, place, new Vector3(0.6f, 0.38f, 0.03f), new Vector3(0.33f, 1.77f, 0f));
		// The flag's swallowtail: a notch of two small boxes at the free end.
		mesh.Box(cloth, place, new Vector3(0.14f, 0.13f, 0.03f), new Vector3(0.68f, 1.89f, 0f));
		mesh.Box(cloth, place, new Vector3(0.14f, 0.13f, 0.03f), new Vector3(0.68f, 1.65f, 0f));
		_mesh = mesh.Bake("owner banner", null);
		return _mesh;
	}
}
