using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Комендантский час" (Level_10_Curfew) — Tools ▸ Crowds ▸ Levels ▸ Build Curfew Level. The same small-town
	/// downtown as Main Street (shared Building / Barricade / Sandbags / Jersey helpers of this partial class), harder: two
	/// parallel streets the army held with sandbag positions and armour (MRAP, Humvee, a burnt MRAP), now overrun —
	/// gunners, grenadiers (and an elite one) and ticks. The camera looks toward −X/−Z: up the screen is −X, right is +Z.
	///   Street A  x[−70,0]     z[−12,12]  — start behind the army's checkpoint; two quota waves; ends in an NBC road
	///                                       block (mob spawns behind it).
	///   Yard      x[−68,−44]   z[12,44]   — the inner yard of the block between the streets, entered through a gate on
	///                                       the right at the end of street A. The tick nest sits here (TickNestBuilder: an
	///                                       immobile 5000 HP breakable blob; ticks crawl out around it and drop from the
	///                                       walls). The stage ends when the nest dies; the key to the gate onto street B
	///                                       lies in its remains.
	///   Street B  x[−132,−42]  z[44,68]   — parallel to street A, like it: a road block behind the entry, two heavier
	///                                       quota waves (fatmen, elite grenadiers, toxic helmets).
	///   Exit                              — a gate in the west NBC road block opens onto the open road (WestRdB).
	/// Camera rule as on Main Street: rows on the camera side of a play area (+X/+Z of it) are one storey; the rows past
	/// it carry the storefronts, the tall floors and the tick perches. Every mob door is checked for clearance
	/// (CheckDoorClearance: frame + walkway in front free of props, barriers, walls and other buildings).
	/// Safe to re-run. See Docs/CurfewLevelFeature.md.
	/// </summary>
	public static partial class TownLevelBuilder
	{
		internal const string CfName = "Level_10_Curfew";
		internal const string CfPrefabPath = LevelFolder + "/" + CfName + ".prefab";
		private const string CfAssetName = "Level_Curfew";
		internal const string CfDisplayName = "Комендантский час";
		private const string CfKeyId = "cf_alley_key";

		// Zone ids kept from the first layout (the condition assets are named after them): cf_alley = the yard.
		private const string CA = "cf_a", CAlley = "cf_alley", CB = "cf_b", CExit = "cf_exit";
		private const string CGAlley = "cf_g_alley", CGKey = "cf_g_key", CGExit = "cf_g_exit";

		private static readonly Rect StA = R(-70f, 0f, -12f, 12f);
		private static readonly Rect CfYard = R(-68f, -44f, 12f, 44f);
		private static readonly Rect StB = R(-132f, -42f, 44f, 68f);
		private const float StBMid = 56f; // street B centre line (z)
		private static readonly Vector2 CfYardGate = new(-62f, 12f); // street A → yard (gate spans X)
		private static readonly Vector2 CfKeyGate = new(-51f, 44f);  // yard → street B
		private static readonly Vector2 CfExitGate = new(-132f - ApronDepth - 0.35f, StBMid);
		private static readonly Rect WestRdB = R(-168f, -138.95f, 44f, 68f); // overlaps the apron edge (2 cm higher)
		private static readonly Vector2 NestAt = new(-58f, 31f);
		private const float YardWallH = 3.2f;

		private static readonly Wave WA1 = new(DifficultyLevel.level1, ("Slow", 12, 2.4f), ("Fast", 10, 3f), ("GunnerBare", 3, 8f),
			("Grenadier", 1, 12f), ("Tick", 3, 7f));
		// Wave 2 of street A was the wall of the level: 41 mobs, 7 of them shooting. Now 25, 4 shooting.
		private static readonly Wave WA2 = new(DifficultyLevel.level2, ("Fast", 14, 2f), ("SlowStrong", 4, 4.5f), ("Fatman", 1, 10f),
			("GunnerMob", 2, 9f), ("Grenadier", 2, 11f), ("Tick", 2, 8f));
		private static readonly Wave WB1 = new(DifficultyLevel.level6, ("Fast", 30, 1.5f), ("Slow", 14, 2.2f), ("SlowStrong", 10, 3.5f),
			("Fatman", 3, 7f), ("GunnerMob", 6, 6f), ("Grenadier", 4, 8f), ("GrenadierElite", 1, 15f), ("Tick", 5, 6f));
		private static readonly Wave WB2 = new(DifficultyLevel.level7, ("Fast", 40, 1.4f), ("SlowStrong", 12, 3f), ("FatmanStrong", 4, 9f),
			("GunnerMob", 8, 5f), ("Grenadier", 5, 7f), ("GrenadierElite", 2, 12f), ("ToxicHelmet", 6, 6f), ("Tick", 6, 5f));

		[MenuItem("Tools/Crowds/Levels/Build Curfew Level")]
		public static void BuildCurfew()
		{
			Init();
			EnsureFolder(PropFolder);
			CreateTownMaterials();
			DumpsterBuilder.Build();
			var nest = TickNestBuilder.Build();
			var gate = BuildChainGatePrefab();
			var key = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropFolder}/KeyPickup.prefab") ?? BuildKeyPrefab();
			var config = BuildCurfewConfig();
			GameObject prefab;
			try
			{
				_meshPrefix = CfName;
				prefab = BuildCurfewLevel(config, gate, nest, key);
			}
			finally
			{
				_meshPrefix = Name;
			}
			Definition(prefab, CfAssetName, CfDisplayName);
			DeleteStaleCurfewMeshes();
			AssetDatabase.SaveAssets();
			LevelRenderOptimizer.Optimize(CfPrefabPath);
			FootstepSurfaceBaker.Bake(CfPrefabPath);
			TireTracks.Apply(CfPrefabPath);
			TruckCargo.Apply(CfPrefabPath);
			CampaignSetup.Apply();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {CfPrefabPath}");
		}

		// Baked meshes of buildings that are no longer in the layout (renamed / removed blocks) — unreferenced leftovers.
		private static void DeleteStaleCurfewMeshes()
		{
			var keep = new HashSet<string> { "Floor", "Decor", "Paint", "StaticMerged" };
			foreach (var (b, _) in _builtBlds)
				keep.Add(b.Name);
			string prefix = CfName + "_";
			foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }))
			{
				var path = AssetDatabase.GUIDToAssetPath(guid);
				var file = System.IO.Path.GetFileNameWithoutExtension(path);
				if (!file.StartsWith(prefix) || keep.Contains(file.Substring(prefix.Length)))
					continue;
				AssetDatabase.DeleteAsset(path);
				Debug.Log($"{Log} Curfew: removed stale mesh {path}");
			}
		}

		// ================================================================== config

		private static LevelConfig BuildCurfewConfig()
		{
			var cleared = MobsCleared();
			SmartConditionWrapper InZone(string zone) =>
				Condition<PlayerInZoneConditionWrapper>($"PlayerInZone_CF_{zone.Substring(3)}", "_zoneId", zone);
			var nestDead = Condition<BreakablesClearedConditionWrapper>("BreakablesCleared_TickNest", "_configId", TickNestBuilder.Id);

			var stages = new List<DifficultyStage>
			{
				QuotaOf(WA1, 3f, 0.45f, cleared, "Комендантский час: блокпост пал. Держитесь за мешками с песком"),
				QuotaOf(WA2, 5f, 0.4f, cleared, "Стрелки и гранатомётчики! Не стойте на открытом месте"),
				Step(DifficultyLevel.level3, 0f, new[] { InZone(CAlley) }, "Улица перекрыта. Ворота во двор справа открыты — через него на параллельную улицу"),
				new DifficultyStage
				{
					// The nest: endless tick spawns around it (no quota) until it dies.
					DifficultyLevel = DifficultyLevel.level4,
					DifficultyTimer = 3f,
					SpeedMultiplier = 1f,
					InterSpawnCooldown = 0.7f,
					RestTime = 2f,
					EndConditions = new[] { nestDead },
					ShowTimer = false,
					SpawnOnlyWhileTimer = false,
					Objective = "Во дворе гнездо клещей. Уничтожьте его — ключ от ворот внутри",
				},
				Step(DifficultyLevel.level5, 0f, new[] { InZone(CB) }, "Гнездо уничтожено! Подберите ключ и откройте ворота на параллельную улицу"),
				QuotaOf(WB1, 6f, 0.26f, cleared, "Вторая улица: позиции армии захвачены — волна 1/2"),
				QuotaOf(WB2, 9f, 0.22f, cleared, "Последний натиск! Припасы у мешков с песком в центре улицы"),
				Step(DifficultyLevel.boss, 0f, new[] { InZone(CExit) }, "Улица зачищена! Военные открыли проезд на западе — уходите"),
				VenueKit.Finish(),
			};
			var config = Config($"{ConfigFolder}/{CfAssetName}.asset", stages, new Vector2(4f, 50f),
				new[] { "Pistol", "SMG", "Shotgun", "AR", "Revolver", "MachineGun" }, System.Array.Empty<string>());
			SetField(config, "_allowBloodPools", false); // the yard would raise blood blobs next to the nest
			EditorUtility.SetDirty(config);
			return config;
		}

		// ================================================================== level

		private static GameObject BuildCurfewLevel(LevelConfig config, GameObject gate, GameObject nest, GameObject key)
		{
			_spawnCounter = 0;
			ResetDoorChecks();
			var l = Begin(CfName, StA, _asphalt);
			l.Sector.GetComponentInChildren<MeshFilter>().sharedMesh =
				BuildFloorMesh(new[] { StA, CfYard, StB, WestRdB }, $"{MeshFolder}/{CfName}_Floor.asset");

			var paint = new GroundPainter();
			var buildings = Child(l.Root.transform, "Buildings");
			var decor = new GameObject("Decor_Temp").transform;
			var mA = MobsFor(WA1, WA2);
			var mB = MobsFor(WB1, WB2);
			var mYard = new[] { Mob("Tick", 3f, (DifficultyLevel.level4, 8f)), Mob("Fast", 1f, (DifficultyLevel.level4, 6f)) };
			var mNest = new[] { Mob("Tick", 1f, (DifficultyLevel.level4, 11f)) };

			_fenceEnds.Clear();
			CurfewBlocks(l, buildings, mA, mB, mYard);
			CurfewBackdrop(l, buildings);

			// The yard's walls toward both streets (brick, stop bullets), each with a gate.
			WallWithGaps(l.Walls, "YardWall_A", new Vector2(CfYard.xMin + 0.2f, 12f), new Vector2(CfYard.xMax, 12f), YardWallH,
				_brickRed, _trimStone, GateW, CfYardGate.x - (CfYard.xMin + 0.2f));
			WallWithGaps(l.Walls, "YardWall_B", new Vector2(CfYard.xMin + 0.2f, 44f), new Vector2(StB.xMax, 44f), YardWallH,
				_brickRed, _trimStone, GateW, CfKeyGate.x - (CfYard.xMin + 0.2f));

			var gates = Child(l.Root.transform, "Gates");
			Gate(gate, gates, "Gate_A_Yard", new Vector3(CfYardGate.x, FloorY, CfYardGate.y), 0f, CGAlley, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level3, null, "Ворота во двор открыты", CAlley, "Ворота за спиной закрылись");
			Gate(gate, gates, "Gate_Yard_B", new Vector3(CfKeyGate.x, FloorY, CfKeyGate.y), 0f, CGKey, LevelGate.OpenMode.WithKey,
				DifficultyLevel.level5, CfKeyId, "Ключ подошёл — ворота на вторую улицу открыты", CB, "Ворота за спиной закрылись");
			Gate(gate, gates, "Gate_ExitWest", new Vector3(CfExitGate.x, FloorY, CfExitGate.y), 90f, CGExit, LevelGate.OpenMode.OnStage,
				DifficultyLevel.boss, null, "Военные открыли проезд на западе — уходите!", null, null);

			// Street A ends in a road block (the dead come through its gaps), street B ends in the exit block with the gate.
			Barricade(l, decor, new Vector2(StA.xMin, StA.yMax), new Vector2(StA.xMin, StA.yMin), Vector2.left, "BarA", mA, 0f,
				"Humvee_Olive", "Truck_Hazmat", "Mrap_Tan");
			Barricade(l, decor, new Vector2(StB.xMin, StB.yMax), new Vector2(StB.xMin, StB.yMin), Vector2.left, "BarB", mB,
				GateW * 0.5f + 0.2f, "Mrap_Tan", "Truck_Hazmat", "Mrap_Tan");
			ArmyBlock(l, decor, "Checkpoint", 0f, -11f, 11f, 0f);
			ArmyBlock(l, decor, "Checkpoint_B", StB.xMax, StB.yMin + 1.4f, StB.yMax - 1.6f, StBMid);
			CurfewStreets(l, decor, paint);
			CurfewYard(l, decor, paint, nest, key, mNest);
			CurfewMission(l);
			CurfewGround(l, paint);

			int blocked = CheckDoorClearance(1.6f, l.Props, l.Walls, l.Mission, gates, buildings, decor);
			Debug.Log($"{Log} Curfew: mob door clearance — {(blocked == 0 ? "all clear" : blocked + " door(s) blocked, see warnings")}.");

			Combine(decor.gameObject, l.Root.transform, $"{CfName}_Decor", castShadows: true);
			paint.Build(l.Root.transform, $"{CfName}_Paint");
			return VenueKit.Finish(l, config, new Vector3(-4f, FloorY, 0f), -90f, CfPrefabPath);
		}

		private static void CurfewBlocks(Level l, Transform parent, MobEntry[] mA, MobEntry[] mB, MobEntry[] mYard)
		{
			_bldSeed = 100;
			var lv12 = new[] { DifficultyLevel.level1, DifficultyLevel.level2 };
			var list = new List<Bld>
			{
				// --- Street A north row: one storey (the street is on their −Z side). A_N2 runs back to street B and walls
				//     the yard on its east side.
				B("A_N1", R(-22f, 0f, 12f, 26f), 1, _brickRed).Back(Side.NZ).MobDoor(Side.NZ, -11f, "A", mA, tall: true),
				B("A_N2", R(-44f, -22f, 12f, 42.8f), 1, _brickTan, _trimDark).Back(Side.NZ).Back(Side.NX)
					.MobDoor(Side.NZ, -29f, "A", mA).MobDoor(Side.NZ, -39f, "A", mA, tall: true)
					.MobDoor(Side.NX, 21f, "Yard", mYard).MobDoor(Side.NX, 35f, "Yard", mYard),
				// --- Street A south row: storefronts toward the camera, tall, tick perches.
				B("A_S1", R(-18f, 0f, -26f, -12f), 2, _brickRed).Shop(Side.PZ, 2, _awnRed).MobDoor(Side.PZ, -13.5f, "A", mA)
					.Stencil(Side.PX, 1, -19f, 5.4f, 9f),
				B("A_S2", R(-34f, -18f, -26f, -12f), 3, _brickCream, _trimDark).Shop(Side.PZ, 5, _awnBlue)
					.MobDoor(Side.PZ, -21.5f, "A", mA).Perch(Side.PZ, -27.5f, 5.2f, lv12),
				B("A_S3", R(-52f, -34f, -26f, -12f), 2, _brickSlate).Back(Side.PZ, 0.5f).MobDoor(Side.PZ, -38.5f, "A", mA, tall: true)
					.MobDoor(Side.PZ, -48f, "A", mA).Perch(Side.PZ, -43.5f, 3.2f, DifficultyLevel.level2),
				B("A_S4", R(-70f, -52f, -26f, -12f), 2, _brickRed).Shop(Side.PZ, 9, _awnCream).MobDoor(Side.PZ, -56f, "A", mA)
					.Perch(Side.PZ, -64f, 3.2f, lv12),

				// --- The block between the streets, west of the yard: its east wall faces the yard (doors, perches toward
				//     the camera), its north side is street B's south row (storefronts). Starts 1 m off street A: the road
				//     block's jersey U runs along z 12.35 there.
				B("Blk_W", R(-96f, -68f, 13f, 44f), 2, _brickRed).Back(Side.PX).Shop(Side.PZ, 3, _awnCream)
					.MobDoor(Side.PX, 20f, "Yard", mYard).MobDoor(Side.PX, 35f, "Yard", mYard)
					.MobDoor(Side.PZ, -75f, "B", mB, tall: true).MobDoor(Side.PZ, -89f, "B", mB)
					.Perch(Side.PX, 27.5f, 3.2f, DifficultyLevel.level3, DifficultyLevel.level4).Perch(Side.PX, 41f, 5.2f, DifficultyLevel.level4)
					.Perch(Side.PZ, -82f, 5.2f, DifficultyLevel.level6),
				// --- Street B south row (the rest of the block).
				B("B_S2", R(-114f, -96f, 13f, 44f), 3, _brickCream, _trimDark).Shop(Side.PZ, 1, _awnBlue)
					.MobDoor(Side.PZ, -100f, "B", mB).MobDoor(Side.PZ, -110f, "B", mB, tall: true)
					.Perch(Side.PZ, -105f, 5.2f, DifficultyLevel.level6, DifficultyLevel.level7),
				B("B_S3", R(-132f, -114f, 13f, 44f), 2, _brickSlate).Back(Side.PZ, 0.4f)
					.MobDoor(Side.PZ, -118f, "B", mB).MobDoor(Side.PZ, -128f, "B", mB, tall: true)
					.Perch(Side.PZ, -123f, 3.2f, DifficultyLevel.level7),

				// --- Street B north row: one storey (camera side).
				B("B_N1", R(-66f, -42f, 68f, 82f), 1, _brickRed).Back(Side.NZ).MobDoor(Side.NZ, -50f, "B", mB)
					.MobDoor(Side.NZ, -60f, "B", mB, tall: true),
				B("B_N2", R(-90f, -66f, 68f, 82f), 1, _brickSlate).Back(Side.NZ).MobDoor(Side.NZ, -72f, "B", mB)
					.MobDoor(Side.NZ, -84f, "B", mB),
				B("B_N3", R(-112f, -90f, 68f, 82f), 1, _brickCream, _trimDark).Back(Side.NZ).MobDoor(Side.NZ, -96f, "B", mB, tall: true)
					.MobDoor(Side.NZ, -106f, "B", mB),
				B("B_N4", R(-132f, -112f, 68f, 82f), 1, _brickTan).Back(Side.NZ).MobDoor(Side.NZ, -118f, "B", mB)
					.MobDoor(Side.NZ, -126f, "B", mB, tall: true),
			};
			foreach (var b in list)
				Building(l, parent, b);
		}

		// Scenery beyond the playable area (no solids).
		private static void CurfewBackdrop(Level l, Transform parent)
		{
			var list = new List<Bld>
			{
				// Behind street A's south row (far from the camera: tall is fine).
				B("BG_A_S", R(-40f, 2f, -44f, -26f), 3, _brickCream, _trimDark).Back(Side.PX, 0.5f),
				B("BG_A_S2", R(-78f, -40f, -46f, -30f), 2, _brickRed),
				// Street A beyond its road block (seen up the screen). Clear of the block's jersey U (x ≥ −77.3, z ≥ −12.66).
				B("BG_AW_S1", R(-104f, -78f, -28f, -13f), 2, _brickSage).Shop(Side.PZ, 4, _awnGreen).Stencil(Side.PX, 2, -21f, 5.4f, 9f),
				B("BG_AW_S2", R(-134f, -104f, -28f, -13f), 3, _brickSlate),
				// Around the open road beyond the west road block of street B.
				B("BG_W_S1", R(-160f, -133f, 20f, 43f), 2, _brickRed).Shop(Side.PZ, 6, _awnCream).Stencil(Side.PX, 0, 37f, 5.4f, 9f),
				B("BG_W_S2", R(-186f, -160f, 20f, 43f), 3, _brickSage).Shop(Side.PZ, 8, _awnGreen),
				B("BG_W_N1", R(-160f, -133f, 69f, 84f), 1, _brickSlate),
				B("BG_W_N2", R(-186f, -160f, 69f, 84f), 1, _brickCream),
				// Street B east of its road block, and the corner behind street A's north row.
				B("BG_BE_N", R(-42f, -16f, 69f, 84f), 1, _brickTan),
				B("BG_N_E", R(-22f, 0f, 26f, 42.8f), 1, _brickSlate),
				// East of the start (the army's side): low warehouses.
				B("BG_E_S", R(2f, 26f, -30f, -12f), 1, _brickSlate).Back(Side.PX).Stencil(Side.PZ, 0, 14f, 3.6f, 8f),
				B("BG_E_N", R(2f, 26f, 12f, 28f), 1, _brickRed),
			};
			foreach (var b in list)
			{
				b.Solid = false;
				Building(l, parent, b);
			}
		}

		// The army's line behind a street's start (street A: the checkpoint the player starts at; street B: behind its
		// entry gate): jerseys across the street at x, sandbags, a burnt MRAP, a vehicle and a hazmat tent beyond. No
		// spawns: the dead come from ahead.
		private static void ArmyBlock(Level l, Transform decor, string name, float x, float z0, float z1, float mid)
		{
			var root = Child(l.Props, name);
			for (float z = z0; z < z1 + 0.5f; z += 2f)
				Jersey(root, decor, new Vector2(x + 0.4f, z), 0f);
			Sandbags(decor, root, new Vector2(x - 1.4f, mid - 7f), 0f, 4f);
			Sandbags(decor, root, new Vector2(x - 1.4f, mid + 7f), 0f, 4f);
			var second = x < -1f ? "Truck_Hazmat" : "Humvee_Olive";
			foreach (var (n, dx, dz, yaw) in new[] { ("Mrap_Wreck", 6f, -4.5f, 70f), (second, 6.5f, 5.5f, 100f) })
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{n}.prefab");
				if (prefab != null)
					Place(root, prefab, new Vector3(x + dx, FloorY, mid + dz), yaw).name = n;
			}
			var tent = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_HazmatTent.prefab");
			if (tent != null)
				Place(root, tent, new Vector3(x + 12f, FloorY, mid), 90f);
		}

		/// <summary>Machine-gun nest: a U of sandbags (front wall + two cheeks), opening toward <paramref name="back"/>.</summary>
		private static void SandbagNest(Transform decor, Transform root, Vector2 c, Vector2 back, float width = 4f, float depth = 2.6f)
		{
			var b = back.normalized;
			var side = new Vector2(-b.y, b.x);
			float frontYaw = Mathf.Atan2(side.x, side.y) * Mathf.Rad2Deg; // the wall runs along 'side'
			float cheekYaw = Mathf.Atan2(b.x, b.y) * Mathf.Rad2Deg;
			Sandbags(decor, root, c, frontYaw, width);
			Sandbags(decor, root, c + side * (width * 0.5f - 0.35f) + b * (depth * 0.5f), cheekYaw, depth - 0.7f);
			Sandbags(decor, root, c - side * (width * 0.5f - 0.35f) + b * (depth * 0.5f), cheekYaw, depth - 0.7f);
		}

		// Storm grate against a curb at z, on the street side (toward the street's centre line).
		private static void CurbGrate(GroundPainter paint, float x, float z, float streetMid)
		{
			const float off = 0.32f;
			paint.TexRect(_sewer, LySewer, new Vector2(x, z + Mathf.Sign(streetMid - z) * off), new Vector2(0.9f, 0.276f), 0f, StormCell);
		}

		// Sidewalks (3 m), curbs, centre line and lane dashes of a street running along X.
		private static void StreetPaint(GroundPainter paint, float x0, float x1, float zMin, float zMax, float laneOffset)
		{
			const float h = LySidewalk;
			float mid = (zMin + zMax) * 0.5f;
			paint.Rect(_sidewalk, h, x0, x1, zMax - 3f, zMax);
			paint.Rect(_sidewalk, h, x0, x1, zMin, zMin + 3f);
			paint.Rect(_curb, LyCurb, x0, x1, zMax - 3.15f, zMax - 3f);
			paint.Rect(_curb, LyCurb, x0, x1, zMin + 3f, zMin + 3.15f);
			foreach (float off in new[] { -0.12f, 0.12f })
				paint.Line(_lineYellow, LyLine, new Vector2(x0 + 2f, mid + off), new Vector2(x1 - 2f, mid + off), 0.12f);
			if (laneOffset > 0f)
				for (float x = x0 + 4f; x < x1 - 4f; x += 6f)
					foreach (float z in new[] { mid - laneOffset, mid + laneOffset })
						paint.Rect(_lineWhite, LyLine, x, x + 3f, z - 0.07f, z + 0.07f);
		}

		private static void CurfewStreets(Level l, Transform decor, GroundPainter paint)
		{
			StreetPaint(paint, StA.xMin, StA.xMax, StA.yMin, StA.yMax, 4.5f);
			StreetPaint(paint, StB.xMin, StB.xMax, StB.yMin, StB.yMax, 5.5f);
			foreach (var (x, z) in new[] { (-16f, 3f), (-47f, -5f), (-66f, 58f), (-95f, 53f), (-122f, 59f) })
				Manhole(paint, x, z);
			foreach (var (x, z, mid) in new[]
			         {
				         (-10f, 9f, 0f), (-40f, -9f, 0f), (-54f, 9f, 0f), (-70f, 47f, StBMid), (-102f, 65f, StBMid), (-126f, 47f, StBMid),
			         })
				CurbGrate(paint, x, z, mid);

			// Army positions: sandbag nests and walls (low: shoot over them), armour and abandoned cars.
			var bags = Child(l.Props, "Sandbags");
			SandbagNest(decor, bags, new Vector2(-14f, -4.5f), Vector2.right);
			SandbagNest(decor, bags, new Vector2(-33f, 6.5f), Vector2.right, 5f);
			Sandbags(decor, bags, new Vector2(-24f, 1.5f), 0f, 5f);
			Sandbags(decor, bags, new Vector2(-44f, -1f), 0f, 6f);
			SandbagNest(decor, bags, new Vector2(-57f, -5f), Vector2.right);
			Sandbags(decor, bags, new Vector2(-62f, 4.5f), 0f, 4f);
			SandbagNest(decor, bags, new Vector2(-62f, 61f), Vector2.right);
			Sandbags(decor, bags, new Vector2(-72f, 51f), 0f, 6f);
			SandbagNest(decor, bags, new Vector2(-86f, 56f), Vector2.right, 6f, 3f);
			Sandbags(decor, bags, new Vector2(-98f, 63.5f), 0f, 5f);
			Sandbags(decor, bags, new Vector2(-100f, 49f), 0f, 5f);
			SandbagNest(decor, bags, new Vector2(-116f, 55f), Vector2.right, 5f);

			var cars = Child(l.Props, "Vehicles");
			foreach (var (n, x, z, yaw) in new[]
			         {
				         ("Mrap_Tan", -28f, -6f, 95f), ("Sedan_Silver", -10f, 6.5f, 12f), ("Humvee_Olive", -41f, 6f, -80f),
				         ("Mrap_Wreck", -50f, 2.5f, 130f), ("Pickup_Red", -63f, -5.5f, 200f),
				         ("Humvee_Olive", -60f, 50f, 75f), ("Mrap_Tan", -78f, 62.5f, -95f), ("Truck_Hazmat", -92f, 49f, 88f),
				         ("Mrap_Wreck", -106f, 61.5f, 60f), ("Sedan_Navy", -124f, 51f, 170f),
			         })
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{n}.prefab");
				if (prefab == null) continue;
				Place(cars, prefab, new Vector3(x, FloorY, z), yaw).name = n;
			}
			int dropped = VehicleGapFixer.Resolve(l.Props, t => t.parent != null && t.parent.name == "Vehicles");
			if (dropped > 0)
				Debug.Log($"{Log} Curfew: {dropped} vehicles dropped (misleading gaps).");

			var lamp = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_StreetLamp.prefab");
			var props = Child(l.Props, "Street");
			if (lamp != null)
				foreach (var (x, z, yaw) in new[]
				         {
					         (-8f, -9.45f, 0f), (-31f, -9.45f, 0f), (-52.5f, 9.45f, 180f), (-22f, 9.45f, 180f),
					         (-82f, 46.55f, 0f), (-106f, 46.55f, 0f), (-55f, 65.45f, 180f), (-101f, 65.45f, 180f),
				         })
					Place(props, lamp, new Vector3(x, FloorY, z), yaw);
			var cansPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_TrashCans.prefab");
			if (cansPrefab != null)
				foreach (var (x, z) in new[] { (-30f, -11.3f), (-48.5f, 10.8f), (-66f, 45.1f), (-113f, 66.7f) })
					Place(props, cansPrefab, new Vector3(x, FloorY, z), 0f);

			var dumps = Child(l.Props, "Dumpsters");
			DumpsterBuilder.Place(dumps, new Vector3(-45f, FloorY, 11.3f), 180f, "Dumpster_A_N");
			DumpsterBuilder.Place(dumps, new Vector3(-66f, FloorY, -10.8f), 0f, "Dumpster_A_W");
			DumpsterBuilder.Place(dumps, new Vector3(-94f, FloorY, 45.3f), 0f, "Dumpster_B_S");
			DumpsterBuilder.Place(dumps, new Vector3(-78f, FloorY, 66.7f), 180f, "Dumpster_B_N");
			Crates(l.Props, (-17f, -10.2f), (-35.5f, 10f), (-51.5f, -10.3f), (-64.5f, 66.3f), (-122.5f, 45.7f), (-129.6f, 66.4f));
			Pallets(l.Props, (-6f, 10f, 0f), (-34f, 10.3f, 90f), (-89.5f, 66.4f, 0f), (-113.5f, 45.8f, 90f));
		}

		private static void CurfewYard(Level l, Transform decor, GroundPainter paint, GameObject nest, GameObject key, MobEntry[] mNest)
		{
			// Trodden dirt over the yard, drains.
			paint.Rect(_dirt, LyDirt, CfYard.xMin + 0.4f, CfYard.xMax - 0.3f, CfYard.yMin + 0.6f, CfYard.yMax - 0.6f);
			foreach (var (x, z) in new[] { (-50f, 17f), (-64f, 39f) })
				AlleyDrain(paint, x, z);

			// The nest in the middle of the yard + tick spawns in a ring around it.
			var props = Child(l.Props, "TickNest");
			var nestGo = (GameObject)PrefabUtility.InstantiatePrefab(nest, props);
			nestGo.name = "TickNest";
			nestGo.transform.SetPositionAndRotation(new Vector3(NestAt.x, FloorY, NestAt.y), Quaternion.Euler(0f, 25f, 0f));
			// Boss bar + tentacle strikes while the player is in the yard (BossSystem).
			if (nestGo.TryGetComponent<Boss>(out var nestBoss))
			{
				var bossSo = new SerializedObject(nestBoss);
				bossSo.FindProperty("_zoneId").stringValue = "cf_alley";
				bossSo.ApplyModifiedPropertiesWithoutUndo();
			}
			for (int i = 0; i < 5; i++)
			{
				float a = (i / 5f) * Mathf.PI * 2f + 0.3f;
				var p = NestAt + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (TickNestBuilder.Radius + 1.2f);
				Spawn(l.Spawns, "Nest", new Vector3(p.x, FloorY, p.y), mNest);
			}

			// The key lies in the remains (appears when the key stage starts, i.e. after the nest died).
			var keyGo = (GameObject)PrefabUtility.InstantiatePrefab(key, l.Mission);
			keyGo.name = "Key_Nest";
			keyGo.transform.position = new Vector3(NestAt.x, FloorY, NestAt.y);
			var keySo = new SerializedObject(keyGo.GetComponent<LevelKeyPickup>());
			keySo.FindProperty("_keyId").stringValue = CfKeyId;
			keySo.FindProperty("_appearOnStage").intValue = (int)DifficultyLevel.level5;
			keySo.ApplyModifiedPropertiesWithoutUndo();
			keyGo.SetActive(false);

			// Cover in the yard: the army fell back here — a burnt MRAP, sandbags, crates and pallets along the walls (clear
			// of the mob doors in A_N2 (x −44, z 21/35) and Blk_W (x −68, z 20/35), and of both gates).
			var yard = Child(l.Props, "Yard");
			var wreck = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/Mrap_Wreck.prefab");
			if (wreck != null)
				Place(yard, wreck, new Vector3(-49.5f, FloorY, 28f), 12f).name = "Mrap_Wreck";
			Sandbags(decor, yard, new Vector2(-56f, 20.5f), 90f, 4.5f);
			Sandbags(decor, yard, new Vector2(-64.5f, 28.5f), 0f, 3.5f);
			var dumps = Child(l.Props, "YardDumpsters");
			DumpsterBuilder.Place(dumps, new Vector3(-62.5f, FloorY, 42.6f), 180f, "Dumpster_Yard");
			Crates(yard, (-46.2f, 14.4f), (-66.6f, 13.9f), (-46.2f, 42f), (-66.6f, 42.4f));
			Pallets(yard, (-46.2f, 28f, 0f));
			var cans = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_TrashCans.prefab");
			if (cans != null)
				Place(yard, cans, new Vector3(-66.8f, FloorY, 27.5f), 90f);
		}

		private static void CurfewMission(Level l)
		{
			Zone(l.Mission, CA, new Vector3(-35f, FloorY, 0f), new Vector3(68f, 2f, 22f));
			Zone(l.Mission, CAlley, new Vector3(CfYard.center.x, FloorY, CfYard.center.y + 1f), new Vector3(23f, 2f, 28f));
			Zone(l.Mission, CB, new Vector3(StB.center.x, FloorY, StBMid), new Vector3(StB.width - 2f, 2f, StB.height - 2f));
			var exitAt = new Vector3(CfExitGate.x - 8f, FloorY, CfExitGate.y);
			Zone(l.Mission, CExit, exitAt, new Vector3(8f, 2f, 20f));
			Primitive(PrimitiveType.Cylinder, "ExitMarker", l.Mission, _exitMark, exitAt + Vector3.up * 0.03f,
				Quaternion.identity, new Vector3(4f, 0.01f, 4f)).AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var marker = AssetDatabase.LoadAssetAtPath<GameObject>(MarkerArrowPath);
			if (marker != null)
			{
				var arrows = Child(l.Root.transform, "Arrows");
				foreach (var (name, pos, stage) in new[]
				         {
					         ("Marker_YardGate", new Vector3(CfYardGate.x, FloorY, CfYardGate.y - 2f), DifficultyLevel.level3),
					         ("Marker_Nest", new Vector3(NestAt.x, FloorY, NestAt.y + 2.5f), DifficultyLevel.level4),
					         ("Marker_KeyGate", new Vector3(CfKeyGate.x, FloorY, CfKeyGate.y - 2f), DifficultyLevel.level5),
					         ("Marker_ExitWest", new Vector3(CfExitGate.x - 2f, FloorY, CfExitGate.y), DifficultyLevel.boss),
				         })
				{
					var go = (GameObject)PrefabUtility.InstantiatePrefab(marker, arrows);
					go.name = name;
					go.transform.SetPositionAndRotation(pos, Quaternion.identity);
					var so = new SerializedObject(go.GetComponent<TutorialArrow>());
					var stages = so.FindProperty("_stages");
					stages.arraySize = 1;
					stages.GetArrayElementAtIndex(0).intValue = (int)stage;
					so.ApplyModifiedPropertiesWithoutUndo();
					go.SetActive(false);
				}
			}

			StageLootPoint(l.Loot, "A_Start", new Vector3(-6f, FloorY, 1.5f), DifficultyLevel.level1, 1.2f,
				Ammo(Caliber.None, 40), Grenade());
			StageLootPoint(l.Loot, "A_Wave2", new Vector3(-30f, FloorY, 0f), DifficultyLevel.level2, 1.6f,
				Weapon("Shotgun"), Ammo(Caliber.Gauge12, 16), Health(30));
			StageLootPoint(l.Loot, "Yard_Entry", new Vector3(CfYardGate.x, FloorY, 16.5f), DifficultyLevel.level3, 1.4f,
				Grenade(), Grenade(), Ammo(Caliber.None, 50), Health(35));
			StageLootPoint(l.Loot, "Nest_Reward", new Vector3(-53.5f, FloorY, 35.5f), DifficultyLevel.level5, 1.6f,
				Weapon("MachineGun"), Ammo(Caliber.None, 80), Health(40));
			StageLootPoint(l.Loot, "B_Entry", new Vector3(CfKeyGate.x, FloorY, 49f), DifficultyLevel.level6, 1.6f,
				Ammo(Caliber.None, 60), Grenade(), Grenade(), Health(30));
			// Inside the central sandbag nest (it opens toward +X).
			StageLootPoint(l.Loot, "B_Centre", new Vector3(-84.4f, FloorY, StBMid), DifficultyLevel.level7, 1.1f,
				Health(50), Grenade(), Grenade(), Ammo(Caliber.None, 90), Bonus("shield"));
			// Three more hearts for the last wave (the hardest), out on the street at both ends and in the middle.
			// They appear with its stage, i.e. in the breather after wave 1.
			StageLootPoint(l.Loot, "B_Heart_E", new Vector3(-54f, FloorY, 57f), DifficultyLevel.level7, 0.5f, Health(40));
			StageLootPoint(l.Loot, "B_Heart_Mid", new Vector3(-104f, FloorY, 55f), DifficultyLevel.level7, 0.5f, Health(40));
			StageLootPoint(l.Loot, "B_Heart_W", new Vector3(-127f, FloorY, 58f), DifficultyLevel.level7, 0.5f, Health(40));
			foreach (var p in new[]
			         {
				         V(-10f, 0f), V(-25f, -2f), V(-40f, 3f), V(-55f, 0f), V(-66f, 2f),
				         V(-56f, 17f), V(-62f, 36f), V(-50f, 39f),
				         V(-56f, 55f), V(-70f, 57f), V(-90f, 59f), V(-104f, 55f), V(-122f, 56f),
			         })
				FallbackPoint(l, p);
		}

		// Ground outside the playable floor (visual): asphalt plane, street A beyond its road block, street B beyond both
		// ends (the open road past the exit block).
		private static void CurfewGround(Level l, GroundPainter paint)
		{
			var plane = Primitive(PrimitiveType.Cube, "GroundPlane", l.Root.transform, _asphalt, new Vector3(-80f, FloorY - 0.06f, 20f),
				Quaternion.identity, new Vector3(280f, 0.02f, 200f));
			plane.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var r = plane.GetComponent<MeshRenderer>();
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.renderingLayerMask = FloorRenderingLayers;
			StreetPaint(paint, -134f, -78f, -12f, 12f, 0f);   // street A beyond its road block (apron x −77…−70)
			StreetPaint(paint, -190f, -140f, 44f, 68f, 0f);   // the open road beyond the exit block
			StreetPaint(paint, -36f, -10f, 44f, 68f, 0f);     // street B behind its army line
			StreetPaint(paint, 1f, 26f, -12f, 12f, 0f);       // east of the start
		}
	}
}
