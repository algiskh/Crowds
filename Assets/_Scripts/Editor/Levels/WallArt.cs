using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Graffiti and torn posters on the walls — Tools ▸ Crowds ▸ Level Tools ▸ Apply Wall Art. Puts a "WallArt" child on the
	/// levels of <see cref="Levels"/>: flat cut-out quads over one atlas (Wall_Art.png, make_order_textures.py), one mesh per
	/// stretch of street. The table gives the wall and the wanted place; the picture slides along the wall to the nearest
	/// spot with bare wall behind it and nothing in front (windows, doors, pipes, crates), or is left out with a warning.
	/// Visual only, nothing else on the prefab is touched, safe to re-run; the level builder calls
	/// <see cref="Apply(string)"/> last. See Docs/MainStreetLevelFeature.md ▸ Wall art.
	/// </summary>
	public static class WallArt
	{
		private const string Log = "[WallArt]";
		private const string ChildName = "WallArt";
		private const string Folder = "Assets/_Prefabs/Levels/";
		private const string Atlas = "Assets/Textures/Order/Wall_Art.png";
		private const float Proud = 0.015f;   // off the wall
		private const float Clear = 1.6f;     // nothing may stand this close in front of the picture
		private const float Slide = 4f;       // how far a picture may move from its wanted place
		private const float Chunk = 24f;      // metres of wall per mesh

		// Only the walls that face the camera: +X (reads towards +Z) and +Z (reads towards −X).
		private enum Wall { PX, PZ }

		// Cells of the atlas, 4 × 2: graffiti on the left, posters on the right.
		private enum Art { Arrow = 0, Skull = 1, LostDog = 2, Evacuation = 3, Circle = 4, Crown = 5, LiveTonight = 6, Quarantine = 7 }

		private readonly struct Spot
		{
			public readonly Wall Wall;
			public readonly float Plane, At, Y, Size, Roll;
			public readonly Art Art;

			/// <summary>The same drawing, smaller and low: fits under the barred back windows.</summary>
			public Spot Low() => new(Wall, Plane, At, Art, 1.08f, 1.9f, Roll);

			// plane = x (PX) or z (PZ) of the wall; at = the other coordinate; y = centre above the floor; size = side of the cell.
			public Spot(Wall wall, float plane, float at, Art art, float y, float size, float roll)
			{
				Wall = wall; Plane = plane; At = at; Art = art; Y = y; Size = size; Roll = roll;
			}
		}

		private static Spot Paint(Wall wall, float plane, float at, Art art, float size = 2.5f, float roll = 0f) =>
			new(wall, plane, at, art, 1.75f, size, roll);

		private static Spot Poster(Wall wall, float plane, float at, Art art, float roll = 0f) =>
			new(wall, plane, at, art, 1.7f, 1.5f, roll);

		// On +Z walls the arrow points to −X: the way through the alleys to the crossroads.
		private static readonly Dictionary<string, Spot[]> Levels = new()
		{
			["Level_09_MainStreet"] = new[]
			{
				// Start alley.
				Poster(Wall.PZ, -4f, -7.4f, Art.LiveTonight, 2f),
				Poster(Wall.PZ, -4f, -8.8f, Art.LostDog, -3f),
				Paint(Wall.PZ, -4f, -21.6f, Art.Arrow),
				Poster(Wall.PZ, -4f, -23.8f, Art.Evacuation, 2f),
				Paint(Wall.PX, -22f, 9f, Art.Crown, 2.2f, 4f),
				// Maze.
				Paint(Wall.PX, -38f, -15f, Art.Circle),
				Poster(Wall.PX, -38f, -4.5f, Art.LiveTonight, -2f),
				Poster(Wall.PX, -38f, 1f, Art.LostDog, 3f),
				Poster(Wall.PX, -38f, 2.5f, Art.LiveTonight, -3f),
				Paint(Wall.PZ, 14f, -42f, Art.Skull), // a dead-end pocket
				Paint(Wall.PZ, -26f, -41f, Art.Arrow),
				Poster(Wall.PZ, -26f, -32f, Art.Evacuation, -2f),
				Poster(Wall.PZ, -26f, -48f, Art.Quarantine, 2f),
				Paint(Wall.PZ, -26f, -58f, Art.Crown, 2.2f, -4f),
				Paint(Wall.PX, -62f, -13f, Art.Skull),
				Poster(Wall.PX, -62f, -1f, Art.LostDog, -2f),
				Poster(Wall.PX, -62f, 9f, Art.Quarantine, 3f),
				Paint(Wall.PX, -62f, 18f, Art.Circle, 2.3f),
				// Service alley.
				Paint(Wall.PZ, -26f, -65f, Art.Arrow),
				Poster(Wall.PZ, -26f, -75f, Art.Quarantine, -3f),
				Poster(Wall.PZ, -26f, -76.5f, Art.Quarantine, 2f),
				Paint(Wall.PZ, -26f, -86f, Art.Skull, 2.3f),
				Poster(Wall.PZ, -26f, -98f, Art.LiveTonight, 3f),
				Paint(Wall.PZ, -26f, -105f, Art.Arrow),
				Poster(Wall.PZ, -26f, -116.5f, Art.Evacuation, -2f),
				// Crossroads: the few bare bits between the shop windows.
				Poster(Wall.PX, -138f, 10.9f, Art.Evacuation, 2f),
				Poster(Wall.PX, -138f, 24f, Art.Quarantine, -2f),
				Poster(Wall.PX, -138f, 39f, Art.Quarantine, 3f),
				Poster(Wall.PZ, -10f, -104f, Art.LiveTonight, -2f),
				Poster(Wall.PZ, -10f, -90f, Art.Evacuation, 2f),
			},
			["Level_12_RollCall"] = new[]
			{
				Poster(Wall.PZ, -12f, -13.4f, Art.Evacuation, 2f), // next to the wall of the shot soldiers
				Poster(Wall.PZ, -12f, -28.6f, Art.Quarantine, -3f),
				Paint(Wall.PZ, -12f, -45f, Art.Skull),
				Poster(Wall.PZ, -26f, -60f, Art.LostDog, 3f),
				Poster(Wall.PZ, -26f, -89f, Art.Quarantine, 2f),
				Poster(Wall.PX, -106f, -23f, Art.Evacuation, -2f),
			},
		};

		[MenuItem("Tools/Crowds/Level Tools/Apply Wall Art")]
		public static void ApplyAll()
		{
			foreach (var level in Levels.Keys)
				Apply($"{Folder}{level}.prefab");
			AssetDatabase.SaveAssets();
		}

		/// <summary>Puts the pictures (back) on one level prefab; no-op for levels without a list.</summary>
		internal static void Apply(string prefabPath)
		{
			string level = System.IO.Path.GetFileNameWithoutExtension(prefabPath);
			if (!Levels.TryGetValue(level, out var spots) || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
				return;
			var material = ArtMaterial();
			if (material == null)
				return;
			var root = PrefabUtility.LoadPrefabContents(prefabPath);
			try
			{
				var old = root.transform.Find(ChildName);
				if (old != null)
					Object.DestroyImmediate(old.gameObject);
				var triangles = Triangles(root);
				var taken = new List<(Wall, float, Rect)>();
				var chunks = new SortedDictionary<string, List<(Spot spot, float s)>>(System.StringComparer.Ordinal);
				int placed = 0;
				foreach (var wanted in spots)
				{
					var spot = wanted;
					if (!FindPlace(spot, triangles, taken, out float s) &&
					    (spot.Size < 2f || !FindPlace(spot = wanted.Low(), triangles, taken, out s)))
					{
						Debug.LogWarning($"{Log} {level}: no bare wall for {spot.Art} at {spot.Wall} {spot.Plane} / {spot.At}.");
						continue;
					}
					placed++;
					string key = $"{spot.Wall}_{Mathf.RoundToInt(-spot.Plane)}_{Mathf.FloorToInt(spot.At / Chunk)}";
					if (!chunks.TryGetValue(key, out var list))
						chunks[key] = list = new List<(Spot, float)>();
					list.Add((spot, s));
				}

				var parent = new GameObject(ChildName).transform;
				parent.SetParent(root.transform, false);
				int index = 0;
				foreach (var pair in chunks)
				{
					var go = new GameObject($"Art_{pair.Key}");
					go.transform.SetParent(parent, false);
					go.AddComponent<MeshFilter>().sharedMesh =
						SuburbBuilder.SaveMesh(BuildMesh(pair.Value), $"{Folder}Meshes/{level}_WallArt_{index++}.asset");
					var r = go.AddComponent<MeshRenderer>();
					r.sharedMaterial = material;
					r.shadowCastingMode = ShadowCastingMode.Off;
					r.lightProbeUsage = LightProbeUsage.Off;
					r.reflectionProbeUsage = ReflectionProbeUsage.Off;
					go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				}
				PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
				Debug.Log($"{Log} {level}: {placed} of {spots.Length} pictures, {chunks.Count} meshes.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		// ================================================================== places

		// s = coordinate along the wall (z or x), y = above the floor, d = out of the wall plane.
		private static Vector3 ToWall(Spot spot, Vector3 p) => spot.Wall == Wall.PX
			? new Vector3(p.z, p.y - FloorY, p.x - spot.Plane)
			: new Vector3(p.x, p.y - FloorY, p.z - spot.Plane);

		private static List<Vector3> Triangles(GameObject root)
		{
			var result = new List<Vector3>();
			foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
			{
				var mesh = filter.sharedMesh;
				if (mesh == null || !filter.TryGetComponent<MeshRenderer>(out var r) || !r.enabled)
					continue;
				var m = filter.transform.localToWorldMatrix;
				var verts = System.Array.ConvertAll(mesh.vertices, v => m.MultiplyPoint3x4(v));
				foreach (int i in mesh.triangles)
					result.Add(verts[i]);
			}
			return result;
		}

		private static bool FindPlace(Spot spot, List<Vector3> triangles, List<(Wall, float, Rect)> taken, out float s)
		{
			// The drawing fills about 0.9 of its cell.
			float half = spot.Size * 0.46f;
			float y0 = spot.Y - half, y1 = spot.Y + half;
			var wall = new List<(Vector2 a, Vector2 b, Vector2 c)>();
			var blocks = new List<Rect>();
			foreach (var (w, plane, rect) in taken)
				if (w == spot.Wall && Mathf.Approximately(plane, spot.Plane))
					blocks.Add(rect);
			for (int i = 0; i < triangles.Count; i += 3)
			{
				Vector3 a = ToWall(spot, triangles[i]), b = ToWall(spot, triangles[i + 1]), c = ToWall(spot, triangles[i + 2]);
				Vector3 min = Vector3.Min(a, Vector3.Min(b, c)), max = Vector3.Max(a, Vector3.Max(b, c));
				if (max.z < -0.005f || min.z > Clear || max.y < y0 || min.y > y1 ||
				    max.x < spot.At - Slide - half || min.x > spot.At + Slide + half)
					continue;
				if (max.z < 0.005f && min.z > -0.005f)
					wall.Add((a, b, c));
				else if (max.z > 0.005f)
					blocks.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
			}

			for (float off = 0f; off <= Slide; off += 0.1f)
				foreach (float sign in new[] { 1f, -1f })
				{
					s = spot.At + off * sign;
					if (IsFree(s, half, y0, y1, wall, blocks))
					{
						taken.Add((spot.Wall, spot.Plane, Rect.MinMaxRect(s - half, y0, s + half, y1)));
						return true;
					}
				}
			s = 0f;
			return false;
		}

		private static bool IsFree(float s, float half, float y0, float y1, List<(Vector2 a, Vector2 b, Vector2 c)> wall, List<Rect> blocks)
		{
			foreach (var b in blocks)
				if (b.xMax > s - half && b.xMin < s + half && b.yMax > y0 && b.yMin < y1)
					return false;
			// Bare wall behind the whole picture (no doorway, no corner).
			const int n = 5;
			for (int i = 0; i < n; i++)
				for (int j = 0; j < n; j++)
				{
					var p = new Vector2(Mathf.Lerp(s - half, s + half, i / (n - 1f)), Mathf.Lerp(y0, y1, j / (n - 1f)));
					bool hit = false;
					foreach (var (a, b, c) in wall)
						if (Inside(p, a, b, c)) { hit = true; break; }
					if (!hit)
						return false;
				}
			return true;
		}

		private static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
		{
			float Side(Vector2 u, Vector2 v) => (v.x - u.x) * (p.y - u.y) - (v.y - u.y) * (p.x - u.x);
			float ab = Side(a, b), bc = Side(b, c), ca = Side(c, a);
			const float e = 1e-4f;
			return ab >= -e && bc >= -e && ca >= -e || ab <= e && bc <= e && ca <= e;
		}

		// ================================================================== mesh, material

		private static Mesh BuildMesh(List<(Spot spot, float s)> spots)
		{
			var v = new List<Vector3>();
			var normals = new List<Vector3>();
			var uv = new List<Vector2>();
			var tris = new List<int>();
			foreach (var (spot, s) in spots)
			{
				bool px = spot.Wall == Wall.PX;
				var n = px ? Vector3.right : Vector3.forward;
				var along = px ? Vector3.forward : Vector3.left; // reading direction
				var c = px ? new Vector3(spot.Plane + Proud, FloorY + spot.Y, s) : new Vector3(s, FloorY + spot.Y, spot.Plane + Proud);
				float sin = Mathf.Sin(spot.Roll * Mathf.Deg2Rad), cos = Mathf.Cos(spot.Roll * Mathf.Deg2Rad);
				var right = (along * cos + Vector3.up * sin) * (spot.Size * 0.5f);
				var up = (Vector3.up * cos - along * sin) * (spot.Size * 0.5f);
				float u0 = (int)spot.Art % 4 * 0.25f, v0 = (int)spot.Art < 4 ? 0.5f : 0f;
				int f = v.Count;
				v.AddRange(new[] { c - right - up, c + right - up, c + right + up, c - right + up });
				uv.AddRange(new Vector2[] { new(u0, v0), new(u0 + 0.25f, v0), new(u0 + 0.25f, v0 + 0.5f), new(u0, v0 + 0.5f) });
				normals.AddRange(new[] { n, n, n, n });
				tris.AddRange(new[] { f, f + 2, f + 1, f, f + 3, f + 2 });
			}
			var mesh = new Mesh();
			mesh.SetVertices(v);
			mesh.SetNormals(normals);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(tris, 0);
			mesh.RecalculateBounds();
			return mesh;
		}

		// Cut-out like the stencil ads; mips keep the alpha coverage, so thin drips don't vanish with distance.
		private static Material ArtMaterial()
		{
			var texture = LevelTextures.Load(Atlas);
			if (texture == null)
				return null;
			if (AssetImporter.GetAtPath(Atlas) is TextureImporter { mipMapsPreserveCoverage: false } importer)
			{
				importer.mipMapsPreserveCoverage = true;
				importer.alphaTestReferenceValue = 0.5f;
				importer.SaveAndReimport();
				texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas);
			}
			var m = Mat("Town_WallArt", Color.white, 0f, 0.08f);
			m.SetTexture("_BaseMap", texture);
			m.SetTexture("_MainTex", texture);
			m.SetFloat("_AlphaClip", 1f);
			m.SetFloat("_Cutoff", 0.5f);
			m.EnableKeyword("_ALPHATEST_ON");
			m.SetOverrideTag("RenderType", "TransparentCutout");
			m.renderQueue = (int)RenderQueue.AlphaTest;
			EditorUtility.SetDirty(m);
			return m;
		}
	}
}
