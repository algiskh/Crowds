using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Dinery layout data used by DineryLevelBuilder: mob spawns at the diner doors, and the light poles it skips (they
	/// stood in line with the N/S alley gates, so mobs walking out read as "spawning from the lamps").
	/// </summary>
	public static class DineryDoorSpawns
	{
		/// <summary>Spawn points just outside the diner doors (world XZ; floor at KeyLevelBuilder.FloorY).</summary>
		internal static readonly (string name, Vector2 position)[] DoorSpawns =
		{
			("DinerBackDoor", new Vector2(-12.5f, -1.2f)), // kitchen steel door, facing −X
			("DinerEntrance", new Vector2(12.5f, 0f)),     // glass entrance doors, facing +X
		};

		/// <summary>Light poles removed: cross aisles in line with the N/S gates, on the outer rows (z = ±38.5).</summary>
		internal static readonly Vector2[] RemovedPoles =
		{
			new(-40f, -38.5f), new(0f, -38.5f), new(40f, -38.5f),
			new(-40f, 38.5f), new(0f, 38.5f), new(40f, 38.5f),
		};

		/// <summary>True for a pole spot DineryLevelBuilder must skip.</summary>
		internal static bool IsRemovedPole(Vector2 p)
		{
			foreach (var r in RemovedPoles)
				if ((r - p).sqrMagnitude < 0.25f)
					return true;
			return false;
		}

	}
}
