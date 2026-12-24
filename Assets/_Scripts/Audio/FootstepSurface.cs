using System;

/// <summary>What the player's feet sound like (Docs/FootstepsFeature.md). Stored as a byte in FootstepSurfaceMap.</summary>
public enum FootstepSurface : byte
{
	None = 0, // unknown: next source (zone → map → FootstepSettings.DefaultSurface)
	Concrete = 1,
	Tile = 2,  // indoor hard floor, echoing
	Grass = 3,
	Gravel = 4,
	Wood = 5,
	Ice = 6,
	Water = 7,
	Mud = 8,
	Snow = 9,
	Blood = 10,
	Oil = 11,
	Metal = 12,
}

/// <summary>Ground material name → footstep surface, used by the editor baker (FootstepSurfaceBaker).</summary>
public static class FootstepSurfaces
{
	// Material name prefixes of closed / indoor levels: their concrete echoes like a hall.
	private static readonly string[] IndoorPrefixes = { "mall_", "cold_", "tutorial", "level_", "surface_" };

	public static FootstepSurface Classify(string materialName)
	{
		if (string.IsNullOrEmpty(materialName))
			return FootstepSurface.None;
		string n = materialName.ToLowerInvariant();
		if (n.StartsWith("veh_", StringComparison.Ordinal)) // vehicle palettes (Veh_Truck_IceCream): never ground
			return FootstepSurface.None;
		if (Has(n, "snow")) // the blown-snow quad hangs above the ground: not a floor
			return Has(n, "drift", "fall", "beam") ? FootstepSurface.None : FootstepSurface.Snow;
		if (Has(n, "blood")) return FootstepSurface.Blood;
		if (Has(n, "_oil", "oilslick")) return FootstepSurface.Oil;
		if (Has(n, "manhole", "grating", "metal_floor", "steel_floor", "catwalk", "diamondplate", "floor_metal", "metalgrate") || n == "metal") return FootstepSurface.Metal;
		if (Has(n, "water", "sludge", "puddle"))
			return FootstepSurface.Water;
		if (Has(n, "mud", "mold"))
			return FootstepSurface.Mud;
		if (n.StartsWith("ice") || Has(n, "_ice", "frost", "glaze"))
			return FootstepSurface.Ice;
		if (Has(n, "grass", "lawn", "turf", "soil"))
			return FootstepSurface.Grass;
		if (Has(n, "gravel", "dirt", "sand", "warningtrack", "chalk"))
			return FootstepSurface.Gravel;
		if (Has(n, "wood", "deck", "porch", "pallet", "plank"))
			return FootstepSurface.Wood;
		if (Has(n, "tile"))
			return FootstepSurface.Tile;
		if (Has(n, "asphalt", "concrete", "sidewalk", "driveway", "curb", "floor", "ground", "parking", "foundation",
			    "line", "coping", "patch", "pavement"))
		{
			foreach (var prefix in IndoorPrefixes)
				if (n.StartsWith(prefix, StringComparison.Ordinal))
					return FootstepSurface.Tile;
			return FootstepSurface.Concrete;
		}
		return FootstepSurface.None;
	}

	private static bool Has(string name, params string[] keys)
	{
		foreach (var key in keys)
			if (name.Contains(key))
				return true;
		return false;
	}
}
