using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Survival level "Dinery" (Level_S_Dinery) — Tools ▸ Crowds ▸ Levels ▸ Build Dinery Survival Level. A huge roadside
	/// parking lot (130 × 100 m) walled by a concrete sound barrier, with a small chrome diner (+ lit "DINERY" roof
	/// sign) in the middle. Rows of painted bays with parked cars (VehicleBuilder prefabs), light poles, a pylon sign,
	/// dumpsters and crates behind the diner. Zombies walk in through ten gaps in the barrier (MobOnly
	/// strips of asphalt outside). No toxic mobs.
	/// Difficulty is an endless ramp: six timed stages (8:15 in total) add heavier mobs and faster spawns, then the
	/// "rush hour" stage never ends — the spawn rate is at its peak, Gunners/Grenadiers/FatmanStrong join and the stage
	/// is dry (DifficultyStage.NoLootDrops: no mob drops, no ammo fallback), so the run always ends there.
	/// Survival best results: LevelProgress.RecordSurvival. Safe to re-run. See Docs/DineryLevelFeature.md.
	/// The campaign level "Закусочная" is the same diner at night on a smaller lot: DineryLevelBuilder.Story.cs.
	/// </summary>
	public static partial class DineryLevelBuilder
	{
		private const string SurvivalName = "Level_S_Dinery";
		private static string Name = SurvivalName; // the level being built: names its meshes
		private const string AssetName = "Level_Dinery";
		private const string DefinitionPath = "Assets/_Data/Levels/Definitions/Survival/Dinery.asset";
		private const string SurvivalLibraryPath = "Assets/_Data/Levels/SurvivalLibrary.asset";
		private const string IconPath = CampaignSetup.IconFolder + "/Dinery.png";
		private const string VehicleFolder = "Assets/_Prefabs/Vehicles";
		internal const string DisplayName = "Dinery";
		private const string Log = "[DineryLevelBuilder]";

		// Lot bounds (inner face of the barrier) and the diner footprint (centred on the origin, entrance at +X).
		private const float SurvivalLotX = 65f, SurvivalLotZ = 50f;
		private static float LotX = SurvivalLotX, LotZ = SurvivalLotZ;
		private const float DinerHalfX = 9f, DinerHalfZ = 5f;
		private const float WallHFar = 2.4f, WallHNear = 1.3f; // −X/−Z sides tall, camera-side (+X/+Z) low
		private const float BayW = 2.7f, BayD = 5.4f;

		private static Material _asphalt, _asphaltPatch, _lineWhite, _lineYellow, _lineBlue, _concrete, _curb, _grass, _barrier, _barrierCap;
		private static Material _steel, _chrome, _redTrim, _windowWarm, _roof, _doorGlass;
		private static Material _skirt, _galvanized, _canvas, _rust, _signsLit, _signsPrint, _signBulb;
		private static Material _poleMetal, _lampGlow, _dumpster, _acUnit, _menuBoard, _awning, _kitchen;

		private const float AlleyDepth = 6.5f; // the strip outside a gap: up to the second row of PineBorder

		[MenuItem("Tools/Crowds/Levels/Build Dinery Survival Level")]
		public static void Build()
		{
			Init();
			CreateDineryMaterials();
			LevelSurfaces.ApplyMaterials(); // asphalt lot + concrete (textured shared materials)
			var config = BuildConfig();
			var prefab = BuildLevel(config);
			BuildDefinition(prefab);
			LevelRenderOptimizer.Optimize($"{LevelFolder}/{Name}.prefab"); // flat/tiny shadows off + static merge
			TireTracks.Apply($"{LevelFolder}/{Name}.prefab");
			TruckCargo.Apply($"{LevelFolder}/{Name}.prefab");
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {LevelFolder}/{Name}.prefab (survival library: {SurvivalLibraryPath})");
		}

		// ================================================================== difficulty

		// Survival ramp: timed stages (the timer is shown), short rests with loot on the stage start, then an endless
		// dry horde. Cumulative start times: 0:00 / 1:00 / 2:15 / 3:45 / 5:15 / 6:45 / 8:15 (rush hour).
		private static LevelConfig BuildConfig()
		{
			var stages = new List<DifficultyStage>
			{
				Timed(DifficultyLevel.level1, 60f, 0f, 1.6f, 0.9f, "Ночная смена в Dinery: продержитесь как можно дольше"),
				Timed(DifficultyLevel.level2, 75f, 0f, 1.6f, 0.6f, "Посетители прибывают"),
				Timed(DifficultyLevel.level3, 90f, 5f, 1.8f, 0.45f, "Толстяки идут на запах бургеров — дробовик у входа"),
				Timed(DifficultyLevel.level4, 90f, 5f, 1.8f, 0.35f, "Стрелки на парковке! Автомат у задней двери"),
				Timed(DifficultyLevel.level5, 90f, 5f, 2f, 0.28f, "Гранатомётчики. Гранаты и аптечки у вывески"),
				Timed(DifficultyLevel.level6, 90f, 5f, 2f, 0.22f, "Последние припасы у входа. Скоро час пик"),
				new()
				{
					// Rush hour: never ends (10 h timer, hidden), peak spawn rate, no drops — nobody outlasts it.
					DifficultyLevel = DifficultyLevel.level7,
					DifficultyTimer = 36000f,
					SpeedMultiplier = 1f,
					InterSpawnCooldown = 0.1f,
					RestTime = 0f,
					EndConditions = System.Array.Empty<SmartConditionWrapper>(),
					ShowTimer = false,
					SpawnOnlyWhileTimer = false,
					NoLootDrops = true,
					Objective = "ЧАС ПИК: припасов больше не будет. Сколько вы продержитесь?",
				},
			};
			var config = Config($"{ConfigFolder}/{AssetName}.asset", stages, new Vector2(12f, 75f),
				new[] { "Pistol", "SMG", "Shotgun", "AR", "Revolver" }, System.Array.Empty<string>());
			var serialized = new SerializedObject(config);
			serialized.FindProperty("_dineryMusic").objectReferenceValue =
				AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/Level/mus_dinery.mp3");
			serialized.ApplyModifiedPropertiesWithoutUndo();
			return config;
		}

		// Timed survival stage: spawning speeds up by speedUp over the stage (SpawnPointSystem lerps the cooldown).
		private static DifficultyStage Timed(DifficultyLevel level, float seconds, float rest, float speedUp, float interSpawn,
			string objective) => new()
		{
			DifficultyLevel = level,
			DifficultyTimer = seconds,
			SpeedMultiplier = speedUp,
			InterSpawnCooldown = interSpawn,
			RestTime = rest,
			EndConditions = System.Array.Empty<SmartConditionWrapper>(),
			ShowTimer = true,
			SpawnOnlyWhileTimer = false,
			Objective = objective,
		};

		// Per spawn point cooldowns (s) per stage; level7 = rush hour.
		private static MobEntry[] Mobs() => new[]
		{
			Mob("Slow", 3f, (DifficultyLevel.level1, 2.6f), (DifficultyLevel.level2, 2.4f), (DifficultyLevel.level3, 2.6f),
				(DifficultyLevel.level4, 2.8f), (DifficultyLevel.level5, 3f), (DifficultyLevel.level6, 3f), (DifficultyLevel.level7, 2.5f)),
			Mob("Fast", 3f, (DifficultyLevel.level1, 5f), (DifficultyLevel.level2, 3f), (DifficultyLevel.level3, 2.2f),
				(DifficultyLevel.level4, 1.8f), (DifficultyLevel.level5, 1.5f), (DifficultyLevel.level6, 1.2f), (DifficultyLevel.level7, 0.8f)),
			Mob("SlowStrong", 1f, (DifficultyLevel.level2, 6f), (DifficultyLevel.level3, 5f), (DifficultyLevel.level4, 5f),
				(DifficultyLevel.level5, 5f), (DifficultyLevel.level6, 4f), (DifficultyLevel.level7, 3f)),
			Mob("Fatman", 1f, (DifficultyLevel.level3, 8f), (DifficultyLevel.level4, 7f), (DifficultyLevel.level5, 6f),
				(DifficultyLevel.level6, 5f), (DifficultyLevel.level7, 3.5f)),
			Mob("GunnerBare", 0.7f, (DifficultyLevel.level4, 12f), (DifficultyLevel.level5, 10f), (DifficultyLevel.level6, 8f),
				(DifficultyLevel.level7, 5f)),
			Mob("Grenadier", 0.4f, (DifficultyLevel.level5, 16f), (DifficultyLevel.level6, 12f), (DifficultyLevel.level7, 8f)),
			Mob("FatmanStrong", 0.6f, (DifficultyLevel.level5, 14f), (DifficultyLevel.level6, 10f), (DifficultyLevel.level7, 5f)),
			Mob("GunnerMob", 0.5f, (DifficultyLevel.level6, 12f), (DifficultyLevel.level7, 6f)),
			// Elite grenadier (red shrapnel grenades): EliteGrenadierRevolverBuilder.
			Mob("GrenadierElite", 0.3f, (DifficultyLevel.level6, 20f), (DifficultyLevel.level7, 10f)),
			// Mold blob (rolls, sticky toxic trail, splits on death): Tools ▸ Crowds ▸ Content ▸ Build Mold Blob.
			Mob(MoldBlobBuilder.BigId, 0.5f, (DifficultyLevel.level2, 18f), (DifficultyLevel.level3, 14f),
				(DifficultyLevel.level4, 12f), (DifficultyLevel.level5, 10f), (DifficultyLevel.level6, 9f), (DifficultyLevel.level7, 7f)),
		};

		// ================================================================== level

		private static GameObject BuildLevel(LevelConfig config)
		{
			_spawnCounter = 0;
			var l = Begin(Name, new Rect(-LotX - 1f, -LotZ - 1f, LotX * 2f + 2f, LotZ * 2f + 2f), _asphalt);
			var paint = new GroundPainter();

			// --- Sound barrier with 10 plain gaps; a MobOnly strip of asphalt to the trees behind each ---
			const float doorW = 4f;
			float[] longDoors = { -40f, 0f, 40f };
			float[] shortDoors = { -25f, 25f };
			WallWithGaps(l.Walls, "Barrier_S", new Vector2(-LotX, -LotZ), new Vector2(LotX, -LotZ), WallHFar, _barrier, _barrierCap,
				doorW, Along(longDoors, LotX));
			WallWithGaps(l.Walls, "Barrier_N", new Vector2(-LotX, LotZ), new Vector2(LotX, LotZ), WallHNear, _barrier, _barrierCap,
				doorW, Along(longDoors, LotX));
			WallWithGaps(l.Walls, "Barrier_W", new Vector2(-LotX, -LotZ), new Vector2(-LotX, LotZ), WallHFar, _barrier, _barrierCap,
				doorW, Along(shortDoors, LotZ));
			WallWithGaps(l.Walls, "Barrier_E", new Vector2(LotX, -LotZ), new Vector2(LotX, LotZ), WallHNear, _barrier, _barrierCap,
				doorW, Along(shortDoors, LotZ));

			var mobs = Mobs();
			foreach (float x in longDoors)
			{
				Spawn(l.Spawns, "AlleyS", FenceGap(l.Props, $"Alley_S_{x:0}", V(x, -LotZ), Vector3.forward, doorW, AlleyDepth, _asphalt), mobs);
				Spawn(l.Spawns, "AlleyN", FenceGap(l.Props, $"Alley_N_{x:0}", V(x, LotZ), Vector3.back, doorW, AlleyDepth, _asphalt), mobs);
				Hatching(paint, new Vector2(x, -LotZ + 1.5f), new Vector2(0f, 1f), doorW);
				Hatching(paint, new Vector2(x, LotZ - 1.5f), new Vector2(0f, -1f), doorW);
			}
			foreach (float z in shortDoors)
			{
				Spawn(l.Spawns, "AlleyW", FenceGap(l.Props, $"Alley_W_{z:0}", V(-LotX, z), Vector3.right, doorW, AlleyDepth, _asphalt), mobs);
				Spawn(l.Spawns, "AlleyE", FenceGap(l.Props, $"Alley_E_{z:0}", V(LotX, z), Vector3.left, doorW, AlleyDepth, _asphalt), mobs);
				Hatching(paint, new Vector2(-LotX + 1.5f, z), new Vector2(1f, 0f), doorW);
				Hatching(paint, new Vector2(LotX - 1.5f, z), new Vector2(-1f, 0f), doorW);
			}

			// --- The diner + its apron ---
			Diner(l.Props, paint);
			PineBorder(l.Props, Name, -LotX, LotX, LotZ);
			// Mobs also come out of the diner: kitchen back door and front entrance (same mob list as the gates).
			foreach (var (area, xz) in DineryDoorSpawns.DoorSpawns)
				Spawn(l.Spawns, area, V(xz.x, xz.y), mobs);
			PylonSign(l.Props, PylonAt);

			// --- Parking: bay rows, parked cars, light poles, lane paint ---
			var cars = LoadCars();
			var poles = new GameObject("PolesTemp");
			Parking(l.Props, paint, cars, poles.transform);
			Combine(poles, l.Props, $"{Name}_LightPoles", castShadows: true);
			LooseVehicles(l.Props);
			// No "looks open, is closed" gaps between cars (carved obstacles + 0.5 m agent radius).
			int removedCars = VehicleGapFixer.Resolve(l.Props, t => t.parent != null && t.parent.name == "ParkedCars");
			if (removedCars > 0)
				Debug.Log($"{Log} {removedCars} parked cars dropped: misleading gaps.");

			// Asphalt patches (repairs) — darker blobs breaking up the huge flat floor.
			int seed = 11;
			for (int i = 0; i < 26; i++)
			{
				seed = (seed * 1103515245 + 12345) & 0x7fffffff;
				float x = -60f + seed % 120;
				float z = -46f + (seed / 120) % 92;
				if (Mathf.Abs(x) < 14f && Mathf.Abs(z) < 10f)
					continue;
				float w = 2f + seed % 5, d = 1.5f + (seed / 7) % 4;
				paint.Rect(_asphaltPatch, 0.01f, x - w, x + w, z - d, z + d);
			}
			paint.Build(l.Root.transform, $"{Name}_Paint");

			// --- Mission: whole-lot zone (ammo fallback), stage loot, fallback points ---
			Zone(l.Mission, "lot", V(0f, 0f), new Vector3(LotX * 2f, 2f, LotZ * 2f));
			StageLootPoint(l.Loot, "Start", V(13f, -2.5f), DifficultyLevel.level1, 1f, Ammo(Caliber.Mm9, 30), Health(20));
			StageLootPoint(l.Loot, "Entrance", V(13f, 2.5f), DifficultyLevel.level3, 1.4f,
				Weapon("Shotgun"), Ammo(Caliber.Gauge12, 24), Health(30));
			StageLootPoint(l.Loot, "BackDoor", V(-12.5f, 0f), DifficultyLevel.level4, 1.4f,
				Weapon("AR"), Ammo(Caliber.None, 40), Ammo(Caliber.Gauge12, 16));
			StageLootPoint(l.Loot, "WestLot", V(-24f, 13.5f), DifficultyLevel.level5, 1.4f,
				Grenade(), Grenade(), Health(40), Bonus("shield"));
			StageLootPoint(l.Loot, "LastOrder", V(13f, 0f), DifficultyLevel.level6, 1.6f,
				Ammo(Caliber.None, 60), Health(50), Grenade(), Bonus("rage"));
			foreach (var p in new[] { V(14f, 7f), V(-6f, -7f), V(30f, -12f), V(-30f, 12f), V(30f, 30f), V(-30f, -30f), V(52f, -30f), V(-38f, 30f) })
				FallbackPoint(l, p);

			return VenueKit.Finish(l, config, V(15f, 0f), -90f, $"{LevelFolder}/{Name}.prefab");
		}

		// Positions along a wall from its start (−half) for WallWithGaps.
		private static float[] Along(float[] coords, float half)
		{
			var r = new float[coords.Length];
			for (int i = 0; i < coords.Length; i++)
				r[i] = coords[i] + half;
			return r;
		}

		// Yellow/black keep-clear hatching in front of an alley gap.
		private static void Hatching(GroundPainter g, Vector2 c, Vector2 inward, float width)
		{
			var side = new Vector2(-inward.y, inward.x);
			for (int k = -2; k <= 2; k++)
			{
				var a = c + side * (k * width * 0.22f) - inward * 1f;
				g.Line(_lineYellow, 0.02f, a, a + inward * 2.2f + side * 0.9f, 0.3f);
			}
		}

		// ================================================================== diner

		private static void Diner(Transform parent, GroundPainter paint)
		{
			// Concrete apron with a red curb, an entrance walk and a patch of grass on both ends.
			paint.Rect(_concrete, 0.03f, -DinerHalfX - 3.5f, DinerHalfX + 4.5f, -DinerHalfZ - 3f, DinerHalfZ + 3f);
			paint.Rect(_grass, 0.04f, -DinerHalfX - 3.2f, -DinerHalfX - 0.3f, DinerHalfZ + 0.6f, DinerHalfZ + 2.7f);
			paint.Rect(_grass, 0.04f, DinerHalfX + 1.2f, DinerHalfX + 4.2f, -DinerHalfZ - 2.7f, -DinerHalfZ - 0.6f);
			foreach (float s in new[] { -1f, 1f })
				paint.Line(_curb, 0.04f, new Vector2(-DinerHalfX - 3.5f, s * (DinerHalfZ + 3f)), new Vector2(DinerHalfX + 4.5f, s * (DinerHalfZ + 3f)), 0.25f);
			paint.Line(_curb, 0.04f, new Vector2(-DinerHalfX - 3.5f, -DinerHalfZ - 3f), new Vector2(-DinerHalfX - 3.5f, DinerHalfZ + 3f), 0.25f);
			paint.Line(_curb, 0.04f, new Vector2(DinerHalfX + 4.5f, -DinerHalfZ - 3f), new Vector2(DinerHalfX + 4.5f, DinerHalfZ + 3f), 0.25f);
			var root = Child(parent, "Diner");
			root.position = V(0f, 0f);
			DinerShell(root);
			float L = DinerHalfX * 2f, W = DinerHalfZ * 2f, ex = DinerHalfX + 1.1f;

			// Solid: body + kitchen + vestibule (carve, stop bullets).
			var body = Child(root, "Solid_Body");
			Solid(body.gameObject, new Vector3(0, 1.6f, 0), new Vector3(L + 0.6f, 3.2f, W + 0.6f), blocksBullets: true);
			var kitchen = Child(root, "Solid_Kitchen");
			Solid(kitchen.gameObject, new Vector3(-L * 0.5f - 1.2f, 1.5f, -1.2f), new Vector3(2.5f, 3f, 5.1f), blocksBullets: true);
			var vest = Child(root, "Solid_Vestibule");
			Solid(vest.gameObject, new Vector3(ex, 1.35f, 0), new Vector3(2.3f, 2.7f, 3.3f), blocksBullets: true);

			// Behind the kitchen: two dumpsters, a grease bin and four crates (breakable, loot).
			// Breakable steel dumpsters (Tools ▸ Crowds ▸ Content ▸ Build Dumpster): very tough, valuable loot inside.
			DumpsterBuilder.Place(parent, To3(new Vector2(-DinerHalfX - 4.6f, 3.4f)), 90f);
			DumpsterBuilder.Place(parent, To3(new Vector2(-DinerHalfX - 4.6f, 6.4f)), 84f);
			var crate = AssetDatabase.LoadAssetAtPath<GameObject>(CratePrefabPath);
			if (crate != null)
				foreach (var (p, i) in new[] { (new Vector2(-DinerHalfX - 3.2f, -5.6f), 0), (new Vector2(-DinerHalfX - 4.6f, -6.4f), 1),
					         (new Vector2(DinerHalfX + 3.4f, -6.3f), 2), (new Vector2(-2f, DinerHalfZ + 2.2f), 3) })
				{
					var c = (GameObject)PrefabUtility.InstantiatePrefab(crate, parent);
					c.name = $"Crate_{i + 1}";
					c.transform.SetPositionAndRotation(To3(p), Quaternion.Euler(0, 13f + i * 41f, 0));
					c.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				}
		}

		[MenuItem("Tools/Crowds/Level Tools/Refresh Roadside Scenery")]
		public static void RefreshScenery()
		{
			Init();
			CreateDineryMaterials();
			foreach (string level in new[] { Name, "Level_01b_TrailerPark" })
			{
				string path = $"{LevelFolder}/{level}.prefab";
				var root = PrefabUtility.LoadPrefabContents(path);
				try
				{
					var props = System.Array.Find(root.GetComponentsInChildren<Transform>(true), t => t.name == "Props");
					if (props.Find("PineBorder")) Object.DestroyImmediate(props.Find("PineBorder").gameObject);
					if (level == Name)
					{
						var diner = props.Find("Diner");
						Object.DestroyImmediate(diner.Find(Name + "_Diner").gameObject);
						DinerShell(diner);
						PineBorder(props,Name,-LotX,LotX,LotZ);
					}
					else PineBorder(props,level,-104,0,24);
					PrefabUtility.SaveAsPrefabAsset(root,path);
				}
				finally { PrefabUtility.UnloadPrefabContents(root); }
			}
			AssetDatabase.SaveAssets();
		}

		private static void DinerShell(Transform root)
		{
			var temp = new GameObject("DinerTemp");
			temp.transform.position = V(0f, 0f);
			var t = temp.transform;
			var id = Quaternion.identity;
			float L = DinerHalfX * 2f, W = DinerHalfZ * 2f;
			// Body: plinth, steel skirt with a red stripe, a band of warm windows with mullions, steel fascia, barrel roof.
			Primitive(PrimitiveType.Cube, "Plinth", t, _concrete, new Vector3(0, 0.15f, 0), id, new Vector3(L + 0.6f, 0.3f, W + 0.6f));
			Primitive(PrimitiveType.Cube, "Skirt", t, _skirt, new Vector3(0, 0.8f, 0), id, new Vector3(L, 1f, W));
			Primitive(PrimitiveType.Cube, "SkirtStripe", t, _redTrim, new Vector3(0, 0.95f, 0), id, new Vector3(L + 0.04f, 0.28f, W + 0.04f));
			Primitive(PrimitiveType.Cube, "Windows", t, _windowWarm, new Vector3(0, 1.9f, 0), id, new Vector3(L - 0.04f, 1.2f, W - 0.04f));
			for (float x = -L * 0.5f; x <= L * 0.5f + 0.01f; x += 1.5f)
				foreach (float s in new[] { -1f, 1f })
					Primitive(PrimitiveType.Cube, "Mullion", t, _chrome, new Vector3(x, 1.9f, s * W * 0.5f), id, new Vector3(0.12f, 1.2f, 0.1f));
			for (float z = -W * 0.5f; z <= W * 0.5f + 0.01f; z += 1.25f)
				foreach (float s in new[] { -1f, 1f })
					Primitive(PrimitiveType.Cube, "Mullion", t, _chrome, new Vector3(s * L * 0.5f, 1.9f, z), id, new Vector3(0.1f, 1.2f, 0.12f));
			Primitive(PrimitiveType.Cube, "Fascia", t, _steel, new Vector3(0, 2.85f, 0), id, new Vector3(L + 0.1f, 0.7f, W + 0.1f));
			Primitive(PrimitiveType.Cube, "FasciaStripe", t, _redTrim, new Vector3(0, 2.85f, 0), id, new Vector3(L + 0.14f, 0.18f, W + 0.14f));
			Primitive(PrimitiveType.Cube, "Eave", t, _roof, new Vector3(0, 3.25f, 0), id, new Vector3(L + 0.6f, 0.12f, W + 0.6f));
			Primitive(PrimitiveType.Cylinder, "BarrelRoof", t, _steel, new Vector3(0, 3.25f, 0), Quaternion.Euler(0, 0, 90),
				new Vector3(2.4f, L - 0.4f, W - 0.2f)); // rotated: x = vertical diameter, z = depth
			// Kitchen block at the back (−X) with a steel door, AC units and an exhaust hood on the roof.
			Primitive(PrimitiveType.Cube, "Kitchen", t, _kitchen, new Vector3(-L * 0.5f - 1.2f, 1.5f, -1.2f), id, new Vector3(2.4f, 3f, 5f));
			Primitive(PrimitiveType.Cube, "BackDoor", t, _dumpster, new Vector3(-L * 0.5f - 2.42f, 1.05f, -1.2f), id, new Vector3(0.06f, 2.1f, 1f));
			foreach (var (x, z) in new[] { (-4.5f, -2.5f), (-1.5f, -2.8f), (4f, -2.6f) })
			{
				// Condenser on the Town_Utility atlas (fan on top, grille, riveted panels).
				var ac = new UvMesh();
				// Top-discharge: the fan on top, plain panels on every side.
				UtilityAtlas.Condenser(ac, new Vector3(x, 4.3f, z), Vector3.right, Vector3.forward, new Vector3(0.6f, 0.4f, 0.6f), topFan: true);
				ac.Attach(t, "AC", _acUnit);
			}
			Primitive(PrimitiveType.Cube, "Hood", t, _galvanized, new Vector3(-L * 0.5f - 1.2f, 3.5f, -1.2f), id, new Vector3(1f, 1f, 1f));
			// Entrance vestibule at the front (+X): steel box, glass doors, red awning.
			float ex = L * 0.5f + 1.1f;
			Primitive(PrimitiveType.Cube, "Vestibule", t, _steel, new Vector3(ex, 1.35f, 0), id, new Vector3(2.2f, 2.7f, 3.2f));
			// The story diner's doors are leaves of their own (a cutscene opens one of them): StoryDoors.
			bool leaves = Name == StoryName;
			if (!leaves)
			{
				Primitive(PrimitiveType.Cube, "Doors", t, _doorGlass, new Vector3(ex + 1.11f, 1.15f, 0), id, new Vector3(0.04f, 2.1f, 1.9f));
				Primitive(PrimitiveType.Cube, "DoorFrame", t, _chrome, new Vector3(ex + 1.14f, 1.15f, 0), id, new Vector3(0.03f, 2.1f, 0.08f));
			}
			Primitive(PrimitiveType.Cube, "Awning", t, _awning, new Vector3(ex + 0.6f, 2.85f, 0), Quaternion.Euler(0, 0, -12f), new Vector3(3.2f, 0.12f, 4.2f));
			RoadsideDetails(t, ex, leaves);
			RoofSign(t);
			Combine(temp, root, $"{Name}_Diner", castShadows: true);
			if (leaves)
			{
				StoryDoors(root, ex);
				StoryWindow(root);
			}
		}

		// Atlas coordinates in pixels from the top left. One material for all printed and embossed surfaces.
		/// <param name="leaves">The door leaves are made apart (StoryDoors): no push bars, handles and kick plates here.</param>
		private static void RoadsideDetails(Transform t, float ex, bool leaves)
		{
			var mat = Mat("Diner_Roadside", Color.white, .12f, .34f);
			var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>($"{MaterialFolder}/Diner_Roadside.png");
			mat.SetTexture("_BaseMap", atlas);
			mat.SetTexture("_MainTex", atlas);
			mat.EnableKeyword("_EMISSION");
			mat.SetTexture("_EmissionMap", atlas);
			mat.SetColor("_EmissionColor", new Color(.22f,.19f,.15f));
			EditorUtility.SetDirty(mat);
			var mesh = new UvMesh();
			Rect Tile(int x, int y, int w, int h) => new((x + 3) / 1024f, (1027 - y - h) / 1024f, (w - 6) / 1024f, (h - 6) / 1024f);
			void Panel(Vector3 c, Vector3 u, Vector3 v, Rect uv)
			{
				u *= .5f;
				v *= .5f;
				mesh.Quad(c-u-v, c+u-v, c+u+v, c-u+v, uv, Vector3.Cross(v,u));
			}
			void Box(Material m, Vector3 c, Vector3 size) =>
				Primitive(PrimitiveType.Cube, "Trim", t, m, c, Quaternion.identity, size);
			var up = Vector3.up;
			var right = Vector3.forward;
			foreach (float sign in new[] { -1f, 1f })
			{
				// The windows stay plain: the warm band of DinerShell; the corrugated sheet under them is its skirt.
				Box(_chrome, new(0, 1.28f, sign * 5.055f), new(18.25f,.082f,.155f));
				Box(_chrome, new(sign * 9.055f, 1.28f, 0), new(.155f,.082f,10.25f));
				Box(_chrome, new(ex + 1.145f, 1.16f, sign * .95f), new(.084f,2.18f,.077f));
				if (leaves)
					continue;
				Box(_chrome, new(ex + 1.15f, 1.14f, sign * .48f), new(.032f,.066f,.88f));
				Box(_chrome, new(ex + 1.2f, 1.07f, sign * .144f), new(.1f,.58f,.05f));
				Box(_redTrim, new(ex + 1.154f, .251f, sign * .48f), new(.04f,.3f,.89f));
			}
			// Standing seams follow the barrel vault.
			Vector3 Roof(float x, float angle) => new(x,3.25f + 1.217f * Mathf.Cos(angle),4.925f * Mathf.Sin(angle));
			for (int i = 0; i < 10; i++)
			{
				float a = (i-5) * Mathf.PI / 10f, b = a + Mathf.PI / 10f;
				for (int j = 0; j < 6; j++)
				{
					float x = (j-3) * 2.94f;
					mesh.Quad(Roof(x,a), Roof(x+2.94f,a), Roof(x+2.94f,b), Roof(x,b), Tile(512,512,512,512), up);
				}
			}
			Awning(t, ex);
			Box(_roof, new(11.84f,.064f,0), new(1.05f,.042f,2.1f));
			Box(_redTrim, new(12.28f,.089f,0), new(.043f,.015f,1.98f));
			Box(_chrome, new(11.27f,2.25f,0), new(.10f,.11f,2.02f));
			// The menu by the door stays as it is: every dish and price of it.
			Box(_menuBoard,new(11.43f,.93f,2.02f),new(.105f,1.48f,1.12f));
			Panel(new(11.49f,.93f,2.02f),right * 1.1f,up * 1.46f,Tile(0,0,384,512));
			foreach (float z in new[] { 1.46f, 2.58f })
			{
				Box(_redTrim,new(11.43f,.87f,z),new(.13f,1.67f,.065f));
				Box(_roof,new(11.43f,.076f,z),new(.55f,.08f,.1f));
			}
			mesh.Attach(t,"Roadside",mat);
			WallSigns(t, ex);
		}

		// ------------------------------------------------------------------ signs (atlas Dinery_Signs_v3, ArtSource/DineryExterior.md)

		// Outlines in pixels of the 1254² atlas, from its top left; hub = a point inside that sees the whole outline.
		private static readonly (Vector2 hub, Vector2[] rim) NameArt = (new(626f, 155f), Px(81,10, 1172,10, 1187,14, 1212,29, 1231,52, 1241,77,
			1242,229, 1228,262, 1209,283, 1188,294, 1166,299, 80,298, 60,292, 39,279, 21,257, 12,235, 10,81, 22,50, 36,33, 53,20));
		private static readonly (Vector2 hub, Vector2[] rim) CupArt = (new(930f, 700f), Px(952,428, 962,434, 968,450, 968,493, 989,502, 1002,516,
			1028,525, 1044,545, 1047,573, 1039,595, 1023,613, 1023,657, 1098,658, 1111,666, 1112,754, 1109,762, 1086,769, 761,767, 753,757,
			753,671, 759,661, 767,658, 811,657, 813,621, 837,600, 835,515, 846,502, 884,487, 888,468, 911,450, 919,430));
		private static readonly (Vector2 hub, Vector2[] rim) ArrowArt = (new(1060f, 860f), Px(1040,783, 1051,786, 1143,858, 1138,865, 1044,935,
			1035,933, 1033,900, 715,901, 709,897, 708,826, 713,821, 1034,821, 1034,789));
		private static readonly (Vector2 hub, Vector2[] rim) PosterArt = (new(335f, 836f), Px(70,454, 600,454, 613,468, 613,1204, 600,1217, 70,1217, 57,1204, 57,468));
		private static readonly (Vector2 hub, Vector2[] rim) OpenArt = (new(917f, 1077f), Oval(new(917f, 1077f), 200f, 145f, 28));

		// The bulbs painted on the arrow: domes of glass over them, so they light up by themselves.
		private static readonly float[] ArrowBulbs = { 755.6f, 806.9f, 859.7f, 911.1f, 962.6f, 1014f, 1069f };
		private const float ArrowBulbY = 858.5f;

		/// <summary>The roadside sign at the front corner of the apron: in front of the diner, where the camera of the game sees it.</summary>
		private static readonly Vector2 PylonAt = new(11f, -7f);

		private static Vector2[] Px(params float[] xy)
		{
			var points = new Vector2[xy.Length / 2];
			for (int i = 0; i < points.Length; i++)
				points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
			return points;
		}

		private static Vector2[] Oval(Vector2 centre, float rx, float ry, int sides)
		{
			var points = new Vector2[sides];
			for (int i = 0; i < sides; i++)
				points[i] = centre + new Vector2(Mathf.Cos(2f * Mathf.PI * i / sides) * rx, Mathf.Sin(2f * Mathf.PI * i / sides) * ry);
			return points;
		}

		private static Vector2 SignUv(Vector2 px) => new(px.x / 1254f, 1f - px.y / 1254f);

		/// <summary>A sign cut out along its outline, so that the black of the atlas stays off: the picture in front, <paramref name="body"/>
		/// on the edge and the back. <paramref name="anchor"/> (atlas pixels) comes to <paramref name="at"/>, on the front plane.</summary>
		private static void Plate(Transform t, string name, (Vector2 hub, Vector2[] rim) art, Vector2 anchor, Vector3 at, Vector3 normal,
			float metresPerPixel, float depth, Material picture, Material body)
		{
			var right = Vector3.Cross(normal, Vector3.up); // of someone looking at the sign
			Vector3 Point(Vector2 px, float back) =>
				at + (right * (px.x - anchor.x) - Vector3.up * (px.y - anchor.y)) * metresPerPixel - normal * back;
			int n = art.rim.Length;
			Vector3[] front = new Vector3[n], rear = new Vector3[n];
			Vector2[] uv = new Vector2[n], plain = new Vector2[n];
			for (int i = 0; i < n; i++)
			{
				front[i] = Point(art.rim[i], 0f);
				rear[i] = Point(art.rim[i], depth);
				uv[i] = SignUv(art.rim[i]);
			}
			UvMesh face = new(), box = new();
			face.Fan(Point(art.hub, 0f), SignUv(art.hub), front, uv, normal);
			box.Fan(Point(art.hub, depth), Vector2.zero, rear, plain, -normal);
			for (int i = 0; i < n; i++)
			{
				int j = (i + 1) % n;
				// Out of the outline, whichever way it runs.
				Vector3 edge = front[j] - front[i], outward = Vector3.Cross(edge, normal);
				if (SignedArea(art.rim) < 0f)
					outward = -outward;
				box.Quad(rear[i], rear[j], front[j], front[i], new Rect(0f, 0f, 1f, 1f), outward);
			}
			face.Attach(t, name, picture);
			box.Attach(t, name + "_Body", body);
		}

		// A low-poly half of a ball on a sign that faces +X.
		private static void Dome(Transform t, Vector3 at, float radius, float height)
		{
			const int sides = 8, rings = 3;
			var dome = new UvMesh();
			Vector3 P(int ring, int side)
			{
				float up = 0.5f * Mathf.PI * ring / rings, round = 2f * Mathf.PI * side / sides;
				return at + new Vector3(Mathf.Sin(up) * height, Mathf.Cos(up) * radius * Mathf.Cos(round), Mathf.Cos(up) * radius * Mathf.Sin(round));
			}
			for (int r = 0; r < rings; r++)
				for (int s = 0; s < sides; s++)
					dome.Quad(P(r, s), P(r, s + 1), P(r + 1, s + 1), P(r + 1, s), new Rect(0f, 0f, 1f, 1f), (P(r, s) + P(r + 1, s + 1)) * 0.5f - at);
			dome.Attach(t, "Bulb", _signBulb);
		}

		// Positive = clockwise as the picture is seen (its y runs down).
		private static float SignedArea(Vector2[] rim)
		{
			float sum = 0f;
			for (int i = 0; i < rim.Length; i++)
			{
				Vector2 a = rim[i], b = rim[(i + 1) % rim.Length];
				sum += a.x * b.y - b.x * a.y;
			}
			return sum;
		}

		// "DINERY" on two posts over the front half of the roof, facing +X (reads along +Z on screen).
		private static void RoofSign(Transform t)
		{
			const float x = 6.7f, y = 5.68f;
			Plate(t, "RoofSign", NameArt, NameArt.hub, new Vector3(x, y, 0f), Vector3.right, 0.0075f, 0.34f, _signsLit, _chrome);
			foreach (float z in new[] { -2.6f, 2.6f })
			{
				Primitive(PrimitiveType.Cube, "Post", t, _galvanized, new Vector3(x - 0.17f, 4.5f, z), Quaternion.identity, new Vector3(0.24f, 0.7f, 0.4f));
				Primitive(PrimitiveType.Cube, "PostFoot", t, _galvanized, new Vector3(x - 0.17f, 4.3f, z), Quaternion.identity, new Vector3(0.6f, 0.12f, 0.76f));
			}
		}

		// Red canvas over the entrance: cloth on top, "ALL DAY BREAKFAST" along the front edge.
		private static void Awning(Transform t, float ex)
		{
			var rot = Quaternion.Euler(0f, 0f, -12f); // of the "Awning" slab in DinerShell
			var centre = new Vector3(ex + 0.6f, 2.85f, 0f);
			Vector3 down = rot * Vector3.right, up = rot * Vector3.up, across = Vector3.forward * 2.1f;
			var cloth = new UvMesh();
			var top = centre + up * 0.064f;
			cloth.Quad(top + down * 1.6f - across, top + down * 1.6f + across, top - down * 1.6f + across, top - down * 1.6f - across,
				new Rect(0f, 0f, 3f, 2.286f), up); // a tile = 1.4 m
			cloth.Attach(t, "Canvas", _canvas);
			const float height = 0.35f;
			var edge = centre + down * 1.6f + new Vector3(0.01f, -0.08f, 0f);
			Primitive(PrimitiveType.Cube, "Valance", t, _awning, edge, Quaternion.identity, new Vector3(0.06f, height, 4.22f));
			var words = new UvMesh();
			Vector2 from = SignUv(new Vector2(21f, 417f)), to = SignUv(new Vector2(1233f, 319f));
			var face = edge + Vector3.right * 0.034f;
			var half = Vector3.up * height * 0.5f;
			words.Quad(face - across - half, face + across - half, face + across + half, face - across + half,
				Rect.MinMaxRect(from.x, from.y, to.x, to.y), Vector3.right);
			words.Attach(t, "AllDayBreakfast", _signsPrint);
		}

		// What hangs on the walls: the breakfast poster on the side of the vestibule the camera sees, the OPEN 24/7 neon on the
		// window right of the door (the pane shot out in the story is on the left), grime along the plinth.
		private static void WallSigns(Transform t, float ex)
		{
			Plate(t, "Poster", PosterArt, PosterArt.hub, new Vector3(ex, 0.99f, 1.635f), Vector3.forward, 0.00172f, 0.04f, _signsPrint, _galvanized);
			Plate(t, "Open247", OpenArt, OpenArt.hub, new Vector3(DinerHalfX + 0.16f, 1.9f, 3.55f), Vector3.right, 0.004f, 0.08f, _signsLit, _chrome);
			var grime = new UvMesh();
			const float bottom = 0.02f, top = 0.29f, tile = 1.2f, v0 = 0.02f, v1 = 0.98f;
			float x = DinerHalfX + 0.31f, z = DinerHalfZ + 0.31f;
			foreach (float s in new[] { -1f, 1f })
			{
				grime.Quad(new(-x, bottom, s * z), new(x, bottom, s * z), new(x, top, s * z), new(-x, top, s * z),
					Rect.MinMaxRect(0f, v0, 2f * x / tile, v1), Vector3.forward * s);
				grime.Quad(new(s * x, bottom, -z), new(s * x, bottom, z), new(s * x, top, z), new(s * x, top, -z),
					Rect.MinMaxRect(0.37f, v0, 0.37f + 2f * z / tile, v1), Vector3.right * s);
			}
			grime.Attach(t, "Grime", _rust);
		}

		// Roadside sign: a cup of coffee with 24/7 and an arrow to the entrance. Low enough for the camera of the game (it is 11 m
		// up), high enough to walk under. Solid foot only.
		private static void PylonSign(Transform parent, Vector2 p)
		{
			var root = Child(parent, "PylonSign");
			root.position = To3(p);
			var temp = new GameObject("PylonTemp");
			temp.transform.position = To3(p);
			var t = temp.transform;
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cylinder, "Foot", t, _concrete, new Vector3(0, 0.4f, 0), id, new Vector3(1.2f, 0.8f, 1.2f));
			Primitive(PrimitiveType.Cylinder, "Pole", t, _poleMetal, new Vector3(0, 2.7f, 0), id, new Vector3(0.36f, 4f, 0.36f));
			const float front = 0.36f;
			Plate(t, "Arrow", ArrowArt, new Vector2(925f, 860f), new Vector3(front, 3.07f, 0f), Vector3.right, 0.0075f, 0.18f, _signsLit, _redTrim);
			foreach (float px in ArrowBulbs)
				Dome(t, new Vector3(front - 0.005f, 3.07f + (860f - ArrowBulbY) * 0.0075f, (px - 925f) * 0.0075f), 0.1f, 0.085f);
			Plate(t, "Cup", CupArt, new Vector2(932f, 769f), new Vector3(front, 3.76f, 0f), Vector3.right, 0.0084f, 0.18f, _signsLit, _redTrim);
			Combine(temp, root, $"{Name}_Pylon", castShadows: true);
			var solid = Child(root, "Solid");
			Solid(solid.gameObject, new Vector3(0, 0.4f, 0), new Vector3(1.3f, 0.8f, 1.3f), blocksBullets: true);
		}

		// ================================================================== parking

		private static List<GameObject> LoadCars()
		{
			var cars = new List<GameObject>();
			foreach (var n in new[] { "Sedan_Red", "Sedan_Silver", "Pickup_Teal", "Sedan_Navy", "Pickup_Red" })
			{
				var car = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{n}.prefab");
				if (car != null)
					cars.Add(car);
			}
			if (cars.Count == 0)
				Debug.LogWarning($"{Log} No vehicle prefabs in {VehicleFolder} (run Build Street Vehicles) — empty parking.");
			return cars;
		}

		private static void PlaceCar(Transform parent, GameObject prefab, Vector3 pos, float yaw)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			go.name = prefab.name;
			go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
		}

		// Deterministic hash → [0, 1).
		private static float Hash(int a, int b)
		{
			unchecked
			{
				uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ 0x9e3779b9u;
				h ^= h >> 13;
				h *= 0x5bd1e995;
				h ^= h >> 15;
				return (h & 0xffffff) / (float)0x1000000;
			}
		}

		// Double bay rows (bays along X, cars nose-in along ±Z) with lanes between them; cross aisles every 20 m.
		// The band beside the diner (|z| < 8) gets one double row on each side of it.
		private static void Parking(Transform parent, GroundPainter paint, List<GameObject> cars, Transform poles)
		{
			var cars3 = Child(parent, "ParkedCars");
			int rowId = 0;
			// Double rows: centre line z, x span.
			bool story = Name == StoryName;
			var rows = new List<(float z, float x0, float x1)>();
			float end = LotX - 7f;
			foreach (float s in new[] { -1f, 1f })
			{
				rows.Add((s * 20.5f, -end, end));
				if (!story)
					rows.Add((s * 38.5f, -end, end));
			}
			if (!story) // the way to the entrance is open there (StoryApproach)
				rows.Add((0f, 18f, end));
			rows.Add((0f, -end, -19f));
			float[] crossAisles = { -40f, -20f, 0f, 20f, 40f };

			foreach (var (zc, x0, x1) in rows)
			{
				rowId++;
				// Centre divider line + the end islands (curb + grass) with a light pole each.
				foreach (float xe in new[] { x0 - 1.4f, x1 + 1.4f })
				{
					paint.Rect(_curb, 0.02f, xe - 1.1f, xe + 1.1f, zc - BayD + 0.4f, zc + BayD - 0.4f);
					paint.Rect(_grass, 0.03f, xe - 0.9f, xe + 0.9f, zc - BayD + 0.6f, zc + BayD - 0.6f);
					LightPole(poles, new Vector2(xe, zc));
					Solid(Child(parent, "Solid_PoleBase").gameObject, new Vector3(xe, FloorY + 0.4f, zc), new Vector3(0.8f, 0.8f, 0.8f), blocksBullets: true);
				}
				paint.Line(_lineWhite, 0.02f, new Vector2(x0, zc), new Vector2(x1, zc), 0.12f);

				int n = Mathf.FloorToInt((x1 - x0) / BayW);
				for (int i = 0; i <= n; i++)
				{
					float x = x0 + i * BayW;
					bool aisle = false;
					foreach (float a in crossAisles)
						aisle |= Mathf.Abs(x + BayW * 0.5f - a) < 3.2f;
					foreach (float side in new[] { -1f, 1f })
					{
						// Bay separator lines (skip inside the cross aisles).
						bool lineAisle = false;
						foreach (float a in crossAisles)
							lineAisle |= Mathf.Abs(x - a) < 3.2f;
						if (!lineAisle)
							paint.Line(_lineWhite, 0.02f, new Vector2(x, zc), new Vector2(x, zc + side * BayD), 0.12f);
						if (i == n || aisle || cars.Count == 0)
							continue;
						float hsh = Hash(rowId * 131 + i, side > 0 ? 7 : 3);
						if (hsh > 0.22f)
							continue; // empty bay — most of the lot is open (room to run)
						float cx = x + BayW * 0.5f + (hsh * 40f % 1f - 0.5f) * 0.25f;
						float cz = zc + side * (BayD * 0.5f + 0.1f);
						bool noseIn = hsh < 0.14f;
						float yaw = (side > 0 ? 0f : 180f) + (noseIn ? 0f : 180f) + (hsh * 100f % 1f - 0.5f) * 5f;
						PlaceCar(cars3, cars[(rowId * 7 + i) % cars.Count], new Vector3(cx, FloorY, cz), yaw);
					}
				}
				// Mid-row light poles at the cross aisles (on the divider).
				foreach (float a in crossAisles)
					// Not in line with a N/S gate on the outer rows: mobs leaving the gate read as coming out of the lamp.
					if (a > x0 + 4f && a < x1 - 4f && !DineryDoorSpawns.IsRemovedPole(new Vector2(a, zc)) &&
					    !(story && Mathf.Abs(a) % 40f < 1f)) // in line with its gates
					{
						LightPole(poles, new Vector2(a, zc));
						Solid(Child(parent, "Solid_PoleBase").gameObject, new Vector3(a, FloorY + 0.4f, zc), new Vector3(0.8f, 0.8f, 0.8f), blocksBullets: true);
					}
			}

			// Lane paint: direction arrows on the main lanes and stop bars at the cross aisles.
			foreach (float z in new[] { -29.5f, -11.5f, 11.5f, 29.5f, -46f, 46f })
				for (float x = -50f; x <= 50f; x += 25f)
					if (Mathf.Abs(z) < LotZ - 4f && Mathf.Abs(x) < LotX - 4f)
					Arrow(paint, _lineWhite, new Vector2(x, z), new Vector2(Mathf.Sign(z), 0f));
		}

		// Light pole: concrete base, steel pole, double head with emissive lamps (visual; the base is a separate solid).
		private static void LightPole(Transform poles, Vector2 p)
		{
			var id = Quaternion.identity;
			var at = new Vector3(p.x, FloorY, p.y);
			Primitive(PrimitiveType.Cylinder, "Base", poles, _concrete, at + new Vector3(0, 0.4f, 0), id, new Vector3(0.7f, 0.8f, 0.7f));
			Primitive(PrimitiveType.Cylinder, "Pole", poles, _poleMetal, at + new Vector3(0, 4.4f, 0), id, new Vector3(0.18f, 7.2f, 0.18f));
			Primitive(PrimitiveType.Cube, "Arm", poles, _poleMetal, at + new Vector3(0, 7.9f, 0), id, new Vector3(0.12f, 0.12f, 2.6f));
			foreach (float s in new[] { -1f, 1f })
			{
				Primitive(PrimitiveType.Cube, "Head", poles, _poleMetal, at + new Vector3(0, 7.85f, s * 1.3f), id, new Vector3(0.5f, 0.2f, 0.8f));
				Primitive(PrimitiveType.Cube, "Lamp", poles, _lampGlow, at + new Vector3(0, 7.74f, s * 1.3f), id, new Vector3(0.4f, 0.03f, 0.65f));
			}
		}

		// A few cars abandoned askew in the lanes + delivery vans by the diner: cover in the open.
		private static void LooseVehicles(Transform parent)
		{
			var root = Child(parent, "AbandonedVehicles");
			var pick = new[] { "Sedan_Silver", "Pickup_Red", "Sedan_Red", "Sedan_Navy", "Pickup_Teal", "Sedan_Silver" };
			var spots = new[] { (27f, 11.5f, 63f), (-35f, -12f, 118f), (8f, 29.5f, 77f), (-12f, -29.5f, -71f), (46f, -29f, 35f), (-48f, 29.5f, -40f) };
			for (int i = 0; i < spots.Length; i++)
			{
				var car = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{pick[i]}.prefab");
				if (car != null)
					PlaceCar(root, car, new Vector3(spots[i].Item1, FloorY, spots[i].Item2), spots[i].Item3);
			}
			var mail = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/Truck_Mail.prefab");
			if (mail != null)
				PlaceCar(root, mail, new Vector3(-16f, FloorY, -10.5f), 90f);
			var iceCream = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/Truck_IceCream.prefab");
			if (iceCream != null)
				PlaceCar(root, iceCream, new Vector3(-38f, FloorY, 11.5f), 95f);
		}

		// Chevron arrow on the floor at c pointing along dir.
		private static void Arrow(GroundPainter g, Material m, Vector2 c, Vector2 dir)
		{
			var side = new Vector2(-dir.y, dir.x);
			g.Line(m, 0.02f, c - dir * 1.2f, c + dir * 0.6f, 0.25f);
			g.Poly(m, 0.02f, new[] { c + dir * 1.4f, c + dir * 0.4f + side * 0.6f, c + dir * 0.4f - side * 0.6f });
		}

		// ================================================================== definition

		private static void BuildDefinition(GameObject prefab)
		{
			if (prefab == null)
				return;
			var definition = LoadOrCreate<LevelDefinition>(DefinitionPath);
			var so = new SerializedObject(definition);
			so.FindProperty("_levelPrefab").objectReferenceValue = prefab;
			so.FindProperty("_displayName").stringValue = DisplayName;
			var icon = CampaignSetup.LoadShotIcon(IconPath);
			if (icon != null)
				so.FindProperty("_icon").objectReferenceValue = icon;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(definition);

			var library = AssetDatabase.LoadAssetAtPath<LevelLibrary>(SurvivalLibraryPath);
			if (library == null)
			{
				Debug.LogWarning($"{Log} {SurvivalLibraryPath} not found — add {DefinitionPath} to the survival library by hand.");
				return;
			}
			var lso = new SerializedObject(library);
			var levels = lso.FindProperty("_levels");
			for (int i = 0; i < levels.arraySize; i++)
				if (levels.GetArrayElementAtIndex(i).objectReferenceValue == definition)
					return;
			levels.arraySize++;
			levels.GetArrayElementAtIndex(levels.arraySize - 1).objectReferenceValue = definition;
			lso.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(library);
		}

		// ================================================================== materials

		private static void CreateDineryMaterials()
		{
			_asphalt = Mat("Diner_Asphalt", new Color(0.2f, 0.2f, 0.21f), 0f, 0.12f);
			_asphaltPatch = Mat("Diner_AsphaltPatch", new Color(0.14f, 0.14f, 0.15f), 0f, 0.18f);
			_lineWhite = Mat("Diner_LineWhite", new Color(0.88f, 0.88f, 0.84f), 0f, 0.2f);
			_lineYellow = Mat("Diner_LineYellow", new Color(0.95f, 0.75f, 0.12f), 0f, 0.25f);
			_lineBlue = Mat("Diner_LineBlue", new Color(0.12f, 0.32f, 0.7f), 0f, 0.2f);
			_concrete = Mat("Diner_Concrete", new Color(0.62f, 0.61f, 0.58f), 0f, 0.12f);
			_curb = Mat("Diner_Curb", new Color(0.74f, 0.73f, 0.69f), 0f, 0.15f);
			_grass = Mat("Diner_Grass", new Color(0.22f, 0.36f, 0.16f), 0f, 0.1f);
			// Sound barrier: precast concrete panels (world UV, 2.5 m per tile), darker cap; kitchen in painted brick.
			_barrier = Mat("Diner_SoundBarrier", new Color(0.5f, 0.48f, 0.44f), 0f, 0.1f);
			LevelSurfaces.Tex(_barrier, LevelTextures.Concrete, new Color(0.5f, 0.48f, 0.44f), 2.5f);
			_barrierCap = Mat("Diner_BarrierCap", new Color(0.36f, 0.35f, 0.33f), 0f, 0.15f);
			LevelSurfaces.Tex(_barrierCap, LevelTextures.Concrete, new Color(0.36f, 0.35f, 0.33f), 1.5f);
			_kitchen = Mat("Diner_KitchenBrick", new Color(0.82f, 0.8f, 0.74f), 0f, 0.12f);
			LevelSurfaces.Tex(_kitchen, LevelTextures.BrickPainted, new Color(0.82f, 0.8f, 0.74f), 2f);
			_steel = Mat("Diner_Steel", new Color(0.78f, 0.8f, 0.82f), 0.85f, 0.7f);
			_chrome = Mat("Diner_Chrome", new Color(0.9f, 0.9f, 0.92f), 1f, 0.85f);
			_redTrim = Mat("Diner_RedTrim", new Color(0.75f, 0.06f, 0.08f), 0.2f, 0.6f);
			_windowWarm = Mat("Diner_WindowWarm", new Color(0.95f, 0.8f, 0.5f), 0f, 0.8f, new Color(1.4f, 1.05f, 0.55f));
			_roof = Mat("Diner_Roof", new Color(0.25f, 0.25f, 0.27f), 0.3f, 0.3f);
			_doorGlass = Mat("Diner_SmokedGlass", new Color(.21f, .34f, .37f), .22f, .78f, new Color(.044f, .071f, .074f));
			_poleMetal = Mat("Diner_PoleMetal", new Color(0.42f, 0.44f, 0.46f), 0.7f, 0.4f);
			_lampGlow = Mat("Diner_LampGlow", new Color(1f, 0.92f, 0.75f), 0f, 0.3f, new Color(3f, 2.6f, 1.9f));
			_dumpster = Mat("Diner_Dumpster", new Color(0.12f, 0.3f, 0.18f), 0.4f, 0.3f);
			_acUnit = UtilityAtlas.Material("Diner_ACUnit", new Color(0.92f, 0.92f, 0.92f));
			_menuBoard = Mat("Diner_MenuBoard", new Color(0.1f, 0.12f, 0.1f), 0f, 0.2f);
			_awning = Mat("Diner_Awning", new Color(0.8f, 0.1f, 0.1f), 0f, 0.35f);
			// The outside (T-011): corrugated skirt, galvanized hood and posts, awning cloth, grime, the atlas of signs lit and not.
			DinerProps.Textures();
			_skirt = Mat("Diner_SkirtMetal", new Color(0.74f, 0.76f, 0.78f), 0.6f, 0.5f);
			LevelSurfaces.Tex(_skirt, LevelTextures.MetalCorrugated, new Color(0.74f, 0.76f, 0.78f), 1.5f);
			_galvanized = Mat("Diner_Galvanized", new Color(0.6f, 0.61f, 0.62f), 0.6f, 0.4f);
			LevelSurfaces.Tex(_galvanized, LevelTextures.MetalGalvanized, new Color(0.6f, 0.61f, 0.62f), 1.5f);
			_canvas = Pictured("Diner_Canvas", "Dinery_Canvas", 0.1f);
			_signsPrint = Pictured("Diner_SignsPrint", "Dinery_Signs_v3", 0.2f);
			_signsLit = Pictured("Diner_SignsLit", "Dinery_Signs_v3", 0.3f);
			_signsLit.EnableKeyword("_EMISSION");
			// Its own map of the light (make_dinery_textures.py): the neon tubes and the letters of OPEN 24/7 at full, the boards dim.
			_signsLit.SetTexture("_EmissionMap", DinerProps.Picture("Dinery_Signs_Glow"));
			_signsLit.SetColor("_EmissionColor", Color.white * 3f);
			_signsLit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; // with None Unity drops _EMISSION on import
			_signBulb = Mat("Diner_SignBulb", new Color(1f, 0.86f, 0.55f), 0f, 0.3f, new Color(3.4f, 2.1f, 0.75f));
			_rust = Pictured("Diner_Grime", "Dinery_Rust", 0.05f);
			_rust.SetFloat("_AlphaClip", 1f);
			_rust.SetFloat("_Cutoff", 0.45f);
			_rust.EnableKeyword("_ALPHATEST_ON");
			_rust.SetOverrideTag("RenderType", "TransparentCutout");
			_rust.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
		}

		// A level material with a picture of Assets/Textures/Dinery on the UVs of the mesh.
		private static Material Pictured(string name, string picture, float smoothness)
		{
			var m = Mat(name, Color.white, 0f, smoothness);
			var map = DinerProps.Picture(picture);
			m.SetTexture("_BaseMap", map);
			m.SetTexture("_MainTex", map);
			EditorUtility.SetDirty(m);
			return m;
		}
	}
}
