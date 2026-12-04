using System;

namespace CastleStoryPlus.Army;

// How many kits of a bricktron's class a weapon stand still takes (KitReservation.RoomFor), without the game. The room
// for the kit's loose pieces is the room of the scarcest piece; with KitBundles a whole kit is stored as one bundle,
// which has its own room on the stand, so a stand whose piece slots are full can still take the kit (#246: the stand
// looked full, the soldier sent back to work found no stand and stayed armed).
internal static class KitRoomRules
{
	// pieceRoom: kits that fit as loose pieces; bundleFits: the bricktron's whole kit fits as a bundle (and its other
	// tools as they are); bundleRoom: the stand's room for bundles of the class.
	public static int Room(int pieceRoom, bool bundleFits, int bundleRoom)
	{
		int room = Math.Max(0, pieceRoom);
		if (!bundleFits)
		{
			return room;
		}
		// It fits, so at least one, whatever the capacity says.
		return Math.Max(room, Math.Max(1, bundleRoom));
	}
}
