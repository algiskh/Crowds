using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Survival level "Slow Swarms" (LevelSwarms) — Tools ▸ Crowds ▸ Levels ▸ Build Slow Swarms Level: an ancient cemetery at
	/// dusk, 68 × 68 m, inside an old red brick wall. The field has no big solid objects (room for the crowds): flat
	/// ledgers, kerbed graves, mounds and fallen stones are visual and up to 25 cm high; the standing headstones are a
	/// belt along the wall that nobody can enter. Grass patches with tufts, uneven gravel paths with flagstones.
	/// Mobs come through eight breaches in the wall (MobOnly aprons outside, two per side).
	/// The stages live in the LevelSwarms config and are kept; the builder only sets the spawn window.
	/// Safe to re-run. See Docs/SwarmsLevelFeature.md. Scenery: SwarmsLevelBuilder.Scenery.cs.
	/// </summary>
	public static partial class SwarmsLevelBuilder
	{
		private const string Name = "LevelSwarms";
		private const string Log = "[SwarmsLevelBuilder]";
		private const string PrefabPath = LevelFolder + "/" + Name + ".prefab";
		private const string ConfigPath = ConfigFolder + "/" + Name + ".asset";
		private const string DefinitionPath = "Assets/_Data/Levels/Definitions/Survival/Swarms.asset";
		private const string SlowGroupPath = "Assets/_Data/Mobs/Groups/EarlySpawnSlowGroup.asset";
		private const string SoldierGroupPath = "Assets/_Data/Mobs/Groups/SoldierSquad.asset";
		private const string LootFolder = "Assets/_Prefabs/MapLoot";

		private const float Half = 34f;          // wall centre line
		private const float WallT = 0.6f;
		private const float WallFar = 2.1f, WallNear = 1.15f; // −X/−Z sides tall, camera-side (+X/+Z) low
		private const float BreachWidth = 5f;
		private const float ApronDepth = 9f, SpawnDepth = 6.5f;
		private const float BeltDepth = 1.9f;    // headstones along the wall, closed to everybody
		private const float GateHalf = 2.4f;     // the closed iron gate in the middle of the −X wall

		private enum Side { West, South, East, North }

		private static readonly (Side side, float at, bool slowGroup, bool soldiers)[] Breaches =
		{
			(Side.West, -19f, true, false), (Side.West, 20f, false, true),
			(Side.South, -13f, false, false), (Side.South, 21f, true, false),
			(Side.East, -20f, false, true), (Side.East, 14f, true, false),
			(Side.North, -21f, true, false), (Side.North, 12f, false, false),
		};

		private static System.Random _rng;

		[MenuItem("Tools/Crowds/Levels/Build Slow Swarms Level")]
		public static void Build()
		{
			var config = AssetDatabase.LoadAssetAtPath<LevelConfig>(ConfigPath);
			if (config == null)
			{
				Debug.LogError($"{Log} {ConfigPath} not found.");
				return;
			}
			Init();
			CreateGraveMaterials();
			BuildGraveEffects();
			_rng = new System.Random(1871);
			SetField(config, "_spawnDistance", new Vector2(12f, 62f));
			EditorUtility.SetDirty(config);

			var prefab = BuildLevel(config);
			// The prefab is rebuilt from scratch: its root object changes, the definition must point at the new one.
			var definition = AssetDatabase.LoadAssetAtPath<LevelDefinition>(DefinitionPath);
			var so = new SerializedObject(definition);
			so.FindProperty("_levelPrefab").objectReferenceValue = prefab;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(definition);

			LevelRenderOptimizer.Optimize(PrefabPath); // static merge + minimap
			FootstepSurfaceBaker.Bake(PrefabPath);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {PrefabPath}");
		}

		private static GameObject BuildLevel(LevelConfig config)
		{
			_spawnCounter = 0;
			float edge = Half + WallT * 0.5f;
			var l = Begin(Name, new Rect(-edge, -edge, edge * 2f, edge * 2f), _soil);
			// Everything visual hangs here, out of the navmesh bake; solidity = explicit obstacles.
			var deco = Child(l.Props, "Deco");
			deco.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

			Ground(l.Root.transform, deco);
			foreach (Side side in System.Enum.GetValues(typeof(Side)))
				BuildWall(l, deco, side);
			MainGate(deco);
			Corners(deco);
			Graves(l.Props, deco);
			Outside(deco);
			MergeDeco(deco);
			SpawnPoints(l);
			GraveBursts(l);
			StartLoot(l);
			Dusk(l.Root);
			return VenueKit.Finish(l, config, V(2f, 0f), -90f, PrefabPath);
		}

		private static void Dusk(GameObject root)
		{
			// Cold dusk: brighter than the violet Night Street and without point lights (fill rate on phones).
			var night = root.AddComponent<NightLighting>();
			SetField(night, "_sunColor", new Color(0.72f, 0.82f, 0.95f));
			SetField(night, "_sunIntensity", 1.6f);
			SetField(night, "_ambientSky", new Color(0.5f, 0.57f, 0.67f));
			SetField(night, "_ambientEquator", new Color(0.36f, 0.4f, 0.43f));
			SetField(night, "_ambientGround", new Color(0.18f, 0.18f, 0.17f));
			SetField(night, "_fogColor", new Color(0.135f, 0.17f, 0.19f));
			SetField(night, "_fogDensity", 0.016f);
			SetField(night, "_profile", AssetDatabase.LoadAssetAtPath<VolumeProfile>(NeonUiBuilder.VolumeProfilePath));
			SetField(night, "_playerLightIntensity", 0f);
		}

		// ================================================================== spawns / loot

		// Cooldowns (s) per breach and stage.
		private static MobEntry[] Mobs() => new[]
		{
			Mob("Slow", 3f, (DifficultyLevel.level1, 7f), (DifficultyLevel.level2, 7f), (DifficultyLevel.level3, 6f),
				(DifficultyLevel.level4, 5f), (DifficultyLevel.level5, 5f), (DifficultyLevel.level6, 6f), (DifficultyLevel.level7, 8f)),
			Mob("SlowStrong", 1.2f, (DifficultyLevel.level4, 10f), (DifficultyLevel.level5, 9f), (DifficultyLevel.level6, 6f),
				(DifficultyLevel.level7, 4f)),
			// The dead garrison: slow armoured soldiers, then running ones, and the (non-toxic) NBC troops.
			Mob("SlowSoldier", 1f, (DifficultyLevel.level3, 9f), (DifficultyLevel.level4, 8f), (DifficultyLevel.level5, 8f),
				(DifficultyLevel.level6, 6f), (DifficultyLevel.level7, 5f)),
			Mob("NbcZombie", 0.8f, (DifficultyLevel.level2, 9f), (DifficultyLevel.level3, 8f), (DifficultyLevel.level4, 8f),
				(DifficultyLevel.level5, 7f), (DifficultyLevel.level6, 6f), (DifficultyLevel.level7, 6f)),
			Mob("ZombieSoldier", 0.7f, (DifficultyLevel.level4, 9f), (DifficultyLevel.level5, 8f), (DifficultyLevel.level6, 7f),
				(DifficultyLevel.level7, 6f)),
		};

		private static void SpawnPoints(VenueKit.Level l)
		{
			var mobs = Mobs();
			var slow = AssetDatabase.LoadAssetAtPath<GroupSpawnConfig>(SlowGroupPath);
			var soldiers = SoldierSquad();
			foreach (var (side, at, slowGroup, soldierGroup) in Breaches)
			{
				var inward = Inward(side);
				var p = OnWall(side, at) - inward * SpawnDepth;
				Spawn(l.Spawns, side.ToString(), To3(p), mobs);
				var group = slowGroup ? slow : soldierGroup ? soldiers : null;
				if (group == null)
					continue;
				var t = Child(l.Spawns, $"Group_{side}_{group.name}");
				t.SetPositionAndRotation(To3(p), Quaternion.LookRotation(To3Dir(inward)));
				SetField(t.gameObject.AddComponent<GroupSpawnPoint>(), "_config", group);
			}
		}

		private static GroupSpawnConfig SoldierSquad()
		{
			var squad = LoadOrCreate<GroupSpawnConfig>(SoldierGroupPath);
			var so = new SerializedObject(squad);
			so.FindProperty("_formation").intValue = (int)ECS.FormationType.Wedge;
			so.FindProperty("_leaderMobId").stringValue = "SlowSoldier";
			var followers = so.FindProperty("_followers");
			followers.arraySize = 1;
			followers.GetArrayElementAtIndex(0).FindPropertyRelative("_mobId").stringValue = "SlowSoldier";
			followers.GetArrayElementAtIndex(0).FindPropertyRelative("_count").intValue = 2;
			so.FindProperty("_spacingX").floatValue = 1.7f;
			so.FindProperty("_spacingZ").floatValue = 1.7f;
			var presets = so.FindProperty("_spawnPresets");
			var cooldowns = new[]
			{
				(DifficultyLevel.level4, 26f), (DifficultyLevel.level5, 23f), (DifficultyLevel.level6, 20f), (DifficultyLevel.level7, 18f),
			};
			presets.arraySize = cooldowns.Length;
			for (int i = 0; i < cooldowns.Length; i++)
			{
				presets.GetArrayElementAtIndex(i).FindPropertyRelative("DifficultyLevel").intValue = (int)cooldowns[i].Item1;
				presets.GetArrayElementAtIndex(i).FindPropertyRelative("Cooldown").floatValue = cooldowns[i].Item2;
			}
			so.FindProperty("_initialDelay").floatValue = 4f;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(squad);
			return squad;
		}

		// Starting loot on the ground (the old level hung it a metre up) + two crates.
		private static void StartLoot(VenueKit.Level l)
		{
			var items = new (string prefab, float x, float z)[]
			{
				("556x30", -1.8f, -1.6f), ("556x30", -3.6f, -1.6f), ("556x30", -1.8f, 1.6f), ("556x30", -3.6f, 1.6f),
				("AR", -6.5f, 0f), ("Shield", 1.5f, 4.5f), ("SpeedUp", -11.5f, 4f),
			};
			foreach (var (name, x, z) in items)
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{LootFolder}/{name}.prefab");
				if (prefab == null)
				{
					Debug.LogWarning($"{Log} {LootFolder}/{name}.prefab not found.");
					continue;
				}
				((GameObject)PrefabUtility.InstantiatePrefab(prefab, l.Loot)).transform.position = V(x, z);
			}
			var crate = AssetDatabase.LoadAssetAtPath<GameObject>(CratePrefabPath);
			foreach (var (x, z, yaw) in new[] { (11.3f, 4.2f, 12f), (14.4f, 3.1f, 47f) })
			{
				var c = (GameObject)PrefabUtility.InstantiatePrefab(crate, l.Props);
				c.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
				c.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			}
		}

		// ================================================================== wall

		private static Vector2 Inward(Side s) => s switch
		{
			Side.West => Vector2.right, Side.East => Vector2.left, Side.South => Vector2.up, _ => Vector2.down,
		};

		// 'at' = world z on the west/east walls, world x on the south/north ones.
		private static Vector2 OnWall(Side s, float at) => s switch
		{
			Side.West => new Vector2(-Half, at), Side.East => new Vector2(Half, at),
			Side.South => new Vector2(at, -Half), _ => new Vector2(at, Half),
		};

		private static Vector3 To3Dir(Vector2 d) => new(d.x, 0f, d.y);

		private static Quaternion Facing(Side side) => Quaternion.LookRotation(To3Dir(Inward(side)));

		private static bool IsFar(Side s) => s is Side.West or Side.South;

		private static bool NearBreach(Vector2 p)
		{
			foreach (var (side, at, _, _) in Breaches)
				if ((OnWall(side, at) + Inward(side) * 3f - p).magnitude < 5f)
					return true;
			return false;
		}

		private static void BuildWall(VenueKit.Level l, Transform deco, Side side)
		{
			float h = IsFar(side) ? WallFar : WallNear;
			var cuts = new List<float>();
			foreach (var b in Breaches)
				if (b.side == side)
					cuts.Add(b.at);
			cuts.Sort();

			float from = -Half;
			for (int i = 0; i <= cuts.Count; i++)
			{
				bool endBroken = i < cuts.Count;
				float to = endBroken ? cuts[i] - BreachWidth * 0.5f : Half;
				Stretch(l, deco, side, from, to, h, startBroken: i > 0, endBroken);
				if (!endBroken)
					break;
				Apron(l, deco, side, cuts[i]);
				from = cuts[i] + BreachWidth * 0.5f;
			}
		}

		// One wall run: uneven panels between stone-capped pillars, stepping down where it ends in a breach.
		private static void Stretch(VenueKit.Level l, Transform deco, Side side, float from, float to, float h, bool startBroken, bool endBroken)
		{
			bool gated = side == Side.West && from < GateHalf && to > -GateHalf;
			var runs = gated
				? new[] { (from, -GateHalf, startBroken, false), (GateHalf, to, false, endBroken) }
				: new[] { (from, to, startBroken, endBroken) };
			foreach (var (a, b, brokenA, brokenB) in runs)
			{
				float a1 = brokenA ? a + 1.7f : a, b1 = brokenB ? b - 1.7f : b;
				int panels = Mathf.Max(1, Mathf.RoundToInt((b1 - a1) / 4.6f));
				float w = (b1 - a1) / panels;
				for (int i = 0; i < panels; i++)
					Panel(deco, side, a1 + i * w, a1 + (i + 1) * w, h + R(-0.12f, 0.06f), capped: true);
				for (int i = 0; i <= panels; i++)
				{
					float at = a1 + i * w;
					if (Mathf.Abs(at) < Half - 0.5f && !(gated && Mathf.Abs(at) < GateHalf + 0.1f)) // corners and gate: own pillars
						Pillar(deco, side, at, h);
				}
				if (brokenA)
					Broken(deco, side, a1, a, h);
				if (brokenB)
					Broken(deco, side, b1, b, h);
			}

			// Solid for everybody: the wall (stops bullets) + the belt of headstones in front of it (bullets fly over).
			var inward = Inward(side);
			var wall = Child(l.Walls, $"Solid_{side}_{from:0}");
			Solid(wall.gameObject, To3(OnWall(side, (from + to) * 0.5f)) + Vector3.up * (h * 0.5f), SideBox(inward, to - from, WallT, h), blocksBullets: true);
			var belt = Child(l.Walls, $"Belt_{side}_{from:0}");
			float beltFrom = from + (startBroken ? 0.6f : 0f), beltTo = to - (endBroken ? 0.6f : 0f);
			Solid(belt.gameObject, To3(OnWall(side, (beltFrom + beltTo) * 0.5f) + inward * (BeltDepth * 0.5f)) + Vector3.up * 0.5f,
				SideBox(inward, beltTo - beltFrom, BeltDepth, 1f), blocksBullets: false);
			Belt(deco, side, beltFrom + 0.7f, beltTo - 0.7f, gated);
		}

		// World-aligned box: length along the wall, depth across it.
		private static Vector3 SideBox(Vector2 inward, float length, float depth, float height) =>
			Mathf.Abs(inward.x) > 0.5f ? new Vector3(depth, height, length) : new Vector3(length, height, depth);

		// Ground outside a breach the mobs walk in over (MobOnly: the player can't leave through it).
		private static void Apron(VenueKit.Level l, Transform deco, Side side, float at)
		{
			var inward = Inward(side);
			var apron = Primitive(PrimitiveType.Cube, $"Apron_{side}_{at:0}", l.Walls, _path,
				To3(OnWall(side, at) - inward * (ApronDepth * 0.5f - WallT * 0.5f + 0.02f)) + Vector3.up * 0.005f, Facing(side),
				new Vector3(BreachWidth, 0.05f, ApronDepth));
			apron.GetComponent<MeshRenderer>().renderingLayerMask = FloorRenderingLayers;
			var modifier = apron.AddComponent<NavMeshModifier>();
			modifier.overrideArea = true;
			int area = UnityEngine.AI.NavMesh.GetAreaFromName("MobOnly");
			modifier.area = area >= 0 ? area : 3;
			Bricks(deco, OnWall(side, at) + inward * 0.6f, 2.2f, 14);
		}

		private static float R(float min, float max) => min + (float)_rng.NextDouble() * (max - min);
	}
}
