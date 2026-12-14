using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Level Tools ▸ Bake Minimaps — bakes the pixel minimap (<see cref="LevelMinimap"/>) of every finite level prefab
	/// (LevelConfig.SectorMode = Sliding; Infinite Scroll levels are skipped). Safe to re-run; LevelRenderOptimizer
	/// calls it for the levels it optimizes after a rebuild. See Docs/MinimapFeature.md.
	/// <list type="number">
	/// <item>Builds a navmesh from the prefab contents with the gameplay NavMeshSurface settings (render meshes,
	/// layers Default/TransparentFX/IgnoreRaycast/Water/UI, NavMeshModifiers, agent type 0). Gates, breakables, keys,
	/// loot and tutorial arrows are left out, so gates read as open passages (the runtime draws closed ones).</item>
	/// <item>Rasterises the triangles into a grid (<see cref="MetresPerTexel"/>, 4×4 samples per texel); MobOnly
	/// triangles don't count.</item>
	/// <item>Keeps only the floor reachable from LevelRoot.PlayerStart (flood fill, height steps ≤ <see cref="MaxStep"/>),
	/// so wall tops and roofs drop out; carving NavMeshObstacles (vehicles, fridges) are cut out.</item>
	/// <item>Colours: floor = dark violet two-tone checker, every other texel touching the floor = neon cyan outline,
	/// the rest transparent. Saved as an RGBA32 point-filtered texture in <see cref="Folder"/>.</item>
	/// </list>
	/// </summary>
	public static class MinimapBaker
	{
		private const string Log = "[MinimapBaker]";
		private const string LevelFolder = "Assets/_Prefabs/Levels";
		private const string Folder = "Assets/_Prefabs/Levels/Minimaps";

		public const float MetresPerTexel = 1f;
		private const int Samples = 4;           // per texel side
		private const int MinSamples = 2;        // of Samples², to count as floor
		private const int Margin = 2;            // texels around the floor (room for the outline)
		private const float MaxStep = 1.5f;      // max height difference between neighbouring floor texels, m
		private const float ObstacleGrow = 0.1f; // carving obstacles cut a bit wider, m
		private const int MaxSize = 1024;

		// Gameplay NavMeshSurface (SampleScene): layers 0,1,2,4,5, render meshes, default area 0, min region 2.
		internal const int LayerMask = 0b110111;
		private const float MinRegionArea = 2f;

		private static readonly Color32 FloorA = new(0x2A, 0x21, 0x48, 235);
		private static readonly Color32 FloorB = new(0x2F, 0x25, 0x50, 235);
		private static readonly Color32 Wall = new(0x3F, 0xE0, 0xD0, 235);

		[MenuItem("Tools/Crowds/Level Tools/Bake Minimaps")]
		public static void BakeAll() => BakeLevels(onlyMissing: false);

		/// <summary>Only the finite levels that have lost their map (rebuilt without the bake); the others aren't touched.</summary>
		[MenuItem("Tools/Crowds/Level Tools/Bake Missing Minimaps")]
		public static void BakeMissing() => BakeLevels(onlyMissing: true);

		private static void BakeLevels(bool onlyMissing)
		{
			int baked = 0;
			foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { LevelFolder }))
			{
				var path = AssetDatabase.GUIDToAssetPath(guid);
				if (Path.GetDirectoryName(path)?.Replace('\\', '/') != LevelFolder)
					continue; // only the level prefabs themselves, not sub-folders
				if (onlyMissing && AssetDatabase.LoadAssetAtPath<GameObject>(path).TryGetComponent<LevelMinimap>(out var map) && map.Map != null)
					continue;
				if (Bake(path, save: false))
					baked++;
			}
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Done: {baked} level minimaps.");
		}

		/// <summary>For the level builders: re-bakes one freshly rebuilt level prefab (no-op for Infinite Scroll).</summary>
		internal static void Bake(string prefabPath) => Bake(prefabPath, save: true);

		private static bool Bake(string prefabPath, bool save)
		{
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
			var assetRoot = asset != null ? asset.GetComponent<LevelRoot>() : null;
			if (assetRoot == null || assetRoot.LevelConfig == null)
				return false;
			if (assetRoot.LevelConfig.SectorMode != SectorMode.Sliding)
			{
				Debug.Log($"{Log} {asset.name}: {assetRoot.LevelConfig.SectorMode} level — no minimap.");
				return false;
			}

			var root = PrefabUtility.LoadPrefabContents(prefabPath);
			try
			{
				var levelRoot = root.GetComponent<LevelRoot>();
				// Sliding levels may store far sectors switched off: the map needs them all (restored before saving).
				var inactive = new List<GameObject>();
				foreach (var sector in root.GetComponentsInChildren<FloorSector>(true))
				{
					if (sector.gameObject.activeSelf)
						continue;
					inactive.Add(sector.gameObject);
					sector.gameObject.SetActive(true);
				}

				var grid = Rasterise(root, out var origin, out int w, out int h);
				foreach (var go in inactive)
					go.SetActive(false);
				if (grid == null)
				{
					Debug.LogWarning($"{Log} {asset.name}: no navmesh built — skipped.");
					return false;
				}

				var seedWorld = levelRoot.PlayerStart != null ? levelRoot.PlayerStart.position : root.transform.position;
				var seedLocal = root.transform.InverseTransformPoint(seedWorld);
				var reach = Flood(grid, w, h, Mathf.FloorToInt((seedLocal.x - origin.x) / MetresPerTexel),
					Mathf.FloorToInt((seedLocal.z - origin.y) / MetresPerTexel));
				int obstacles = CarveObstacles(root, reach, origin, w, h);

				var texture = SaveTexture(Paint(reach, w, h), w, h, $"{Folder}/{asset.name}_Minimap.asset");
				var component = root.GetComponent<LevelMinimap>();
				if (component == null)
					component = root.AddComponent<LevelMinimap>();
				component.Setup(texture, origin, MetresPerTexel);
				EditorUtility.SetDirty(component);
				PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

				int floor = 0;
				foreach (bool r in reach)
					if (r)
						floor++;
				Debug.Log($"{Log} {asset.name}: {w}×{h} texels, {floor} m² floor, {obstacles} obstacles cut.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			if (save)
				AssetDatabase.SaveAssets();
			return true;
		}

		// ================================================================== navmesh → grid

		private struct Cell
		{
			public int Samples;
			public float Height; // lowest floor height seen in the texel (roofs above floors lose)
		}

		private static Cell[] Rasterise(GameObject root, out Vector2 origin, out int w, out int h)
		{
			origin = default;
			w = h = 0;

			var excluded = new HashSet<Transform>();
			AddRoots<LevelGate>(root, excluded);
			AddRoots<Breakable>(root, excluded);
			AddRoots<LevelKeyPickup>(root, excluded);
			AddRoots<TutorialArrow>(root, excluded);
			AddRoots<MapLoot>(root, excluded);
			AddRoots<Loot>(root, excluded);

			// Sources collected by hand: NavMeshBuilder.CollectSources sees nothing in a prefab-contents preview scene.
			// Same rules as the gameplay NavMeshSurface: render meshes on the layer mask, nearest NavMeshModifier
			// (self, or an ancestor with applyToChildren) may ignore the object or override its area, objects carrying a
			// NavMeshAgent/NavMeshObstacle are skipped.
			var sources = new List<NavMeshBuildSource>();
			foreach (var mf in root.GetComponentsInChildren<MeshFilter>(false))
			{
				var renderer = mf.GetComponent<MeshRenderer>();
				if (mf.sharedMesh == null || renderer == null || !renderer.enabled ||
				    (LayerMask & (1 << mf.gameObject.layer)) == 0 ||
				    mf.GetComponent<NavMeshAgent>() != null || mf.GetComponent<NavMeshObstacle>() != null ||
				    UnderAny(mf.transform, excluded) || !AreaOf(mf.transform, out int area))
					continue;
				sources.Add(new NavMeshBuildSource
				{
					shape = NavMeshBuildSourceShape.Mesh,
					sourceObject = mf.sharedMesh,
					transform = mf.transform.localToWorldMatrix,
					area = area,
					component = mf,
				});
			}
			if (sources.Count == 0)
				return null;

			var bounds = new Bounds();
			bool any = false;
			foreach (var s in sources)
			{
				if (s.component is not MeshFilter mf || mf.sharedMesh == null)
					continue;
				var b = mf.sharedMesh.bounds;
				for (int i = 0; i < 8; i++)
				{
					var corner = s.transform.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
						new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
					if (!any)
						bounds = new Bounds(corner, Vector3.zero);
					else
						bounds.Encapsulate(corner);
					any = true;
				}
			}
			if (!any)
				return null;
			bounds.Expand(2f);

			var settings = NavMesh.GetSettingsByID(0);
			settings.minRegionArea = MinRegionArea;
			var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
			if (data == null)
				return null;
			var instance = NavMesh.AddNavMeshData(data);
			NavMeshTriangulation tri;
			try
			{
				tri = NavMesh.CalculateTriangulation();
			}
			finally
			{
				instance.Remove();
				Object.DestroyImmediate(data);
			}

			int mobOnly = NavMesh.GetAreaFromName("MobOnly");
			var verts = new Vector3[tri.vertices.Length];
			bool[] use = new bool[tri.vertices.Length];
			for (int i = 0; i < verts.Length; i++)
			{
				use[i] = bounds.Contains(tri.vertices[i]); // drop any other navmesh loaded in the Editor
				verts[i] = root.transform.InverseTransformPoint(tri.vertices[i]);
			}

			float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
			for (int t = 0; t < tri.areas.Length; t++)
			{
				if (!UseTriangle(tri, t, use, mobOnly))
					continue;
				for (int k = 0; k < 3; k++)
				{
					var v = verts[tri.indices[t * 3 + k]];
					x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x);
					z0 = Mathf.Min(z0, v.z); z1 = Mathf.Max(z1, v.z);
				}
			}
			if (x0 > x1)
				return null;

			origin = new Vector2(Mathf.Floor(x0 / MetresPerTexel - Margin) * MetresPerTexel,
				Mathf.Floor(z0 / MetresPerTexel - Margin) * MetresPerTexel);
			w = Mathf.Min(MaxSize, Mathf.CeilToInt((x1 - origin.x) / MetresPerTexel) + Margin);
			h = Mathf.Min(MaxSize, Mathf.CeilToInt((z1 - origin.y) / MetresPerTexel) + Margin);
			var grid = new Cell[w * h];
			for (int i = 0; i < grid.Length; i++)
				grid[i].Height = float.MaxValue;

			float step = MetresPerTexel / Samples;
			for (int t = 0; t < tri.areas.Length; t++)
			{
				if (!UseTriangle(tri, t, use, mobOnly))
					continue;
				var a = verts[tri.indices[t * 3]];
				var b = verts[tri.indices[t * 3 + 1]];
				var c = verts[tri.indices[t * 3 + 2]];
				float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
				if (Mathf.Abs(area) < 1e-6f)
					continue;
				int sx0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - origin.x) / step));
				int sx1 = Mathf.Min(w * Samples - 1, Mathf.CeilToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - origin.x) / step));
				int sz0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - origin.y) / step));
				int sz1 = Mathf.Min(h * Samples - 1, Mathf.CeilToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - origin.y) / step));
				for (int sz = sz0; sz <= sz1; sz++)
				{
					float z = origin.y + (sz + 0.5f) * step;
					for (int sx = sx0; sx <= sx1; sx++)
					{
						float x = origin.x + (sx + 0.5f) * step;
						// Barycentric (sign-agnostic: either winding).
						float u = ((b.x - x) * (c.z - z) - (c.x - x) * (b.z - z)) / area;
						float v = ((c.x - x) * (a.z - z) - (a.x - x) * (c.z - z)) / area;
						float k = 1f - u - v;
						if (u < 0f || v < 0f || k < 0f)
							continue;
						ref var cell = ref grid[sz / Samples * w + sx / Samples];
						cell.Samples++;
						cell.Height = Mathf.Min(cell.Height, u * a.y + v * b.y + k * c.y);
					}
				}
			}
			return grid;
		}

		private static bool UseTriangle(NavMeshTriangulation tri, int t, bool[] use, int mobOnly) =>
			tri.areas[t] != mobOnly && use[tri.indices[t * 3]] && use[tri.indices[t * 3 + 1]] && use[tri.indices[t * 3 + 2]];

		/// <summary>Area of a source per its nearest applicable NavMeshModifier; false = ignored from the build.</summary>
		internal static bool AreaOf(Transform t, out int area)
		{
			area = 0;
			for (var p = t; p != null; p = p.parent)
			{
				var m = p.GetComponent<NavMeshModifier>();
				if (m == null || !m.enabled || !m.AffectsAgentType(0) || (p != t && !m.applyToChildren))
					continue;
				if (m.ignoreFromBuild)
					return false;
				if (m.overrideArea)
					area = m.area;
				return true;
			}
			return true;
		}

		internal static void AddRoots<T>(GameObject root, HashSet<Transform> into) where T : Component
		{
			foreach (var c in root.GetComponentsInChildren<T>(true))
				into.Add(c.transform);
		}

		internal static bool UnderAny(Transform t, HashSet<Transform> roots)
		{
			for (; t != null; t = t.parent)
				if (roots.Contains(t))
					return true;
			return false;
		}

		// ================================================================== reachability

		private static bool[] Flood(Cell[] grid, int w, int h, int sx, int sz)
		{
			bool Floor(int i) => grid[i].Samples >= MinSamples;

			var reach = new bool[w * h];
			// Seed: the PlayerStart texel, or the nearest floor texel; else the largest floor region.
			int seed = -1;
			for (int r = 0; r <= 6 && seed < 0; r++)
			for (int dz = -r; dz <= r && seed < 0; dz++)
			for (int dx = -r; dx <= r && seed < 0; dx++)
			{
				int x = sx + dx, z = sz + dz;
				if (x >= 0 && z >= 0 && x < w && z < h && Floor(z * w + x))
					seed = z * w + x;
			}

			if (seed >= 0)
			{
				Fill(seed, reach);
				return reach;
			}

			Debug.LogWarning($"{Log} PlayerStart is off the navmesh — using the largest floor region.");
			var best = new bool[w * h];
			int bestCount = 0;
			var seen = new bool[w * h];
			for (int i = 0; i < grid.Length; i++)
			{
				if (!Floor(i) || seen[i])
					continue;
				var region = new bool[w * h];
				int count = Fill(i, region);
				for (int j = 0; j < region.Length; j++)
					seen[j] |= region[j];
				if (count > bestCount)
				{
					bestCount = count;
					best = region;
				}
			}
			return best;

			int Fill(int start, bool[] into)
			{
				int count = 0;
				var stack = new Stack<int>();
				stack.Push(start);
				into[start] = true;
				while (stack.Count > 0)
				{
					int i = stack.Pop();
					count++;
					int x = i % w, z = i / w;
					for (int dz = -1; dz <= 1; dz++)
					for (int dx = -1; dx <= 1; dx++)
					{
						int nx = x + dx, nz = z + dz;
						if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= w || nz >= h)
							continue;
						int n = nz * w + nx;
						if (into[n] || !Floor(n) || Mathf.Abs(grid[n].Height - grid[i].Height) > MaxStep)
							continue;
						into[n] = true;
						stack.Push(n);
					}
				}
				return count;
			}
		}

		/// <summary>Solid carving obstacles (vehicles, fridges; not gates or breakables) leave a hole in the floor.</summary>
		private static int CarveObstacles(GameObject root, bool[] reach, Vector2 origin, int w, int h)
		{
			int count = 0;
			foreach (var o in root.GetComponentsInChildren<NavMeshObstacle>(true))
			{
				if (!o.carving || o.GetComponentInParent<LevelGate>(true) != null || o.GetComponentInParent<TunnelCollapse>(true) != null || o.GetComponentInParent<Breakable>(true) != null)
					continue;
				count++;
				var toLocal = root.transform.worldToLocalMatrix * o.transform.localToWorldMatrix;
				// Footprint as a local-space ellipse/box test: map each texel centre into the obstacle's frame.
				var toObstacle = toLocal.inverse;
				var corners = new Vector3[4];
				var half = o.shape == NavMeshObstacleShape.Box
					? o.size * 0.5f
					: new Vector3(o.radius, 0f, o.radius);
				for (int i = 0; i < 4; i++)
					corners[i] = toLocal.MultiplyPoint3x4(o.center + new Vector3(i % 2 == 0 ? -half.x : half.x, 0f,
						i < 2 ? -half.z : half.z));
				float x0 = Mathf.Min(Mathf.Min(corners[0].x, corners[1].x), Mathf.Min(corners[2].x, corners[3].x));
				float x1 = Mathf.Max(Mathf.Max(corners[0].x, corners[1].x), Mathf.Max(corners[2].x, corners[3].x));
				float z0 = Mathf.Min(Mathf.Min(corners[0].z, corners[1].z), Mathf.Min(corners[2].z, corners[3].z));
				float z1 = Mathf.Max(Mathf.Max(corners[0].z, corners[1].z), Mathf.Max(corners[2].z, corners[3].z));
				var scale = o.transform.lossyScale;
				float growX = ObstacleGrow / Mathf.Max(0.01f, Mathf.Abs(scale.x));
				float growZ = ObstacleGrow / Mathf.Max(0.01f, Mathf.Abs(scale.z));

				int tx0 = Mathf.Max(0, Mathf.FloorToInt((x0 - origin.x) / MetresPerTexel) - 1);
				int tx1 = Mathf.Min(w - 1, Mathf.CeilToInt((x1 - origin.x) / MetresPerTexel) + 1);
				int tz0 = Mathf.Max(0, Mathf.FloorToInt((z0 - origin.y) / MetresPerTexel) - 1);
				int tz1 = Mathf.Min(h - 1, Mathf.CeilToInt((z1 - origin.y) / MetresPerTexel) + 1);
				for (int z = tz0; z <= tz1; z++)
				for (int x = tx0; x <= tx1; x++)
				{
					var p = toObstacle.MultiplyPoint3x4(new Vector3(origin.x + (x + 0.5f) * MetresPerTexel, 0f,
						origin.y + (z + 0.5f) * MetresPerTexel)) - o.center;
					bool inside = o.shape == NavMeshObstacleShape.Box
						? Mathf.Abs(p.x) <= half.x + growX && Mathf.Abs(p.z) <= half.z + growZ
						: p.x * p.x + p.z * p.z <= (half.x + growX) * (half.x + growX);
					if (inside)
						reach[z * w + x] = false;
				}
			}
			return count;
		}

		// ================================================================== texture

		private static Color32[] Paint(bool[] reach, int w, int h)
		{
			var pixels = new Color32[w * h];
			for (int z = 0; z < h; z++)
			for (int x = 0; x < w; x++)
			{
				int i = z * w + x;
				if (reach[i])
				{
					pixels[i] = ((x + z) & 1) == 0 ? FloorA : FloorB;
					continue;
				}
				bool edge = false;
				for (int dz = -1; dz <= 1 && !edge; dz++)
				for (int dx = -1; dx <= 1 && !edge; dx++)
				{
					int nx = x + dx, nz = z + dz;
					edge = nx >= 0 && nz >= 0 && nx < w && nz < h && reach[nz * w + nx];
				}
				pixels[i] = edge ? Wall : new Color32(0, 0, 0, 0);
			}
			return pixels;
		}

		private static Texture2D SaveTexture(Color32[] pixels, int w, int h, string path)
		{
			if (!AssetDatabase.IsValidFolder(Folder))
				AssetDatabase.CreateFolder(LevelFolder, Path.GetFileName(Folder));
			var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
			bool created = tex == null;
			if (created)
				tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = Path.GetFileNameWithoutExtension(path) };
			else
				tex.Reinitialize(w, h, TextureFormat.RGBA32, false);
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Point;
			tex.SetPixels32(pixels);
			tex.Apply(false, false);
			if (created)
				AssetDatabase.CreateAsset(tex, path);
			else
				EditorUtility.SetDirty(tex);
			return tex;
		}
	}
}
