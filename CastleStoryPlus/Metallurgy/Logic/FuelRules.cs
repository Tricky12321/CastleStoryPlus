namespace CastleStoryPlus.Metallurgy;

// What a furnace may burn.
internal enum FuelMode
{
	// Coal first, orange crystal when there is no coal (the game with Metallurgy).
	Auto = 0,
	// Coal only: the furnace waits for coal and never burns or fetches crystal.
	Coal = 1,
	// Orange crystal only: coal is neither fetched nor burnt, and coal inside is carried out.
	Crystal = 2
}

// What the fuel is to fetch (the heat of a recipe).
internal enum FuelFetch
{
	// Leave what the game asked for.
	Unchanged,
	// Fetch coal.
	Coal,
	// Fetch nothing for heat.
	Nothing
}

// The decisions of a furnace's fuel mode as plain functions, so they can be tested without the game (CoalFuel holds
// the game side).
internal static class FuelRules
{
	public static FuelMode FromRaw(int raw, FuelMode fallback)
	{
		return (raw >= 0 && raw <= (int)FuelMode.Crystal) ? (FuelMode)raw : fallback;
	}

	// May the furnace fetch or burn coal.
	public static bool CoalAllowed(FuelMode mode)
	{
		return mode != FuelMode.Crystal;
	}

	// May the furnace burn the orange crystal it holds.
	public static bool CrystalAllowed(FuelMode mode)
	{
		return mode != FuelMode.Coal;
	}

	// The fuel to fetch when the game asks for orange crystal (or, in coal mode, for nothing while heat is still needed
	// and the furnace holds no coal).
	public static FuelFetch Fetch(FuelMode mode, bool holdsCoal, bool coalFound)
	{
		if (mode == FuelMode.Crystal)
		{
			return FuelFetch.Unchanged;
		}
		if (holdsCoal)
		{
			return FuelFetch.Nothing;
		}
		return (mode == FuelMode.Coal || coalFound) ? FuelFetch.Coal : FuelFetch.Unchanged;
	}

	// How many pieces of the coal the furnace holds stay in it (the rest is carried out): all while it burns coal and
	// makes none, a few while it makes charcoal, none when it burns crystal only.
	public static int Kept(FuelMode mode, bool makesCoal, int stored, int reserve)
	{
		if (mode == FuelMode.Crystal)
		{
			return 0;
		}
		return makesCoal ? System.Math.Min(stored, reserve) : stored;
	}
}
