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
	/// parking lot (130 × 100 m) walled by a concrete sound barrier, with a small chrome diner (+ neon "DINERY" roof
	/// sign) in the middle. Rows of painted bays with parked cars (VehicleBuilder prefabs), light poles, a pylon sign,
	/// dumpsters and crates behind the diner. Zombies walk in through ten dark alley gaps in the barrier (MobOnly
	/// vestibules). No toxic mobs.
	/// Difficulty is an endless ramp: six timed stages (8:15 in total) add heavier mobs and faster spawns, then the
	/// "rush hour" stage never ends — the spawn rate is at its peak, Gunners/Grenadiers/FatmanStrong join and the stage
	/// is dry (DifficultyStage.NoLootDrops: no mob drops, no ammo fallback), so the run always ends there.
	/// Survival best results: LevelProgress.RecordSurvival. Safe to re-run. See Docs/DineryLevelFeature.md.
	/// </summary>
	public static class DineryLevelBuilder
	{
		private const string Name = "Level_S_Dinery";
		private const string AssetName = "Level_Dinery";
		private const string DefinitionPath = "Assets/_Data/Levels/Definitions/Survival/Dinery.asset";
		private const string SurvivalLibraryPath = "Assets/_Data/Levels/SurvivalLibrary.asset";
		private const string IconPath = CampaignSetup.IconFolder + "/Dinery.png";
		private const string VehicleFolder = "Assets/_Prefabs/Vehicles";
		internal const string DisplayName = "Dinery";
		private const string Log = "[DineryLevelBuilder]";

		// Lot bounds (inner face of the barrier) and the diner footprint (centred on the origin, entrance at +X).
		private const float LotX = 65f, LotZ = 50f;
		private const float DinerHalfX = 9f, DinerHalfZ = 5f;
		private const float WallHFar = 2.4f, WallHNear = 1.3f; // −X/−Z sides tall, camera-side (+X/+Z) low
		private const float BayW = 2.7f, BayD = 5.4f;

		private static Material _asphalt, _asphaltPatch, _lineWhite, _lineYellow, _lineBlue, _concrete, _curb, _grass, _barrier, _barrierCap;
		private static Material _steel, _chrome, _redTrim, _windowWarm, _roof, _doorGlass, _neonRed, _neonPink, _signBoard, _signFace;
		private static Material _poleMetal, _lampGlow, _dumpster, _acUnit, _menuBoard, _awning, _kitchen;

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
			return Config($"{ConfigFolder}/{AssetName}.asset", stages, new Vector2(12f, 75f),
				new[] { "Pistol", "SMG", "Shotgun", "AR", "Revolver" }, System.Array.Empty<string>());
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

			// --- Sound barrier with 10 alley gaps; a dark MobOnly vestibule behind each ---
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
				Spawn(l.Spawns, "AlleyS", MobDoor(l.Props, $"Alley_S_{x:0}", V(x, -LotZ), Vector3.forward, doorW, 4.5f, 2.4f, _lineYellow), mobs);
				Spawn(l.Spawns, "AlleyN", MobDoor(l.Props, $"Alley_N_{x:0}", V(x, LotZ), Vector3.back, doorW, 4.5f, 2.4f, _lineYellow), mobs);
				Hatching(paint, new Vector2(x, -LotZ + 1.5f), new Vector2(0f, 1f), doorW);
				Hatching(paint, new Vector2(x, LotZ - 1.5f), new Vector2(0f, -1f), doorW);
			}
			foreach (float z in shortDoors)
			{
				Spawn(l.Spawns, "AlleyW", MobDoor(l.Props, $"Alley_W_{z:0}", V(-LotX, z), Vector3.right, doorW, 4.5f, 2.4f, _lineYellow), mobs);
				Spawn(l.Spawns, "AlleyE", MobDoor(l.Props, $"Alley_E_{z:0}", V(LotX, z), Vector3.left, doorW, 4.5f, 2.4f, _lineYellow), mobs);
				Hatching(paint, new Vector2(-LotX + 1.5f, z), new Vector2(1f, 0f), doorW);
				Hatching(paint, new Vector2(LotX - 1.5f, z), new Vector2(-1f, 0f), doorW);
			}

			// --- The diner + its apron ---
			Diner(l.Props, paint);
			// Mobs also come out of the diner: kitchen back door and front entrance (same mob list as the gates).
			foreach (var (area, xz) in DineryDoorSpawns.DoorSpawns)
				Spawn(l.Spawns, area, V(xz.x, xz.y), mobs);
			PylonSign(l.Props, new Vector2(-24f, 9.5f));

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
			StageLootPoint(l.Loot, "Pylon", V(-24f, 13.5f), DifficultyLevel.level5, 1.4f,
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
			var temp = new GameObject("DinerTemp");
			temp.transform.position = V(0f, 0f);
			var t = temp.transform;
			var id = Quaternion.identity;
			float L = DinerHalfX * 2f, W = DinerHalfZ * 2f;
			// Body: plinth, steel skirt with a red stripe, a band of warm windows with mullions, steel fascia, barrel roof.
			Primitive(PrimitiveType.Cube, "Plinth", t, _concrete, new Vector3(0, 0.15f, 0), id, new Vector3(L + 0.6f, 0.3f, W + 0.6f));
			Primitive(PrimitiveType.Cube, "Skirt", t, _steel, new Vector3(0, 0.8f, 0), id, new Vector3(L, 1f, W));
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
			Primitive(PrimitiveType.Cube, "Hood", t, _chrome, new Vector3(-L * 0.5f - 1.2f, 3.5f, -1.2f), id, new Vector3(1f, 1f, 1f));
			// Entrance vestibule at the front (+X): steel box, glass doors, red awning.
			float ex = L * 0.5f + 1.1f;
			Primitive(PrimitiveType.Cube, "Vestibule", t, _steel, new Vector3(ex, 1.35f, 0), id, new Vector3(2.2f, 2.7f, 3.2f));
			Primitive(PrimitiveType.Cube, "Doors", t, _doorGlass, new Vector3(ex + 1.11f, 1.15f, 0), id, new Vector3(0.04f, 2.1f, 1.9f));
			Primitive(PrimitiveType.Cube, "DoorFrame", t, _chrome, new Vector3(ex + 1.12f, 1.15f, 0), id, new Vector3(0.03f, 2.1f, 0.08f));
			Primitive(PrimitiveType.Cube, "Awning", t, _awning, new Vector3(ex + 0.6f, 2.85f, 0), Quaternion.Euler(0, 0, -12f), new Vector3(3.2f, 0.12f, 4.2f));
			// "OPEN" neon in the front window + a menu board by the door.
			Primitive(PrimitiveType.Cube, "OpenSign", t, _neonPink, new Vector3(L * 0.5f + 0.04f, 2.1f, 2.6f), id, new Vector3(0.04f, 0.5f, 1.3f));
			Primitive(PrimitiveType.Cube, "MenuBoard", t, _menuBoard, new Vector3(ex + 1.6f, 0.75f, 2.4f), Quaternion.Euler(0, 0, 8f), new Vector3(0.08f, 1.2f, 0.8f));
			// Roof sign: frame on two posts, "DINERY" in neon block letters facing +X (reads along +Z on screen).
			RoofSign(t);
			Combine(temp, root, $"{Name}_Diner", castShadows: true);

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

		// 5×7 block font for the sign, rows top → bottom.
		private static readonly Dictionary<char, string[]> Font = new()
		{
			['D'] = new[] { "11110", "10001", "10001", "10001", "10001", "10001", "11110" },
			['I'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" },
			['N'] = new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" },
			['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },
			['R'] = new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" },
			['Y'] = new[] { "10001", "10001", "01010", "00100", "00100", "00100", "00100" },
		};

		// Neon block letters of 'text' on the local XY plane (x = reading direction, y up), face toward local −Z.
		private static void NeonText(Transform parent, string text, float pixel, float faceZ, Material neon)
		{
			float width = (text.Length * 6 - 1) * pixel;
			for (int c = 0; c < text.Length; c++)
			{
				if (!Font.TryGetValue(text[c], out var rows))
					continue;
				for (int r = 0; r < rows.Length; r++)
					for (int k = 0; k < 5; k++)
						if (rows[r][k] == '1')
							Primitive(PrimitiveType.Cube, "Px", parent, neon,
								new Vector3(-width * 0.5f + (c * 6 + k + 0.5f) * pixel, (3f - r) * pixel, faceZ), Quaternion.identity,
								new Vector3(pixel * 0.9f, pixel * 0.9f, 0.08f));
			}
		}

		private static void RoofSign(Transform t)
		{
			// Local frame: forward = world −X, so local +X (reading direction) = world +Z and the face (local −Z) looks at +X.
			var sign = Child(t, "RoofSign");
			sign.SetLocalPositionAndRotation(new Vector3(1.5f, 5.6f, 0f), Quaternion.LookRotation(Vector3.left));
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cube, "Board", sign, _signBoard, Vector3.zero, id, new Vector3(9f, 2.2f, 0.3f));
			Primitive(PrimitiveType.Cube, "Border", sign, _neonRed, new Vector3(0, 0, -0.16f), id, new Vector3(9.2f, 2.4f, 0.02f));
			Primitive(PrimitiveType.Cube, "Face", sign, _signFace, new Vector3(0, 0, -0.18f), id, new Vector3(8.8f, 2f, 0.02f));
			NeonText(sign, "DINERY", 0.22f, -0.22f, _neonRed);
			foreach (float x in new[] { -3f, 3f })
				Primitive(PrimitiveType.Cube, "Post", sign, _poleMetal, new Vector3(x, -1.75f, 0.1f), id, new Vector3(0.18f, 1.6f, 0.18f));
		}

		// Tall roadside pylon by the lot: pole + double-sided lit "DINERY" box. Solid foot only.
		private static void PylonSign(Transform parent, Vector2 p)
		{
			var root = Child(parent, "PylonSign");
			root.position = To3(p);
			var temp = new GameObject("PylonTemp");
			temp.transform.position = To3(p);
			var t = temp.transform;
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cylinder, "Foot", t, _concrete, new Vector3(0, 0.4f, 0), id, new Vector3(1.2f, 0.8f, 1.2f));
			Primitive(PrimitiveType.Cylinder, "Pole", t, _poleMetal, new Vector3(0, 4.5f, 0), id, new Vector3(0.45f, 8f, 0.45f));
			var box = Child(t, "Box");
			box.SetLocalPositionAndRotation(new Vector3(0, 9.3f, 0), Quaternion.LookRotation(Vector3.left));
			Primitive(PrimitiveType.Cube, "Body", box, _signBoard, Vector3.zero, id, new Vector3(6f, 2.2f, 0.6f));
			Primitive(PrimitiveType.Cube, "Face", box, _signFace, new Vector3(0, 0, -0.31f), id, new Vector3(5.6f, 1.8f, 0.02f));
			NeonText(box, "DINERY", 0.14f, -0.36f, _neonRed);
			Primitive(PrimitiveType.Cube, "Arrow", box, _neonPink, new Vector3(0, -1.5f, -0.1f), id, new Vector3(3.5f, 0.5f, 0.3f));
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
			var rows = new List<(float z, float x0, float x1)>();
			foreach (float s in new[] { -1f, 1f })
			{
				rows.Add((s * 20.5f, -58f, 58f));
				rows.Add((s * 38.5f, -58f, 58f));
			}
			rows.Add((0f, 18f, 58f));
			rows.Add((0f, -58f, -19f));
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
					if (a > x0 + 4f && a < x1 - 4f && !DineryDoorSpawns.IsRemovedPole(new Vector2(a, zc)))
					{
						LightPole(poles, new Vector2(a, zc));
						Solid(Child(parent, "Solid_PoleBase").gameObject, new Vector3(a, FloorY + 0.4f, zc), new Vector3(0.8f, 0.8f, 0.8f), blocksBullets: true);
					}
			}

			// Lane paint: direction arrows on the main lanes and stop bars at the cross aisles.
			foreach (float z in new[] { -29.5f, -11.5f, 11.5f, 29.5f, -46f, 46f })
				for (float x = -50f; x <= 50f; x += 25f)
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
			var icon = LoadIcon();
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

		// Sprites/LevelIcons/Dinery.png (drawn logo) as a 256² UI sprite.
		private static Sprite LoadIcon()
		{
			if (AssetImporter.GetAtPath(IconPath) is TextureImporter importer &&
			    (importer.textureType != TextureImporterType.Sprite || importer.mipmapEnabled ||
			     importer.spriteImportMode != SpriteImportMode.Single))
			{
				importer.textureType = TextureImporterType.Sprite;
				importer.spriteImportMode = SpriteImportMode.Single;
				importer.mipmapEnabled = false;
				importer.alphaIsTransparency = true;
				importer.maxTextureSize = 256;
				importer.textureCompression = TextureImporterCompression.Uncompressed;
				importer.SaveAndReimport();
			}
			var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
			if (sprite == null)
				Debug.LogWarning($"{Log} {IconPath} missing or not a sprite — the menu shows no icon.");
			return sprite;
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
			_doorGlass = Mat("Diner_DoorGlass", new Color(0.6f, 0.7f, 0.75f), 0.1f, 0.9f, new Color(0.7f, 0.6f, 0.4f));
			_neonRed = Mat("Diner_NeonRed", new Color(1f, 0.15f, 0.15f), 0f, 0.5f, new Color(3.2f, 0.35f, 0.3f));
			_neonPink = Mat("Diner_NeonPink", new Color(1f, 0.3f, 0.7f), 0f, 0.5f, new Color(2.6f, 0.6f, 1.7f));
			_signBoard = Mat("Diner_SignBoard", new Color(0.08f, 0.08f, 0.1f), 0.4f, 0.4f);
			_signFace = Mat("Diner_SignFace", new Color(0.95f, 0.92f, 0.8f), 0f, 0.3f, new Color(0.5f, 0.46f, 0.36f));
			_poleMetal = Mat("Diner_PoleMetal", new Color(0.42f, 0.44f, 0.46f), 0.7f, 0.4f);
			_lampGlow = Mat("Diner_LampGlow", new Color(1f, 0.92f, 0.75f), 0f, 0.3f, new Color(3f, 2.6f, 1.9f));
			_dumpster = Mat("Diner_Dumpster", new Color(0.12f, 0.3f, 0.18f), 0.4f, 0.3f);
			_acUnit = UtilityAtlas.Material("Diner_ACUnit", new Color(0.92f, 0.92f, 0.92f));
			_menuBoard = Mat("Diner_MenuBoard", new Color(0.1f, 0.12f, 0.1f), 0f, 0.2f);
			_awning = Mat("Diner_Awning", new Color(0.8f, 0.1f, 0.1f), 0f, 0.35f);
		}
	}
}
