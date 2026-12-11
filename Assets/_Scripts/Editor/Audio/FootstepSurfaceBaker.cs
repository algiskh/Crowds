using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Level Tools ▸ Bake Footstep Surfaces (Docs/FootstepsFeature.md): for every level prefab in
	/// Assets/_Prefabs/Levels, rasterises the upward faces of ground materials (FootstepSurfaces.Classify on the
	/// material name: asphalt/concrete/tile/grass/gravel/wood/ice/water…) top-down into a 0.5 m grid; the highest
	/// classified face wins per cell. One FootstepSurfaceMap per FloorSector (in its local space, so Infinite Scroll's
	/// recycled sectors carry their map) plus one on the level root for ground outside any sector.
	/// Visual-only meshes without colliders count too (the suburb lawns / road). Safe to re-run.
	/// </summary>
	public static class FootstepSurfaceBaker
	{
		private const string LevelsFolder = "Assets/_Prefabs/Levels";
		private const float CellSize = 0.5f;
		private const int MaxCells = 1600; // per side: 800 m

		[MenuItem("Tools/Crowds/Level Tools/Bake Footstep Surfaces")]
		public static void BakeAll()
		{
			foreach (var path in Directory.GetFiles(LevelsFolder, "*.prefab"))
				Bake(path.Replace('\\', '/'));
			AssetDatabase.SaveAssets();
		}

		public static void Bake(string prefabPath)
		{
			var root = PrefabUtility.LoadPrefabContents(prefabPath);
			try
			{
				foreach (var old in root.GetComponentsInChildren<FootstepSurfaceMap>(true))
					Object.DestroyImmediate(old);

				var groups = new Dictionary<Transform, List<MeshRenderer>>();
				foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
				{
					var filter = renderer.GetComponent<MeshFilter>();
					if (filter == null || filter.sharedMesh == null || !AnyClassified(renderer.sharedMaterials))
						continue;
					var sector = renderer.GetComponentInParent<FloorSector>(true);
					var owner = sector != null ? sector.transform : root.transform;
					if (!groups.TryGetValue(owner, out var list))
						groups[owner] = list = new List<MeshRenderer>();
					list.Add(renderer);
				}

				var report = new List<string>();
				foreach (var pair in groups)
				{
					var stats = BakeMap(pair.Key, pair.Value);
					if (stats != null)
						report.Add($"{pair.Key.name}: {stats}");
				}
				PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
				Debug.Log($"[Footsteps] {Path.GetFileNameWithoutExtension(prefabPath)} → {groups.Count} map(s). " +
				          string.Join("; ", report));
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		private static bool AnyClassified(Material[] materials)
		{
			foreach (var material in materials)
				if (material != null && FootstepSurfaces.Classify(material.name) != FootstepSurface.None)
					return true;
			return false;
		}

		private struct Tri
		{
			public Vector3 A, B, C;
			public byte Surface;
		}

		private static string BakeMap(Transform owner, List<MeshRenderer> renderers)
		{
			var tris = new List<Tri>();
			var toOwner = owner.worldToLocalMatrix;
			foreach (var renderer in renderers)
				CollectTriangles(renderer, toOwner * renderer.localToWorldMatrix, tris);
			if (tris.Count == 0)
				return null;

			float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
			foreach (var t in tris)
			{
				minX = Mathf.Min(minX, t.A.x, t.B.x, t.C.x);
				maxX = Mathf.Max(maxX, t.A.x, t.B.x, t.C.x);
				minZ = Mathf.Min(minZ, t.A.z, t.B.z, t.C.z);
				maxZ = Mathf.Max(maxZ, t.A.z, t.B.z, t.C.z);
			}
			int width = Mathf.Min(MaxCells, Mathf.CeilToInt((maxX - minX) / CellSize) + 1);
			int depth = Mathf.Min(MaxCells, Mathf.CeilToInt((maxZ - minZ) / CellSize) + 1);
			var origin = new Vector2(minX, minZ);
			var surfaces = new byte[width * depth];
			var heights = new float[width * depth];
			for (int i = 0; i < heights.Length; i++)
				heights[i] = float.NegativeInfinity;

			foreach (var t in tris)
				Rasterize(t, origin, width, depth, surfaces, heights);

			var counts = new int[16];
			var heightsCm = new short[heights.Length];
			for (int i = 0; i < heights.Length; i++)
			{
				counts[surfaces[i]]++;
				heightsCm[i] = surfaces[i] == 0 ? (short)0 : (short)Mathf.Clamp(Mathf.RoundToInt(heights[i] * 100f), short.MinValue, short.MaxValue);
			}

			var map = owner.gameObject.AddComponent<FootstepSurfaceMap>();
			map.SetData(origin, CellSize, width, depth, surfaces, heightsCm);
			var parts = new List<string>();
			for (int s = 1; s < counts.Length; s++)
				if (counts[s] > 0)
					parts.Add($"{(FootstepSurface)s} {counts[s] * CellSize * CellSize:0} m²");
			return $"{width}x{depth} ({string.Join(", ", parts)})";
		}

		private static void CollectTriangles(MeshRenderer renderer, Matrix4x4 matrix, List<Tri> tris)
		{
			var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
			var materials = renderer.sharedMaterials;
			Vector3[] vertices;
			try
			{
				vertices = mesh.vertices;
			}
			catch
			{
				vertices = null;
			}
			if (vertices == null || vertices.Length == 0)
			{
				Debug.LogWarning($"[Footsteps] {renderer.name}: mesh '{mesh.name}' not readable, skipped.");
				return;
			}
			for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
			{
				var material = materials[sub];
				var surface = material != null ? FootstepSurfaces.Classify(material.name) : FootstepSurface.None;
				if (surface == FootstepSurface.None || mesh.GetTopology(sub) != MeshTopology.Triangles)
					continue;
				var indices = mesh.GetTriangles(sub);
				for (int i = 0; i + 2 < indices.Length; i += 3)
				{
					var a = matrix.MultiplyPoint3x4(vertices[indices[i]]);
					var b = matrix.MultiplyPoint3x4(vertices[indices[i + 1]]);
					var c = matrix.MultiplyPoint3x4(vertices[indices[i + 2]]);
					var normal = Vector3.Cross(b - a, c - a);
					float length = normal.magnitude;
					// Floors only (either winding: mirrored props flip it); walls and steep slopes are skipped.
					if (length < 1e-6f || Mathf.Abs(normal.y) / length < 0.5f)
						continue;
					tris.Add(new Tri { A = a, B = b, C = c, Surface = (byte)surface });
				}
			}
		}

		private static void Rasterize(Tri t, Vector2 origin, int width, int depth, byte[] surfaces, float[] heights)
		{
			int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(t.A.x, t.B.x, t.C.x) - origin.x) / CellSize));
			int x1 = Mathf.Min(width - 1, Mathf.FloorToInt((Mathf.Max(t.A.x, t.B.x, t.C.x) - origin.x) / CellSize));
			int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(t.A.z, t.B.z, t.C.z) - origin.y) / CellSize));
			int z1 = Mathf.Min(depth - 1, Mathf.FloorToInt((Mathf.Max(t.A.z, t.B.z, t.C.z) - origin.y) / CellSize));
			float d = (t.B.z - t.C.z) * (t.A.x - t.C.x) + (t.C.x - t.B.x) * (t.A.z - t.C.z);
			if (Mathf.Abs(d) < 1e-9f)
				return;
			for (int z = z0; z <= z1; z++)
			for (int x = x0; x <= x1; x++)
			{
				float px = origin.x + (x + 0.5f) * CellSize, pz = origin.y + (z + 0.5f) * CellSize;
				float w1 = ((t.B.z - t.C.z) * (px - t.C.x) + (t.C.x - t.B.x) * (pz - t.C.z)) / d;
				float w2 = ((t.C.z - t.A.z) * (px - t.C.x) + (t.A.x - t.C.x) * (pz - t.C.z)) / d;
				float w3 = 1f - w1 - w2;
				const float eps = -1e-4f;
				if (w1 < eps || w2 < eps || w3 < eps)
					continue;
				float y = w1 * t.A.y + w2 * t.B.y + w3 * t.C.y;
				int i = z * width + x;
				if (y <= heights[i])
					continue;
				heights[i] = y;
				surfaces[i] = t.Surface;
			}
		}
	}
}
