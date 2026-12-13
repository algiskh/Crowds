using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Холодный склад" (Level_08_ColdStorage) — Tools ▸ Crowds ▸ Levels ▸ Build Cold Storage Level.
	/// A linear run of corridors and halls toward −X (up the screen), six platforms linked by gates:
	///   P1 Loading corridor    x[−36,0]     z[−6,6]   — start, wave 1 (Slow + Fast) out of wall pipes, pallets as cover.
	///   P2 Cold corridor       x[−84,−36]   z[−7,7]   — warehouse fridges on both walls leak ice (slippery puddles in
	///                                                   front of each); shotgun at the entry; a Fast-heavy wave.
	///   P3 Freezer hall (key)  x[−116,−84]  z[−15,15] — fridge islands + wall rows, ice everywhere. The key lies on the
	///                                                   ice in the far south-west corner from the start of the hall
	///                                                   wave; the north-west door opens with it. The wave is a big quota
	///                                                   but the stage ends when the player walks into P4 — so the player
	///                                                   may grab the key and leave early (the survivors follow).
	///   P4 Service corridor    x[−160,−116] z[3,15]   — six stinking sewer hatches (Toxic / FastToxic come out of them),
	///                                                   two oil slicks.
	///   P5 Dispatch corridor   x[−196,−160] z[0,18]   — breakable pallets, crates, two open fridges; AR at the entry;
	///                                                   Fast + Fatman + gunners.
	///   P6 Underground parking x[−250,−196] z[−14,28] — painted bays with parked cars (VehicleBuilder prefabs),
	///                                                   columns, barriers, a booth; two waves of the top mobs
	///                                                   (FatmanStrong, helmeted gunners, grenadiers, SlowStrong,
	///                                                   ToxicHelmet, FastToxic) out of stairwell doors and the street
	///                                                   ramp; then the exit ramp opens.
	/// New prop: <c>_Prefabs/Props/WarehouseFridge(.prefab|_Open.prefab)</c> — a steel two-door cold-storage cabinet
	/// with a compressor on top, frost and icicles, carving + bullet-blocking, with an ice puddle in front
	/// (OilSlick-shaped ModifierZone with a TractionModifier: player and mobs slide). Reuses KeyLevelBuilder props
	/// (walls, gates, key, hatches, pipes, oil slicks), Mall pallets, crates and street vehicles. Safe to re-run.
	/// See Docs/ColdStorageLevelFeature.md.
	/// </summary>
	public static class ColdStorageLevelBuilder
	{
		private const string Log = "[ColdStorageLevelBuilder]";
		private const string Name = "Level_08_ColdStorage";
		private const string AssetName = "Level_ColdStorage";
		internal const string DisplayName = "Холодный склад";

		internal const string FridgePrefabPath = PropFolder + "/WarehouseFridge.prefab";
		internal const string FridgeOpenPrefabPath = PropFolder + "/WarehouseFridge_Open.prefab";
		private const string HatchPrefabPath = PropFolder + "/SewerHatch.prefab";
		private const string GatePrefabPath = PropFolder + "/LevelGate.prefab";
		private const string KeyPrefabPath = PropFolder + "/KeyPickup.prefab";
		private const string OilSlickPrefabPath = PropFolder + "/OilSlick.prefab";
		private const string MarkerArrowPath = PropFolder + "/TutorialArrow_Marker.prefab";
		private const string PalletBoxesPath = "Assets/_Prefabs/Breakables/PalletBoxes.prefab";
		private const string PalletWrappedPath = "Assets/_Prefabs/Breakables/PalletWrapped.prefab";
		private const string VehicleFolder = "Assets/_Prefabs/Vehicles";

		// Warehouse fridge: local front = +Z, width along X, ground at y = 0.
		internal const float FridgeW = 2.6f, FridgeD = 1.3f, FridgeH = 2.5f;
		private const float IceGrip = 3.5f;   // like the Mall ice patch (the hockey rink is 3)

		private const string KeyIdCold = "coldkey";
		private const string Z1 = "cs_p1", Z2 = "cs_p2", Z3 = "cs_p3", Z4 = "cs_p4", Z5 = "cs_p5", Z6 = "cs_p6", ZExit = "cs_exit";
		private const string G1 = "cs_g1", G2 = "cs_g2", G3 = "cs_g3", G4 = "cs_g4", G5 = "cs_g5", GX = "cs_gx";

		// Platform rects (x0, x1, z0, z1); boundaries are wall centre lines.
		private static readonly Rect P1 = R(-36f, 0f, -6f, 6f);
		private static readonly Rect P2 = R(-84f, -36f, -7f, 7f);
		private static readonly Rect P3 = R(-116f, -84f, -15f, 15f);
		private static readonly Rect P4 = R(-160f, -116f, 3f, 15f);
		private static readonly Rect P5 = R(-196f, -160f, 0f, 18f);
		private static readonly Rect P6 = R(-250f, -196f, -14f, 28f);
		private static readonly Rect PExit = R(-262f, -250f, -10f, -2f);
		private const float ExitZ = -6f;
		private static readonly Vector3 KeyPos = new(-111f, FloorY, -11f);

		private static Material _steel, _doorPanel, _chrome, _dark, _compressor, _panelBlue, _display, _frost, _interior, _ice;
		private static Material _copper, _box, _asphalt, _lineWhite, _lineYellow, _concrete, _signGreen, _tray, _lamp, _lampHousing;
		private static Material _insulated, _booth, _boothGlass;

		// ================================================================== waves

		// One wave = one stage: quota per mob id + the spawn cooldown that mob gets at this platform's points.
		private readonly struct Wave
		{
			public readonly DifficultyLevel Level;
			public readonly (string id, int count, float cooldown)[] Mobs;

			public Wave(DifficultyLevel level, params (string, int, float)[] mobs)
			{
				Level = level;
				Mobs = mobs;
			}
		}

		// SlowRotten = Slow with the Toxic look but no poison: a share of the slow crowd in the corridors (not in the
		// hatch corridor P4, where that look must keep meaning "toxic").
		private static readonly Wave W1 = new(DifficultyLevel.level1, ("Slow", 12, 2.2f), ("SlowRotten", 6, 3f), ("Fast", 8, 3.5f));
		private static readonly Wave W2 = new(DifficultyLevel.level3, ("Fast", 26, 1.6f), ("Slow", 8, 2.5f), ("SlowRotten", 4, 3.5f),
			("Fatman", 3, 6f));
		private static readonly Wave W3 = new(DifficultyLevel.level5, ("Fast", 32, 1.8f), ("Slow", 20, 2.4f),
			("FastToxic", 8, 4f), ("Fatman", 5, 7f), ("ToxicHelmet", 5, 7f));
		private static readonly Wave W4 = new(DifficultyLevel.level6, ("Toxic", 14, 3.5f), ("FastToxic", 14, 3.5f),
			("ToxicHelmet", 4, 8f));
		private static readonly Wave W5 = new(DifficultyLevel.level8, ("Fast", 34, 1.6f), ("Slow", 10, 2.4f), ("SlowRotten", 6, 3.2f),
			("Fatman", 6, 6f), ("GunnerBare", 4, 8f));
		private static readonly Wave W6 = new(DifficultyLevel.level10, ("Fast", 30, 1.6f), ("SlowStrong", 12, 2.8f),
			("ToxicHelmet", 8, 5f), ("FatmanStrong", 3, 10f), ("GunnerMob", 4, 8f), ("Grenadier", 2, 10f));
		private static readonly Wave W7 = new(DifficultyLevel.level11, ("Fast", 30, 1.5f), ("FastToxic", 18, 2.5f),
			("SlowStrong", 16, 2.6f), ("ToxicHelmet", 8, 4.5f), ("FatmanStrong", 5, 8f), ("GunnerMob", 6, 7f),
			("Grenadier", 4, 9f));

		[MenuItem("Tools/Crowds/Levels/Build Cold Storage Level")]
		public static void Build()
		{
			Init();
			EnsureFolder(PropFolder);
			CreateColdMaterials();

			var hatch = AssetDatabase.LoadAssetAtPath<GameObject>(HatchPrefabPath) ?? BuildHatchPrefab();
			var gate = AssetDatabase.LoadAssetAtPath<GameObject>(GatePrefabPath) ?? BuildGatePrefab();
			var key = AssetDatabase.LoadAssetAtPath<GameObject>(KeyPrefabPath) ?? BuildKeyPrefab();
			var oil = AssetDatabase.LoadAssetAtPath<GameObject>(OilSlickPrefabPath) ?? BuildOilSlickPrefab();
			var fridge = BuildFridgePrefab(FridgePrefabPath, open: false);
			var fridgeOpen = BuildFridgePrefab(FridgeOpenPrefabPath, open: true);

			var config = BuildConfig();
			var prefab = BuildLevel(config, hatch, gate, key, oil, fridge, fridgeOpen);
			Definition(prefab, AssetName, DisplayName);
			LevelSurfaces.ApplyLevel(LevelSurfaces.ColdStoragePath); // tiles, broken tiles in P4, asphalt, void mask
			TruckCargo.Apply($"{LevelFolder}/{Name}.prefab");
			AssetDatabase.SaveAssets();
			CampaignSetup.Apply();
			Debug.Log($"{Log} Level built: {LevelFolder}/{Name}.prefab");
		}

		// ================================================================== config

		private static LevelConfig BuildConfig()
		{
			var cleared = MobsCleared();
			SmartConditionWrapper InZone(string zone) =>
				Condition<PlayerInZoneConditionWrapper>($"PlayerInZone_CS_{zone.Substring(3)}", "_zoneId", zone);
			var in2 = InZone(Z2);
			var in3 = InZone(Z3);
			var in4 = InZone(Z4);
			var in5 = InZone(Z5);
			var in6 = InZone(Z6);
			var atExit = InZone(ZExit);

			var stages = new List<DifficultyStage>
			{
				QuotaOf(W1, 3f, 0.5f, cleared, "Погрузочный коридор: зомби лезут из труб — отбейтесь"),
				Step(DifficultyLevel.level2, 0f, new[] { in2 }, "Проход открыт. Впереди холодильники — у них скользко"),
				QuotaOf(W2, 4f, 0.35f, cleared, "Холодильный коридор: не поскользнитесь на льду"),
				Step(DifficultyLevel.level4, 0f, new[] { in3 }, "Дверь в морозильный цех открыта"),
				QuotaOf(W3, 4f, 0.3f, in4,
					"Ключ — на льду в дальнем углу цеха. Заберите его и уходите через северо-западную дверь — или зачистите цех"),
				QuotaOf(W4, 3f, 0.4f, cleared, "Служебный коридор: из люков лезут токсики"),
				Step(DifficultyLevel.level7, 0f, new[] { in5 }, "Проход в экспедицию открыт: там автомат"),
				QuotaOf(W5, 4f, 0.3f, cleared, "Экспедиция: держитесь за паллетами"),
				Step(DifficultyLevel.level9, 0f, new[] { in6 }, "Спуск на подземную парковку открыт — пулемёт у въезда"),
				QuotaOf(W6, 5f, 0.28f, cleared, "Подземная парковка: самые опасные мертвецы — волна 1/2"),
				QuotaOf(W7, 10f, 0.25f, cleared, "Подземная парковка — последняя волна. Припасы в центре"),
				Step(DifficultyLevel.boss, 0f, new[] { atExit }, "Выезд открыт — уходите по пандусу!"),
				VenueKit.Finish(),
			};
			var config = Config($"{ConfigFolder}/{AssetName}.asset", stages, new Vector2(4f, 50f),
				new[] { "Pistol", "SMG", "AR", "Rifle", "Shotgun", "Revolver" }, System.Array.Empty<string>());
			SetField(config, "_allowBloodPools", false); // corridors + ice: no slippery blood pools on top
			EditorUtility.SetDirty(config);
			return config;
		}

		private static DifficultyStage QuotaOf(Wave w, float rest, float interSpawn, SmartConditionWrapper end, string objective)
		{
			var quota = new (string, int)[w.Mobs.Length];
			for (int i = 0; i < w.Mobs.Length; i++)
				quota[i] = (w.Mobs[i].id, w.Mobs[i].count);
			return Quota(w.Level, rest, interSpawn, end, objective, quota);
		}

		// Spawn-point mob list for a platform: every id of its waves, with one preset per wave it appears in, so each
		// quota id can always be spawned (a quota id with no point would never let MobsCleared finish).
		private static MobEntry[] MobsFor(params Wave[] waves)
		{
			var order = new List<string>();
			var presets = new Dictionary<string, List<(DifficultyLevel, float)>>();
			var weights = new Dictionary<string, float>();
			foreach (var w in waves)
				foreach (var (id, count, cooldown) in w.Mobs)
				{
					if (!presets.TryGetValue(id, out var list))
					{
						presets[id] = list = new List<(DifficultyLevel, float)>();
						order.Add(id);
						weights[id] = 0f;
					}
					list.Add((w.Level, cooldown));
					weights[id] = Mathf.Max(weights[id], count);
				}
			var result = new MobEntry[order.Count];
			for (int i = 0; i < order.Count; i++)
				result[i] = Mob(order[i], Mathf.Max(1f, weights[order[i]] / 4f), presets[order[i]].ToArray());
			return result;
		}

		// ================================================================== level

		private static GameObject BuildLevel(LevelConfig config, GameObject hatch, GameObject gate, GameObject key,
			GameObject oil, GameObject fridge, GameObject fridgeOpen)
		{
			var floorMat = AssetDatabase.LoadAssetAtPath<Material>(FloorMaterialPath);
			var l = Begin(Name, P1, floorMat);
			// Begin builds a one-rect floor; rebuild the mesh with every platform.
			var floorFilter = l.Sector.GetComponentInChildren<MeshFilter>();
			floorFilter.sharedMesh = BuildFloorMesh(new[] { P1, P2, P3, P4, P5, P6, PExit }, $"{MeshFolder}/{Name}_Floor.asset");

			var paint = new GroundPainter();
			var decor = new GameObject("Decor_Temp").transform;
			var fridges = Child(l.Root.transform, "Fridges");

			BuildWalls(l, paint);
			BuildGates(l, gate);
			BuildMission(l, key);

			// --- P1: loading corridor ---
			var m1 = MobsFor(W1);
			foreach (var (x, side) in new[] { (-14f, 1f), (-28f, 1f), (-20f, -1f), (-32f, -1f) })
				Pipe(l, "P1", P1, x, side, m1);
			Pallets(l.Props, (-17f, -3.6f, 10f), (-24.5f, 3.4f, -15f));
			Crates(l.Props, (-10f, -4.4f), (-30.5f, 4.2f));

			// --- P2: cold corridor, fridges on both walls ---
			var m2 = MobsFor(W2);
			foreach (var (x, side) in new[] { (-50f, 1f), (-64f, 1f), (-78f, 1f), (-42f, -1f), (-57f, -1f), (-71f, -1f) })
				Pipe(l, "P2", P2, x, side, m2);
			int fridgeN = 0;
			foreach (float x in new[] { -42f, -45f, -56f, -59f, -70f, -73f })
				WallFridge(fridges, x is -45f or -70f ? fridgeOpen : fridge, P2, x, 1f, ref fridgeN);
			foreach (float x in new[] { -49f, -52f, -63f, -66f, -77f, -80f })
				WallFridge(fridges, x is -52f or -77f ? fridgeOpen : fridge, P2, x, -1f, ref fridgeN);
			ColdPipes(decor, P2);

			// --- P3: freezer hall with the key ---
			var m3 = MobsFor(W3);
			foreach (var (x, side) in new[] { (-97f, 1f), (-106f, 1f), (-89f, -1f), (-96f, -1f) })
				Pipe(l, "P3", P3, x, side, m3);
			foreach (var (wall, inward) in new[]
			         {
				         (new Vector3(-84f, FloorY, 11f), Vector3.left), (new Vector3(-84f, FloorY, -11f), Vector3.left),
				         (new Vector3(-116f, FloorY, -3f), Vector3.right),
			         })
			{
				Outlet(l.Props, $"OpenPipe_P3_{l.Props.childCount}", wall, inward);
				Spawn(l.Spawns, "P3", OutletSpawnPoint(wall, inward), m3);
			}
			// Two islands of back-to-back fridges, a row on the north wall, a row on the south wall by the key.
			foreach (var (z, xs) in new[] { (-6f, new[] { -92f, -95f, -98f }), (6f, new[] { -102f, -105f, -108f }) })
				foreach (float x in xs)
				{
					PlaceFridge(fridges, fridgeN % 3 == 0 ? fridgeOpen : fridge, new Vector3(x, FloorY, z + FridgeD * 0.5f), Vector3.forward, ref fridgeN);
					PlaceFridge(fridges, fridgeN % 4 == 1 ? fridgeOpen : fridge, new Vector3(x, FloorY, z - FridgeD * 0.5f), Vector3.back, ref fridgeN);
				}
			foreach (float x in new[] { -88f, -91f })
				WallFridge(fridges, fridge, P3, x, 1f, ref fridgeN);
			foreach (float x in new[] { -104f, -107f, -110f, -113f })
				WallFridge(fridges, x == -110f ? fridgeOpen : fridge, P3, x, -1f, ref fridgeN);
			Crates(l.Props, (-86.5f, -8f), (-113f, 3.5f), (-100.5f, 12.5f));
			ColdPipes(decor, P3);

			// --- P4: service corridor with sewer hatches (the only spawns) + oil ---
			var m4 = MobsFor(W4);
			int hatchIndex = 0;
			foreach (float x in new[] { -126f, -138f, -150f })
				foreach (float z in new[] { 6f, 12f })
				{
					var h = (GameObject)PrefabUtility.InstantiatePrefab(hatch, l.Props);
					h.name = $"SewerHatch_{++hatchIndex}";
					h.transform.SetPositionAndRotation(new Vector3(x, FloorY, z), Quaternion.identity);
					Spawn(l.Spawns, "P4", new Vector3(x, FloorY, z), m4);
				}
			foreach (var (x, z, r, seed) in new[] { (-132f, 9.2f, 1.6f, 41), (-144f, 8.6f, 1.8f, 43) })
			{
				var slick = (GameObject)PrefabUtility.InstantiatePrefab(oil, l.Props);
				slick.name = $"OilSlick_{seed}";
				slick.transform.SetPositionAndRotation(new Vector3(x, FloorY + 0.012f, z), Quaternion.Euler(0, seed * 7f, 0));
				var so = new SerializedObject(slick.GetComponent<OilSlick>());
				so.FindProperty("_radius").floatValue = r;
				so.FindProperty("_seed").intValue = seed;
				so.ApplyModifiedPropertiesWithoutUndo();
			}
			Crates(l.Props, (-156.5f, 5f), (-120f, 13.2f));
			ServicePipes(decor, P4);

			// --- P5: dispatch corridor ---
			var m5 = MobsFor(W5);
			foreach (var (x, side) in new[] { (-168f, 1f), (-182f, 1f), (-192f, 1f), (-172f, -1f), (-186f, -1f) })
				Pipe(l, "P5", P5, x, side, m5);
			WallFridge(fridges, fridgeOpen, P5, -178f, -1f, ref fridgeN);
			WallFridge(fridges, fridgeOpen, P5, -175f, 1f, ref fridgeN);
			Pallets(l.Props, (-170f, 12f, 5f), (-171.8f, 12.2f, -8f), (-184f, 6f, 80f), (-185.9f, 5.7f, 95f), (-189f, 13f, 20f));
			Crates(l.Props, (-166f, 4f), (-181f, 14.6f), (-193f, 3f));

			// --- P6: underground parking ---
			BuildParking(l, paint, decor);

			// --- Corridor dressing, cold pipes, lamps (one baked mesh) + ground paint ---
			CorridorDressing(decor);
			Combine(decor.gameObject, l.Root.transform, $"{Name}_Decor", castShadows: false);
			paint.Build(l.Root.transform, $"{Name}_Paint");

			return VenueKit.Finish(l, config, new Vector3(-3f, FloorY, 0f), -90f, $"{LevelFolder}/{Name}.prefab");
		}

		private static Rect R(float x0, float x1, float z0, float z1) => new(x0, z0, x1 - x0, z1 - z0);

		// ================================================================== walls / gates / mission

		private static void BuildWalls(Level l, GroundPainter paint)
		{
			var w = l.Walls;
			// Cross walls (x = const) cover both neighbours' z ranges, with the connecting gate gap.
			WallZGaps(w, "P1_Start", 0f, P1.yMin, P1.yMax, 0f);
			WallZGaps(w, "P1_P2", -36f, P2.yMin, P2.yMax, GateWidth, 0f);
			WallZGaps(w, "P2_P3", -84f, P3.yMin, P3.yMax, GateWidth, 0f);
			WallZGaps(w, "P3_P4", -116f, P3.yMin, P3.yMax, GateWidth, 9f);
			WallZGaps(w, "P4_P5", -160f, P5.yMin, P5.yMax, GateWidth, 9f);
			WallZGaps(w, "P5_P6", -196f, P6.yMin, P6.yMax, GateWidth, 9f);
			// Parking west wall: the exit gate + the street ramp (mob door).
			WallZGapsMixed(w, "P6_West", -250f, P6.yMin, P6.yMax, (ExitZ, GateWidth), (16f, StreetRampW + WallThickness));
			WallZGaps(w, "Exit_End", -262f, PExit.yMin, PExit.yMax, 0f);

			// Long walls (z = const) of each platform, between the inner faces of its cross walls (1 cm into them):
			// ending inside a cross wall left the end face coplanar with its face, which flickered where the two
			// materials differ (broken tiles of P4 against the concrete P3|P4 wall).
			const float inset = WallThickness - 0.01f;
			foreach (var (name, r) in new[] { ("P1", P1), ("P2", P2), ("P3", P3), ("P4", P4), ("P5", P5), ("Exit", PExit) })
			{
				WallXGaps(w, $"{name}_N", r.yMax, r.xMin + inset, r.xMax - inset, 0f);
				WallXGaps(w, $"{name}_S", r.yMin, r.xMin + inset, r.xMax - inset, 0f);
			}
			// Parking: stairwell doors in the north and south walls.
			WallXGaps(w, "P6_N", P6.yMax, P6.xMin, P6.xMax, StairDoorW + WallThickness, StairsN);
			WallXGaps(w, "P6_S", P6.yMin, P6.xMin, P6.xMax, StairDoorW + WallThickness, StairsS);

			// Hazard stripes under every gate.
			foreach (var (x, z) in new[] { (-36f, 0f), (-84f, 0f), (-116f, 9f), (-160f, 9f), (-196f, 9f), (-250f, ExitZ) })
			{
				const int n = 8;
				float sw = GateWidth / n;
				for (int i = 0; i < n; i++)
					paint.Rect(i % 2 == 0 ? _hazard : _hazardDark, 0.01f, x - 0.7f, x + 0.7f, z - GateWidth * 0.5f + sw * i,
						z - GateWidth * 0.5f + sw * (i + 1));
			}
		}

		private const float StairDoorW = 2.6f, StreetRampW = 4.4f;
		private static readonly float[] StairsN = { -212f, -238f };
		private static readonly float[] StairsS = { -214f, -236f };

		// Wall along Z at x from z0 to z1 (WallZ: full-thickness corners), gaps of gapW centred at the given z.
		private static void WallZGaps(Transform p, string name, float x, float z0, float z1, float gapW, params float[] gaps)
		{
			var list = new List<(float, float)>();
			foreach (float g in gaps)
				list.Add((g, gapW));
			WallZGapsMixed(p, name, x, z0, z1, list.ToArray());
		}

		private static void WallZGapsMixed(Transform p, string name, float x, float z0, float z1, params (float at, float width)[] gaps)
		{
			var sorted = new List<(float at, float width)>(gaps);
			sorted.Sort((a, b) => a.at.CompareTo(b.at));
			float cursor = z0;
			int n = 0;
			foreach (var (at, width) in sorted)
			{
				float g0 = at - width * 0.5f;
				if (g0 > cursor + 0.05f)
					WallZ(p, $"{name}_{++n}", x, cursor, g0);
				cursor = at + width * 0.5f;
			}
			if (z1 > cursor + 0.05f)
				WallZ(p, $"{name}_{++n}", x, cursor, z1);
		}

		private static void WallXGaps(Transform p, string name, float z, float x0, float x1, float gapW, params float[] gaps)
		{
			var sorted = new List<float>(gaps);
			sorted.Sort();
			float cursor = x0;
			int n = 0;
			foreach (float g in sorted)
			{
				float g0 = g - gapW * 0.5f;
				if (g0 > cursor + 0.05f)
					WallX(p, $"{name}_{++n}", z, cursor, g0);
				cursor = g + gapW * 0.5f;
			}
			if (x1 > cursor + 0.05f)
				WallX(p, $"{name}_{++n}", z, cursor, x1);
		}

		private static void BuildGates(Level l, GameObject gate)
		{
			var gates = Child(l.Root.transform, "Gates");
			Gate(gate, gates, "Gate_P1_P2", new Vector3(-36f, FloorY, 0f), 90f, G1, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level2, null, "Проход в холодильный коридор открыт", Z2, "Дверь за спиной закрылась");
			Gate(gate, gates, "Gate_P2_P3", new Vector3(-84f, FloorY, 0f), 90f, G2, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level4, null, "Морозильный цех открыт", Z3, "Дверь за спиной закрылась");
			// The key door stays open behind the player: leaving the hall early, the survivors follow (no softlock of
			// the next MobsCleared on mobs locked behind a sealed door).
			Gate(gate, gates, "Gate_P3_P4_Key", new Vector3(-116f, FloorY, 9f), 90f, G3, LevelGate.OpenMode.WithKey,
				DifficultyLevel.level5, KeyIdCold, "Дверь отперта — уходите!", null, null);
			Gate(gate, gates, "Gate_P4_P5", new Vector3(-160f, FloorY, 9f), 90f, G4, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level7, null, "Проход в экспедицию открыт", Z5, "Дверь за спиной закрылась");
			Gate(gate, gates, "Gate_P5_P6", new Vector3(-196f, FloorY, 9f), 90f, G5, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level9, null, "Спуск на парковку открыт", Z6, "Ворота парковки закрылись");
			Gate(gate, gates, "Gate_Exit", new Vector3(-250f, FloorY, ExitZ), 90f, GX, LevelGate.OpenMode.OnStage,
				DifficultyLevel.boss, null, "Выезд открыт!", null, null);
		}

		private static void BuildMission(Level l, GameObject key)
		{
			// Zones (inset ~1 m from the walls).
			foreach (var (id, r) in new[] { (Z1, P1), (Z2, P2), (Z3, P3), (Z4, P4), (Z5, P5), (Z6, P6) })
				Zone(l.Mission, id, new Vector3(r.center.x, FloorY, r.center.y), new Vector3(r.width - 2f, 2f, r.height - 2f));
			Zone(l.Mission, ZExit, new Vector3(-257f, FloorY, ExitZ), new Vector3(8f, 2f, 6f));
			Primitive(PrimitiveType.Cylinder, "ExitMarker", l.Mission, _exitMark, new Vector3(-257.5f, FloorY + 0.03f, ExitZ),
				Quaternion.identity, new Vector3(4f, 0.01f, 4f)).AddComponent<NavMeshModifier>().ignoreFromBuild = true;

			// Key: appears with the hall wave, on the ice in front of the south-west fridges.
			var keyGo = (GameObject)PrefabUtility.InstantiatePrefab(key, l.Mission);
			keyGo.name = "Key_ColdHall";
			keyGo.transform.position = KeyPos;
			var kso = new SerializedObject(keyGo.GetComponent<LevelKeyPickup>());
			kso.FindProperty("_keyId").stringValue = KeyIdCold;
			kso.FindProperty("_appearOnStage").intValue = (int)DifficultyLevel.level5;
			kso.FindProperty("_pickupMessage").stringValue = "Ключ у вас — северо-западная дверь откроется";
			kso.ApplyModifiedPropertiesWithoutUndo();
			keyGo.SetActive(false);

			// A floating marker over the key during the hall wave (if the tutorial arrows were built).
			var marker = AssetDatabase.LoadAssetAtPath<GameObject>(MarkerArrowPath);
			if (marker != null)
			{
				var arrows = Child(l.Root.transform, "Arrows");
				var go = (GameObject)PrefabUtility.InstantiatePrefab(marker, arrows);
				go.name = "Marker_Key";
				go.transform.SetPositionAndRotation(KeyPos, Quaternion.identity);
				var so = new SerializedObject(go.GetComponent<TutorialArrow>());
				var stages = so.FindProperty("_stages");
				stages.arraySize = 1;
				stages.GetArrayElementAtIndex(0).intValue = (int)DifficultyLevel.level5;
				so.ApplyModifiedPropertiesWithoutUndo();
				go.SetActive(false);
			}

			// Stage loot.
			StageLootPoint(l.Loot, "P1_Start", new Vector3(-8f, FloorY, 2.5f), DifficultyLevel.level1, 1f, Ammo(Caliber.Mm9, 24));
			StageLootPoint(l.Loot, "P2_Entry", new Vector3(-41f, FloorY, 0f), DifficultyLevel.level2, 1.6f,
				Weapon("Shotgun"), Ammo(Caliber.Gauge12, 16), Ammo(Caliber.Mm9, 30), Health(25));
			StageLootPoint(l.Loot, "P3_Entry", new Vector3(-88.5f, FloorY, 0f), DifficultyLevel.level4, 1.4f,
				Ammo(Caliber.None, 30), Health(30), Grenade());
			StageLootPoint(l.Loot, "P3_ByTheKey", new Vector3(-107f, FloorY, -10.2f), DifficultyLevel.level5, 1f,
				Ammo(Caliber.None, 20), Health(20));
			StageLootPoint(l.Loot, "P4_Entry", new Vector3(-121f, FloorY, 9f), DifficultyLevel.level6, 1.2f,
				Ammo(Caliber.None, 25), Health(30));
			StageLootPoint(l.Loot, "P5_Entry", new Vector3(-165f, FloorY, 9f), DifficultyLevel.level7, 1.5f,
				Weapon("AR"), Ammo(Caliber.Cal556, 60), Health(30));
			StageLootPoint(l.Loot, "P6_Entry", new Vector3(-202f, FloorY, 9f), DifficultyLevel.level9, 1.8f,
				Weapon("MachineGun"), Ammo(Caliber.Cal762, 120), Health(40), Grenade());
			StageLootPoint(l.Loot, "P6_Centre", new Vector3(-224f, FloorY, 7f), DifficultyLevel.level11, 2f,
				Health(50), Grenade(), Grenade(), Ammo(Caliber.None, 60), Bonus("shield"), Bonus("rage"));

			// Ammo fallback points, 2 per platform (the drop lands in the player's zone).
			foreach (var (x, z) in new[]
			         {
				         (-12f, 0f), (-27f, -1f), (-50f, 0f), (-67f, 0f), (-90f, -1f), (-112f, 0f),
				         (-132f, 5f), (-154f, 11f), (-176f, 9f), (-190f, 8f), (-208f, 10f), (-238f, 10f),
			         })
				FallbackPoint(l, new Vector3(x, FloorY, z));
		}

		// Open wall pipe on the north (+1) or south (−1) wall of a platform at x, with a spawn point in front.
		private static void Pipe(Level l, string area, Rect r, float x, float side, MobEntry[] mobs)
		{
			var wall = new Vector3(x, FloorY, side > 0 ? r.yMax : r.yMin);
			var inward = side > 0 ? Vector3.back : Vector3.forward;
			Outlet(l.Props, $"OpenPipe_{area}_{l.Props.childCount}", wall, inward);
			Spawn(l.Spawns, area, OutletSpawnPoint(wall, inward), mobs);
		}

		private static void Crates(Transform parent, params (float x, float z)[] at)
		{
			var crate = AssetDatabase.LoadAssetAtPath<GameObject>(CratePrefabPath);
			if (crate == null)
			{
				Debug.LogWarning($"{Log} {CratePrefabPath} not found — no crates.");
				return;
			}
			foreach (var (x, z) in at)
			{
				var c = (GameObject)PrefabUtility.InstantiatePrefab(crate, parent);
				c.name = "Crate";
				c.transform.SetPositionAndRotation(new Vector3(x, FloorY, z), Quaternion.Euler(0, (x * 37f + z * 11f) % 90f, 0));
				// Excluded from the bake: a crate in the bake would leave a permanent hole once broken.
				c.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			}
		}

		// Breakable pallets of goods (built by the Mall builder), alternating cartons / shrink-wrapped.
		private static void Pallets(Transform parent, params (float x, float z, float yaw)[] at)
		{
			var prefabs = new[]
			{
				AssetDatabase.LoadAssetAtPath<GameObject>(PalletBoxesPath),
				AssetDatabase.LoadAssetAtPath<GameObject>(PalletWrappedPath),
			};
			if (prefabs[0] == null && prefabs[1] == null)
			{
				Debug.LogWarning($"{Log} Pallet breakables not found (run Build Mall Level once) — crates instead.");
				foreach (var (x, z, _) in at)
					Crates(parent, (x, z));
				return;
			}
			for (int i = 0; i < at.Length; i++)
			{
				var prefab = prefabs[i % 2] ?? prefabs[(i + 1) % 2];
				var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
				go.name = prefab.name;
				go.transform.SetPositionAndRotation(new Vector3(at[i].x, FloorY, at[i].z), Quaternion.Euler(0, at[i].yaw, 0));
			}
		}

		// ================================================================== fridges

		// Fridge with its back to the north (+1) or south (−1) wall of the platform, facing into it.
		private static void WallFridge(Transform parent, GameObject prefab, Rect r, float x, float side, ref int n)
		{
			float z = side > 0
				? r.yMax - WallThickness * 0.5f - FridgeD * 0.5f - 0.05f
				: r.yMin + WallThickness * 0.5f + FridgeD * 0.5f + 0.05f;
			PlaceFridge(parent, prefab, new Vector3(x, FloorY, z), side > 0 ? Vector3.back : Vector3.forward, ref n);
		}

		// Instance with its own puddle shape (seed) and puddle height (3 levels 1 cm apart: overlapping puddles of
		// neighbours don't z-fight).
		private static void PlaceFridge(Transform parent, GameObject prefab, Vector3 pos, Vector3 facing, ref int n)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			go.name = $"{prefab.name}_{++n}";
			go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(facing));
			var slick = go.GetComponentInChildren<OilSlick>(true);
			if (slick == null)
				return;
			var so = new SerializedObject(slick);
			so.FindProperty("_seed").intValue = 100 + n * 7;
			so.ApplyModifiedPropertiesWithoutUndo();
			var t = slick.transform;
			t.localPosition = new Vector3(t.localPosition.x, 0.015f + (n % 3) * 0.01f, t.localPosition.z);
		}

		/// <summary>
		/// _Prefabs/Props/WarehouseFridge(.prefab|_Open.prefab): a steel two-door cold-storage cabinet (2.6 × 1.3 × 2.5 m)
		/// with a compressor unit and fans on top, a blue header with a temperature display, chrome handles, a frost
		/// rim at the door seals, frost patches and icicles. The open variant has the right door swung out, a glowing
		/// frosted interior with shelves of boxes and a frost mound spilling onto the floor. Visual = one baked mesh;
		/// the root carves the navmesh and stops bullets. In front: an ice puddle (OilSlick blob shape) that is a
		/// ModifierZone with a TractionModifier — player and mobs slide on it. Bigger on the open variant.
		/// </summary>
		internal static GameObject BuildFridgePrefab(string path, bool open)
		{
			string name = System.IO.Path.GetFileNameWithoutExtension(path);
			return SavePrefab(path, root =>
			{
				var t = new GameObject($"{name}_Temp").transform;
				var id = Quaternion.identity;
				const float plinth = 0.14f, header = 0.32f;
				float front = FridgeD * 0.5f;
				float doorH = FridgeH - plinth - header - 0.04f, doorY = plinth + 0.02f + doorH * 0.5f, doorW = FridgeW * 0.5f - 0.06f;

				Primitive(PrimitiveType.Cube, "Plinth", t, _dark, new Vector3(0, plinth * 0.5f, 0), id,
					new Vector3(FridgeW + 0.04f, plinth, FridgeD + 0.04f));
				Primitive(PrimitiveType.Cube, "Body", t, _steel, new Vector3(0, plinth + (FridgeH - plinth) * 0.5f, 0), id,
					new Vector3(FridgeW, FridgeH - plinth, FridgeD));
				Primitive(PrimitiveType.Cube, "Header", t, _panelBlue, new Vector3(0, FridgeH - header * 0.5f, front + 0.02f), id,
					new Vector3(FridgeW, header, 0.05f));
				Primitive(PrimitiveType.Cube, "Display", t, _display, new Vector3(-FridgeW * 0.3f, FridgeH - header * 0.5f, front + 0.05f), id,
					new Vector3(0.42f, 0.14f, 0.02f));
				Primitive(PrimitiveType.Cube, "Vent", t, _dark, new Vector3(FridgeW * 0.25f, FridgeH - header * 0.5f, front + 0.05f), id,
					new Vector3(0.7f, 0.12f, 0.02f));

				// Left door (always closed).
				Primitive(PrimitiveType.Cube, "DoorL", t, _doorPanel, new Vector3(-FridgeW * 0.25f, doorY, front + 0.03f), id,
					new Vector3(doorW, doorH, 0.06f));
				Primitive(PrimitiveType.Cube, "HandleL", t, _chrome, new Vector3(-0.14f, doorY + 0.1f, front + 0.09f), id,
					new Vector3(0.05f, 0.8f, 0.06f));
				Primitive(PrimitiveType.Cube, "Sticker", t, _hazard, new Vector3(-FridgeW * 0.32f, doorY + doorH * 0.32f, front + 0.065f), id,
					new Vector3(0.26f, 0.26f, 0.01f));
				Primitive(PrimitiveType.Cube, "FrostPatchL", t, _frost, new Vector3(-FridgeW * 0.36f, plinth + 0.35f, front + 0.065f),
					Quaternion.Euler(0, 0, 8f), new Vector3(0.45f, 0.5f, 0.02f));

				if (!open)
				{
					Primitive(PrimitiveType.Cube, "DoorR", t, _doorPanel, new Vector3(FridgeW * 0.25f, doorY, front + 0.03f), id,
						new Vector3(doorW, doorH, 0.06f));
					Primitive(PrimitiveType.Cube, "HandleR", t, _chrome, new Vector3(0.14f, doorY + 0.1f, front + 0.09f), id,
						new Vector3(0.05f, 0.8f, 0.06f));
					Primitive(PrimitiveType.Cube, "Seam", t, _frost, new Vector3(0f, doorY, front + 0.065f), id,
						new Vector3(0.06f, doorH, 0.02f));
					Primitive(PrimitiveType.Cube, "FrostPatchR", t, _frost, new Vector3(FridgeW * 0.3f, doorY + doorH * 0.28f, front + 0.065f),
						Quaternion.Euler(0, 0, -12f), new Vector3(0.5f, 0.35f, 0.02f));
				}
				else
				{
					// Right door swung out on its outer hinge; the frosted, still glowing inside shows.
					var hinge = new Vector3(FridgeW * 0.5f - 0.02f, doorY, front + 0.03f);
					var rot = Quaternion.Euler(0, 115f, 0);
					Primitive(PrimitiveType.Cube, "DoorROpen", t, _doorPanel, hinge + rot * new Vector3(-doorW * 0.5f, 0, 0), rot,
						new Vector3(doorW, doorH, 0.06f));
					Primitive(PrimitiveType.Cube, "HandleROpen", t, _chrome, hinge + rot * new Vector3(-doorW + 0.12f, 0.1f, 0.06f), rot,
						new Vector3(0.05f, 0.8f, 0.06f));
					Primitive(PrimitiveType.Cube, "Interior", t, _interior, new Vector3(FridgeW * 0.25f, doorY, front + 0.006f), id,
						new Vector3(doorW - 0.08f, doorH - 0.08f, 0.01f));
					for (int s = 0; s < 4; s++)
					{
						float y = plinth + 0.35f + s * 0.48f;
						Primitive(PrimitiveType.Cube, "Shelf", t, _chrome, new Vector3(FridgeW * 0.25f, y, front + 0.03f), id,
							new Vector3(doorW - 0.1f, 0.03f, 0.05f));
						for (int b = 0; b < 2; b++)
						{
							if ((s * 3 + b) % 4 == 3)
								continue;
							Primitive(PrimitiveType.Cube, "Box", t, (s + b) % 3 == 0 ? _frost : _box,
								new Vector3(FridgeW * 0.25f + (b - 0.5f) * 0.5f, y + 0.17f, front + 0.04f),
								Quaternion.Euler(0, (s * 13 + b * 29) % 20 - 10f, 0), new Vector3(0.42f, 0.32f, 0.1f));
						}
					}
					// Frost spilled out of the open door + ice chunks.
					Primitive(PrimitiveType.Sphere, "FrostMound", t, _frost, new Vector3(FridgeW * 0.22f, 0.05f, front + 0.55f),
						Quaternion.Euler(0, 20f, 0), new Vector3(1.3f, 0.32f, 0.9f));
					foreach (var (x, z, a) in new[] { (0.9f, 1.3f, 20f), (-0.1f, 1.1f, 65f), (0.5f, 1.7f, 130f) })
						Primitive(PrimitiveType.Cube, "IceChunk", t, _frost, new Vector3(x, 0.07f, front + z), Quaternion.Euler(12f, a, 9f),
							new Vector3(0.24f, 0.14f, 0.2f));
				}

				// Frost rim along the door seals, icicles under the header, frost on the top edge.
				Primitive(PrimitiveType.Cube, "FrostRim", t, _frost, new Vector3(open ? -FridgeW * 0.25f : 0f, plinth + 0.06f, front + 0.07f), id,
					new Vector3(open ? doorW : FridgeW - 0.1f, 0.12f, 0.08f));
				Primitive(PrimitiveType.Cube, "FrostTop", t, _frost, new Vector3(0, FridgeH + 0.02f, front - 0.08f), id,
					new Vector3(FridgeW - 0.06f, 0.05f, 0.18f));
				for (int k = 0; k < 7; k++)
				{
					float len = 0.12f + (k * 37 % 5) * 0.05f;
					Primitive(PrimitiveType.Cube, "Icicle", t, _frost,
						new Vector3(-FridgeW * 0.45f + k * FridgeW * 0.15f, FridgeH - header - len * 0.5f, front + 0.06f), id,
						new Vector3(0.05f, len, 0.05f));
				}

				// Compressor unit with two fans on top, a copper line down the side.
				const float compH = 0.5f;
				float compD = FridgeD * 0.75f;
				// Town_Utility atlas: riveted panels all round (the grille photo stretched into an oval on the long low faces),
				// two fan faces just above the top.
				var comp = new UvMesh();
				var compC = new Vector3(0, FridgeH + compH * 0.5f, -0.05f);
				comp.Box(compC, Vector3.right, Vector3.up, Vector3.forward, new Vector3(FridgeW * 0.36f, compH * 0.5f, compD * 0.5f),
					UtilityAtlas.AcSide, UtilityAtlas.AcSide, UtilityAtlas.AcSide, UtilityAtlas.AcSide, null);
				float fanHalf = Mathf.Min(compD, FridgeW * 0.36f) * 0.46f, fanY = FridgeH + compH + 0.003f;
				foreach (float fx in new[] { -FridgeW * 0.18f, FridgeW * 0.18f })
					comp.Quad(new Vector3(fx - fanHalf, fanY, -0.05f - fanHalf), new Vector3(fx + fanHalf, fanY, -0.05f - fanHalf),
						new Vector3(fx + fanHalf, fanY, -0.05f + fanHalf), new Vector3(fx - fanHalf, fanY, -0.05f + fanHalf),
						UtilityAtlas.Fan, Vector3.up);
				comp.Attach(t, "Compressor", _compressor);
				float side = FridgeW * 0.5f + 0.04f;
				PipeSegment(t, new Vector3(side, 0.3f, -0.3f), new Vector3(side, FridgeH + 0.25f, -0.3f), 0.03f, _copper);
				PipeSegment(t, new Vector3(side, FridgeH + 0.25f, -0.3f), new Vector3(FridgeW * 0.36f, FridgeH + 0.25f, -0.3f), 0.03f, _copper);
				Joint(t, new Vector3(side, FridgeH + 0.25f, -0.3f), 0.03f, _copper);

				Combine(t.gameObject, root.transform, $"Prop_{name}", castShadows: true);
				Solid(root, new Vector3(0, FridgeH * 0.5f, 0), new Vector3(FridgeW + 0.1f, FridgeH, FridgeD + 0.1f), blocksBullets: true);

				// The leak: an ice puddle in front (zone = what you see).
				float radius = open ? 1.9f : 1.45f;
				var puddle = new GameObject("IcePuddle");
				puddle.transform.SetParent(root.transform, false);
				puddle.transform.localPosition = new Vector3(open ? FridgeW * 0.15f : 0f, 0.015f, front + radius * 0.8f);
				puddle.transform.localScale = new Vector3(1.35f, 1f, 1.05f);
				puddle.AddComponent<MeshFilter>();
				var r = puddle.AddComponent<MeshRenderer>();
				r.sharedMaterial = _ice;
				r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				var zone = puddle.AddComponent<OilSlick>();
				SetField(zone, "_radius", radius);
				SetField(zone, "_irregularity", 0.35f);
				SetField(zone, "_seed", open ? 7 : 3);
				SetField(zone, "_linger", 0.1f);
				SetField(zone, "_modifiers", new Modifier[]
				{
					new TractionModifier { Id = ModifierConstants.TractionIce, Source = BuffSource.Environment, Value = IceGrip },
				});
			});
		}

		// ================================================================== parking

		private static void BuildParking(Level l, GroundPainter paint, Transform decor)
		{
			var m6 = MobsFor(W6, W7);
			// Stairwell doors (north/south) and the street ramp (west): dark MobOnly vestibules.
			foreach (float x in StairsN)
				Spawn(l.Spawns, "P6", MobDoor(l.Props, $"Stairs_N_{x:0}", new Vector3(x, FloorY, P6.yMax), Vector3.back,
					StairDoorW, 3.5f, 2.1f, _signGreen), m6);
			foreach (float x in StairsS)
				Spawn(l.Spawns, "P6", MobDoor(l.Props, $"Stairs_S_{x:0}", new Vector3(x, FloorY, P6.yMin), Vector3.forward,
					StairDoorW, 3.5f, 2.1f, _signGreen), m6);
			Spawn(l.Spawns, "P6", MobDoor(l.Props, "StreetRamp", new Vector3(P6.xMin, FloorY, 16f), Vector3.right,
				StreetRampW, 5f, 2.1f, _lineYellow), m6);

			// Floor: dark parking concrete, bay lines, lane dashes and arrows, exit chevrons.
			const float h0 = 0.01f, h1 = 0.02f;
			paint.Rect(_asphalt, h0, P6.xMin + 0.8f, P6.xMax - 0.8f, P6.yMin + 0.4f, P6.yMax - 0.4f);
			paint.Rect(_asphalt, h0, PExit.xMin + 0.4f, PExit.xMax - 0.8f, PExit.yMin + 0.4f, PExit.yMax - 0.4f);

			var cars = LoadCars();
			const float bayW = 2.7f;
			int bays = Mathf.FloorToInt((P6.width - 1.2f) / bayW);
			float bayX0 = P6.xMax - 0.6f;
			int carN = 0;
			foreach (float side in new[] { 1f, -1f })
			{
				float wallFace = side > 0 ? P6.yMax - 0.4f : P6.yMin + 0.4f;
				float lineEnd = wallFace - side * 5.6f;
				float carZ = wallFace - side * 2.8f;
				var doors = side > 0 ? StairsN : StairsS;
				for (int i = 0; i <= bays; i++)
				{
					float x = bayX0 - i * bayW;
					paint.Line(_lineWhite, h1, new Vector2(x, wallFace - side * 0.2f), new Vector2(x, lineEnd), 0.12f);
					if (i == bays)
						break;
					float cx = x - bayW * 0.5f;
					bool nearDoor = false;
					foreach (float d in doors)
						nearDoor |= Mathf.Abs(cx - d) < 3.4f;
					if (nearDoor)
					{
						// Keep the stairwell approach clear: yellow hatching instead of a bay.
						for (int k = 0; k < 3; k++)
							paint.Line(_lineYellow, h1, new Vector2(cx - 1f + k, wallFace - side * 0.6f), new Vector2(cx - 0.2f + k, lineEnd + side * 0.6f), 0.18f);
						continue;
					}
					int hsh = (i * 7 + (side > 0 ? 3 : 11)) % 10;
					if (cars.Count == 0 || hsh < 4)
						continue; // empty bay
					PlaceCar(l.Props, cars[(carN++ + i) % cars.Count], new Vector3(cx + (hsh % 3 - 1) * 0.12f, FloorY, carZ),
						side > 0 ? (hsh % 2 == 0 ? 0f : 180f) + (hsh % 3 - 1) * 2f : (hsh % 2 == 0 ? 180f : 0f) + (hsh % 3 - 1) * 2f);
				}
			}
			// Lane: dashed centre line + direction arrows toward the exit.
			for (float x = P6.xMax - 4f; x > P6.xMin + 3f; x -= 4f)
				paint.Rect(_lineYellow, h1, x - 1.2f, x, 6.9f, 7.1f);
			foreach (float x in new[] { -206f, -222f, -240f })
				Arrow(paint, _lineWhite, h1, new Vector2(x, 2.5f), new Vector2(-1f, 0f));
			for (int i = 0; i < 2; i++)
				Arrow(paint, _signGreen, h1, new Vector2(-251.5f - i * 2.4f, ExitZ), new Vector2(-1f, 0f));

			// Columns along the bay fronts + a central row; each with a hazard guard.
			foreach (float z in new[] { P6.yMax - 6.2f, P6.yMin + 6.2f })
				for (int k = 1; k <= 5; k++)
					ParkingColumn(l.Props, paint, bayX0 - k * 3 * bayW, z);
			foreach (float x in new[] { -211f, -227f, -243f })
				ParkingColumn(l.Props, paint, x, 4f);

			// Cover in the open middle: abandoned cars, jersey barriers, the ticket booth by the entry.
			if (cars.Count > 0)
			{
				PlaceCar(l.Props, cars[0], new Vector3(-219f, FloorY, 13.5f), 32f);
				PlaceCar(l.Props, cars[cars.Count > 3 ? 3 : 0], new Vector3(-233f, FloorY, 0.5f), -63f);
			}
			var iceCream = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/Truck_IceCream.prefab");
			if (iceCream != null)
				PlaceCar(l.Props, iceCream, new Vector3(-240.5f, FloorY, 14.5f), 78f);
			foreach (var (x, z, yaw) in new[] { (-213f, 1f, 15f), (-215.3f, 1.7f, 25f), (-229f, 15.5f, -20f), (-231.2f, 16.4f, -28f), (-244f, 2f, 90f) })
				Barrier(l.Props, new Vector2(x, z), yaw);
			Booth(l.Props, decor, new Vector2(-200.5f, 4.2f));
			ExitSign(decor);
		}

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

		private static void ParkingColumn(Transform parent, GroundPainter paint, float x, float z)
		{
			var root = Child(parent, "Column");
			root.position = new Vector3(x, FloorY, z);
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cube, "Concrete", root, _concrete, new Vector3(0, 1.6f, 0), id, new Vector3(0.7f, 3.2f, 0.7f));
			Primitive(PrimitiveType.Cube, "GuardY", root, _hazard, new Vector3(0, 0.35f, 0), id, new Vector3(0.74f, 0.3f, 0.74f));
			Primitive(PrimitiveType.Cube, "GuardB", root, _hazardDark, new Vector3(0, 0.65f, 0), id, new Vector3(0.74f, 0.3f, 0.74f));
			Primitive(PrimitiveType.Cube, "GuardY2", root, _hazard, new Vector3(0, 0.95f, 0), id, new Vector3(0.74f, 0.3f, 0.74f));
			Solid(root.gameObject, new Vector3(0, 1.5f, 0), new Vector3(0.8f, 3f, 0.8f), blocksBullets: true);
			paint.Rect(_lineYellow, 0.02f, x - 0.75f, x + 0.75f, z - 0.75f, z + 0.75f);
		}

		// Low concrete jersey barrier: carves the navmesh, bullets fly over it.
		private static void Barrier(Transform parent, Vector2 p, float yaw)
		{
			var root = Child(parent, "JerseyBarrier");
			root.SetPositionAndRotation(To3(p), Quaternion.Euler(0, yaw, 0));
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cube, "Base", root, _concrete, new Vector3(0, 0.2f, 0), id, new Vector3(0.62f, 0.4f, 2.2f));
			Primitive(PrimitiveType.Cube, "Top", root, _concrete, new Vector3(0, 0.6f, 0), id, new Vector3(0.3f, 0.45f, 2.2f));
			Primitive(PrimitiveType.Cube, "Stripe", root, _hazard, new Vector3(0, 0.55f, 0), id, new Vector3(0.32f, 0.1f, 2.22f));
			Solid(root.gameObject, new Vector3(0, 0.4f, 0), new Vector3(0.7f, 0.8f, 2.3f), blocksBullets: false);
		}

		// Ticket booth next to the entry with a raised boom (solid booth, decor boom).
		private static void Booth(Transform parent, Transform decor, Vector2 p)
		{
			var root = Child(parent, "TicketBooth");
			root.position = To3(p);
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cube, "Cabin", root, _booth, new Vector3(0, 1.1f, 0), id, new Vector3(1.6f, 2.2f, 1.6f));
			Primitive(PrimitiveType.Cube, "Glass", root, _boothGlass, new Vector3(0, 1.45f, 0), id, new Vector3(1.64f, 0.8f, 1.64f));
			Primitive(PrimitiveType.Cube, "Roof", root, _hazardDark, new Vector3(0, 2.28f, 0), id, new Vector3(1.9f, 0.16f, 1.9f));
			Solid(root.gameObject, new Vector3(0, 1.1f, 0), new Vector3(1.7f, 2.2f, 1.7f), blocksBullets: true);
			// Boom arm raised at 70°, striped.
			var pivot = new Vector3(p.x, FloorY + 1f, p.y + 1.1f);
			Primitive(PrimitiveType.Cube, "BoomPost", decor, _booth, new Vector3(pivot.x, FloorY + 0.5f, pivot.z), id, new Vector3(0.3f, 1f, 0.3f));
			var rot = Quaternion.Euler(70f, 0, 0);
			for (int i = 0; i < 6; i++)
				Primitive(PrimitiveType.Cube, "Boom", decor, i % 2 == 0 ? _lineWhite : _hazard,
					pivot + rot * new Vector3(0, 0, 0.3f + i * 0.6f), rot, new Vector3(0.08f, 0.1f, 0.6f));
		}

		private static void ExitSign(Transform decor)
		{
			var id = Quaternion.identity;
			// Green "exit" box over the exit gate + two pointing chevrons painted on it.
			var c = new Vector3(-249.5f, FloorY + 2.55f, ExitZ);
			Primitive(PrimitiveType.Cube, "ExitSign", decor, _signGreen, c, id, new Vector3(0.15f, 0.5f, 2.4f));
			Primitive(PrimitiveType.Cube, "ExitSignFrame", decor, _hazardDark, c + new Vector3(0.05f, 0, 0), id, new Vector3(0.12f, 0.6f, 2.5f));
			foreach (float x in new[] { -253f, -256f, -259f })
				foreach (float s in new[] { -1f, 1f })
					Primitive(PrimitiveType.Cube, "RampStripe", decor, _hazard, new Vector3(x, FloorY + 0.03f, ExitZ + s * 3.4f), id,
						new Vector3(1.2f, 0.02f, 0.25f));
		}

		// Chevron arrow on the floor at c pointing along dir.
		private static void Arrow(GroundPainter g, Material m, float h, Vector2 c, Vector2 dir)
		{
			var n = new Vector2(-dir.y, dir.x);
			g.Poly(m, h, new[] { c + dir * 0.9f, c + n * 0.8f, c + n * 0.8f - dir * 0.4f, c + dir * 0.5f });
			g.Poly(m, h, new[] { c + dir * 0.9f, c + dir * 0.5f, c - n * 0.8f - dir * 0.4f, c - n * 0.8f });
		}

		// ================================================================== corridor dressing

		// Cable trays + caged lamps along the long walls of the corridors (P1, P2, P4, P5).
		private static void CorridorDressing(Transform decor)
		{
			var id = Quaternion.identity;
			foreach (var r in new[] { P1, P2, P4, P5 })
			{
				foreach (float side in new[] { -1f, 1f })
				{
					float face = side > 0 ? r.yMax - WallThickness * 0.5f : r.yMin + WallThickness * 0.5f;
					Primitive(PrimitiveType.Cube, "CableTray", decor, _tray, new Vector3(r.center.x, FloorY + 1.85f, face - side * 0.12f), id,
						new Vector3(r.width - 1.2f, 0.08f, 0.24f));
				}
				int k = 0;
				for (float x = r.xMax - 4f; x > r.xMin + 2f; x -= 8f, k++)
				{
					float side = k % 2 == 0 ? 1f : -1f;
					float face = side > 0 ? r.yMax - WallThickness * 0.5f : r.yMin + WallThickness * 0.5f;
					Primitive(PrimitiveType.Cube, "LampHousing", decor, _lampHousing, new Vector3(x, FloorY + 2.05f, face - side * 0.07f), id,
						new Vector3(0.7f, 0.2f, 0.14f));
					Primitive(PrimitiveType.Cube, "LampGlow", decor, _lamp, new Vector3(x, FloorY + 2.03f, face - side * 0.15f), id,
						new Vector3(0.6f, 0.12f, 0.05f));
				}
			}
		}

		// Thick white insulated refrigerant lines along both long walls, a little below the wall top (P2, P3).
		private static void ColdPipes(Transform decor, Rect r)
		{
			foreach (float side in new[] { -1f, 1f })
			{
				float face = side > 0 ? r.yMax - WallThickness * 0.5f : r.yMin + WallThickness * 0.5f;
				var a = new Vector3(r.xMax - 0.6f, FloorY + 2.0f, face - side * 0.16f);
				var b = new Vector3(r.xMin + 0.6f, FloorY + 2.0f, face - side * 0.16f);
				PipeSegment(decor, a, b, 0.11f, _insulated);
				for (float x = r.xMax - 3f; x > r.xMin + 1f; x -= 4f)
					Primitive(PrimitiveType.Cylinder, "Clamp", decor, _frost, new Vector3(x, FloorY + 2.0f, face - side * 0.16f),
						Quaternion.Euler(0, 0, 90), new Vector3(0.26f, 0.06f, 0.26f));
			}
		}

		// Supply / return heating pipes along the north wall of the service corridor.
		private static void ServicePipes(Transform decor, Rect r)
		{
			float face = r.yMax - WallThickness * 0.5f;
			PipeSegment(decor, new Vector3(r.xMax - 0.6f, FloorY + 1.55f, face - 0.14f), new Vector3(r.xMin + 0.6f, FloorY + 1.55f, face - 0.14f),
				PipeRadius, _pipeSupply);
			PipeSegment(decor, new Vector3(r.xMax - 0.6f, FloorY + 1.15f, face - 0.18f), new Vector3(r.xMin + 0.6f, FloorY + 1.15f, face - 0.18f),
				PipeRadius, _pipeReturn);
			Valve(decor, new Vector3(-138f, FloorY + 1.55f, face - 0.14f), Vector3.back);
		}

		// ================================================================== materials

		private static void CreateColdMaterials()
		{
			_steel = Mat("Cold_FridgeSteel", new Color(0.70f, 0.73f, 0.76f), 0.6f, 0.55f);
			_doorPanel = Mat("Cold_FridgeDoor", new Color(0.86f, 0.88f, 0.90f), 0.3f, 0.45f);
			_chrome = Mat("Cold_Chrome", new Color(0.80f, 0.82f, 0.85f), 0.9f, 0.8f);
			_dark = Mat("Cold_Dark", new Color(0.08f, 0.09f, 0.10f), 0f, 0.3f);
			_compressor = UtilityAtlas.Material("Cold_Compressor", new Color(0.62f, 0.65f, 0.7f)); // the beige photo cooled to steel grey
			_panelBlue = Mat("Cold_PanelBlue", new Color(0.10f, 0.30f, 0.65f), 0f, 0.4f);
			_display = Mat("Cold_Display", new Color(0.3f, 0.9f, 1f), 0f, 0.6f, new Color(0.4f, 1.4f, 1.8f));
			_frost = Mat("Cold_Frost", new Color(0.90f, 0.95f, 1f), 0f, 0.35f, new Color(0.08f, 0.10f, 0.12f));
			_interior = Mat("Cold_Interior", new Color(0.75f, 0.90f, 1f), 0f, 0.6f, new Color(0.5f, 0.8f, 1.1f));
			_ice = Mat("Cold_Ice", new Color(0.62f, 0.80f, 0.93f), 0.1f, 0.95f);
			_copper = Mat("Cold_Copper", new Color(0.72f, 0.42f, 0.25f), 0.8f, 0.5f);
			_box = Mat("Cold_Box", new Color(0.62f, 0.48f, 0.32f), 0f, 0.1f);
			_asphalt = Mat("Cold_ParkingFloor", new Color(0.30f, 0.31f, 0.32f), 0f, 0.3f);
			_lineWhite = Mat("Cold_LineWhite", new Color(0.88f, 0.88f, 0.85f), 0f, 0.2f);
			_lineYellow = Mat("Cold_LineYellow", new Color(0.95f, 0.75f, 0.10f), 0f, 0.2f);
			_concrete = Mat("Cold_Concrete", new Color(0.56f, 0.56f, 0.54f), 0f, 0.15f);
			_signGreen = Mat("Cold_SignGreen", new Color(0.10f, 0.70f, 0.30f), 0f, 0.4f, new Color(0.1f, 0.9f, 0.3f));
			_tray = Mat("Cold_CableTray", new Color(0.38f, 0.40f, 0.42f), 0.7f, 0.35f);
			_lamp = Mat("Cold_LampGlow", new Color(0.85f, 0.95f, 1f), 0f, 0.2f, new Color(1.6f, 1.9f, 2.2f));
			_lampHousing = Mat("Cold_LampHousing", new Color(0.12f, 0.12f, 0.12f), 0.5f, 0.3f);
			_insulated = Mat("Cold_PipeInsulated", new Color(0.86f, 0.87f, 0.87f), 0f, 0.2f);
			_booth = Mat("Cold_Booth", new Color(0.80f, 0.80f, 0.76f), 0.1f, 0.3f);
			_boothGlass = Mat("Cold_BoothGlass", new Color(0.30f, 0.45f, 0.55f), 0.1f, 0.9f);

			// Ice: the seamless ice texture; the puddle mesh UVs span 0..1 over the blob.
			LevelTextures.Apply(_ice, LevelTextures.Ice, new Color(0.85f, 0.95f, 1f), 0.6f);
			LevelTextures.Apply(_frost, LevelTextures.Ice, Color.white);
			LevelTextures.Apply(_box, LevelTextures.CardboardPlain, new Color(0.85f, 0.75f, 0.62f));
		}
	}
}
