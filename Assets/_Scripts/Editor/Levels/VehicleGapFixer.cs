using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Removes "false passages" between parked vehicles: a gap that looks walkable from the top-down camera but is
	/// closed on the navmesh (vehicle obstacles are carved with 0.1 m padding, the agent radius is 0.5 m, so anything
	/// under ~1.1 m between obstacle boxes is shut). Gaps that read as solid (cars almost touching) stay; for the rest one
	/// removable car of the pair is deleted. Used by DineryLevelBuilder and by Tools ▸ Crowds ▸ Fix Dinery Car Gaps.
	/// </summary>
	public static class VehicleGapFixer
	{
		private const string Log = "[VehicleGaps]";
		private const string DineryPrefab = "Assets/_Prefabs/Levels/Level_S_Dinery.prefab";

		// Obstacle-box gap (m): below = reads as one block; from here up to Passable = looks open but is closed.
		public const float SolidGap = 0.15f;
		// Agent diameter + a little slack so the gap is clearly walkable.
		public const float PassableGap = 1.15f;

		[MenuItem("Tools/Crowds/Fix Dinery Car Gaps")]
		public static void FixDinery()
		{
			var root = PrefabUtility.LoadPrefabContents(DineryPrefab);
			try
			{
				int removed = Resolve(root.transform, t => t.parent != null && t.parent.name == "ParkedCars");
				if (removed > 0)
					PrefabUtility.SaveAsPrefabAsset(root, DineryPrefab);
				Debug.Log($"{Log} Dinery: {removed} parked cars removed.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			MinimapBaker.Bake(DineryPrefab); // cars are cut out of the minimap's floor
		}

		/// <summary>
		/// Deletes cars (<paramref name="removable"/> decides which may go) until no two vehicle obstacles under
		/// <paramref name="root"/> leave a misleading gap. Returns the number removed. Pairs of fixed vehicles are logged.
		/// </summary>
		public static int Resolve(Transform root, System.Func<Transform, bool> removable)
		{
			var cars = new List<(Transform t, Vector2[] box)>();
			foreach (var obstacle in root.GetComponentsInChildren<NavMeshObstacle>(true))
			{
				if (obstacle.shape != NavMeshObstacleShape.Box || obstacle.GetComponent<BulletBlocker>() == null)
					continue; // vehicles = box obstacle + bullet blocker (gates/breakables are other components)
				if (!PrefabUtility.IsAnyPrefabInstanceRoot(obstacle.gameObject))
					continue;
				cars.Add((obstacle.transform, Corners(obstacle)));
			}

			var dead = new HashSet<Transform>();
			for (int i = 0; i < cars.Count; i++)
			{
				if (dead.Contains(cars[i].t))
					continue;
				for (int j = i + 1; j < cars.Count; j++)
				{
					if (dead.Contains(cars[j].t))
						continue;
					float gap = Distance(cars[i].box, cars[j].box);
					if (gap < SolidGap || gap >= PassableGap)
						continue;
					// Prefer removing the later removable car (keeps the first of a cluster).
					var victim = removable(cars[j].t) ? cars[j].t : removable(cars[i].t) ? cars[i].t : null;
					if (victim == null)
					{
						Debug.LogWarning($"{Log} {cars[i].t.name} ↔ {cars[j].t.name}: {gap:0.00} m gap between fixed vehicles.",
							cars[i].t);
						continue;
					}
					dead.Add(victim);
					if (victim == cars[i].t)
						break;
				}
			}
			foreach (var t in dead)
				Object.DestroyImmediate(t.gameObject);
			return dead.Count;
		}

		// Obstacle box footprint in world XZ (the obstacle size already includes its padding).
		private static Vector2[] Corners(NavMeshObstacle o)
		{
			var t = o.transform;
			var c = o.center;
			var h = o.size * 0.5f;
			var result = new Vector2[4];
			int k = 0;
			foreach (var (sx, sz) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
			{
				var w = t.TransformPoint(c + new Vector3(sx * h.x, 0f, sz * h.z));
				result[k++] = new Vector2(w.x, w.z);
			}
			return result;
		}

		// Distance between two convex quads (0 when they overlap).
		private static float Distance(Vector2[] a, Vector2[] b)
		{
			if (Overlap(a, b))
				return 0f;
			float best = float.MaxValue;
			for (int i = 0; i < 4; i++)
			for (int j = 0; j < 4; j++)
			{
				best = Mathf.Min(best, PointSegment(a[i], b[j], b[(j + 1) % 4]));
				best = Mathf.Min(best, PointSegment(b[i], a[j], a[(j + 1) % 4]));
			}
			return best;
		}

		private static float PointSegment(Vector2 p, Vector2 s0, Vector2 s1)
		{
			var d = s1 - s0;
			float t = Mathf.Clamp01(Vector2.Dot(p - s0, d) / Mathf.Max(1e-8f, d.sqrMagnitude));
			return (s0 + d * t - p).magnitude;
		}

		// Separating axis test on the quads' edge normals.
		private static bool Overlap(Vector2[] a, Vector2[] b)
		{
			foreach (var poly in new[] { a, b })
				for (int i = 0; i < 4; i++)
				{
					var e = poly[(i + 1) % 4] - poly[i];
					var n = new Vector2(-e.y, e.x);
					Project(a, n, out float a0, out float a1);
					Project(b, n, out float b0, out float b1);
					if (a1 < b0 || b1 < a0)
						return false;
				}
			return true;
		}

		private static void Project(Vector2[] poly, Vector2 axis, out float min, out float max)
		{
			min = max = Vector2.Dot(poly[0], axis);
			for (int i = 1; i < poly.Length; i++)
			{
				float d = Vector2.Dot(poly[i], axis);
				min = Mathf.Min(min, d);
				max = Mathf.Max(max, d);
			}
		}
	}
}
