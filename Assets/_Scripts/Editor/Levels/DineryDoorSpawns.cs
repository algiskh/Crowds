using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Patches the built Dinery prefab in place (no full rebuild, so later tweaks and spawn lists added by other tools
	/// survive): mob spawns at the diner's kitchen back door and front entrance (spawn lists copied from an alley gate),
	/// and removes the light poles standing in line with the N/S alley gates on the outer bay rows — mobs walking out
	/// of a gate passed right by them and read as "spawning from the lamps". DineryLevelBuilder does the same on a
	/// rebuild. Tools ▸ Crowds ▸ Dinery ▸ Diner Door Spawns; batch: -executeMethod
	/// Crowds.EditorTools.DineryDoorSpawns.PatchFromCommandLine.
	/// </summary>
	public static class DineryDoorSpawns
	{
		private const string Log = "[DineryDoorSpawns]";
		internal const string PrefabPath = "Assets/_Prefabs/Levels/Level_S_Dinery.prefab";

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

		[MenuItem("Tools/Crowds/Dinery/Diner Door Spawns")]
		public static void Patch()
		{
			var root = PrefabUtility.LoadPrefabContents(PrefabPath);
			int spawns = 0, bases = 0, tris = 0;
			try
			{
				spawns = AddDoorSpawns(root);
				bases = RemovePoleBases(root);
				tris = RemovePoleGeometry(root);
				if (spawns + bases + tris > 0)
					PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			if (bases > 0)
				MinimapBaker.Bake(PrefabPath); // pole bases were cut out of the minimap's floor
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} {spawns} door spawns added, {bases} pole bases and {tris} pole triangles removed.");
		}

		public static void PatchFromCommandLine() => Patch();

		private static int AddDoorSpawns(GameObject root)
		{
			var points = root.GetComponentsInChildren<SpawnPoint>(true);
			SpawnPoint template = null;
			foreach (var p in points)
				if (p.name.StartsWith("Spawn_Alley"))
				{
					template = p;
					break;
				}
			if (template == null)
			{
				Debug.LogWarning($"{Log} no alley spawn point to copy the mob list from.");
				return 0;
			}
			int added = 0;
			foreach (var (name, xz) in DoorSpawns)
			{
				bool exists = false;
				foreach (var p in points)
					exists |= p.name.StartsWith($"Spawn_{name}"); // builder names: Spawn_<area>_<n>
				if (exists)
					continue;
				var copy = Object.Instantiate(template.gameObject, template.transform.parent);
				copy.name = $"Spawn_{name}";
				copy.transform.position = new Vector3(xz.x, KeyLevelBuilder.FloorY, xz.y);
				added++;
			}
			return added;
		}

		private static int RemovePoleBases(GameObject root)
		{
			var doomed = new List<GameObject>();
			foreach (var o in root.GetComponentsInChildren<NavMeshObstacle>(true))
			{
				if (o.name != "Solid_PoleBase")
					continue;
				var c = o.transform.TransformPoint(o.center);
				if (IsRemovedPole(new Vector2(c.x, c.z)))
					doomed.Add(o.gameObject);
			}
			foreach (var go in doomed)
				Object.DestroyImmediate(go);
			return doomed.Count;
		}

		// The poles are combined (and statically merged) into shared mesh assets: drop the triangles of each removed
		// pole — base, pole, arm, heads, lamps: a 1 × 3.6 m column, above the ground paint.
		private static int RemovePoleGeometry(GameObject root)
		{
			int removed = 0;
			float minTop = KeyLevelBuilder.FloorY + 0.1f;
			foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
			{
				var mesh = mf.sharedMesh;
				if (mesh == null || !AssetDatabase.Contains(mesh) || PrefabUtility.IsPartOfPrefabInstance(mf))
					continue;
				var path = AssetDatabase.GetAssetPath(mesh);
				if (!path.StartsWith("Assets/")) // built-in primitives
					continue;
				var bounds = mf.GetComponent<Renderer>() != null ? mf.GetComponent<Renderer>().bounds : default;
				bool near = false;
				foreach (var p in RemovedPoles)
					near |= bounds.Intersects(new Bounds(new Vector3(p.x, KeyLevelBuilder.FloorY + 4f, p.y), new Vector3(1f, 9f, 3.6f)));
				if (!near)
					continue;

				var vertices = mesh.vertices;
				var world = new Vector3[vertices.Length];
				var m = mf.transform.localToWorldMatrix;
				for (int i = 0; i < vertices.Length; i++)
					world[i] = m.MultiplyPoint3x4(vertices[i]);
				int meshRemoved = 0;
				var submeshes = new List<int[]>();
				for (int s = 0; s < mesh.subMeshCount; s++)
				{
					var src = mesh.GetTriangles(s);
					var keep = new List<int>(src.Length);
					for (int t = 0; t < src.Length; t += 3)
					{
						var a = world[src[t]];
						var b = world[src[t + 1]];
						var c = world[src[t + 2]];
						if (InColumn(a) && InColumn(b) && InColumn(c) && Mathf.Max(a.y, Mathf.Max(b.y, c.y)) > minTop)
						{
							meshRemoved++;
							continue;
						}
						keep.Add(src[t]);
						keep.Add(src[t + 1]);
						keep.Add(src[t + 2]);
					}
					submeshes.Add(keep.ToArray());
				}
				if (meshRemoved == 0)
					continue;
				for (int s = 0; s < submeshes.Count; s++)
					mesh.SetTriangles(submeshes[s], s, calculateBounds: false);
				mesh.RecalculateBounds();
				EditorUtility.SetDirty(mesh);
				removed += meshRemoved;
				Debug.Log($"{Log} {mf.name}: {meshRemoved} pole triangles removed from {path}.");
			}
			return removed;
		}

		private static bool InColumn(Vector3 v)
		{
			foreach (var p in RemovedPoles)
				if (Mathf.Abs(v.x - p.x) <= 0.5f && Mathf.Abs(v.z - p.y) <= 1.8f)
					return true;
			return false;
		}
	}
}
