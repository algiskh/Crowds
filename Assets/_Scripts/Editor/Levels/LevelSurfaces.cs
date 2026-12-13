using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Level surfaces — Tools ▸ Crowds ▸ Level Tools ▸ Apply Level Surfaces. Safe to re-run; the level builders call it after a
	/// rebuild. See Docs/LevelSurfacesFeature.md.
	/// <list type="bullet">
	/// <item>Textures (Assets/Textures, made from the photos in Assets/REFs by ArtSource/make_level_textures.py):
	/// asphalt on the parking floors (Dinery lot, Cold Storage underground parking), concrete on the walls, white
	/// tiles on the floors of the closed levels, broken tiles on the floor and walls of the rooms with sewer hatches
	/// (toxic spawns). Every textured material uses world UVs (_CROWDS_WORLD_UV in Crowds/Lit See-Through), so the
	/// stretched primitive walls keep a metric scale.</item>
	/// <item>Toxic rooms: the floor mesh is split in two submeshes (white / broken tiles) by rect; walls whose
	/// footprint lies in the room get the broken tiles.</item>
	/// <item>Void (closed levels): a baked top-down mask of the platforms (<see cref="LevelVoidMask"/>) fades every
	/// see-through surface outside them to a near-black, and an unlit plane of the same colour under the level fills
	/// the empty background.</item>
	/// </list>
	/// </summary>
	public static class LevelSurfaces
	{
		private const string Log = "[LevelSurfaces]";
		private const string MaskFolder = "Assets/_Prefabs/Levels/Meshes";
		private const string WorldUvKeyword = "_CROWDS_WORLD_UV";
		private const string VoidPlaneName = "VoidPlane";

		// Void mask: fully visible up to InnerMargin from a platform (covers the 0.8 m walls on the boundary lines),
		// fading to the void colour over FadeLength. Texels per metre; the mask reaches MaskMargin past the platforms.
		private const float InnerMargin = 0.55f, FadeLength = 1.8f, TexelsPerMetre = 2f, MaskMargin = 6f;
		private const float VoidPlaneDrop = 0.6f, VoidPlaneMargin = 80f;
		internal static readonly Color VoidColor = new(0.02f, 0.02f, 0.025f, 1f);

		internal const string TutorialPath = "Assets/_Prefabs/Levels/Level_00_Tutorial.prefab";
		internal const string Tutorial2Path = "Assets/_Prefabs/Levels/Level_00b_Tutorial2.prefab";
		internal const string KeyPath = "Assets/_Prefabs/Levels/Level_02_Key.prefab";
		internal const string MallPath = "Assets/_Prefabs/Levels/Level_07_Mall.prefab";
		internal const string ColdStoragePath = "Assets/_Prefabs/Levels/Level_08_ColdStorage.prefab";

		private enum FloorKind { Keep, Tile, StoreTile }

		private sealed class Spec
		{
			public string Path;
			public FloorKind Floor;
			public Rect[] ToxicRooms = System.Array.Empty<Rect>();
			public bool Void;
		}

		private static Rect R(float x0, float x1, float z0, float z1) => new(x0, z0, x1 - x0, z1 - z0);

		private static readonly Spec[] Levels =
		{
			// Road tunnel: its own asphalt and tiled walls stay.
			new() { Path = TunnelLevelBuilder.PrefabPath, Floor = FloorKind.Keep, Void = true },
			// Tutorial: the toxic lane between the two collapsed blocks (hazard bands at its ends).
			new() { Path = TutorialPath, Floor = FloorKind.Tile, ToxicRooms = new[] { R(-76.6f, -65.4f, -5f, 5f) }, Void = true },
			// Key: P2, the long hall with the six hatches.
			// Tutorial 2: broken tiles in the toxic-zombie room R3.
			new() { Path = Tutorial2Path, Floor = FloorKind.Tile, ToxicRooms = new[] { R(-120f, -84f, -5f, 5f) }, Void = true },
			new() { Path = KeyPath, Floor = FloorKind.Tile, ToxicRooms = new[] { R(-30f, 14f, -12f, 12f) }, Void = true },
			new() { Path = MallPath, Floor = FloorKind.StoreTile, Void = true },
			// Cold Storage: P4, the service corridor with the hatches. P6 parking: asphalt via Cold_ParkingFloor.
			new() { Path = ColdStoragePath, Floor = FloorKind.Tile, ToxicRooms = new[] { R(-160f, -116f, 3f, 15f) }, Void = true },
		};

		private static Material _floorTile, _floorTileStore, _tileBroken, _void, _wall;

		// ================================================================== menu

		[MenuItem("Tools/Crowds/Level Tools/Apply Level Surfaces")]
		public static void ApplyAll()
		{
			ApplyMaterials();
			foreach (var spec in Levels)
				ApplyLevel(spec, save: false);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Done: textured materials + {Levels.Length} closed levels.");
		}

		/// <summary>
		/// Batch mode: <c>-executeMethod Crowds.EditorTools.LevelSurfaces.ApplyFromCommandLine -surfaceLevel &lt;prefab&gt;</c>
		/// (repeatable) — re-applies the surfaces to just those level prefabs.
		/// </summary>
		public static void ApplyFromCommandLine()
		{
			var args = System.Environment.GetCommandLineArgs();
			for (int i = 0; i + 1 < args.Length; i++)
				if (args[i] == "-surfaceLevel")
					ApplyLevel(args[i + 1]);
			AssetDatabase.SaveAssets();
		}

		/// <summary>For the level builders: re-applies the surfaces to one freshly rebuilt level prefab.</summary>
		internal static void ApplyLevel(string prefabPath)
		{
			ApplyMaterials();
			foreach (var spec in Levels)
				if (spec.Path == prefabPath)
					ApplyLevel(spec, save: true);
			if (System.Array.IndexOf(LevelRenderOptimizer.LevelPaths, prefabPath) >= 0)
				LevelRenderOptimizer.Optimize(prefabPath); // after the surfaces: shadows + static merge
		}

		// ================================================================== materials

		/// <summary>Creates / updates every textured material (shared assets: no prefab changes needed).</summary>
		internal static void ApplyMaterials()
		{
			EnsureFolder(MaterialFolder);

			// Floors of the closed levels: 0.5 m white tiles (8 per texture → 4 m), a bit darker than the photo so
			// blood, loot and mobs keep their contrast.
			_floorTile = Mat("Surface_FloorTile", new Color(0.62f, 0.62f, 0.6f), 0f, 0.3f);
			Tex(_floorTile, LevelTextures.TileWhite, new Color(0.62f, 0.62f, 0.6f), 4f);
			// Store floor (Mall): 0.6 m tiles, slightly polished.
			_floorTileStore = Mat("Surface_FloorTileStore", new Color(0.66f, 0.66f, 0.64f), 0f, 0.45f);
			Tex(_floorTileStore, LevelTextures.TileWhite, new Color(0.66f, 0.66f, 0.64f), 4.8f);
			// Rooms with sewer hatches: broken glazed tiles (colour texture), floor and walls.
			_tileBroken = Mat("Surface_TileBroken", new Color(0.55f, 0.53f, 0.48f), 0f, 0.15f);
			Tex(_tileBroken, LevelTextures.TileBroken, new Color(0.55f, 0.55f, 0.55f), 4f);

			// Concrete walls (Key, Tutorial, Cold Storage) and concrete props.
			_wall = Mat("Level_Wall", new Color(0.46f, 0.45f, 0.42f), 0f, 0.15f);
			Tex(_wall, LevelTextures.Concrete, new Color(0.46f, 0.45f, 0.42f), 3f);
			Tex(Mat("Level_WallCap", new Color(0.30f, 0.30f, 0.29f), 0f, 0.2f), LevelTextures.Concrete,
				new Color(0.30f, 0.30f, 0.29f), 3f);
			Tex(Mat("Cold_Concrete", new Color(0.56f, 0.56f, 0.54f), 0f, 0.15f), LevelTextures.Concrete,
				new Color(0.56f, 0.56f, 0.54f), 3f);
			Tex(Mat("Diner_Concrete", new Color(0.62f, 0.61f, 0.58f), 0f, 0.12f), LevelTextures.Concrete,
				new Color(0.62f, 0.61f, 0.58f), 3f);

			// Parking floors: asphalt.
			Tex(Mat("Diner_Asphalt", new Color(0.2f, 0.2f, 0.21f), 0f, 0.12f), LevelTextures.Asphalt,
				new Color(0.2f, 0.2f, 0.21f), 3f);
			Tex(Mat("Diner_AsphaltPatch", new Color(0.14f, 0.14f, 0.15f), 0f, 0.18f), LevelTextures.Asphalt,
				new Color(0.14f, 0.14f, 0.15f), 2.5f);
			Tex(Mat("Cold_ParkingFloor", new Color(0.30f, 0.31f, 0.32f), 0f, 0.3f), LevelTextures.Asphalt,
				new Color(0.30f, 0.31f, 0.32f), 3f);

			ApplyGrass();
			ApplyStreet();
			_void = VoidMaterial();
			AssetDatabase.SaveAssets();
		}

		// Every lawn / verge / field material and its average colour (the colour its builder gives it).
		private static readonly (string path, Color average)[] GrassMaterials =
		{
			("Assets/_Materials/Suburb/Suburb_Grass.mat", new Color(0.34f, 0.56f, 0.25f)),
			("Assets/_Materials/Suburb/Suburb_GrassAlt.mat", new Color(0.30f, 0.51f, 0.22f)),
			("Assets/_Materials/Level/Diner_Grass.mat", new Color(0.22f, 0.36f, 0.16f)),
			("Assets/_Materials/Level/Ball_Grass.mat", new Color(0.24f, 0.5f, 0.2f)),
			("Assets/_Materials/Level/Ball_GrassAlt.mat", new Color(0.3f, 0.58f, 0.24f)),
		};

		/// <summary>
		/// Grass texture (LevelTextures.Grass, 256) on every grass material, 3 m per tile, world UVs — tinted so each
		/// keeps its colour. Called by ApplyMaterials and SuburbBuilder (which resets the suburb colours on every run).
		/// </summary>
		internal static void ApplyGrass()
		{
			foreach (var (path, average) in GrassMaterials)
			{
				var m = AssetDatabase.LoadAssetAtPath<Material>(path);
				if (m == null)
				{
					Debug.LogWarning($"{Log} {path} not found — no grass texture.");
					continue;
				}
				Tex(m, LevelTextures.Grass, average, 3f);
			}
			AssetDatabase.SaveAssets();
		}

		// Outdoor (suburb / ballpark / diner) materials that stayed flat colour: texture, average colour (= the colour
		// their builder gives them — the builders reset it on every run), metres per tile. World UVs.
		private static readonly (string path, string texture, Color average, float metres)[] StreetMaterials =
		{
			("Assets/_Materials/Suburb/Suburb_Asphalt.mat", LevelTextures.Asphalt, new Color(0.2f, 0.2f, 0.22f), 3f),
			("Assets/_Materials/Suburb/Suburb_Sidewalk.mat", LevelTextures.Concrete, new Color(0.73f, 0.72f, 0.69f), 2f),
			("Assets/_Materials/Suburb/Suburb_Curb.mat", LevelTextures.Concrete, new Color(0.82f, 0.82f, 0.8f), 1.5f),
			("Assets/_Materials/Suburb/Suburb_Driveway.mat", LevelTextures.Concrete, new Color(0.66f, 0.65f, 0.62f), 2.5f),
			("Assets/_Materials/Suburb/Suburb_PoolCoping.mat", LevelTextures.Concrete, new Color(0.9f, 0.9f, 0.86f), 1.5f),
			("Assets/_Materials/Suburb/Suburb_Gravel.mat", LevelTextures.Asphalt, new Color(0.56f, 0.54f, 0.5f), 1.2f),
			("Assets/_Materials/Suburb/Suburb_Soil.mat", LevelTextures.Concrete, new Color(0.3f, 0.24f, 0.18f), 2f),
			("Assets/_Materials/Suburb/Suburb_Brick.mat", LevelTextures.BrickRed, new Color(0.56f, 0.26f, 0.19f), 2f),
			("Assets/_Materials/Suburb/Suburb_FenceWood.mat", LevelTextures.WoodPaintedWhite, new Color(0.58f, 0.42f, 0.29f), 1.5f),
			("Assets/_Materials/Suburb/Suburb_FenceWoodDark.mat", LevelTextures.WoodPaintedWhite, new Color(0.43f, 0.31f, 0.21f), 1.5f),
			("Assets/_Materials/Suburb/Suburb_PorchWood.mat", LevelTextures.WoodPaintedWhite, new Color(0.55f, 0.45f, 0.35f), 1.5f),
			("Assets/_Materials/Suburb/Suburb_ShedRed.mat", LevelTextures.MetalCorrugated, new Color(0.55f, 0.16f, 0.13f), 1.5f),
			("Assets/_Materials/Suburb/Suburb_Hedge.mat", LevelTextures.Hedge, new Color(0.15f, 0.33f, 0.13f), 1.2f),
			("Assets/_Materials/Suburb/Suburb_HedgeTop.mat", LevelTextures.Hedge, new Color(0.22f, 0.43f, 0.17f), 1.2f),
			("Assets/_Materials/Suburb/Suburb_Bark.mat", LevelTextures.Bark, new Color(0.32f, 0.22f, 0.15f), 1.4f),
			("Assets/_Materials/Level/Ball_Dirt.mat", LevelTextures.Concrete, new Color(0.66f, 0.44f, 0.28f), 2f),
			("Assets/_Materials/Level/Ball_WarningTrack.mat", LevelTextures.Asphalt, new Color(0.5f, 0.33f, 0.22f), 1.5f),
			("Assets/_Materials/Level/Ball_Concrete.mat", LevelTextures.Concrete, new Color(0.55f, 0.55f, 0.53f), 3f),
			("Assets/_Materials/Level/Diner_Curb.mat", LevelTextures.Concrete, new Color(0.74f, 0.73f, 0.69f), 1.5f),
		};

		/// <summary>
		/// Textures for the outdoor street materials (StreetMaterials), tinted to keep their colours. Called by
		/// ApplyMaterials, SuburbBuilder and BaseballLevelBuilder (which reset those colours on every run).
		/// </summary>
		internal static void ApplyStreet()
		{
			foreach (var (path, texture, average, metres) in StreetMaterials)
			{
				var m = AssetDatabase.LoadAssetAtPath<Material>(path);
				if (m == null)
				{
					Debug.LogWarning($"{Log} {path} not found — not textured.");
					continue;
				}
				Tex(m, texture, average, metres);
			}
			AssetDatabase.SaveAssets();
		}

		/// <summary>Batch mode: <c>-executeMethod Crowds.EditorTools.LevelSurfaces.ApplyGrassFromCommandLine</c>.</summary>
		public static void ApplyGrassFromCommandLine() => ApplyGrass();

		/// <summary>Texture tinted to keep <paramref name="average"/>, world UVs, <paramref name="metresPerTile"/>.</summary>
		internal static void Tex(Material m, string texture, Color average, float metresPerTile)
		{
			LevelTextures.Apply(m, texture, LevelTextures.TintFor(texture, average), 1f / metresPerTile);
			if (m.shader.keywordSpace.FindKeyword(WorldUvKeyword).isValid)
				m.EnableKeyword(WorldUvKeyword);
			else
				Debug.LogWarning($"{Log} {m.name}: shader {m.shader.name} has no {WorldUvKeyword} — mesh UVs are used.");
			EditorUtility.SetDirty(m);
		}

		private static Material VoidMaterial()
		{
			string path = $"{MaterialFolder}/Level_Void.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Level_Void" };
				AssetDatabase.CreateAsset(m, path);
			}
			m.SetColor("_BaseColor", VoidColor);
			m.SetColor("_Color", VoidColor);
			m.enableInstancing = true;
			EditorUtility.SetDirty(m);
			return m;
		}

		// ================================================================== levels

		private static void ApplyLevel(Spec spec, bool save)
		{
			if (AssetDatabase.LoadAssetAtPath<GameObject>(spec.Path) == null)
			{
				Debug.LogWarning($"{Log} {spec.Path} not found — skipped (build the level first).");
				return;
			}
			var root = PrefabUtility.LoadPrefabContents(spec.Path);
			try
			{
				var floor = FindFloor(root);
				if (floor == null)
				{
					Debug.LogWarning($"{Log} {spec.Path}: no FloorSector/MeshFilter — skipped.");
					return;
				}
				var platforms = TopRects(floor.sharedMesh);
				var baseMat = spec.Floor switch
				{
					FloorKind.Tile => _floorTile,
					FloorKind.StoreTile => _floorTileStore,
					_ => floor.GetComponent<MeshRenderer>().sharedMaterial,
				};
				SplitFloor(floor, platforms, spec.ToxicRooms, baseMat, _tileBroken);
				int walls = RetileWalls(root, spec.ToxicRooms, platforms);

				if (spec.Void)
					BuildVoid(root, platforms, Path.GetFileNameWithoutExtension(spec.Path));

				PrefabUtility.SaveAsPrefabAsset(root, spec.Path);
				Debug.Log($"{Log} {Path.GetFileName(spec.Path)}: {platforms.Count} floor rects, " +
				          $"{spec.ToxicRooms.Length} toxic rooms ({walls} walls retiled), void {(spec.Void ? "on" : "off")}.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			if (save)
				AssetDatabase.SaveAssets();
		}

		private static MeshFilter FindFloor(GameObject root)
		{
			var sector = root.GetComponentInChildren<FloorSector>(true);
			if (sector == null)
				return null;
			foreach (var mf in sector.GetComponentsInChildren<MeshFilter>(true))
				if (mf.name == "FloorMesh" && mf.sharedMesh != null)
					return mf;
			return null;
		}

		/// <summary>XZ rects of the up-facing quads of a floor mesh (KeyLevelBuilder.BuildFloorMesh layout: 4 verts,
		/// 2 triangles per quad).</summary>
		private static List<Rect> TopRects(Mesh mesh)
		{
			var verts = mesh.vertices;
			var normals = mesh.normals;
			var rects = new List<Rect>();
			for (int s = 0; s < mesh.subMeshCount; s++)
			{
				var tris = mesh.GetTriangles(s);
				for (int i = 0; i + 5 < tris.Length; i += 6)
				{
					if (normals[tris[i]].y < 0.9f)
						continue;
					float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
					for (int k = 0; k < 6; k++)
					{
						var v = verts[tris[i + k]];
						x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x);
						z0 = Mathf.Min(z0, v.z); z1 = Mathf.Max(z1, v.z);
					}
					rects.Add(new Rect(x0, z0, x1 - x0, z1 - z0));
				}
			}
			return rects;
		}

		// ------------------------------------------------------------------ floor split

		/// <summary>
		/// Rewrites the floor mesh in place: the skirts stay, the top quads are cut by the toxic rooms into submesh 0
		/// (base floor) and submesh 1 (broken tiles). UV = world XZ in metres, like BuildFloorMesh.
		/// </summary>
		private static void SplitFloor(MeshFilter floor, List<Rect> platforms, Rect[] toxic, Material baseMat, Material toxicMat)
		{
			var mesh = floor.sharedMesh;
			var srcVerts = mesh.vertices;
			var srcNormals = mesh.normals;
			var srcUvs = mesh.uv;
			float y = FloorY;

			var verts = new List<Vector3>();
			var normals = new List<Vector3>();
			var uvs = new List<Vector2>();
			var baseTris = new List<int>();
			var toxicTris = new List<int>();

			// Skirts (every non-up triangle), copied as they are.
			for (int s = 0; s < mesh.subMeshCount; s++)
			{
				var tris = mesh.GetTriangles(s);
				for (int i = 0; i + 2 < tris.Length; i += 3)
				{
					if (srcNormals[tris[i]].y >= 0.9f)
					{
						y = srcVerts[tris[i]].y;
						continue;
					}
					for (int k = 0; k < 3; k++)
					{
						int src = tris[i + k];
						baseTris.Add(verts.Count);
						verts.Add(srcVerts[src]);
						normals.Add(srcNormals[src]);
						uvs.Add(srcUvs.Length == srcVerts.Length ? srcUvs[src] : Vector2.zero);
					}
				}
			}

			void Top(Rect r, List<int> into)
			{
				int i = verts.Count;
				verts.Add(new Vector3(r.xMin, y, r.yMin));
				verts.Add(new Vector3(r.xMin, y, r.yMax));
				verts.Add(new Vector3(r.xMax, y, r.yMax));
				verts.Add(new Vector3(r.xMax, y, r.yMin));
				uvs.Add(new Vector2(r.xMin, r.yMin));
				uvs.Add(new Vector2(r.xMin, r.yMax));
				uvs.Add(new Vector2(r.xMax, r.yMax));
				uvs.Add(new Vector2(r.xMax, r.yMin));
				for (int k = 0; k < 4; k++) normals.Add(Vector3.up);
				into.Add(i); into.Add(i + 1); into.Add(i + 2);
				into.Add(i); into.Add(i + 2); into.Add(i + 3);
			}

			foreach (var p in platforms)
			{
				var outside = new List<Rect> { p };
				foreach (var t in toxic)
				{
					var next = new List<Rect>();
					foreach (var piece in outside)
					{
						if (Intersect(piece, t, out var inside))
							Top(inside, toxicTris);
						Subtract(piece, t, next);
					}
					outside = next;
				}
				foreach (var piece in outside)
					Top(piece, baseTris);
			}

			bool hasToxic = toxicTris.Count > 0;
			mesh.Clear();
			mesh.SetVertices(verts);
			mesh.SetNormals(normals);
			mesh.SetUVs(0, uvs);
			mesh.subMeshCount = hasToxic ? 2 : 1;
			mesh.SetTriangles(baseTris, 0);
			if (hasToxic)
				mesh.SetTriangles(toxicTris, 1);
			mesh.RecalculateBounds();
			mesh.RecalculateTangents();
			EditorUtility.SetDirty(mesh);

			var renderer = floor.GetComponent<MeshRenderer>();
			renderer.sharedMaterials = hasToxic ? new[] { baseMat, toxicMat } : new[] { baseMat };
		}

		private static bool Intersect(Rect a, Rect b, out Rect r)
		{
			float x0 = Mathf.Max(a.xMin, b.xMin), x1 = Mathf.Min(a.xMax, b.xMax);
			float z0 = Mathf.Max(a.yMin, b.yMin), z1 = Mathf.Min(a.yMax, b.yMax);
			r = new Rect(x0, z0, x1 - x0, z1 - z0);
			return x1 - x0 > 0.01f && z1 - z0 > 0.01f;
		}

		/// <summary>a − b as up to 4 rects (full-height strips left/right, then bottom/top between them).</summary>
		private static void Subtract(Rect a, Rect b, List<Rect> into)
		{
			if (!Intersect(a, b, out var i))
			{
				into.Add(a);
				return;
			}
			void Add(float x0, float x1, float z0, float z1)
			{
				if (x1 - x0 > 0.01f && z1 - z0 > 0.01f)
					into.Add(new Rect(x0, z0, x1 - x0, z1 - z0));
			}
			Add(a.xMin, i.xMin, a.yMin, a.yMax);
			Add(i.xMax, a.xMax, a.yMin, a.yMax);
			Add(i.xMin, i.xMax, a.yMin, i.yMin);
			Add(i.xMin, i.xMax, i.yMax, a.yMax);
		}

		// ------------------------------------------------------------------ toxic walls

		/// <summary>
		/// Concrete walls standing (≥ 75 % of their footprint) inside a toxic room get the broken tiles — unless one of
		/// their long faces looks onto a regular platform: a cross wall between a toxic room and its neighbour (e.g. Cold
		/// Storage P3|P4 beside the gate) stays concrete, it is seen from the clean side too.
		/// </summary>
		private static int RetileWalls(GameObject root, Rect[] toxic, List<Rect> platforms)
		{
			bool InToxic(Vector2 p)
			{
				foreach (var t in toxic)
					if (t.Contains(p))
						return true;
				return false;
			}
			bool OnCleanPlatform(Vector2 p)
			{
				if (InToxic(p))
					return false;
				foreach (var r in platforms)
					if (r.Contains(p))
						return true;
				return false;
			}
			bool FacesCleanPlatform(Bounds b)
			{
				const float probe = 0.3f;
				var c = new Vector2(b.center.x, b.center.z);
				return b.size.x < b.size.z
					? OnCleanPlatform(new Vector2(b.min.x - probe, c.y)) || OnCleanPlatform(new Vector2(b.max.x + probe, c.y))
					: OnCleanPlatform(new Vector2(c.x, b.min.z - probe)) || OnCleanPlatform(new Vector2(c.x, b.max.z + probe));
			}

			int count = 0;
			foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
			{
				var mat = r.sharedMaterial;
				if (mat != _wall && mat != _tileBroken)
					continue;
				var b = r.bounds;
				float area = Mathf.Max(b.size.x * b.size.z, 1e-4f);
				float inside = 0f;
				foreach (var t in toxic)
				{
					var room = new Rect(t.xMin - 0.5f, t.yMin - 0.5f, t.width + 1f, t.height + 1f);
					if (Intersect(new Rect(b.min.x, b.min.z, b.size.x, b.size.z), room, out var i))
						inside += i.width * i.height;
				}
				var want = inside >= area * 0.75f && !FacesCleanPlatform(b) ? _tileBroken : _wall;
				if (want == mat)
					continue;
				r.sharedMaterial = want;
				if (want == _tileBroken)
					count++;
			}
			return count;
		}

		// ------------------------------------------------------------------ void

		private static void BuildVoid(GameObject root, List<Rect> platforms, string name)
		{
			if (platforms.Count == 0)
				return;
			float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
			foreach (var p in platforms)
			{
				x0 = Mathf.Min(x0, p.xMin); x1 = Mathf.Max(x1, p.xMax);
				z0 = Mathf.Min(z0, p.yMin); z1 = Mathf.Max(z1, p.yMax);
			}
			var area = new Rect(x0 - MaskMargin, z0 - MaskMargin, x1 - x0 + MaskMargin * 2f, z1 - z0 + MaskMargin * 2f);
			var mask = BakeMask(platforms, area, $"{MaskFolder}/{name}_VoidMask.asset");

			var component = root.GetComponent<LevelVoidMask>();
			if (component == null)
				component = root.AddComponent<LevelVoidMask>();
			component.Setup(mask, area, VoidColor);
			EditorUtility.SetDirty(component);

			// Background: an unlit plane in the void colour under the floor (below the 0.5 m skirts).
			var old = root.transform.Find(VoidPlaneName);
			if (old != null)
				Object.DestroyImmediate(old.gameObject);
			var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
			plane.name = VoidPlaneName;
			Object.DestroyImmediate(plane.GetComponent<Collider>());
			plane.transform.SetParent(root.transform, false);
			plane.transform.localPosition = new Vector3(area.center.x, FloorY - VoidPlaneDrop, area.center.y);
			plane.transform.localScale = new Vector3((area.width + VoidPlaneMargin * 2f) / 10f, 1f,
				(area.height + VoidPlaneMargin * 2f) / 10f);
			var r = plane.GetComponent<MeshRenderer>();
			r.sharedMaterial = _void;
			r.shadowCastingMode = ShadowCastingMode.Off;
			r.receiveShadows = false;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			plane.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
		}

		/// <summary>R8 mask over <paramref name="area"/>: 1 within InnerMargin of a platform, smooth fade to 0.</summary>
		private static Texture2D BakeMask(List<Rect> platforms, Rect area, string path)
		{
			int w = Mathf.Clamp(Mathf.CeilToInt(area.width * TexelsPerMetre), 8, 2048);
			int h = Mathf.Clamp(Mathf.CeilToInt(area.height * TexelsPerMetre), 8, 2048);
			var data = new byte[w * h];
			for (int j = 0; j < h; j++)
			{
				float z = area.yMin + (j + 0.5f) / h * area.height;
				for (int i = 0; i < w; i++)
				{
					float x = area.xMin + (i + 0.5f) / w * area.width;
					float d = float.MaxValue;
					foreach (var p in platforms)
					{
						float dx = Mathf.Max(0f, Mathf.Max(p.xMin - x, x - p.xMax));
						float dz = Mathf.Max(0f, Mathf.Max(p.yMin - z, z - p.yMax));
						d = Mathf.Min(d, Mathf.Sqrt(dx * dx + dz * dz));
					}
					float v = 1f - Mathf.SmoothStep(0f, 1f, (d - InnerMargin) / FadeLength);
					data[j * w + i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);
				}
			}

			EnsureFolder(MaskFolder);
			var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
			bool created = tex == null;
			if (created)
				tex = new Texture2D(w, h, TextureFormat.R8, false, true) { name = Path.GetFileNameWithoutExtension(path) };
			else
				tex.Reinitialize(w, h, TextureFormat.R8, false);
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Bilinear;
			tex.SetPixelData(data, 0);
			tex.Apply(false, false);
			if (created)
				AssetDatabase.CreateAsset(tex, path);
			else
				EditorUtility.SetDirty(tex);
			return tex;
		}
	}
}
