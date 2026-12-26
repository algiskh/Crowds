using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Shared pieces of the arena-style campaign levels (Baseball, Mall): flat ground dressing painted into one
	/// decal-receiving mesh (<see cref="GroundPainter"/>), free-angle walls that stop bullets, mob doors (dark
	/// vestibules on the MobOnly navmesh area — mobs walk out, the player can't walk in), quota waves / breathers,
	/// level root wiring and the menu definition. Uses the KeyLevelBuilder helpers.
	/// </summary>
	internal static class VenueKit
	{
		internal const string LevelFolder = "Assets/_Prefabs/Levels";
		internal const string MeshFolder = LevelFolder + "/Meshes";
		internal const string ConfigFolder = "Assets/_Data/Levels/Configs";
		internal const string DefinitionFolder = "Assets/_Data/Levels/Definitions";
		private const string MobOnlyArea = "MobOnly";

		/// <summary>
		/// Minimum clear height of every mob passage (mob doors here, hockey tunnels): the tallest mob, FatmanStrong,
		/// is ≈ 3.2 m (VAT mesh bounds), Fatman ≈ 2.8 m — lower ceilings let their heads poke through the roof.
		/// </summary>
		internal const float MobPassageMinHeight = 3.6f;

		private static Material _vestibule;

		// Small batches so the opposite treeline can be culled. Keep camera-facing sides low.
		// No tree stands on the roads of clear (centre line, half of the width the crowns stay out of).
		internal static void PineBorder(Transform parent, string level, float minX, float maxX, float halfZ, params (Vector2[] line, float half)[] clear)
		{
			var random = new System.Random(934);
			float R(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
			var shapes = new[] { SoftMesh.PineShape(1, false), SoftMesh.PineShape(2, false), SoftMesh.PineShape(3, false) };
			var trunk = SoftMesh.PineTrunkShape();
			var bark = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/Grave_Bark.mat");
			bool OnRoad(Vector3 p) => System.Array.Exists(clear, road =>
			{
				var at = new Vector2(p.x, p.z);
				for (int i = 0; i + 1 < road.line.Length; i++)
				{
					Vector2 a = road.line[i], along = road.line[i + 1] - a;
					if ((a + along * Mathf.Clamp01(Vector2.Dot(at - a, along) / along.sqrMagnitude) - at).magnitude < road.half)
						return true;
				}
				return false;
			});
			var needles = Mat("Roadside_Pine", new Color(.105f,.236f,.184f), 0, .08f);
			var tips = Mat("Roadside_Spruce", new Color(.165f,.314f,.217f), 0, .07f);
			var ground = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/Tunnel_Grass.mat");
			var root = Child(parent, "PineBorder");
			try
			{
				for (int side = 0; side < 4; side++)
				{
					bool alongX = side < 2, near = side % 2 == 1;
					float start = alongX ? minX - 18 : -halfZ, end = alongX ? maxX + 18 : halfZ;
					var outward = (alongX ? Vector3.forward : Vector3.right) * (near ? 1 : -1);
					var tangent = alongX ? Vector3.right : Vector3.forward;
					var edge = alongX ? V(0,near ? halfZ : -halfZ) : V(near ? maxX : minX,0);
					for (float from = start; from < end; from += 40)
					{
						var temp = new GameObject("Trees");
						float span = Mathf.Min(40,end-from);
						if (level is "Level_S_Dinery" or DineryLevelBuilder.StoryName)
							Primitive(PrimitiveType.Cube, "Verge", temp.transform, ground,
								edge + tangent * (from + span/2) + outward * 9f - Vector3.up * .16f,
								Quaternion.identity, alongX ? new(span,.2f,18) : new(18,.2f,span));
						for (float a = from + 1; a < from + span; a += R(2.4f,4.2f))
						for (int row = 0; row < 3; row++)
						{
							float depth = R(3.2f,5.6f) + row * 4.1f;
							float offset = a + R(-1,1);
							if (depth < 6 && (alongX ? Mathf.Abs(offset % 40) < 4 || Mathf.Abs(offset % 40) > 36
								: Mathf.Abs(Mathf.Abs(offset)-25) < 4 || Mathf.Abs(offset) < 5)) continue;
							var tree = Child(temp.transform,"Pine");
							tree.position = edge + outward * depth + tangent * offset - Vector3.up * .13f;
							tree.rotation = Quaternion.Euler(R(-4,4),R(0,360),R(-4,4));
							float h = R(4.4f,8.5f);
							tree.localScale = new Vector3(h, near ? Mathf.Min(h,depth * .74f) : h,h);
							tree.gameObject.AddComponent<MeshFilter>().sharedMesh = shapes[random.Next(3)];
							tree.gameObject.AddComponent<MeshRenderer>().sharedMaterial = random.Next(3) == 0 ? tips : needles;
							var stem = Child(tree, "Trunk");
							stem.gameObject.AddComponent<MeshFilter>().sharedMesh = trunk;
							stem.gameObject.AddComponent<MeshRenderer>().sharedMaterial = bark;
							if (OnRoad(tree.position)) // after the random numbers: the others stay where they were
								Object.DestroyImmediate(tree.gameObject);
						}
						Combine(temp,root,$"{level}_Pines_{side}_{from:0}",false);
					}
				}
			}
			finally
			{
				foreach (var shape in shapes)
					Object.DestroyImmediate(shape);
				Object.DestroyImmediate(trunk);
			}
		}

		internal static void Init()
		{
			EnsureFolder(MaterialFolder);
			EnsureFolder(MeshFolder);
			EnsureFolder(ConditionFolder);
			CreateMaterials();
			if (AssetDatabase.LoadAssetAtPath<GameObject>(WallSparkPrefabPath) == null)
				BuildWallSparkEffect();
			_vestibule = Mat("Venue_VestibuleBlack", new Color(0.015f, 0.015f, 0.017f), 0f, 0f);
		}

		// ================================================================== stages

		internal static DifficultyStage Quota(DifficultyLevel level, float rest, float interSpawn, SmartConditionWrapper end,
			string objective, params (string id, int count)[] quota)
		{
			var entries = new MobQuotaEntry[quota.Length];
			for (int i = 0; i < quota.Length; i++)
				entries[i] = new MobQuotaEntry { MobId = quota[i].id, Count = quota[i].count };
			return new DifficultyStage
			{
				DifficultyLevel = level,
				DifficultyTimer = Mathf.Max(1f, rest), // only the rest window; the quota + MobsCleared end the wave
				SpeedMultiplier = 1f,
				InterSpawnCooldown = interSpawn,
				RestTime = rest,
				EndConditions = new[] { end },
				ShowTimer = false,
				SpawnOnlyWhileTimer = false,
				Objective = objective,
				MobQuota = entries,
			};
		}

		internal static DifficultyStage Breather(DifficultyLevel level, float seconds, string objective) => new()
		{
			DifficultyLevel = level,
			DifficultyTimer = seconds,
			SpeedMultiplier = 1f,
			InterSpawnCooldown = 0.5f,
			RestTime = seconds,
			EndConditions = System.Array.Empty<SmartConditionWrapper>(),
			ShowTimer = true,
			SpawnOnlyWhileTimer = true,
			Objective = objective,
		};

		internal static DifficultyStage Finish() => new()
		{
			DifficultyLevel = DifficultyLevel.finish,
			SpeedMultiplier = 1f,
			InterSpawnCooldown = 0.5f,
			EndConditions = System.Array.Empty<SmartConditionWrapper>(),
			ShowTimer = false,
		};

		/// <summary>Common config: stages, ammo fallback, one sliding sector, spawn window, mob drop filters.</summary>
		internal static LevelConfig Config(string path, List<DifficultyStage> stages, Vector2 spawnDistance,
			string[] allowedWeaponDrops, string[] bannedBonuses)
		{
			var lowAmmo = Condition<NoAmmoAroundConditionWrapper>("LowAmmoNoneAround", p =>
			{
				p.FindPropertyRelative("_sameCaliberOnly").boolValue = true;
				p.FindPropertyRelative("_lowAmmoThreshold").intValue = 3;
			});
			var config = LoadOrCreate<LevelConfig>(path);
			SetField(config, "_difficultyStages", stages);
			var fallback = new AdditionalLootConfig();
			fallback.AdditionalLoot[lowAmmo] = new[] { Ammo(Caliber.None, FallbackAmmoCount) };
			SetField(config, "_AdditionalLootConfigs", new List<AdditionalLootConfig> { fallback });
			SetField(config, "_sectorMode", SectorMode.Sliding);
			SetField(config, "_activeSectorRadius", 1);
			SetField(config, "_spawnDistance", spawnDistance);
			SetField(config, "_allowedMobWeaponDrops", allowedWeaponDrops);
			SetField(config, "_bannedMobBonusIds", bannedBonuses);
			EditorUtility.SetDirty(config);
			return config;
		}

		internal static SmartConditionWrapper MobsCleared() => Condition<MobsClearedConditionWrapper>("MobsCleared", null, null);

		// ================================================================== level root

		internal sealed class Level
		{
			public GameObject Root;
			public LevelRoot LevelRoot;
			public FloorSector Sector;
			public Transform Walls, Props, Spawns, Mission, Loot, Fallback;
		}

		internal static Level Begin(string name, Rect floor, Material floorMat) => Begin(name, floorMat, floor);

		internal static Level Begin(string name, Material floorMat, params Rect[] floor)
		{
			// A build that failed halfway leaves its root in the open scene.
			foreach (var left in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
				if (left.name == name && left.GetComponent<LevelRoot>() != null && !PrefabUtility.IsPartOfPrefabInstance(left))
					Object.DestroyImmediate(left);
			var l = new Level { Root = new GameObject(name) };
			l.LevelRoot = l.Root.AddComponent<LevelRoot>();
			var floorGo = new GameObject("Floor");
			floorGo.transform.SetParent(l.Root.transform, false);
			l.Sector = floorGo.AddComponent<FloorSector>();
			var slab = new GameObject("FloorMesh");
			slab.transform.SetParent(floorGo.transform, false);
			slab.AddComponent<MeshFilter>().sharedMesh = BuildFloorMesh(floor, $"{MeshFolder}/{name}_Floor.asset");
			var r = slab.AddComponent<MeshRenderer>();
			r.sharedMaterial = floorMat;
			r.renderingLayerMask = FloorRenderingLayers;
			l.Walls = Child(l.Root.transform, "Walls");
			l.Props = Child(l.Root.transform, "Props");
			l.Spawns = Child(l.Root.transform, "SpawnPoints");
			l.Mission = Child(l.Root.transform, "Mission");
			l.Loot = Child(l.Root.transform, "StageLoot");
			l.Fallback = Child(l.Root.transform, "AmmoFallbackPoints");
			return l;
		}

		internal static void FallbackPoint(Level l, Vector3 pos)
		{
			var p = Child(l.Fallback, $"AmmoPoint_{l.Fallback.childCount + 1}");
			p.position = pos;
			p.gameObject.tag = AdditionalSpawnTag;
		}

		internal static GameObject Finish(Level l, LevelConfig config, Vector3 start, float startYaw, string prefabPath)
		{
			try
			{
				var startT = Child(l.Mission, "PlayerStart");
				startT.SetPositionAndRotation(start, Quaternion.Euler(0f, startYaw, 0f));
				var so = new SerializedObject(l.LevelRoot);
				so.FindProperty("_levelConfig").objectReferenceValue = config;
				var sectors = so.FindProperty("_sectors");
				sectors.arraySize = 1;
				sectors.GetArrayElementAtIndex(0).objectReferenceValue = l.Sector;
				so.FindProperty("_playerStart").objectReferenceValue = startT;
				so.ApplyModifiedPropertiesWithoutUndo();
				var saved = PrefabUtility.SaveAsPrefabAsset(l.Root, prefabPath, out bool ok);
				if (!ok)
					Debug.LogError($"[VenueKit] Failed to save {prefabPath}");
				return saved;
			}
			finally
			{
				Object.DestroyImmediate(l.Root);
			}
		}

		internal static void Definition(GameObject prefab, string assetName, string displayName)
		{
			if (prefab == null)
				return;
			var definition = LoadOrCreate<LevelDefinition>($"{DefinitionFolder}/{assetName}.asset");
			var so = new SerializedObject(definition);
			so.FindProperty("_levelPrefab").objectReferenceValue = prefab;
			so.FindProperty("_displayName").stringValue = displayName;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(definition);
		}

		// ================================================================== walls / doors

		/// <summary>Straight wall from a to b (XZ), any angle; stops bullets (sparks). Ends overlap a little.</summary>
		internal static GameObject WallSeg(Transform parent, string name, Vector2 a, Vector2 b, float height, Material mat,
			Material cap, float thickness = WallThickness)
		{
			var d = b - a;
			float len = d.magnitude + thickness * 0.5f;
			var rot = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y));
			var mid = (a + b) * 0.5f;
			var go = Primitive(PrimitiveType.Cube, name, parent, mat, new Vector3(mid.x, FloorY + height * 0.5f, mid.y), rot,
				new Vector3(thickness, height, len));
			SparkOnHit(go.AddComponent<BulletBlocker>());
			if (cap != null)
				Primitive(PrimitiveType.Cube, "Cap", go.transform, cap, new Vector3(0, 0.5f + 0.04f / height, 0), Quaternion.identity,
					new Vector3(1.06f, 0.08f / height, 1f));
			return go;
		}

		/// <summary>Wall a→b with gaps of <paramref name="gapWidth"/> centred at the given distances along it.</summary>
		internal static void WallWithGaps(Transform parent, string name, Vector2 a, Vector2 b, float height, Material mat,
			Material cap, float gapWidth, params float[] gapsAt)
		{
			float len = (b - a).magnitude;
			var dir = (b - a) / len;
			var cuts = new List<float>(gapsAt);
			cuts.Sort();
			float cursor = 0f;
			int n = 0;
			foreach (float g in cuts)
			{
				float g0 = g - gapWidth * 0.5f;
				if (g0 > cursor + 0.05f)
					WallSeg(parent, $"{name}_{++n}", a + dir * cursor, a + dir * g0, height, mat, cap);
				cursor = g + gapWidth * 0.5f;
			}
			if (len > cursor + 0.05f)
				WallSeg(parent, $"{name}_{++n}", a + dir * cursor, b, height, mat, cap);
		}

		/// <summary>
		/// Mob door in a wall: a dark vestibule outside the wall line (floor on the MobOnly navmesh area — mobs walk
		/// out, the player's agent excludes it), black sides/back/ceiling, a portal frame on the inner face. The wall
		/// itself must leave a gap of <paramref name="width"/> here. Returns the spawn point position (deep inside).
		/// The lintel spans height … height + 0.3.
		/// </summary>
		internal static Vector3 MobDoor(Transform parent, string name, Vector3 wallPoint, Vector3 inward, float width,
			float depth, float height, Material frame, bool fatmen = true)
		{
			// FatmanStrong must not poke through the ceiling. fatmen = false: a low door — the caller keeps fatmen out of
			// its spawn list (still well above the 2 m agent height).
			height = fatmen ? Mathf.Max(height, MobPassageMinHeight) : Mathf.Max(height, 2.2f);
			var root = Child(parent, name);
			root.SetPositionAndRotation(new Vector3(wallPoint.x, FloorY, wallPoint.z), Quaternion.LookRotation(-inward));
			var id = Quaternion.identity;
			float z0 = -WallThickness * 0.5f, z1 = depth;
			float zc = (z0 + z1) * 0.5f, len = z1 - z0;

			var floor = Primitive(PrimitiveType.Cube, "Floor", root, _vestibule, new Vector3(0, 0.01f, zc), id, new Vector3(width, 0.02f, len));
			var modifier = floor.AddComponent<NavMeshModifier>();
			modifier.overrideArea = true;
			int area = UnityEngine.AI.NavMesh.GetAreaFromName(MobOnlyArea);
			if (area < 0)
			{
				Debug.LogWarning("[VenueKit] Nav area 'MobOnly' missing — run Build Hockey Level once (it creates it); using 3.");
				area = 3;
			}
			modifier.area = area;
			// Sides and ceiling start behind the wall (zw): inside the wall thickness its own ends line the doorway.
			// Overlapping them left coplanar faces with the wall ends / wall top (z-fighting).
			float zw = WallThickness * 0.5f, zs = (zw + z1) * 0.5f, ls = z1 - zw;
			foreach (float s in new[] { -1f, 1f })
				Primitive(PrimitiveType.Cube, "Side", root, _vestibule, new Vector3(s * (width * 0.5f + 0.1f), height * 0.5f, zs), id,
					new Vector3(0.2f, height, ls));
			var back = Primitive(PrimitiveType.Cube, "Back", root, _vestibule, new Vector3(0, height * 0.5f, z1), id,
				new Vector3(width + 0.4f, height, 0.2f));
			back.AddComponent<BulletBlocker>();
			// The ceiling stays out of the bake: its top is a walkable slab (navmesh on the roof — spawns sampled
			// up there got stuck), and under a low door (≈ agent height) it also cuts the floor's clearance.
			Primitive(PrimitiveType.Cube, "Ceiling", root, _vestibule, new Vector3(0, height + 0.05f, zs), id,
				new Vector3(width + 0.4f, 0.1f, ls)).AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			// Door frame proud of the wall face, its inner face 4 cm inside the opening: no face shared with the wall. No frame
			// material = a plain gap in the wall.
			const float frameIn = 0.04f, frameOut = 0.3f, frameDepth = 0.25f;
			float zf = z0 - frameDepth * 0.5f + 0.05f;
			foreach (float s in frame == null ? System.Array.Empty<float>() : new[] { -1f, 1f })
				Primitive(PrimitiveType.Cube, "Jamb", root, frame, new Vector3(s * (width * 0.5f + (frameOut - frameIn) * 0.5f), height * 0.5f, zf), id,
					new Vector3(frameOut + frameIn, height, frameDepth));
			// Same for the lintel: over a low door its underside (≈ agent height) fails the clearance test and the bake
			// cuts the navmesh right in the doorway — the vestibule becomes an island, mobs spawn and can't get out.
			if (frame != null)
				Primitive(PrimitiveType.Cube, "Lintel", root, frame, new Vector3(0, height + 0.15f, zf), id,
					new Vector3(width + 2f * frameOut, 0.3f, frameDepth)).AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
				if (r.sharedMaterial == _vestibule)
					r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			return root.TransformPoint(new Vector3(0, 0, depth * 0.6f));
		}

		/// <summary>
		/// A plain way through a fence: no walls, no roof, only a strip of <paramref name="ground"/> on the MobOnly area from the
		/// wall line outward (mobs come in, the player can't go out). The wall must leave the gap. Returns the spawn position at
		/// the far end of the strip.
		/// </summary>
		internal static Vector3 FenceGap(Transform parent, string name, Vector3 wallPoint, Vector3 inward, float width, float depth, Material ground)
		{
			var root = Child(parent, name);
			root.SetPositionAndRotation(new Vector3(wallPoint.x, FloorY, wallPoint.z), Quaternion.LookRotation(-inward));
			float z0 = -WallThickness * 0.5f;
			var floor = Primitive(PrimitiveType.Cube, "Floor", root, ground, new Vector3(0f, -0.04f, (z0 + depth) * 0.5f), Quaternion.identity,
				new Vector3(width, 0.12f, depth - z0)); // down to the verge outside, which lies lower
			var renderer = floor.GetComponent<MeshRenderer>();
			renderer.renderingLayerMask = FloorRenderingLayers;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			var modifier = floor.AddComponent<NavMeshModifier>();
			modifier.overrideArea = true;
			modifier.area = HockeyLevelBuilder.MobOnlyAreaIndex;
			return root.TransformPoint(new Vector3(0f, 0f, depth - 1f));
		}

		/// <summary>Solid prop root: carving obstacle (+ optional bullet blocker) over a local box; excluded from the bake.</summary>
		internal static void Solid(GameObject go, Vector3 center, Vector3 size, bool blocksBullets)
		{
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var o = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
			o.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
			o.center = center;
			o.size = size;
			o.carving = true;
			o.carveOnlyStationary = true;
			if (!blocksBullets)
				return;
			var blocker = go.AddComponent<BulletBlocker>();
			SetField(blocker, "_center", center);
			SetField(blocker, "_size", size);
			SparkOnHit(blocker);
		}

		internal static Vector3 V(float x, float z) => new(x, FloorY, z);

		internal static Vector2 Dir(float degrees)
		{
			float r = degrees * Mathf.Deg2Rad;
			return new Vector2(Mathf.Cos(r), Mathf.Sin(r));
		}

		internal static Vector3 To3(Vector2 p) => new(p.x, FloorY, p.y);

		/// <summary>Catmull-Rom curve through the points, a point every <paramref name="step"/> m or less.</summary>
		internal static List<Vector2> Smooth(IList<Vector2> points, float step)
		{
			var curve = new List<Vector2>();
			for (int i = 0; i + 1 < points.Count; i++)
			{
				Vector2 p0 = points[Mathf.Max(0, i - 1)], p1 = points[i], p2 = points[i + 1], p3 = points[Mathf.Min(points.Count - 1, i + 2)];
				int steps = Mathf.CeilToInt((p2 - p1).magnitude / step);
				for (int s = 0; s < steps; s++)
				{
					float t = s / (float)steps, t2 = t * t, t3 = t2 * t;
					curve.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3));
				}
			}
			curve.Add(points[^1]);
			return curve;
		}

		// ================================================================== ground painter

		/// <summary>
		/// Flat ground dressing (lines, dirt, paint) collected per material and baked into one mesh (one submesh per
		/// material) lying on the floor: visual only (ignored by the bake), receives decals. Heights are metres above
		/// the floor top; keep overlapping layers ≥ 1 cm apart (closer ones z-fight and the decals flicker).
		/// All polygons must be convex.
		/// </summary>
		internal sealed class GroundPainter
		{
			/// <summary>Uneven path along a smooth curve: both edges wander by ±<paramref name="rough"/> m. Returns the curve.</summary>
			public List<Vector2> Trail(Material m, float h, IList<Vector2> points, float width, float rough, System.Random random)
			{
				float R() => ((float)random.NextDouble() * 2f - 1f) * rough;
				var curve = Smooth(points, 1.1f);
				Vector2 lastL = default, lastR = default;
				for (int i = 0; i < curve.Count; i++)
				{
					var d = (curve[Mathf.Min(curve.Count - 1, i + 1)] - curve[Mathf.Max(0, i - 1)]).normalized;
					var n = new Vector2(-d.y, d.x);
					var left = curve[i] + n * (width * 0.5f + R());
					var right = curve[i] - n * (width * 0.5f + R());
					if (i > 0)
					{
						Poly(m, h, new[] { lastL, left, right });
						Poly(m, h, new[] { lastL, right, lastR });
					}
					lastL = left;
					lastR = right;
				}
				return curve;
			}

			private readonly List<Material> _order = new();
			private readonly Dictionary<Material, (List<Vector3> v, List<int> t, List<Vector2> uv)> _parts = new();

			private (List<Vector3> v, List<int> t, List<Vector2> uv) Part(Material m)
			{
				if (!_parts.TryGetValue(m, out var p))
				{
					p = (new List<Vector3>(), new List<int>(), new List<Vector2>());
					_parts[m] = p;
					_order.Add(m);
				}
				return p;
			}

			// UVs: world XZ / 4 m unless given (one per point, e.g. an atlas cell stretched over the shape).
			public void Poly(Material m, float h, IList<Vector2> pts, IList<Vector2> uvs = null)
			{
				var (v, t, uv) = Part(m);
				int b = v.Count;
				for (int i = 0; i < pts.Count; i++)
				{
					var p = pts[i];
					v.Add(new Vector3(p.x, FloorY + h, p.y));
					uv.Add(uvs != null ? uvs[i] : p * 0.25f);
				}
				for (int i = 1; i + 1 < pts.Count; i++)
				{
					var a = v[b];
					var c1 = v[b + i];
					var c2 = v[b + i + 1];
					// Front face up: cross(b−a, c−a) must point +Y.
					if (Vector3.Cross(c1 - a, c2 - a).y >= 0f)
					{
						t.Add(b); t.Add(b + i); t.Add(b + i + 1);
					}
					else
					{
						t.Add(b); t.Add(b + i + 1); t.Add(b + i);
					}
				}
			}

			public void Rect(Material m, float h, float x0, float x1, float z0, float z1) =>
				Poly(m, h, new[] { new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0) });

			public void Line(Material m, float h, Vector2 a, Vector2 b, float width)
			{
				var d = (b - a).normalized;
				var n = new Vector2(-d.y, d.x) * (width * 0.5f);
				Poly(m, h, new[] { a + n, b + n, b - n, a - n });
			}

			public void Disc(Material m, float h, Vector2 c, float r, int seg = 40)
			{
				var pts = new Vector2[seg];
				for (int i = 0; i < seg; i++)
					pts[i] = c + Dir(i * 360f / seg) * r;
				Poly(m, h, pts);
			}

			// Pie slice from the centre, angles in degrees (x = cos, z = sin); span must be ≤ 180°.
			public void Pie(Material m, float h, Vector2 c, float r, float a0, float a1, int seg = 32)
			{
				var pts = new List<Vector2> { c };
				for (int i = 0; i <= seg; i++)
					pts.Add(c + Dir(Mathf.Lerp(a0, a1, i / (float)seg)) * r);
				Poly(m, h, pts);
			}

			public void Band(Material m, float h, Vector2 c, float r0, float r1, float a0, float a1, int seg = 48)
			{
				for (int i = 0; i < seg; i++)
				{
					var d0 = Dir(Mathf.Lerp(a0, a1, i / (float)seg));
					var d1 = Dir(Mathf.Lerp(a0, a1, (i + 1) / (float)seg));
					Poly(m, h, new[] { c + d0 * r0, c + d0 * r1, c + d1 * r1, c + d1 * r0 });
				}
			}

			public void Ring(Material m, float h, Vector2 c, float r0, float r1, int seg = 40) => Band(m, h, c, r0, r1, 0f, 360f, seg);

			/// <summary>Rectangle <paramref name="size"/> (x along the yaw direction) turned by <paramref name="yaw"/>
			/// degrees (x = cos, z = sin), the atlas cell <paramref name="uv"/> stretched over it.</summary>
			public void TexRect(Material m, float h, Vector2 c, Vector2 size, float yaw, Rect uv)
			{
				var a = Dir(yaw) * (size.x * 0.5f);
				var n = new Vector2(-a.y, a.x).normalized * (size.y * 0.5f);
				Poly(m, h, new[] { c - a - n, c + a - n, c + a + n, c - a + n },
					new[] { new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMin, uv.yMax) });
			}

			/// <summary>Disc with the circle inscribed in the atlas cell <paramref name="uv"/> mapped onto it.</summary>
			public void TexDisc(Material m, float h, Vector2 c, float r, float yaw, Rect uv, int seg = 24)
			{
				var pts = new Vector2[seg];
				var uvs = new Vector2[seg];
				for (int i = 0; i < seg; i++)
				{
					var d = Dir(i * 360f / seg);
					pts[i] = c + Dir(yaw + i * 360f / seg) * r;
					uvs[i] = uv.center + Vector2.Scale(d, uv.size * 0.5f);
				}
				Poly(m, h, pts, uvs);
			}

			public void Build(Transform parent, string name)
			{
				var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
				var verts = new List<Vector3>();
				var uvs = new List<Vector2>();
				var subs = new List<List<int>>();
				foreach (var m in _order)
				{
					var (v, t, uv) = _parts[m];
					int b = verts.Count;
					verts.AddRange(v);
					uvs.AddRange(uv);
					var tris = new List<int>(t.Count);
					foreach (int i in t)
						tris.Add(i + b);
					subs.Add(tris);
				}
				mesh.SetVertices(verts);
				var normals = new Vector3[verts.Count];
				for (int i = 0; i < verts.Count; i++)
					normals[i] = Vector3.up;
				mesh.normals = normals;
				mesh.SetUVs(0, uvs);
				mesh.subMeshCount = subs.Count;
				for (int i = 0; i < subs.Count; i++)
					mesh.SetTriangles(subs[i], i);
				mesh.RecalculateBounds();

				string path = $"{MeshFolder}/{name}.asset";
				mesh = SuburbBuilder.SaveMesh(mesh, path);   // in place: loaded instances see the new geometry

				var go = new GameObject(name);
				go.transform.SetParent(parent, false);
				go.AddComponent<MeshFilter>().sharedMesh = mesh;
				var r = go.AddComponent<MeshRenderer>();
				r.sharedMaterials = _order.ToArray();
				r.renderingLayerMask = FloorRenderingLayers;
				r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			}
		}

		/// <summary>Stepped bleachers along a→b, rising away from the field (<paramref name="outward"/>); visual only.</summary>
		internal static void Bleachers(Transform parent, Vector2 a, Vector2 b, Vector2 outward, int tiers, Material seatA,
			Material seatB, Material riser)
		{
			var root = Child(parent, "Bleachers");
			root.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var d = b - a;
			var rot = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y));
			for (int i = 0; i < tiers; i++)
			{
				var mid = (a + b) * 0.5f + outward * (0.45f + i * 0.9f);
				float top = 0.5f + i * 0.45f;
				Primitive(PrimitiveType.Cube, "Riser", root, riser, new Vector3(mid.x, FloorY + top * 0.5f, mid.y), rot,
					new Vector3(0.9f, top, d.magnitude));
				SeatRow(root, "Seats", new Vector3(mid.x, FloorY + top, mid.y), Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y)),
					d.magnitude - 0.3f, i % 2 == 0 ? seatA : seatB);
			}
		}

		// ================================================================== stadium seats

		private const float SeatPitch = 0.56f, SeatWidth = 0.46f;
		private static readonly Dictionary<int, Mesh> SeatRowMeshes = new();

		/// <summary>
		/// One row of moulded plastic stadium seats (refs Assets/REFs/Props/Stadium_Seat*.jpg): per seat a pedestal, a
		/// slightly tilted pan and a reclined backrest — one colour, no faces the camera never sees (≈ 60 verts/seat).
		/// The whole row is one mesh asset (MeshFolder/StadiumSeatRow_&lt;count&gt;, shared by every row of that
		/// count). Local frame: X along the row (centred), seats face −Z, y = 0 is the tread they stand on.
		/// No shadows, excluded from the navmesh bake. Returns null when <paramref name="length"/> fits no seat.
		/// </summary>
		internal static GameObject SeatRow(Transform parent, string name, Vector3 localPos, Quaternion localRot, float length,
			Material mat)
		{
			if (length < SeatWidth)
				return null;
			int count = Mathf.FloorToInt((length - SeatWidth) / SeatPitch) + 1;
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.transform.SetLocalPositionAndRotation(localPos, localRot);
			go.AddComponent<MeshFilter>().sharedMesh = SeatRowMesh(count);
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = mat;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			return go;
		}

		private static Mesh SeatRowMesh(int count)
		{
			if (SeatRowMeshes.TryGetValue(count, out var cached) && cached != null)
				return cached;
			var verts = new List<Vector3>();
			var normals = new List<Vector3>();
			var uvs = new List<Vector2>();
			var tris = new List<int>();
			const int skipTop = 1 << 2, skipBottom = 1 << 3;
			float x0 = -(count - 1) * SeatPitch * 0.5f;
			var panTilt = Quaternion.Euler(6f, 0f, 0f);    // front edge up: the pan cradles the sitter
			var backTilt = Quaternion.Euler(12f, 0f, 0f);  // top leans back (+Z)
			for (int i = 0; i < count; i++)
			{
				float x = x0 + i * SeatPitch;
				SeatBox(verts, normals, uvs, tris, new Vector3(x, 0.17f, 0.04f), new Vector3(0.08f, 0.34f, 0.26f), Quaternion.identity,
					skipTop | skipBottom);
				SeatBox(verts, normals, uvs, tris, new Vector3(x, 0.38f, 0f), new Vector3(SeatWidth, 0.05f, 0.42f), panTilt, skipBottom);
				var backBase = new Vector3(x, 0.39f, 0.21f);
				SeatBox(verts, normals, uvs, tris, backBase + backTilt * new Vector3(0f, 0.21f, 0f), new Vector3(SeatWidth - 0.02f, 0.42f, 0.045f),
					backTilt, skipBottom);
			}
			var mesh = new Mesh { name = $"StadiumSeatRow_{count}" };
			if (verts.Count > 65000)
				mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
			mesh.SetVertices(verts);
			mesh.SetNormals(normals);
			mesh.SetUVs(0, uvs);
			mesh.SetTriangles(tris, 0);
			mesh.RecalculateBounds();
			EnsureFolder(MeshFolder);
			mesh = SuburbBuilder.SaveMesh(mesh, $"{MeshFolder}/StadiumSeatRow_{count}.asset");
			SeatRowMeshes[count] = mesh;
			return mesh;
		}

		// Box with flat-shaded faces (+X, −X, +Y, −Y, +Z, −Z); bits of skipMask drop faces in that order.
		private static void SeatBox(List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs, List<int> tris, Vector3 centre,
			Vector3 size, Quaternion rot, int skipMask)
		{
			var h = size * 0.5f;
			var axes = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
			for (int f = 0; f < 6; f++)
			{
				if ((skipMask & (1 << f)) != 0)
					continue;
				var n = axes[f];
				// Two tangents spanning the face, ordered so the winding is clockwise seen from outside (Unity front face).
				var u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
				var v = Vector3.Cross(u, n);
				var c = Vector3.Scale(n, h);
				var du = Vector3.Scale(u, h);
				var dv = Vector3.Scale(v, h);
				int start = verts.Count;
				var corners = new[] { c - du - dv, c - du + dv, c + du + dv, c + du - dv };
				for (int k = 0; k < 4; k++)
				{
					verts.Add(centre + rot * corners[k]);
					normals.Add(rot * n);
					uvs.Add(new Vector2(k >= 2 ? 1f : 0f, k == 1 || k == 2 ? 1f : 0f));
				}
				tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
				tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
			}
		}

		/// <summary>
		/// Bakes every renderer under <paramref name="temp"/> into one mesh (one submesh per material), saved as
		/// MeshFolder/&lt;name&gt;.asset (rewritten in place), placed under <paramref name="parent"/>; destroys temp.
		/// Excluded from the navmesh bake (solidity comes from explicit obstacles).
		/// </summary>
		internal static GameObject Combine(GameObject temp, Transform parent, string name, bool castShadows)
		{
			try
			{
				var order = new List<Material>();
				var groups = new Dictionary<Material, List<CombineInstance>>();
				var toLocal = temp.transform.worldToLocalMatrix;
				foreach (var r in temp.GetComponentsInChildren<MeshRenderer>())
				{
					var mf = r.GetComponent<MeshFilter>();
					if (mf == null || mf.sharedMesh == null)
						continue;
					var m = r.sharedMaterial;
					if (!groups.TryGetValue(m, out var list))
					{
						groups[m] = list = new List<CombineInstance>();
						order.Add(m);
					}
					list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = toLocal * r.transform.localToWorldMatrix });
				}
				var subs = new List<CombineInstance>();
				foreach (var m in order)
				{
					var sub = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
					sub.CombineMeshes(groups[m].ToArray(), true, true);
					subs.Add(new CombineInstance { mesh = sub, transform = Matrix4x4.identity });
				}
				var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
				mesh.CombineMeshes(subs.ToArray(), false, false);
				mesh.RecalculateBounds();
				foreach (var s in subs)
					Object.DestroyImmediate(s.mesh);

				string path = $"{MeshFolder}/{name}.asset";
				mesh = SuburbBuilder.SaveMesh(mesh, path);   // in place: loaded instances see the new geometry

				var go = new GameObject(name);
				go.transform.SetParent(parent, false);
				go.transform.SetPositionAndRotation(temp.transform.position, temp.transform.rotation);
				go.AddComponent<MeshFilter>().sharedMesh = mesh;
				var renderer = go.AddComponent<MeshRenderer>();
				renderer.sharedMaterials = order.ToArray();
				renderer.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
				renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				return go;
			}
			finally
			{
				Object.DestroyImmediate(temp);
			}
		}

		internal static void EnsureLevelFolders() => EnsureFolder(Path.GetDirectoryName(MeshFolder + "/x").Replace('\\', '/'));
	}
}
