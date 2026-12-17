using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Мейн-стрит" (Level_09_MainStreet) — Tools ▸ Crowds ▸ Levels ▸ Build Main Street Level. A small American
	/// downtown of two- and three-storey brick blocks (refs Assets/REFs/Buildings/Building*.jpg, buildings2.png, building_windows*):
	/// a maze of back alleys behind the shops, ending at a big crossroads where the National Guard closed every road with
	/// NBC barricades. Runs toward −X (up the screen):
	///   S1 Back alley       x[−30,0]     z[−4,4]    — start; fire escapes, dumpsters, a fenced yard; wave 1 from back doors.
	///   S2 Alley maze       x[−62,−30]   z[−26,22]  — a ring of alleys around a block, chain-link fences make dead-end
	///                                                pockets (a dumpster with loot in each); wave 2.
	///   S3 Service alley    x[−118,−62]  z[−26,−18] — a long narrow run to the crossroads; wave 3.
	///   S4 Crossroads       Main St x[−150,−96] z[−10,10] × Elm St x[−138,−118] z[−40,40] — storefronts with signs,
	///                                                abandoned cars, traffic lights; four road ends closed by sheriff cruisers,
	///                                                hazmat trucks and jersey barriers — zombies climb through the gaps
	///                                                (MobOnly aprons behind them) and walk out of shop doors; two big waves.
	///   Exit                after the battle the Guard opens a gate in the west road block: out along Main St (open road).
	/// Ground paint layers (≥ 1 cm apart, else they flicker where they overlap): see the Ly* constants.
	/// Camera rule (camera looks −X −Z at 47°): a building with a playable area on its −X / −Z side hides that area,
	/// so those are one storey; two/three storeys only where the play area lies on the building's +X / +Z side.
	/// Buildings: textured brick (Brick_Red / Brick_Painted tints, world UVs), storefront glass, awnings, painted signboards
	/// (Town_Signs atlas), upper-floor windows (some lit), cornices, fire escapes, rooftop AC units / tanks; each one baked
	/// into one mesh; solid = carving obstacles + bullet blockers around the mob-door vestibules (VenueKit.MobDoor).
	/// Chain-link fences reuse the hockey goal-net texture (cut-out, bullets go through). Reinforced dumpsters
	/// (DumpsterBuilder) hold valuable loot. Safe to re-run. See Docs/MainStreetLevelFeature.md.
	/// </summary>
	public static partial class TownLevelBuilder
	{
		private const string Log = "[TownLevelBuilder]";
		internal const string Name = "Level_09_MainStreet";
		internal const string PrefabPath = LevelFolder + "/" + Name + ".prefab";
		private const string AssetName = "Level_MainStreet";
		internal const string DisplayName = "Мейн-стрит";
		internal const string ChainGatePath = PropFolder + "/ChainLinkGate.prefab";
		private const string VehicleFolder = "Assets/_Prefabs/Vehicles";
		private const string SuburbFolder = "Assets/_Prefabs/Suburb";
		private const string PalletPath = "Assets/_Prefabs/Breakables/PalletBoxes.prefab";
		private const string MarkerArrowPath = PropFolder + "/TutorialArrow_Marker.prefab";

		// Storeys: ground floor, upper floors, parapet. Mob doors: width / depth of the dark vestibule.
		private const float GroundH = 4.2f, StoreyH = 3.4f, Parapet = 0.6f;
		private const float DoorW = 3f, DoorDepth = 3.6f;
		private const float DoorLowH = 2.2f;   // ordinary mob doors (no fatmen spawn there; agent height is 2 m)
		private const float DoorTallH = 3.6f;  // the few fatman doors (VenueKit.MobPassageMinHeight), no signs over them
		private const float DoorFrameHalf = DoorW * 0.5f + 0.3f;   // VenueKit.MobDoor jambs reach 0.3 m past the opening
		private const float TallLintelTop = DoorTallH + 0.3f;       // VenueKit.MobDoor lintel spans height … height + 0.3
		private const float GateW = 8f, FenceH = 2.6f;
		private const float BarrierGap = 2.6f, ApronDepth = 7f;
		// Ground paint heights above the floor.
		private const float LyDirt = 0.01f, LyLine = 0.03f, LyGrass = 0.06f,
			LySewer = 0.07f, LySidewalk = 0.08f, LyCurb = 0.09f;

		// Zones / gates.
		private const string Z1 = "ms_s1", Z2 = "ms_s2", Z3 = "ms_s3", Z4 = "ms_s4", ZExit = "ms_exit";
		private const string G1 = "ms_g1", G2 = "ms_g2", G3 = "ms_g3", GX = "ms_gx";

		private static Rect R(float x0, float x1, float z0, float z1) => new(x0, z0, x1 - x0, z1 - z0);

		// Walkable floor (rects must not overlap: coplanar quads would z-fight).
		private static readonly Rect S1 = R(-30f, 0f, -4f, 4f);
		private static readonly Rect Yard = R(-22f, -12f, 4f, 12f);
		private static readonly Rect S2 = R(-62f, -30f, -26f, 22f);
		private static readonly Rect S3 = R(-118f, -62f, -26f, -18f);
		private static readonly Rect MainSt = R(-150f, -96f, -10f, 10f);
		private static readonly Rect ElmN = R(-138f, -118f, 10f, 40f);
		private static readonly Rect ElmS = R(-138f, -118f, -40f, -10f);
		private static readonly Rect Lot = R(-150f, -138f, -40f, -10f);
		// Exit: the gate in the outer jersey line of the west road block (BarW) and the open road beyond it.
		private static readonly Vector2 ExitGate = new(-150f - ApronDepth - 0.35f, 0f);
		private static readonly Rect WestRd = R(-186f, -156.95f, -10f, 10f); // overlaps the apron edge (it sits 2 cm higher)

		// ================================================================== waves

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

		// "Tick" (Docs/TickMobFeature.md) crawls out of the doors in every wave; more of them wait on the walls (Perch).
		private static readonly Wave W1 = new(DifficultyLevel.level1, ("Slow", 10, 2.4f), ("SlowRotten", 4, 3.2f), ("Fast", 8, 3.4f),
			("Tick", 2, 7f));
		private static readonly Wave W2 = new(DifficultyLevel.level3, ("Fast", 22, 1.8f), ("Slow", 14, 2.4f), ("Fatman", 3, 7f),
			("GunnerBare", 2, 9f), ("Tick", 3, 7f));
		private static readonly Wave W3 = new(DifficultyLevel.level5, ("Fast", 18, 1.6f), ("SlowRotten", 8, 2.6f),
			("SlowStrong", 4, 5f), ("Fatman", 2, 8f), ("Tick", 3, 6f));
		private static readonly Wave W4 = new(DifficultyLevel.level7, ("Fast", 40, 1.5f), ("Slow", 24, 2.2f), ("SlowStrong", 10, 3.5f),
			("Fatman", 5, 6f), ("GunnerBare", 4, 8f), ("FastToxic", 6, 6f), ("Tick", 4, 6f));
		private static readonly Wave W5 = new(DifficultyLevel.level8, ("Fast", 46, 1.4f), ("SlowStrong", 14, 3f), ("Fatman", 4, 7f),
			("FatmanStrong", 4, 9f), ("GunnerMob", 5, 7f), ("Grenadier", 3, 10f), ("ToxicHelmet", 6, 6f), ("Tick", 4, 6f));

		private static Material _asphalt, _sidewalk, _curb, _lineYellow, _lineWhite, _sewer, _dirt, _grass;
		private static Material _brickRed, _brickCream, _brickSage, _brickSlate, _brickTan, _stucco, _trimStone, _trimDark, _roofTar;
		private static Material _glassShop, _glassWin, _glassLit, _frameWhite, _frameDark, _frameGreen, _doorMetal, _shutter;
		private static Material _awnRed, _awnGreen, _awnBlue, _awnCream, _signBack, _signs, _iron, _utility, _galv, _tankWood;
		private static Material _doorsAtlas, _windowsAtlas, _stencils;
		private const float StencilRow = 0.25f; // Town_Stencils: 4 rows
		private const string StencilsTexture = "Assets/Textures/Town_Stencils.png";
		// Town_Doors / Town_Windows cells (ArtSource/make_level_textures.py DOORS / WINDOWS): width / height of each photo.
		private static readonly float[] DoorAspects = { 0.542f, 0.459f, 0.652f, 0.525f };
		private static readonly float[] WindowAspects = { 0.753f, 0.503f, 0.527f, 0.743f, 0.510f };
		private const int WinShutters = 0, WinSashA = 1, WinSashB = 2, WinBoarded = 3, WinCasement = 4;
		internal static Material _chainLink, _postMetal;
		private static Material _corrugated, _jersey, _sandbag, _signalBody, _lampRed, _lampAmber, _lampGreen;

		[MenuItem("Tools/Crowds/Levels/Build Main Street Level")]
		public static void Build()
		{
			Init();
			EnsureFolder(PropFolder);
			CreateTownMaterials();
			DumpsterBuilder.Build();
			var gate = BuildChainGatePrefab();
			var config = BuildConfig();
			var prefab = BuildLevel(config, gate);
			Definition(prefab, AssetName, DisplayName);
			AssetDatabase.SaveAssets();
			LevelRenderOptimizer.Optimize(PrefabPath); // shadows off on flat/tiny, static merge, minimap
			FootstepSurfaceBaker.Bake(PrefabPath); // asphalt / concrete / dirt
			TireTracks.Apply(PrefabPath);
			TruckCargo.Apply(PrefabPath);
			CampaignSetup.Apply();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {PrefabPath}");
		}

		// ================================================================== config

		private static LevelConfig BuildConfig()
		{
			var cleared = MobsCleared();
			SmartConditionWrapper InZone(string zone) =>
				Condition<PlayerInZoneConditionWrapper>($"PlayerInZone_MS_{zone.Substring(3)}", "_zoneId", zone);

			var stages = new List<DifficultyStage>
			{
				QuotaOf(W1, 3f, 0.5f, cleared, "Задворки Мейн-стрит: мертвецы лезут из задних дверей — отбейтесь"),
				Step(DifficultyLevel.level2, 0f, new[] { InZone(Z2) }, "Сетчатые ворота открыты. Переулки петляют — ищите проход на юго-запад"),
				QuotaOf(W2, 4f, 0.35f, cleared, "Лабиринт подворотен. Мусорные контейнеры очень прочные, но внутри — ценное"),
				Step(DifficultyLevel.level4, 0f, new[] { InZone(Z3) }, "Проход к перекрёстку открыт"),
				QuotaOf(W3, 4f, 0.3f, cleared, "Узкий служебный проезд — не дайте себя зажать"),
				Step(DifficultyLevel.level6, 0f, new[] { InZone(Z4) }, "Перекрёсток. Военные перекрыли улицы — но мертвецы лезут через заслоны"),
				QuotaOf(W4, 6f, 0.25f, cleared, "Большая битва на перекрёстке — волна 1/2"),
				QuotaOf(W5, 10f, 0.4f, cleared, "Последняя волна! Припасы в центре перекрёстка"),
				Step(DifficultyLevel.boss, 0f, new[] { InZone(ZExit) }, "Перекрёсток зачищен! Военные открыли проезд на западе — уходите по Мейн-стрит"),
				VenueKit.Finish(),
			};
			var config = Config($"{ConfigFolder}/{AssetName}.asset", stages, new Vector2(4f, 48f),
				new[] { "Pistol", "SMG", "Shotgun", "AR", "Revolver" }, System.Array.Empty<string>());
			// Blood pools would merge in the narrow alleys and raise blood blobs behind the player (old platforms).
			SetField(config, "_allowBloodPools", false);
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

		// Spawn list for a section: every id of its waves with one preset per wave (every quota id stays spawnable).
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

		private static GameObject BuildLevel(LevelConfig config, GameObject gate)
		{
			_spawnCounter = 0;
			ResetDoorChecks();
			_meshPrefix = Name;
			var l = Begin(Name, S1, _asphalt);
			l.Sector.GetComponentInChildren<MeshFilter>().sharedMesh =
				BuildFloorMesh(new[] { S1, Yard, S2, S3, MainSt, ElmN, ElmS, Lot, WestRd }, $"{MeshFolder}/{Name}_Floor.asset");

			var paint = new GroundPainter();
			var buildings = Child(l.Root.transform, "Buildings");
			var decor = new GameObject("Decor_Temp").transform;
			var m1 = MobsFor(W1);
			var m2 = MobsFor(W2);
			var m3 = MobsFor(W3);
			var m4 = MobsFor(W4, W5);

			// Fences first: their ends are kept clear of facade decor (no fake door / window behind a fence post).
			_fenceEnds.Clear();
			BuildFences(l, decor);
			BuildBlocks(l, buildings, m1, m2, m3, m4);
			BuildBackdrop(l, buildings);
			BuildGates(l, gate);
			Barricade(l, decor, new Vector2(-138f, 40f), new Vector2(-118f, 40f), Vector2.up, "BarN", m4, 0f, "Sheriff_Cruiser_Lights", "Truck_Hazmat", "Sheriff_Cruiser");
			Barricade(l, decor, new Vector2(-118f, -40f), new Vector2(-138f, -40f), Vector2.down, "BarS", m4, 0f, "Truck_Hazmat", "Sheriff_Cruiser_Lights", "Truck_Hazmat");
			Barricade(l, decor, new Vector2(-150f, 10f), new Vector2(-150f, -10f), Vector2.left, "BarW", m4, GateW * 0.5f + 0.2f,
				"Sheriff_Cruiser", "Truck_Hazmat", "Sheriff_Cruiser_Lights"); // exit gate in the middle of its outer line
			Barricade(l, decor, new Vector2(-96f, -10f), new Vector2(-96f, 10f), Vector2.right, "BarE", m4, 0f, "Truck_Hazmat", "Sheriff_Cruiser", "Truck_Hazmat");
			StreetDressing(l, decor, paint);
			AlleyDressing(l, decor, paint);
			BuildMission(l);
			BuildGround(l, paint);

			Combine(decor.gameObject, l.Root.transform, $"{Name}_Decor", castShadows: true);
			paint.Build(l.Root.transform, $"{Name}_Paint");
			return VenueKit.Finish(l, config, new Vector3(-3f, FloorY, 0f), -90f, PrefabPath);
		}

		// ================================================================== buildings

		private enum Side { PX, NX, PZ, NZ }

		private sealed class Face
		{
			public Side Side;
			public bool Shop;            // storefront ground floor (glass, awnings, signboard)
			public int Sign = -1;        // Town_Signs index over the storefront / garage
			public Material Awning;
			public float FireEscape = -1f; // 0..1 along the face, < 0 = none
			public bool Garage;          // a corrugated roll-up door on a back face
		}

		private sealed class Door
		{
			public Side Side;
			public float At;             // world coordinate along the face (z for X faces, x for Z faces)
			public string Area;
			public MobEntry[] Mobs;
			public bool Tall;            // fatman door: 3.6 m clear; low doors get the list without fatmen
			public float Height => Tall ? DoorTallH : DoorLowH;
		}

		private sealed class Bld
		{
			public string Name;
			public Rect R;
			public int Floors = 2;
			public Material Wall, Trim;
			public readonly List<Face> Faces = new();
			public readonly List<Door> Doors = new();
			public readonly List<(Side side, float at, float height, DifficultyLevel[] stages)> Perches = new();
			public readonly List<(Side side, int index, float at, float y, float width)> Stencils = new();
			public bool Solid = true;
			public int Seed;

			// Painted stencil ad (Town_Stencils row) on a blank brick face: world coordinate along the face, centre height
			// above the floor, width (height = width / 4).
			public Bld Stencil(Side s, int index, float at, float y, float width)
			{
				Stencils.Add((s, index, at, y, width));
				return this;
			}

			public Bld Shop(Side s, int sign, Material awning)
			{
				Faces.Add(new Face { Side = s, Shop = true, Sign = sign, Awning = awning });
				return this;
			}

			public Bld Back(Side s, float fireEscape = -1f, bool garage = false, int sign = -1)
			{
				Faces.Add(new Face { Side = s, FireEscape = fireEscape, Garage = garage, Sign = sign });
				return this;
			}

			// Tick ambush point on a camera-facing wall (TickPerch): world coordinate along the face, height above the floor.
			public Bld Perch(Side s, float at, float height, params DifficultyLevel[] stages)
			{
				Perches.Add((s, at, height, stages));
				return this;
			}

			public Bld MobDoor(Side s, float at, string area, MobEntry[] mobs, bool tall = false)
			{
				Doors.Add(new Door { Side = s, At = at, Area = area, Mobs = tall ? mobs : NoFatmen(mobs), Tall = tall });
				return this;
			}
		}

		private static int _bldSeed;

		// Prefix of the baked building meshes (MeshFolder): the level being built (Main Street or Curfew share Building()).
		private static string _meshPrefix = Name;

		private static bool IsFatman(string id) => id.StartsWith("Fatman");

		// Spawn list for a low door: fatmen (≈ 3.5 m tall) only come out of the tall doors and the open barricade gaps.
		private static MobEntry[] NoFatmen(MobEntry[] mobs)
		{
			var list = new List<MobEntry>();
			foreach (var m in mobs)
				if (!IsFatman(m.Id))
					list.Add(m);
			return list.ToArray();
		}

		private static Bld B(string name, Rect r, int floors, Material wall, Material trim = null) =>
			new() { Name = name, R = r, Floors = floors, Wall = wall, Trim = trim ?? _trimStone, Seed = ++_bldSeed * 7919 };

		private static void BuildBlocks(Level l, Transform parent, MobEntry[] m1, MobEntry[] m2, MobEntry[] m3, MobEntry[] m4)
		{
			_bldSeed = 0;
			var list = new List<Bld>
			{
				// --- S1: back alley. South row shows its backs (fire escapes, back doors, a garage) to the alley.
				B("S1S_Warehouse", R(-30f, -20f, -26f, -4f), 1, _brickRed).Back(Side.PZ, 0.25f).MobDoor(Side.PZ, -26.5f, "S1", m1)
					.Perch(Side.PZ, -20.9f, 3f, DifficultyLevel.level1),
				B("S1S_Garage", R(-20f, -9f, -26f, -4f), 2, _brickCream, _trimDark).Back(Side.PZ, garage: true, sign: 7)
					.MobDoor(Side.PZ, -17.8f, "S1", m1), // ≥ 1.8 m off the shared wall with the warehouse (x −20)
				B("S1S_Corner", R(-9f, 0f, -26f, -4f), 2, _brickSlate).Back(Side.PZ, 0.55f).MobDoor(Side.PZ, -4f, "S1", m1)
					.Stencil(Side.PX, 0, -8.7f, 4.9f, 9f), // MAPLE GARAGES on the blank end wall facing the street, by the start
				B("S1N_West", R(-30f, -22f, 4f, 22f), 1, _brickSage).Back(Side.PX).MobDoor(Side.NZ, -26f, "S1", m1)
					.Perch(Side.PX, 8.5f, 3f, DifficultyLevel.level1),
				B("S1N_YardBack", R(-22f, -12f, 12f, 22f), 1, _stucco, _trimDark).Back(Side.NZ),
				B("S1N_East", R(-12f, 0f, 4f, 22f), 1, _brickRed).Back(Side.PX).MobDoor(Side.NZ, -5f, "S1", m1),

				// --- S2: the maze ring around the central block.
				B("S2C_South", R(-54f, -38f, -18f, -2f), 1, _brickRed).Back(Side.PX, 0.6f).MobDoor(Side.PX, -10f, "S2", m2, tall: true),
				B("S2C_North", R(-54f, -38f, -2f, 14f), 1, _brickTan, _trimDark).Back(Side.PX).Back(Side.PZ, 0.35f)
					.MobDoor(Side.PX, 7f, "S2", m2).MobDoor(Side.PZ, -50f, "S2", m2).Perch(Side.PZ, -39.8f, 3.1f, DifficultyLevel.level3),
				B("S2_NorthRow", R(-62f, -30f, 22f, 34f), 1, _brickSlate).MobDoor(Side.NZ, -40f, "S2", m2)
					.MobDoor(Side.NZ, -57f, "S2", m2),
				B("S2_SouthRow_E", R(-46f, -30f, -38f, -26f), 2, _brickCream).Back(Side.PZ, 0.4f).MobDoor(Side.PZ, -36f, "S2", m2)
					.Perch(Side.PZ, -43.5f, 3.2f, DifficultyLevel.level3),
				B("S2_SouthRow_W", R(-62f, -46f, -38f, -26f), 3, _brickRed).Back(Side.PZ, sign: 12).MobDoor(Side.PZ, -52f, "S2", m2),
				B("Mid_South", R(-89f, -62f, -18f, 2f), 1, _brickSage).Back(Side.PX, 0.3f)
					.MobDoor(Side.PX, -6f, "S2", m2).MobDoor(Side.NZ, -71f, "S3", m3).MobDoor(Side.NZ, -82f, "S3", m3, tall: true),
				B("Mid_North", R(-89f, -62f, 2f, 22f), 2, _brickRed).Back(Side.PX).MobDoor(Side.PX, 13f, "S2", m2, tall: true)
					.Perch(Side.PX, 5f, 3.2f, DifficultyLevel.level3),

				// --- S3: service alley south row (backs) + the crossroads' south-east block.
				B("SE1_East", R(-82f, -62f, -40f, -26f), 2, _brickRed).Back(Side.PZ, 0.5f).MobDoor(Side.PZ, -70f, "S3", m3, tall: true)
					.Perch(Side.PZ, -78f, 3.2f, DifficultyLevel.level5),
				B("SE1_Mid", R(-100f, -82f, -40f, -26f), 3, _brickCream, _trimDark).Back(Side.PZ, garage: true).MobDoor(Side.PZ, -94f, "S3", m3)
					.Perch(Side.PZ, -84.5f, 3.4f, DifficultyLevel.level5),
				B("SE1_West", R(-118f, -100f, -40f, -26f), 1, _brickSlate).Back(Side.PZ, 0.6f).MobDoor(Side.PZ, -112f, "S3", m3)
					.Perch(Side.PZ, -103.5f, 3f, DifficultyLevel.level5),

				// --- S4 crossroads: storefront blocks.
				B("SE2_Liquor", R(-118f, -104f, -18f, -10f), 1, _brickRed).Shop(Side.PZ, 6, _awnGreen)
					.MobDoor(Side.PZ, -114.5f, "S4", m4).MobDoor(Side.NZ, -109f, "S3", m3),
				B("SE2_Cinema", R(-104f, -89f, -18f, -10f), 1, _brickCream, _trimDark).Shop(Side.PZ, 8, _awnRed)
					.MobDoor(Side.PZ, -100.5f, "S4", m4),
				B("NW_Hardware", R(-150f, -138f, 10f, 24f), 1, _brickRed).Shop(Side.PX, 0, _awnGreen).MobDoor(Side.PX, 13.5f, "S4", m4),
				B("NW_Pharmacy", R(-150f, -138f, 24f, 40f), 3, _brickSlate).Shop(Side.PX, 1, _awnBlue).MobDoor(Side.PX, 36f, "S4", m4)
					.Perch(Side.PX, 27f, 5.2f, DifficultyLevel.level7).Perch(Side.PX, 31.5f, 6.4f, DifficultyLevel.level8),
				B("NE_Hotel", R(-118f, -89f, 10f, 24f), 1, _brickTan, _trimDark).MobDoor(Side.NX, 18f, "S4", m4),
				B("NE_Bar", R(-118f, -89f, 24f, 40f), 1, _brickRed).Back(Side.PZ, 0.4f).MobDoor(Side.NX, 33f, "S4", m4),
			};
			foreach (var b in list)
				Building(l, parent, b);
		}

		// Scenery beyond the playable area (no solids): rows along the closed roads and behind the maze.
		private static void BuildBackdrop(Level l, Transform parent)
		{
			var list = new List<Bld>
			{
				// West road beyond the barricade (top of the screen): shops facing the road.
				B("BG_W_S1", R(-176f, -158f, -30f, -10f), 2, _brickRed).Shop(Side.PZ, 2, _awnRed),
				B("BG_W_S2", R(-200f, -176f, -30f, -10f), 3, _brickCream, _trimDark).Shop(Side.PZ, 9, _awnCream),
				B("BG_W_N1", R(-176f, -158f, 10f, 30f), 2, _brickSage).Shop(Side.PX, 5, _awnBlue),
				B("BG_W_N2", R(-200f, -176f, 10f, 30f), 3, _brickRed).Back(Side.PX),
				// South road beyond the barricade (left of the screen): shops facing it.
				B("BG_S_W1", R(-160f, -138f, -66f, -48f), 2, _brickSlate).Shop(Side.PX, 4, _awnBlue),
				B("BG_S_W2", R(-160f, -138f, -88f, -66f), 2, _brickRed).Shop(Side.PX, 3, _awnCream),
				B("BG_S_E1", R(-118f, -96f, -66f, -44f), 2, _brickCream, _trimDark).Back(Side.PZ, 0.5f),
				B("BG_S_E2", R(-118f, -96f, -88f, -66f), 2, _brickTan).Back(Side.PX),
				B("BG_SW", R(-200f, -160f, -66f, -40f), 2, _brickRed).Back(Side.PZ),
				// Behind the maze and around the start.
				B("BG_S2_South", R(-62f, -30f, -52f, -38f), 2, _brickSlate).Stencil(Side.PX, 3, -46f, 5.2f, 8f),
				B("BG_SE1", R(-96f, -62f, -56f, -40f), 2, _brickRed),
				B("BG_S1_South", R(-30f, 6f, -40f, -26f), 2, _brickCream).Back(Side.PX),
				B("BG_NW_Back", R(-176f, -150f, 30f, 56f), 2, _brickRed),
				B("BG_N_E", R(-118f, -89f, 48f, 66f), 2, _brickSage).Back(Side.PZ).Stencil(Side.PX, 2, 57f, 5.4f, 9f),
				B("BG_N_W", R(-160f, -138f, 48f, 66f), 2, _brickRed).Shop(Side.PX, 14, _awnCream),
				B("BG_Mid_N", R(-89f, -62f, 22f, 40f), 2, _brickCream).Back(Side.PZ),
				B("BG_S1_N", R(-30f, 6f, 22f, 36f), 2, _brickTan).Back(Side.PZ).Stencil(Side.PX, 1, 29f, 5.4f, 9f),
			};
			foreach (var b in list)
			{
				b.Solid = false;
				Building(l, parent, b);
			}
		}

		// Face frame: origin (start of the face, ground), along a (reading direction for a viewer facing the face),
		// outward normal n, length.
		private static void Frame(Rect r, Side s, out Vector3 o, out Vector3 a, out Vector3 n, out float len)
		{
			switch (s)
			{
				case Side.PX: o = new Vector3(r.xMax, FloorY, r.yMin); a = Vector3.forward; n = Vector3.right; len = r.height; break;
				case Side.NX: o = new Vector3(r.xMin, FloorY, r.yMax); a = Vector3.back; n = Vector3.left; len = r.height; break;
				case Side.PZ: o = new Vector3(r.xMax, FloorY, r.yMax); a = Vector3.left; n = Vector3.forward; len = r.width; break;
				default: o = new Vector3(r.xMin, FloorY, r.yMin); a = Vector3.right; n = Vector3.back; len = r.width; break;
			}
		}

		private static float AlongOf(Rect r, Side s, float at) => s switch
		{
			Side.PX => at - r.yMin,
			Side.NX => r.yMax - at,
			Side.PZ => r.xMax - at,
			_ => at - r.xMin,
		};

		private static float Height(Bld b) => GroundH + (b.Floors - 1) * StoreyH + Parapet;

		private static void Building(Level l, Transform parent, Bld b)
		{
			var root = Child(parent, b.Name);
			var temp = new GameObject($"{b.Name}_Temp").transform;
			float H = Height(b), Hb = H - Parapet;
			var id = Quaternion.identity;

			// Door channels (vestibules cut into the ground floor) and per-face door spans (no facade dressing there).
			var holes = new List<Rect>();
			var holeTops = new List<float>();
			var doorSpans = new Dictionary<Side, List<(float, float)>>();
			foreach (var d in b.Doors)
			{
				Frame(b.R, d.Side, out var o, out var a, out var n, out _);
				float s = AlongOf(b.R, d.Side, d.At);
				float hw = DoorW * 0.5f + 0.35f;
				// The vestibule side walls (VenueKit.MobDoor: ±(DoorW/2 + 0.2)) must stay inside the building, or they poke
				// into the neighbour that shares the wall.
				float len = d.Side is Side.PX or Side.NX ? b.R.height : b.R.width;
				if (s - DoorW * 0.5f - 0.2f < 0f || s + DoorW * 0.5f + 0.2f > len)
					Debug.LogWarning($"[TownLevelBuilder] {b.Name}: mob door at {d.At} on {d.Side} sticks out past the building edge.");
				holes.Add(RectOf(o + a * (s - hw), o + a * (s + hw) - n * (DoorDepth + 0.3f)));
				holeTops.Add(d.Height + 0.3f); // VenueKit.MobDoor lintel top
				if (!doorSpans.TryGetValue(d.Side, out var spans))
					doorSpans[d.Side] = spans = new List<(float, float)>();
				spans.Add((s - hw - 0.2f, s + hw + 0.2f));
			}
			var blocks = Subtract(b.R, holes);

			// Body: ground floor around the channels, upper floors over the whole footprint.
			foreach (var r in blocks)
				Primitive(PrimitiveType.Cube, "Ground", temp, b.Wall, new Vector3(r.center.x, FloorY + GroundH * 0.5f, r.center.y), id,
					new Vector3(r.width, GroundH, r.height));
			// Wall over each door: the channel is cut through the whole ground floor, the opening only as high as the door.
			for (int i = 0; i < holes.Count; i++)
			{
				var r = holes[i];
				float y0 = holeTops[i];
				Primitive(PrimitiveType.Cube, "OverDoor", temp, b.Wall, new Vector3(r.center.x, FloorY + (y0 + GroundH) * 0.5f, r.center.y), id,
					new Vector3(r.width, GroundH - y0, r.height));
			}
			Primitive(PrimitiveType.Cube, "Upper", temp, b.Wall, new Vector3(b.R.center.x, FloorY + (GroundH + Hb) * 0.5f, b.R.center.y), id,
				new Vector3(b.R.width, Hb - GroundH, b.R.height));
			// Parapet + tar roof.
			const float pt = 0.3f;
			foreach (var (c, size) in new[]
			         {
				         (new Vector2(b.R.center.x, b.R.yMin + pt * 0.5f), new Vector2(b.R.width, pt)),
				         (new Vector2(b.R.center.x, b.R.yMax - pt * 0.5f), new Vector2(b.R.width, pt)),
				         (new Vector2(b.R.xMin + pt * 0.5f, b.R.center.y), new Vector2(pt, b.R.height - 2f * pt)),
				         (new Vector2(b.R.xMax - pt * 0.5f, b.R.center.y), new Vector2(pt, b.R.height - 2f * pt)),
			         })
				Primitive(PrimitiveType.Cube, "Parapet", temp, b.Wall, new Vector3(c.x, FloorY + Hb + Parapet * 0.5f, c.y), id,
					new Vector3(size.x, Parapet, size.y));
			Primitive(PrimitiveType.Cube, "Roof", temp, _roofTar, new Vector3(b.R.center.x, FloorY + Hb + 0.02f, b.R.center.y), id,
				new Vector3(b.R.width - 2f * pt, 0.04f, b.R.height - 2f * pt));
			RoofClutter(temp, b, Hb);

			foreach (var f in b.Faces)
				Facade(temp, b, f, doorSpans.TryGetValue(f.Side, out var sp) ? sp : new List<(float, float)>(), TallDoorSpans(b, f.Side));
			foreach (var st in b.Stencils)
			{
				Frame(b.R, st.side, out var o, out var a, out var n, out _);
				Quad(temp, "Stencil", _stencils, new Rect(0f, 1f - (st.index + 1) * StencilRow, 1f, StencilRow), o, a, n,
					AlongOf(b.R, st.side, st.at), st.y, 0.012f, st.width, st.width * 0.25f);
			}

			// Mob doors (dark vestibules + spawn points). Built under the root, not baked into the building mesh.
			foreach (var d in b.Doors)
			{
				Frame(b.R, d.Side, out var o, out var a, out var n, out _);
				float s = AlongOf(b.R, d.Side, d.At);
				// VenueKit.MobDoor takes the centre line of a WallThickness wall; here the facade is the outer face, so the
				// door goes half a wall in (otherwise its frame stood ~0.5 m proud of the facade).
				float half = WallThickness * 0.5f;
				var spawn = VenueKit.MobDoor(root, $"Door_{d.Area}_{root.childCount}", o + a * s - n * half, n, DoorW, DoorDepth - half,
					d.Height, _frameDark,
					fatmen: d.Tall);
				float top = (d.Tall ? Mathf.Max(d.Height, VenueKit.MobPassageMinHeight) : Mathf.Max(d.Height, 2.2f)) + 0.3f;
				_doorChecks.Add(new DoorCheck
				{
					Name = $"{b.Name}/{d.Side}@{d.At:0.#}", Owner = root, Door = root.GetChild(root.childCount - 1),
					Centre = o + a * s, Along = a, Out = n, Top = top,
				});
				foreach (var p in b.Perches)
					if (p.side == d.Side && Mathf.Abs(p.at - d.At) < DoorFrameHalf + 0.6f && p.height < top + 1f)
						Debug.LogWarning($"{Log} {b.Name}: tick perch at {p.at} sits in the frame of the mob door at {d.At} ({d.Side}).");
				if (b.Solid)
					Spawn(l.Spawns, d.Area, spawn, d.Mobs);
			}

			// Tick ambush points on the facade (TickSystem spawns a tick there when the listed stage starts).
			if (b.Solid)
				for (int i = 0; i < b.Perches.Count; i++)
				{
					var p = b.Perches[i];
					Frame(b.R, p.side, out var o, out var a, out var n, out _);
					float s = AlongOf(b.R, p.side, p.at);
					var go = new GameObject($"TickPerch_{i}");
					go.transform.SetParent(root, false);
					go.transform.SetPositionAndRotation(o + a * s + n * 0.02f + Vector3.up * p.height, Quaternion.LookRotation(n));
					var perch = go.AddComponent<TickPerch>();
					SetField(perch, "_stages", p.stages);
				}

			Combine(temp.gameObject, root, $"{_meshPrefix}_{b.Name}", castShadows: true);
			_builtBlds.Add((b, root));

			if (!b.Solid)
				return;
			// Solid: carving + bullet-blocking boxes around the door channels.
			var solids = Child(root, "Solid");
			int k = 0;
			foreach (var r in blocks)
				VenueKit.Solid(Child(solids, $"Box_{++k}").gameObject, new Vector3(r.center.x, FloorY + H * 0.5f, r.center.y),
					new Vector3(r.width, H, r.height), blocksBullets: true);
		}

		// ================================================================== mob door clearance check

		private struct DoorCheck
		{
			public string Name;
			public Transform Owner, Door;
			public Vector3 Centre, Along, Out; // door centre on the facade (floor level), along the face, outward
			public float Top;
		}

		private static readonly List<DoorCheck> _doorChecks = new();
		private static readonly List<(Bld b, Transform root)> _builtBlds = new();

		private static void ResetDoorChecks()
		{
			_doorChecks.Clear();
			_builtBlds.Clear();
		}

		/// <summary>
		/// Warns about anything that intrudes into a mob door: its frame (≈ 3.6 m wide, ~0.2 m proud of the wall, up to the
		/// lintel top) and <paramref name="front"/> metres of walkway in front of it — other buildings' footprints, props,
		/// barriers, walls, gates, vehicles, other doors' frames. Run before the decor is merged (per-primitive bounds;
		/// rotated props are tested by their axis-aligned bounds, so a near miss may be reported too).
		/// Returns the number of doors with findings.
		/// </summary>
		private static int CheckDoorClearance(float front, params Transform[] roots)
		{
			int issues = 0;
			float halfW = DoorFrameHalf + 0.1f;
			var renderers = new List<Renderer>();
			foreach (var root in roots)
				if (root != null)
					renderers.AddRange(root.GetComponentsInChildren<Renderer>(true));
			var corners = new Vector3[8];
			foreach (var door in _doorChecks)
			{
				var hits = new List<string>();
				// Other buildings: footprint against the door box (plan view).
				foreach (var (b, broot) in _builtBlds)
				{
					if (broot == door.Owner)
						continue;
					var r = b.R;
					var box = new Bounds(new Vector3(r.center.x, FloorY + 2f, r.center.y), new Vector3(r.width, 4f, r.height));
					if (Overlaps(door, halfW, front, box, corners))
						hits.Add($"building {b.Name}");
				}
				foreach (var rend in renderers)
				{
					if (rend == null || rend.transform.IsChildOf(door.Door))
						continue;
					// Building meshes are covered by the footprint test; from there only other doors' frames count.
					var buildingRoot = OwnerBuilding(rend.transform);
					if (buildingRoot != null && (buildingRoot == door.Owner || !InDoor(rend.transform, buildingRoot)))
						continue;
					var bounds = rend.bounds;
					if (bounds.size == Vector3.zero || bounds.max.y < FloorY + 0.15f)
						continue;
					if (Overlaps(door, halfW, front, bounds, corners))
						hits.Add(PathOf(rend.transform));
				}
				if (hits.Count == 0)
					continue;
				issues++;
				Debug.LogWarning($"{Log} Door clearance: {door.Name} ← {string.Join(", ", hits.GetRange(0, Mathf.Min(6, hits.Count)))}" +
				                 (hits.Count > 6 ? $" (+{hits.Count - 6})" : string.Empty));
			}
			Debug.Log($"{Log} Door clearance: {_doorChecks.Count} doors against {_builtBlds.Count} buildings and {renderers.Count} renderers.");
			return issues;
		}

		private static Transform OwnerBuilding(Transform t)
		{
			foreach (var (_, root) in _builtBlds)
				if (t.IsChildOf(root))
					return root;
			return null;
		}

		private static bool InDoor(Transform t, Transform stop)
		{
			for (var x = t; x != null && x != stop; x = x.parent)
				if (x.name.StartsWith("Door_"))
					return true;
			return false;
		}

		private static string PathOf(Transform t) => t.parent != null ? $"{t.parent.name}/{t.name}" : t.name;

		// Bounds → door-local extents (along, up, out) from its 8 corners; overlap with the frame + walkway box.
		private static bool Overlaps(in DoorCheck door, float halfW, float front, Bounds bounds, Vector3[] corners)
		{
			var mn = bounds.min;
			var mx = bounds.max;
			int k = 0;
			for (int i = 0; i < 2; i++)
			for (int j = 0; j < 2; j++)
			for (int l = 0; l < 2; l++)
				corners[k++] = new Vector3(i == 0 ? mn.x : mx.x, j == 0 ? mn.y : mx.y, l == 0 ? mn.z : mx.z);
			float a0 = float.MaxValue, a1 = float.MinValue, o0 = float.MaxValue, o1 = float.MinValue;
			foreach (var c in corners)
			{
				var d = c - door.Centre;
				float along = Vector3.Dot(d, door.Along), outward = Vector3.Dot(d, door.Out);
				a0 = Mathf.Min(a0, along); a1 = Mathf.Max(a1, along);
				o0 = Mathf.Min(o0, outward); o1 = Mathf.Max(o1, outward);
			}
			float y0 = mn.y - FloorY, y1 = mx.y - FloorY;
			return a1 > -halfW && a0 < halfW && o1 > 0.05f && o0 < front && y1 > 0.15f && y0 < door.Top;
		}

		private static Rect RectOf(Vector3 p, Vector3 q) =>
			Rect.MinMaxRect(Mathf.Min(p.x, q.x), Mathf.Min(p.z, q.z), Mathf.Max(p.x, q.x), Mathf.Max(p.z, q.z));

		// r minus the holes as a few axis-aligned rects (grid of hole edges, row strips merged vertically).
		private static List<Rect> Subtract(Rect r, List<Rect> holes)
		{
			var xs = new SortedSet<float> { r.xMin, r.xMax };
			var zs = new SortedSet<float> { r.yMin, r.yMax };
			var clipped = new List<Rect>();
			foreach (var h in holes)
			{
				var c = Rect.MinMaxRect(Mathf.Max(h.xMin, r.xMin), Mathf.Max(h.yMin, r.yMin), Mathf.Min(h.xMax, r.xMax), Mathf.Min(h.yMax, r.yMax));
				if (c.width <= 0.01f || c.height <= 0.01f)
					continue;
				clipped.Add(c);
				xs.Add(c.xMin); xs.Add(c.xMax); zs.Add(c.yMin); zs.Add(c.yMax);
			}
			var X = new List<float>(xs);
			var Z = new List<float>(zs);
			var result = new List<Rect>();
			var open = new Dictionary<(float, float), Rect>(); // strips growing along z
			for (int j = 0; j + 1 < Z.Count; j++)
			{
				var row = new List<(float, float)>();
				float start = float.NaN;
				for (int i = 0; i + 1 < X.Count; i++)
				{
					var centre = new Vector2((X[i] + X[i + 1]) * 0.5f, (Z[j] + Z[j + 1]) * 0.5f);
					bool free = true;
					foreach (var c in clipped)
						free &= !c.Contains(centre);
					if (free && float.IsNaN(start)) start = X[i];
					if (!free && !float.IsNaN(start)) { row.Add((start, X[i])); start = float.NaN; }
				}
				if (!float.IsNaN(start))
					row.Add((start, X[X.Count - 1]));
				var next = new Dictionary<(float, float), Rect>();
				foreach (var span in row)
					next[span] = open.TryGetValue(span, out var prev)
						? Rect.MinMaxRect(span.Item1, prev.yMin, span.Item2, Z[j + 1])
						: Rect.MinMaxRect(span.Item1, Z[j], span.Item2, Z[j + 1]);
				foreach (var kv in open)
					if (!next.ContainsKey(kv.Key))
						result.Add(kv.Value);
				open = next;
			}
			result.AddRange(open.Values);
			return result;
		}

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

		private static bool InSpans(List<(float, float)> spans, float s0, float s1)
		{
			foreach (var (a, b) in spans)
				if (s1 > a && s0 < b)
					return true;
			return false;
		}

		// Box on a face: centre at s along, y above the floor, d out from the wall; size = (along, height, depth).
		private static void FBox(Transform t, Material m, Vector3 o, Vector3 a, Vector3 n, float s, float y, float d, Vector3 size,
			float pitch = 0f)
		{
			Primitive(PrimitiveType.Cube, m != null ? m.name : "Box", t, m, o + a * s + n * d + Vector3.up * y,
				Quaternion.LookRotation(n) * Quaternion.Euler(pitch, 0f, 0f), new Vector3(size.x, size.y, size.z));
		}

		// Ends of the fences / sheet walls of the level being built (BuildFences, before the buildings).
		private static readonly List<Vector2> _fenceEnds = new();
		private const float FenceClear = 1.0f; // half-width kept free of facade decor around a fence that meets the wall, m

		/// <summary>
		/// <paramref name="doors"/> plus a span around every fence end that touches this face: the decor that avoids mob
		/// doors (fake doors, windows, meters, signs, pipes, garages, shop bays) avoids the fence junctions too.
		/// </summary>
		private static List<(float, float)> WithFenceEnds(List<(float, float)> doors, Vector3 o, Vector3 a, Vector3 n, float len)
		{
			List<(float, float)> result = null;
			foreach (var p in _fenceEnds)
			{
				var d = new Vector3(p.x - o.x, 0f, p.y - o.z);
				float along = Vector3.Dot(d, a);
				float off = Vector3.Dot(d, n);
				if (along < -FenceClear || along > len + FenceClear || off < -0.3f || off > 0.8f)
					continue;
				result ??= new List<(float, float)>(doors);
				result.Add((along - FenceClear, along + FenceClear));
			}
			return result ?? doors;
		}

		// Spans (along the face) of the tall doors' frames: their lintel tops out at ≈ 3.9 m, right where a one-storey
		// building's cornice runs — the bands are cut there (DoorFrameHalf + a margin on each side).
		private static List<(float, float)> TallDoorSpans(Bld b, Side side)
		{
			var spans = new List<(float, float)>();
			foreach (var d in b.Doors)
				if (d.Tall && d.Side == side)
				{
					float s = AlongOf(b.R, side, d.At);
					spans.Add((s - DoorFrameHalf - 0.15f, s + DoorFrameHalf + 0.15f));
				}
			return spans;
		}

		// Band along a face (FBox) split around the spans it would cross (bottom below a tall lintel's top).
		private static void Band(Transform t, Material m, Vector3 o, Vector3 a, Vector3 n, float len, float y, float d, float h,
			float depth, List<(float, float)> cuts)
		{
			float bottom = y - h * 0.5f;
			var pieces = new List<(float, float)> { (0.01f, len - 0.01f) };
			if (cuts != null && bottom < TallLintelTop + 0.05f)
				foreach (var (c0, c1) in cuts)
				{
					var next = new List<(float, float)>();
					foreach (var (p0, p1) in pieces)
					{
						if (c1 <= p0 || c0 >= p1) { next.Add((p0, p1)); continue; }
						if (c0 > p0 + 0.05f) next.Add((p0, c0));
						if (c1 < p1 - 0.05f) next.Add((c1, p1));
					}
					pieces = next;
				}
			foreach (var (p0, p1) in pieces)
				FBox(t, m, o, a, n, (p0 + p1) * 0.5f, y, d, new Vector3(p1 - p0, h, depth));
		}

		private static void Facade(Transform t, Bld b, Face f, List<(float, float)> doors, List<(float, float)> tallDoors)
		{
			Frame(b.R, f.Side, out var o, out var a, out var n, out float len);
			doors = WithFenceEnds(doors, o, a, n, len);
			float Hb = Height(b) - Parapet;
			int seed = b.Seed + (int)f.Side * 31;
			var tape = new WarningKit.Batch(); // barrier tape over shop windows / doors (WarningKit atlas)

			// Cornice + a string course over the ground floor.
			// No overhang past the face ends: the bands of neighbouring buildings / of the other face at a corner were
			// coplanar there (z-fighting).
			// A tall mob door's lintel would run through a one-storey building's cornice: the bands are cut over it.
			Band(t, b.Trim, o, a, n, len, Hb - 0.2f, 0.12f, 0.45f, 0.3f, tallDoors);
			Band(t, b.Trim, o, a, n, len, GroundH - 0.1f, 0.06f, 0.25f, 0.16f, tallDoors);

			// Upper floors: framed sash windows with sills and lintels; a few lit.
			int count = Mathf.Max(1, Mathf.FloorToInt((len - 1.4f) / 2.7f));
			float pitchW = (len - 1.4f) / count;
			for (int fl = 1; fl < b.Floors; fl++)
			{
				float yb = GroundH + (fl - 1) * StoreyH + 0.8f;
				for (int i = 0; i < count; i++)
				{
					float s = 0.7f + pitchW * (i + 0.5f);
					float h = Hash(seed + fl, i);
					bool lit = h < 0.14f;
					if (lit)
					{
						// Lit: the old emissive glass in a painted frame (a photo can't glow).
						var frame = f.Shop || (seed & 1) == 0 ? _frameWhite : _frameGreen;
						FBox(t, frame, o, a, n, s, yb + 0.95f, 0.02f, new Vector3(1.3f, 1.95f, 0.06f));
						FBox(t, _glassLit, o, a, n, s, yb + 0.95f, 0.04f, new Vector3(1.06f, 1.7f, 0.04f));
						FBox(t, frame, o, a, n, s, yb + 0.95f, 0.065f, new Vector3(1.06f, 0.07f, 0.02f)); // meeting rail
					}
					else
					{
						// Photo window (Town_Windows): one style per face (wooden sash / dark casement), a few
						// shuttered or boarded up.
						int cell = h < 0.24f ? WinBoarded : h < 0.34f ? WinShutters
							: (seed & 1) == 0 ? (Hash(seed, fl * 31 + i) < 0.5f ? WinSashA : WinSashB) : WinCasement;
						float wh = 1.95f;
						AtlasQuad(t, _windowsAtlas, o, a, n, s, yb + 0.95f, 0.03f, wh * WindowAspects[cell], wh, cell, WindowAspects.Length);
						// Storefront faces: some upper windows taped up too.
						if (f.Shop && cell != WinBoarded && Hash(seed + 7, fl * 17 + i) < 0.16f)
							WarningKit.TapeOver(tape, o + a * s + n * 0.045f + Vector3.up * (yb + 0.95f), a, n,
								wh * WindowAspects[cell] * 0.9f, wh * 0.85f, Hash(seed + 11, fl * 17 + i), seed * 13 + fl * 7 + i);
					}
					FBox(t, b.Trim, o, a, n, s, yb - 0.06f, 0.08f, new Vector3(1.5f, 0.12f, 0.18f));
					FBox(t, b.Trim, o, a, n, s, yb + 2.02f, 0.05f, new Vector3(1.5f, 0.22f, 0.12f));
				}
			}

			if (f.Shop)
				Storefront(t, b, f, o, a, n, len, doors, tape, seed);
			else
				BackFace(t, b, f, o, a, n, len, doors, seed);
			tape.Emit(t, "Tape");

			if (f.FireEscape >= 0f && b.Floors > 1)
			{
				// The landings end on the piers between the windows (a fixed 4.4 m landing at any spot ran its side rails
				// into the window frames): two windows wide centred on the pier between them, or one window wide when the
				// windows stand far apart. Windows are centred at 0.7 + pitchW·(i + ½), piers at 0.7 + pitchW·i.
				float want = Mathf.Clamp(len * f.FireEscape, 2.6f, len - 2.6f);
				float centre, width;
				if (count >= 2 && pitchW * 2f <= 6.2f)
				{
					int j = Mathf.Clamp(Mathf.RoundToInt((want - 0.7f) / pitchW), 1, count - 1);
					centre = 0.7f + pitchW * j;
					width = pitchW * 2f;
				}
				else
				{
					int j = Mathf.Clamp(Mathf.FloorToInt((want - 0.7f) / pitchW), 0, count - 1);
					centre = 0.7f + pitchW * (j + 0.5f);
					width = Mathf.Min(pitchW, 4.4f);
				}
				FireEscape(t, b, o, a, n, centre, width, doors);
			}
		}

		private static void Storefront(Transform t, Bld b, Face f, Vector3 o, Vector3 a, Vector3 n, float len, List<(float, float)> doors,
			WarningKit.Batch tape, int seed)
		{
			// Bays between the building edges and the mob doors.
			var cuts = new List<(float, float)>(doors);
			cuts.Sort((p, q) => p.Item1.CompareTo(q.Item1));
			var bays = new List<(float, float)>();
			float cursor = 0.6f;
			foreach (var (c0, c1) in cuts)
			{
				if (c0 - cursor > 2.5f)
					bays.Add((cursor, c0));
				cursor = Mathf.Max(cursor, c1);
			}
			if (len - 0.6f - cursor > 2.5f)
				bays.Add((cursor, len - 0.6f));

			foreach (var (s0, s1) in bays)
			{
				float w = s1 - s0, c = (s0 + s1) * 0.5f;
				// Shop door in wide bays, the rest glass over a kickplate; dark frame, mullions every ~1.6 m.
				bool hasDoor = w > 5f;
				FBox(t, _frameDark, o, a, n, c, 1.7f, 0.03f, new Vector3(w, 3.1f, 0.08f));
				FBox(t, b.Trim, o, a, n, c, 0.28f, 0.08f, new Vector3(w, 0.56f, 0.12f));
				FBox(t, _glassShop, o, a, n, c, 1.82f, 0.08f, new Vector3(w - 0.2f, 2.5f, 0.04f));
				int mullions = Mathf.Max(1, Mathf.RoundToInt(w / 1.6f));
				for (int i = 1; i < mullions; i++)
					FBox(t, _frameDark, o, a, n, s0 + w * i / mullions, 1.82f, 0.11f, new Vector3(0.08f, 2.5f, 0.04f));
				if (hasDoor)
				{
					FBox(t, _frameDark, o, a, n, c, 1.25f, 0.12f, new Vector3(1.3f, 2.5f, 0.04f));
					FBox(t, _glassWin, o, a, n, c, 1.15f, 0.15f, new Vector3(1.0f, 2.2f, 0.03f));
				}
				if (f.Awning != null)
					FBox(t, f.Awning, o, a, n, c, 3.12f, 0.62f, new Vector3(w + 0.1f, 0.07f, 1.35f), 18f);
				// Barrier tape over about half of the bays: neat bands, a neat X or slapped on crooked (WarningKit.TapeOver);
				// in front of the mullions and the door glass. Door bays: sometimes only the door is taped (an X).
				int bay = Mathf.RoundToInt(c * 10f);
				float roll = Hash(seed + 3, bay);
				if (roll < 0.5f)
					WarningKit.TapeOver(tape, o + a * c + n * 0.175f + Vector3.up * 1.82f, a, n, w - 0.3f, 2.4f,
						Hash(seed + 5, bay), seed * 7 + bay);
				else if (hasDoor && roll < 0.75f)
					WarningKit.TapeOver(tape, o + a * c + n * 0.175f + Vector3.up * 1.15f, a, n, 1.0f, 2.1f,
						0.3f + 0.25f * Hash(seed + 9, bay), seed * 5 + bay);
			}
			// Signboard over the widest bay (never across a mob door: dark board + painted face from the atlas).
			(float b0, float b1) best = (0f, 0f);
			foreach (var bay in bays)
				if (bay.Item2 - bay.Item1 > best.b1 - best.b0)
					best = bay;
			if (f.Sign >= 0 && best.b1 - best.b0 > 3f)
			{
				float sw = Mathf.Min(best.b1 - best.b0 - 0.6f, 9.6f), c = (best.b0 + best.b1) * 0.5f;
				// Board proud of the cornice / string course (≤ 0.27 m out): on one-storey buildings they share its height.
				FBox(t, _signBack, o, a, n, c, 3.78f, 0.33f, new Vector3(sw + 0.2f, 0.82f, 0.12f));
				SignQuad(t, o, a, n, c, 3.78f, 0.40f, sw, sw / 4f > 0.72f ? 0.72f : sw / 4f, f.Sign);
			}
		}

		private static void BackFace(Transform t, Bld b, Face f, Vector3 o, Vector3 a, Vector3 n, float len, List<(float, float)> doors, int seed)
		{
			// High barred windows, a drain pipe, utility boxes; optional roll-up garage door with a sign over it.
			float garageAt = -10f;
			if (f.Garage)
			{
				garageAt = len * 0.5f;
				for (int tries = 0; tries < 8 && InSpans(doors, garageAt - 2.2f, garageAt + 2.2f); tries++)
					garageAt = Mathf.Repeat(garageAt + len * 0.23f, len - 5f) + 2.5f;
				// Roll-up door: corrugated slats (mesh UVs, rotated so the ribs run horizontally).
				Primitive(PrimitiveType.Cube, "Shutter", t, _shutter, o + a * garageAt + n * 0.06f + Vector3.up * 1.6f,
					Quaternion.LookRotation(n) * Quaternion.Euler(0f, 0f, 90f), new Vector3(3.2f, 3.6f, 0.08f));
				FBox(t, _frameDark, o, a, n, garageAt, 1.6f, 0.03f, new Vector3(3.9f, 3.35f, 0.06f));
				FBox(t, _hazardDark, o, a, n, garageAt, 3.42f, 0.14f, new Vector3(3.9f, 0.3f, 0.26f));
				if (f.Sign >= 0)
				{
					FBox(t, _signBack, o, a, n, garageAt, 3.85f, 0.33f, new Vector3(4.6f, 0.62f, 0.12f));
					SignQuad(t, o, a, n, garageAt, 3.85f, 0.40f, 4.4f, 0.55f, f.Sign);
				}
			}
			else if (f.Sign >= 0)
			{
				float c = len * 0.35f;
				for (int tries = 0; tries < 8 && InSpans(doors, c - 1.5f, c + 1.5f); tries++)
					c = Mathf.Repeat(c + len * 0.23f, len - 3.2f) + 1.6f;
				FBox(t, _signBack, o, a, n, c, 2.6f, 0.06f, new Vector3(2.5f, 0.68f, 0.06f));
				SignQuad(t, o, a, n, c, 2.6f, 0.1f, 2.4f, 0.6f, f.Sign);
			}
			int count = Mathf.Max(1, Mathf.FloorToInt(len / 4.2f));
			for (int i = 0; i < count; i++)
			{
				float s = len * (i + 0.5f) / count;
				if (InSpans(doors, s - 0.8f, s + 0.8f) || Mathf.Abs(s - garageAt) < 2.6f)
					continue;
				float h = Hash(seed, i);
				if (h < 0.55f)
				{
					// Small high window with bars.
					FBox(t, _frameDark, o, a, n, s, 2.55f, 0.02f, new Vector3(1.25f, 0.95f, 0.05f));
					FBox(t, _glassWin, o, a, n, s, 2.55f, 0.04f, new Vector3(1.05f, 0.78f, 0.03f));
					for (int k = -2; k <= 2; k++)
						FBox(t, _iron, o, a, n, s + k * 0.2f, 2.55f, 0.09f, new Vector3(0.03f, 0.9f, 0.03f));
				}
				else if (h < 0.75f)
				{
					UtilityBox(t, o, a, n, s, Hash(seed, i * 5 + 2));
				}
				else
				{
					// Fake back door (steel, no spawn) with a lamp over it.
					FBox(t, _frameDark, o, a, n, s, 1.15f, 0.02f, new Vector3(1.3f, 2.4f, 0.05f));
					// Photo steel door (Town_Doors), its own aspect at 2.2 m (the frame is 1.3 m wide).
					int cell = Mathf.Min(DoorAspects.Length - 1, (int)(Hash(seed, i * 7 + 3) * DoorAspects.Length));
					AtlasQuad(t, _doorsAtlas, o, a, n, s, 1.1f, 0.05f, Mathf.Min(1.2f, 2.2f * DoorAspects[cell]), 2.2f, cell, DoorAspects.Length);
					FBox(t, _lampAmber, o, a, n, s, 2.6f, 0.12f, new Vector3(0.25f, 0.16f, 0.2f));
				}
			}
			// Drain pipe from the roof.
			float pipeAt = len * (0.15f + 0.7f * Hash(seed, 99));
			if (!InSpans(doors, pipeAt - 0.4f, pipeAt + 0.4f) && Mathf.Abs(pipeAt - garageAt) > 2.4f)
				Primitive(PrimitiveType.Cylinder, "Drain", t, _galv, o + a * pipeAt + n * 0.1f + Vector3.up * ((Height(b) - Parapet) * 0.5f),
					Quaternion.identity, new Vector3(0.12f, Height(b) - Parapet, 0.12f));
		}

		// Black steel fire escape: a landing per upper storey, railings, stairs between them, a drop ladder.
		private static void FireEscape(Transform t, Bld b, Vector3 o, Vector3 a, Vector3 n, float s, float w,
			List<(float, float)> doors)
		{
			const float depth = 1.25f;
			// Drop ladder at one end of the first landing, never down in front of a doorway (the other end, or none).
			float ladder = s + w * 0.4f;
			if (InSpans(doors, ladder - 0.3f, ladder + 0.7f))
				ladder = InSpans(doors, s - w * 0.4f - 0.7f, s - w * 0.4f + 0.3f) ? float.NaN : s - w * 0.4f - 0.4f;
			for (int fl = 1; fl < b.Floors; fl++)
			{
				float y = GroundH + (fl - 1) * StoreyH + 0.05f;
				FBox(t, _iron, o, a, n, s, y, depth * 0.5f, new Vector3(w, 0.07f, depth));
				FBox(t, _iron, o, a, n, s, y + 1.0f, depth - 0.02f, new Vector3(w, 0.05f, 0.05f));
				FBox(t, _iron, o, a, n, s, y + 0.5f, depth - 0.02f, new Vector3(w, 0.03f, 0.03f));
				foreach (float e in new[] { -1f, 1f })
				{
					FBox(t, _iron, o, a, n, s + e * w * 0.5f, y + 1.0f, depth * 0.5f, new Vector3(0.05f, 0.05f, depth));
					FBox(t, _iron, o, a, n, s + e * w * 0.5f, y + 0.5f, depth - 0.02f, new Vector3(0.05f, 1.0f, 0.05f));
				}
				for (int k = -1; k <= 1; k++)
					FBox(t, _iron, o, a, n, s + k * w * 0.25f, y + 0.5f, depth - 0.02f, new Vector3(0.03f, 1.0f, 0.03f));
				// Stairs up to the next landing (alternating direction), or the drop ladder from the first one.
				if (fl + 1 < b.Floors)
				{
					float dir = fl % 2 == 0 ? 1f : -1f;
					float run = w * 0.7f, rise = StoreyH;
					float ang = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
					var centre = o + a * (s + dir * 0.05f) + n * (depth * 0.55f) + Vector3.up * (y + rise * 0.5f);
					var rot = Quaternion.LookRotation(n) * Quaternion.Euler(0f, 0f, dir * -ang);
					Primitive(PrimitiveType.Cube, "Stair", t, _iron, centre, rot, new Vector3(Mathf.Sqrt(run * run + rise * rise), 0.08f, 0.7f));
				}
				if (fl == 1 && !float.IsNaN(ladder))
				{
					FBox(t, _iron, o, a, n, ladder, y - 1.0f, depth * 0.8f, new Vector3(0.05f, 2.0f, 0.05f));
					FBox(t, _iron, o, a, n, ladder + 0.4f, y - 1.0f, depth * 0.8f, new Vector3(0.05f, 2.0f, 0.05f));
				}
			}
		}

		private static void RoofClutter(Transform t, Bld b, float Hb)
		{
			var id = Quaternion.identity;
			float y = FloorY + Hb;
			var r = b.R;
			int n = Mathf.Clamp(Mathf.RoundToInt(r.width * r.height / 90f), 1, 5);
			for (int i = 0; i < n; i++)
			{
				float hx = Hash(b.Seed, i * 3), hz = Hash(b.Seed, i * 3 + 1), kind = Hash(b.Seed, i * 3 + 2);
				var p = new Vector3(Mathf.Lerp(r.xMin + 2f, r.xMax - 2f, hx), y, Mathf.Lerp(r.yMin + 2f, r.yMax - 2f, hz));
				if (kind < 0.55f)
				{
					// Condenser (Town_Utility), one fan per unit: on top, or the grille outlet on one face turned to one of 4 sides.
					float acKind = Hash(b.Seed, i * 3 + 7);
					var fwd = Quaternion.Euler(0f, 90f * Mathf.FloorToInt(acKind * 8f % 4f), 0f) * Vector3.forward;
					var ac = new UvMesh();
					UtilityAtlas.Condenser(ac, p + Vector3.up * 0.45f, Vector3.Cross(Vector3.up, fwd), fwd, new Vector3(0.6f, 0.45f, 0.6f),
						topFan: acKind < 0.5f);
					ac.Attach(t, "AC", _utility);
				}
				else if (kind < 0.8f)
					Primitive(PrimitiveType.Cube, "Hatch", t, b.Wall, p + Vector3.up * 1.1f, id, new Vector3(2.4f, 2.2f, 2.6f));
				else
				{
					Primitive(PrimitiveType.Cube, "Vent", t, _galv, p + Vector3.up * 0.4f, id, new Vector3(0.5f, 0.8f, 0.5f));
					Primitive(PrimitiveType.Cube, "VentCap", t, _galv, p + Vector3.up * 0.85f, id, new Vector3(0.75f, 0.1f, 0.75f));
				}
			}
			// Water tank on the tall ones (classic downtown silhouette).
			if (b.Floors >= 3 && r.width * r.height > 150f)
			{
				var p = new Vector3(r.xMin + r.width * 0.3f, y, r.yMin + r.height * 0.7f);
				foreach (var (dx, dz) in new[] { (-0.8f, -0.8f), (0.8f, -0.8f), (-0.8f, 0.8f), (0.8f, 0.8f) })
					Primitive(PrimitiveType.Cube, "Leg", t, _iron, p + new Vector3(dx, 1f, dz), id, new Vector3(0.12f, 2f, 0.12f));
				Primitive(PrimitiveType.Cylinder, "Tank", t, _tankWood, p + Vector3.up * 3.1f, id, new Vector3(2.6f, 2.4f, 2.6f));
				foreach (float hy in new[] { 2.35f, 3.85f }) // iron hoops round the staves
					Primitive(PrimitiveType.Cylinder, "Hoop", t, _iron, p + Vector3.up * hy, id, new Vector3(2.64f, 0.07f, 2.64f));
				Primitive(PrimitiveType.Cylinder, "TankRoof", t, _roofTar, p + Vector3.up * 4.45f, id, new Vector3(2.8f, 0.3f, 2.8f));
			}
		}

		// Sign quad from the atlas (2 columns × 8 rows): reads along +a for a viewer facing the face.
		private static void SignQuad(Transform t, Vector3 o, Vector3 a, Vector3 n, float s, float y, float d, float w, float h, int index)
		{
			int col = index % 2, row = index / 2;
			Quad(t, "Sign", _signs, new Rect(col * 0.5f, 1f - (row + 1) * 0.125f, 0.5f, 0.125f), o, a, n, s, y, d, w, h);
		}

		// Quad from a one-row atlas of <paramref name="cells"/> equal cells (Town_Doors / Town_Windows).
		private static void AtlasQuad(Transform t, Material material, Vector3 o, Vector3 a, Vector3 n, float s, float y, float d,
			float w, float h, int cell, int cells)
		{
			Quad(t, material == _doorsAtlas ? "Door" : "Window", material, new Rect((float)cell / cells, 0f, 1f / cells, 1f),
				o, a, n, s, y, d, w, h);
		}

		private static void Quad(Transform t, string name, Material material, Rect uv, Vector3 o, Vector3 a, Vector3 n, float s,
			float y, float d, float w, float h)
		{
			var c = o + a * s + n * d + Vector3.up * y;
			var hw = a * (w * 0.5f);
			var hh = Vector3.up * (h * 0.5f);
			var mesh = new Mesh { name = name };
			mesh.SetVertices(new List<Vector3> { c - hw - hh, c + hw - hh, c + hw + hh, c - hw + hh });
			mesh.SetUVs(0, new List<Vector2>
			{
				new(uv.xMin, uv.yMin), new(uv.xMax, uv.yMin), new(uv.xMax, uv.yMax), new(uv.xMin, uv.yMax),
			});
			mesh.SetNormals(new List<Vector3> { n, n, n, n });
			mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
			mesh.RecalculateBounds();
			var go = new GameObject(name);
			go.transform.SetParent(t, false);
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = material;
		}

		// ================================================================== fences / gates

		private static void BuildFences(Level l, Transform decor)
		{
			var solids = Child(l.Walls, "Fences");
			// Start: the alley is fenced off at the camera-side end.
			ChainFence(decor, solids, new Vector2(0f, -4f), new Vector2(0f, 4f), FenceH);
			// S1 yard: fence along the alley with an open gateway.
			ChainFenceGaps(decor, solids, new Vector2(-22f, 4f), new Vector2(-12f, 4f), FenceH, 3f, 6.5f);
			// S2 maze: a fence across the north alley (two dead-end pockets), a fence with a narrow gap across the east alley.
			ChainFence(decor, solids, new Vector2(-46f, 14f), new Vector2(-46f, 22f), FenceH);
			ChainFenceGaps(decor, solids, new Vector2(-38f, 9f), new Vector2(-30f, 9f), FenceH, 2.4f, 5.6f);
			ChainFenceGaps(decor, solids, new Vector2(-62f, 6f), new Vector2(-54f, 6f), FenceH, 2.4f, 2f);
			// S3: half-fence halfway, cover to shoot through.
			ChainFence(decor, solids, new Vector2(-90f, -26f), new Vector2(-90f, -22.5f), FenceH);
			// Vacant lot (closed scenery): chain-link on the street sides, corrugated sheet on the outer sides (blocks bullets).
			ChainFence(decor, solids, new Vector2(-150f, -10f), new Vector2(-138f, -10f), FenceH);
			ChainFence(decor, solids, new Vector2(-138f, -10f), new Vector2(-138f, -40f), FenceH);
			SheetWall(decor, l.Walls, new Vector2(-150f, -10f), new Vector2(-150f, -40f), 3f);
			SheetWall(decor, l.Walls, new Vector2(-150f, -40f), new Vector2(-138f, -40f), 3f);

			// Warning signs wired to the chain-link here and there (facing the side the player sees).
			var signs = new WarningKit.Batch();
			FenceSign(signs, new Vector2(0f, -4f), new Vector2(0f, 4f), 0.3f, new Vector2(-5f, 0f), WarningKit.Sign.Caution, -4f);
			FenceSign(signs, new Vector2(-22f, 4f), new Vector2(-17f, 4f), 0.45f, new Vector2(-19.5f, 0f), WarningKit.Sign.Danger, 3f);
			FenceSign(signs, new Vector2(-46f, 14f), new Vector2(-46f, 22f), 0.6f, new Vector2(-40f, 18f), WarningKit.Sign.Caution, 6f);
			FenceSign(signs, new Vector2(-90f, -26f), new Vector2(-90f, -22.5f), 0.5f, new Vector2(-95f, -24f), WarningKit.Sign.Danger, -2f);
			FenceSign(signs, new Vector2(-150f, -10f), new Vector2(-138f, -10f), 0.55f, new Vector2(-144f, 0f), WarningKit.Sign.Biohazard, 1f);
			FenceSign(signs, new Vector2(-138f, -10f), new Vector2(-138f, -40f), 0.3f, new Vector2(-128f, -20f), WarningKit.Sign.Danger, -7f);
			FenceSign(signs, new Vector2(-138f, -10f), new Vector2(-138f, -40f), 0.72f, new Vector2(-128f, -30f), WarningKit.Sign.Caution, 2f);
			signs.Emit(decor, "WarningSigns");
		}

		// Sign on the chain-link a→b at fraction t, 1.35 m up, printed side toward the point `towards`.
		internal static void FenceSign(WarningKit.Batch batch, Vector2 a, Vector2 b, float t, Vector2 towards, WarningKit.Sign kind, float roll)
		{
			var p = Vector2.Lerp(a, b, t);
			var d = (b - a).normalized;
			var nrm = new Vector2(-d.y, d.x);
			if (Vector2.Dot(towards - p, nrm) < 0f)
				nrm = -nrm;
			var normal = new Vector3(nrm.x, 0f, nrm.y);
			batch.SignPlate(new Vector3(p.x, FloorY + 1.35f, p.y) + normal * 0.035f, normal, 0.62f, kind, roll);
		}

		/// <summary>Call before <see cref="ChainFence"/> from another level builder: its materials and end list.</summary>
		internal static void PrepareFences()
		{
			_fenceEnds.Clear();
			CreateTownMaterials();
		}

		internal static void ChainFenceGaps(Transform decor, Transform solids, Vector2 a, Vector2 b, float h, float gapW, params float[] gapsAt)
		{
			float len = (b - a).magnitude;
			var dir = (b - a) / len;
			var cuts = new List<float>(gapsAt);
			cuts.Sort();
			float cursor = 0f;
			foreach (float g in cuts)
			{
				float g0 = g - gapW * 0.5f;
				if (g0 > cursor + 0.05f)
					ChainFence(decor, solids, a + dir * cursor, a + dir * g0, h);
				cursor = g + gapW * 0.5f;
			}
			if (len > cursor + 0.05f)
				ChainFence(decor, solids, a + dir * cursor, b, h);
		}

		/// <summary>Chain-link fence a→b: galvanised posts ≤ 2.5 m apart, top rail, cut-out mesh; carves, bullets pass.</summary>
		internal static void LoadFenceMaterials()
		{
			_postMetal = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/Town_PostMetal.mat");
			_chainLink = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/Town_ChainLink.mat");
		}

		internal static void ChainFence(Transform decor, Transform solids, Vector2 a, Vector2 b, float h)
		{
			var d = b - a;
			float len = d.magnitude;
			if (len < 0.1f)
				return;
			_fenceEnds.Add(a);
			_fenceEnds.Add(b);
			var id = Quaternion.identity;
			int posts = Mathf.Max(1, Mathf.CeilToInt(len / 2.5f));
			for (int i = 0; i <= posts; i++)
			{
				var p = a + d * (i / (float)posts);
				Primitive(PrimitiveType.Cylinder, "Post", decor, _postMetal, new Vector3(p.x, FloorY + h * 0.5f, p.y), id, new Vector3(0.08f, h, 0.08f));
			}
			var mid = (a + b) * 0.5f;
			var rot = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y));
			Primitive(PrimitiveType.Cylinder, "Rail", decor, _postMetal, new Vector3(mid.x, FloorY + h - 0.05f, mid.y), rot * Quaternion.Euler(90f, 0f, 0f),
				new Vector3(0.05f, len, 0.05f));
			MeshPanel(decor, a, b, 0.05f, h - 0.08f);
			var s = Child(solids, "ChainFence");
			s.SetPositionAndRotation(new Vector3(mid.x, FloorY, mid.y), rot);
			s.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var o = s.gameObject.AddComponent<NavMeshObstacle>();
			o.shape = NavMeshObstacleShape.Box;
			o.center = new Vector3(0f, h * 0.5f, 0f);
			o.size = new Vector3(0.2f, h, len + 0.1f);
			o.carving = true;
			o.carveOnlyStationary = true;
		}

		// Double-sided cut-out quad with metric UVs (1.2 m per net texture).
		private static void MeshPanel(Transform parent, Vector2 a, Vector2 b, float y0, float y1)
		{
			float len = (b - a).magnitude;
			const float tile = 1.2f;
			var mesh = new Mesh { name = "ChainLink" };
			mesh.SetVertices(new List<Vector3>
			{
				new(a.x, FloorY + y0, a.y), new(b.x, FloorY + y0, b.y), new(b.x, FloorY + y1, b.y), new(a.x, FloorY + y1, a.y),
			});
			mesh.SetUVs(0, new List<Vector2> { new(0, y0 / tile), new(len / tile, y0 / tile), new(len / tile, y1 / tile), new(0, y1 / tile) });
			var d = (b - a) / len;
			var nrm = new Vector3(-d.y, 0f, d.x);
			mesh.SetNormals(new List<Vector3> { nrm, nrm, nrm, nrm });
			mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
			var go = new GameObject("ChainLink");
			go.transform.SetParent(parent, false);
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = _chainLink;
		}

		// Corrugated sheet-metal wall on posts (outer boundary of the lot): stops bullets.
		private static void SheetWall(Transform decor, Transform walls, Vector2 a, Vector2 b, float h)
		{
			_fenceEnds.Add(a);
			_fenceEnds.Add(b);
			var go = WallSeg(walls, "SheetWall", a, b, h, _corrugated, null, 0.12f);
			var d = b - a;
			int posts = Mathf.CeilToInt(d.magnitude / 3f);
			for (int i = 0; i <= posts; i++)
			{
				var p = a + d * (i / (float)posts);
				Primitive(PrimitiveType.Cube, "Post", decor, _iron, new Vector3(p.x, FloorY + h * 0.5f, p.y), Quaternion.identity, new Vector3(0.14f, h, 0.14f));
			}
			go.name = "SheetWall";
		}

		/// <summary>
		/// _Prefabs/Props/ChainLinkGate.prefab: a LevelGate whose panel is an 8 m chain-link gate (frame tubes, diagonal
		/// brace, mesh, hazard sign) — it sinks into the ground when it opens; bullets go through it.
		/// </summary>
		private static GameObject BuildChainGatePrefab()
		{
			return SavePrefab(ChainGatePath, root =>
			{
				root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var gate = root.AddComponent<LevelGate>();
				var obstacle = root.AddComponent<NavMeshObstacle>();
				obstacle.shape = NavMeshObstacleShape.Box;
				obstacle.center = new Vector3(0f, 1f, 0f);
				obstacle.size = new Vector3(GateW + 0.4f, 2f, 1.2f);
				obstacle.carving = true;
				obstacle.carveOnlyStationary = false;

				var panel = new GameObject("Panel").transform;
				panel.SetParent(root.transform, false);
				var temp = new GameObject("GateTemp").transform;
				var id = Quaternion.identity;
				float h = FenceH;
				// Local: the gate spans X, faces ±Z. MeshPanel works in world XZ at FloorY: build around the origin.
				foreach (float x in new[] { -GateW * 0.5f, 0f, GateW * 0.5f })
					Primitive(PrimitiveType.Cylinder, "Upright", temp, _postMetal, new Vector3(x, FloorY + h * 0.5f, 0f), id, new Vector3(0.07f, h, 0.07f));
				foreach (float y in new[] { 0.12f, h - 0.05f, h * 0.5f })
					Primitive(PrimitiveType.Cylinder, "Tube", temp, _postMetal, new Vector3(0f, FloorY + y, 0f), Quaternion.Euler(0f, 0f, 90f),
						new Vector3(0.05f, GateW, 0.05f));
				foreach (float sx in new[] { -1f, 1f })
				{
					float ang = Mathf.Atan2(h - 0.2f, GateW * 0.5f) * Mathf.Rad2Deg;
					Primitive(PrimitiveType.Cylinder, "Brace", temp, _postMetal, new Vector3(sx * GateW * 0.25f, FloorY + h * 0.5f, 0f),
						Quaternion.Euler(0f, 0f, 90f + sx * -ang), new Vector3(0.04f, Mathf.Sqrt(GateW * GateW * 0.25f + h * h), 0.04f));
				}
				MeshPanel(temp, new Vector2(-GateW * 0.5f, 0f), new Vector2(GateW * 0.5f, 0f), 0.06f, h - 0.06f);
				// DANGER sign wired to the mesh, one on each side.
				var signs = new WarningKit.Batch();
				signs.SignPlate(new Vector3(1.8f, FloorY + 1.5f, 0.045f), Vector3.forward, 0.8f, WarningKit.Sign.Danger, 2.5f);
				signs.SignPlate(new Vector3(-1.8f, FloorY + 1.45f, -0.045f), Vector3.back, 0.8f, WarningKit.Sign.Danger, -3f);
				signs.Emit(temp, "Signs");
				temp.position = new Vector3(0f, -FloorY, 0f); // ground at the prefab's y = 0
				Combine(temp.gameObject, panel, "Town_ChainLinkGate", castShadows: true);

				var so = new SerializedObject(gate);
				so.FindProperty("_panel").objectReferenceValue = panel;
				so.FindProperty("_obstacle").objectReferenceValue = obstacle;
				so.FindProperty("_sinkDepth").floatValue = h + 0.2f;
				// Steel gate rumble (ArtSource/make_gate_sounds.py): the clips are 2.8 s, the panel moves for 2.4 s.
				so.FindProperty("_openTime").floatValue = 2.4f;
				so.FindProperty("_openSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(GateOpenSound);
				so.FindProperty("_closeSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(GateCloseSound);
				so.ApplyModifiedPropertiesWithoutUndo();
			});
		}

		private const string GateOpenSound = "Assets/_Sounds/Gate/gate_steel_open.wav";
		private const string GateCloseSound = "Assets/_Sounds/Gate/gate_steel_close.wav";

		private static void BuildGates(Level l, GameObject gate)
		{
			var gates = Child(l.Root.transform, "Gates");
			Gate(gate, gates, "Gate_S1_S2", new Vector3(-30f, FloorY, 0f), 90f, G1, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level2, null, "Ворота в переулки открыты", Z2, "Ворота за спиной закрылись");
			Gate(gate, gates, "Gate_S2_S3", new Vector3(-62f, FloorY, -22f), 90f, G2, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level4, null, "Проход к перекрёстку открыт", Z3, "Ворота за спиной закрылись");
			Gate(gate, gates, "Gate_S3_S4", new Vector3(-118f, FloorY, -22f), 90f, G3, LevelGate.OpenMode.OnStage,
				DifficultyLevel.level6, null, "Выход на перекрёсток открыт", Z4, "Проулок за спиной перекрыт");
			Gate(gate, gates, "Gate_ExitWest", new Vector3(ExitGate.x, FloorY, ExitGate.y), 90f, GX, LevelGate.OpenMode.OnStage,
				DifficultyLevel.boss, null, "Военные открыли проезд на западе — уходите!", null, null);
		}

		// ================================================================== barricades

		/// <summary>
		/// NBC road block across a→b (the end of a street): vehicles (sheriff cruiser or Humvee / hazmat truck) in the segments between two
		/// gaps, jersey barriers filling the rest, sandbags and signs in front. Behind it an apron of ordinary floor closed by
		/// a solid jersey U (outer line + two sides): loot dropped by mobs killed there stays reachable, and the mobs spawn
		/// right in front of the closed outer line (they appear where the player can't go). Decon dressing farther out.
		/// </summary>
		private static void Barricade(Level l, Transform decor, Vector2 a, Vector2 b, Vector2 outward, string area, MobEntry[] mobs,
			float gateHalf, params string[] vehicles)
		{
			var root = Child(l.Props, area);
			float len = (b - a).magnitude;
			var u = (b - a) / len;
			float seg = (len - 2f * BarrierGap) / 3f;
			float[] starts = { 0f, seg + BarrierGap, 2f * (seg + BarrierGap) };
			var lineYaw = Mathf.Atan2(u.x, u.y) * Mathf.Rad2Deg;
			for (int i = 0; i < 3; i++)
			{
				float s0 = starts[i], s1 = s0 + seg;
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{vehicles[i % vehicles.Length]}.prefab");
				float vLen = prefab != null ? Length(prefab) : 99f;
				if (prefab != null && vLen <= seg + 0.6f)
				{
					var c = a + u * ((s0 + s1) * 0.5f) + outward * 0.6f;
					var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
					go.name = prefab.name;
					go.transform.SetPositionAndRotation(new Vector3(c.x, FloorY, c.y), Quaternion.Euler(0f, lineYaw + (i == 1 ? 180f : 0f) + (i - 1) * 4f, 0f));
				}
				else
					for (float s = s0; s < s1 - 0.5f; s += 2f)
						Jersey(root, decor, a + u * Mathf.Min(s + 1f, s1 - 1f), lineYaw);
				// Sandbags in front of the middle of each segment (low: shoot over them).
				var sb = a + u * ((s0 + s1) * 0.5f) - outward * 0.9f;
				Sandbags(decor, root, sb, lineYaw, seg * 0.55f);
			}
			// Signs on stands just in front of the gaps' neighbours (read from the street).
			for (int g = 0; g < 2; g++)
			{
				float s = starts[g] + seg - 1.2f;
				var p = a + u * s - outward * 2.2f;
				SignStand(decor, p, -outward, g == 0 ? 13 : 14);
			}
			// Apron behind the line: ordinary walkable floor (the main floor ends at the line). Local z along the line
			// (yaw of u), local x across it.
			var c3 = a + u * (len * 0.5f) + outward * (ApronDepth * 0.5f - 0.02f);
			var apron = Primitive(PrimitiveType.Cube, "Apron", root, _asphalt, new Vector3(c3.x, FloorY + 0.01f, c3.y),
				Quaternion.Euler(0f, lineYaw, 0f), new Vector3(ApronDepth + 0.04f, 0.02f, len + 0.4f));
			var apronRenderer = apron.GetComponent<MeshRenderer>();
			apronRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			apronRenderer.renderingLayerMask = FloorRenderingLayers;
			// Closed U of jersey barriers: outer line at the apron's far edge, short sides back to the barricade line.
			// gateHalf > 0: an opening in the middle of the outer line for a gate (BuildGates puts it there).
			var outerA = a + outward * (ApronDepth + 0.35f);
			for (float s = 0f; s < len + 0.01f; s += 2f)
			{
				float at = Mathf.Min(s + 1f, len - 1f + 0.2f);
				if (gateHalf > 0f && Mathf.Abs(at - len * 0.5f) < gateHalf + 0.9f)
					continue;
				Jersey(root, decor, outerA + u * at, lineYaw);
			}
			foreach (var (end, dir) in new[] { (a - u * 0.35f, -1f), (b + u * 0.35f, 1f) })
				for (float s = 0.2f; s < ApronDepth + 0.2f; s += 2f)
					Jersey(root, decor, end + outward * Mathf.Min(s + 1f, ApronDepth - 0.65f), lineYaw + 90f);
			// An exit gate needs a fence to be a gate in: chain-link over the jersey line on both sides of it and along the
			// sides of the apron.
			if (gateHalf > 0f)
			{
				float gateEdge = GateW * 0.5f + 0.1f;
				var farA = outerA - u * 0.35f;
				var farB = outerA + u * (len + 0.35f);
				ChainFence(decor, root, farA, outerA + u * (len * 0.5f - gateEdge), FenceH);
				ChainFence(decor, root, outerA + u * (len * 0.5f + gateEdge), farB, FenceH);
				ChainFence(decor, root, a - u * 0.35f, farA, FenceH);
				ChainFence(decor, root, b + u * 0.35f, farB, FenceH);
			}
			// Spawns right in front of the outer line, behind each gap.
			for (int g = 0; g < 2; g++)
			{
				float s = starts[g] + seg + BarrierGap * 0.5f;
				var p = a + u * s + outward * (ApronDepth - 1.3f);
				Spawn(l.Spawns, area, new Vector3(p.x, FloorY, p.y), mobs);
				var q = p + u * (g == 0 ? -3f : 3f);
				Spawn(l.Spawns, area, new Vector3(q.x, FloorY, q.y), mobs);
			}
			// Decon dressing farther out (beyond the apron): sawhorses, a hazmat tent on one side (an exit block keeps
			// its road clear: only the tent, off to the side).
			var saw = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_Barricade.prefab");
			if (saw != null && gateHalf <= 0f)
				foreach (float s in new[] { len * 0.2f, len * 0.5f, len * 0.8f })
				{
					var p = a + u * s + outward * (ApronDepth + 2.4f);
					var go = (GameObject)PrefabUtility.InstantiatePrefab(saw, root);
					go.transform.SetPositionAndRotation(new Vector3(p.x, FloorY, p.y), Quaternion.Euler(0f, lineYaw + 90f, 0f));
				}
			var tent = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_HazmatTent.prefab");
			if (tent != null)
			{
				var p = a + u * (len * 0.25f) + outward * (ApronDepth + (gateHalf > 0f ? 19f : 7f)); // past the exit zone
				var go = (GameObject)PrefabUtility.InstantiatePrefab(tent, root);
				go.transform.SetPositionAndRotation(new Vector3(p.x, FloorY, p.y), Quaternion.Euler(0f, lineYaw, 0f));
			}
			// A second car parked behind as a backstop of the scene: the sheriff's where they hold the line, else the army's.
			bool sheriff = System.Array.Exists(vehicles, v => v.StartsWith("Sheriff"));
			var back = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{(sheriff ? "Sheriff_Cruiser" : "Humvee_Olive")}.prefab");
			if (back != null && gateHalf <= 0f)
			{
				var p = a + u * (len * 0.72f) + outward * (ApronDepth + 5.5f);
				var go = (GameObject)PrefabUtility.InstantiatePrefab(back, root);
				go.transform.SetPositionAndRotation(new Vector3(p.x, FloorY, p.y), Quaternion.Euler(0f, lineYaw + 70f, 0f));
			}
		}

		private static float Length(GameObject prefab)
		{
			// The body alone: the glow of a working light bar (a child) is longer than the car.
			if (prefab.TryGetComponent<MeshFilter>(out var body) && body.sharedMesh != null)
				return body.sharedMesh.bounds.size.z * prefab.transform.localScale.z;
			var b = new Bounds();
			bool any = false;
			foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
			{
				if (mf.sharedMesh == null) continue;
				var mb = mf.sharedMesh.bounds;
				var size = Vector3.Scale(mb.size, mf.transform.lossyScale);
				if (!any) { b = new Bounds(Vector3.zero, size); any = true; }
				else b.Encapsulate(new Bounds(Vector3.zero, size));
			}
			return any ? b.size.z : 5f;
		}

		// Concrete jersey barrier (2 m): wide foot + tapered top, carves and stops bullets.
		private static void Jersey(Transform root, Transform decor, Vector2 p, float yaw)
		{
			var rot = Quaternion.Euler(0f, yaw, 0f);
			var c = new Vector3(p.x, FloorY, p.y);
			Primitive(PrimitiveType.Cube, "JerseyFoot", decor, _jersey, c + Vector3.up * 0.2f, rot, new Vector3(0.62f, 0.4f, 1.96f));
			Primitive(PrimitiveType.Cube, "JerseyTop", decor, _jersey, c + Vector3.up * 0.62f, rot, new Vector3(0.3f, 0.5f, 1.96f));
			Primitive(PrimitiveType.Cube, "JerseyStripe", decor, _hazard, c + Vector3.up * 0.75f, rot, new Vector3(0.31f, 0.12f, 1.2f));
			var s = Child(root, "Jersey");
			s.SetPositionAndRotation(c, rot);
			VenueKit.Solid(s.gameObject, new Vector3(0f, 0.45f, 0f), new Vector3(0.7f, 0.9f, 2f), blocksBullets: true);
		}

		// Low wall of sandbags along yaw (length L): two staggered rows, carves, low enough to shoot over.
		// Sandbag wall along yaw (length L): one textured block (Sandbags texture, world UVs) with a narrower top course;
		// carves, low enough to shoot over.
		private static void Sandbags(Transform decor, Transform root, Vector2 p, float yaw, float L)
		{
			var rot = Quaternion.Euler(0f, yaw, 0f);
			var c = new Vector3(p.x, FloorY, p.y);
			Primitive(PrimitiveType.Cube, "SandbagWall", decor, _sandbag, c + Vector3.up * 0.33f, rot, new Vector3(0.7f, 0.66f, L));
			Primitive(PrimitiveType.Cube, "SandbagTop", decor, _sandbag, c + Vector3.up * 0.8f, rot, new Vector3(0.5f, 0.28f, L - 0.3f));
			var s = Child(root, "Sandbags");
			s.SetPositionAndRotation(c, rot);
			VenueKit.Solid(s.gameObject, new Vector3(0f, 0.47f, 0f), new Vector3(0.7f, 0.94f, L + 0.1f), blocksBullets: false);
		}

		// Sign on two legs facing 'facing' (atlas index).
		private static void SignStand(Transform decor, Vector2 p, Vector2 facing, int index)
		{
			var n = new Vector3(facing.x, 0f, facing.y);
			var o = new Vector3(p.x, FloorY, p.y);
			var a = new Vector3(-n.z, 0f, n.x); // reading direction for a viewer facing the sign
			foreach (float s in new[] { -0.8f, 0.8f })
				Primitive(PrimitiveType.Cube, "Leg", decor, _postMetal, o + a * s + Vector3.up * 0.75f, Quaternion.identity, new Vector3(0.06f, 1.5f, 0.06f));
			Primitive(PrimitiveType.Cube, "Board", decor, _signBack, o + Vector3.up * 1.35f, Quaternion.LookRotation(n), new Vector3(2.1f, 0.6f, 0.05f));
			SignQuad(decor, o - a * 0f, a, n, 0f, 1.35f, 0.03f, 2f, 0.5f, index);
		}

		// ================================================================== dressing

		/// <summary>
		/// Utility box on a back wall (Town_Utility atlas, its proportions): a meter bank (2 × 3 meters), a grey plastic
		/// enclosure or a rusty high-voltage panel, with a galvanized conduit from its top up to under the string course.
		/// </summary>
		private static void UtilityBox(Transform t, Vector3 o, Vector3 a, Vector3 n, float s, float kind)
		{
			var (size, y, front, side) = kind < 0.4f ? (new Vector3(0.64f, 1.28f, 0.22f), 1.45f, UtilityAtlas.Meters, UtilityAtlas.GreySide)
				: kind < 0.75f ? (new Vector3(0.6f, 0.78f, 0.18f), 1.55f, UtilityAtlas.Enclosure, UtilityAtlas.GreySide)
				: (new Vector3(0.78f, 1.0f, 0.26f), 1.4f, UtilityAtlas.Rust, UtilityAtlas.RustSide);
			var box = new UvMesh();
			box.Box(o + a * s + n * (size.z * 0.5f + 0.005f) + Vector3.up * y, a, Vector3.up, n, size * 0.5f,
				front, null, side, side, side);
			box.Attach(t, "UtilityBox", _utility);
			float top = y + size.y * 0.5f, end = GroundH - 0.3f, cs = s + size.x * 0.25f;
			Primitive(PrimitiveType.Cylinder, "Conduit", t, _galv, o + a * cs + n * 0.06f + Vector3.up * ((top + end) * 0.5f),
				Quaternion.identity, new Vector3(0.07f, end - top, 0.07f));
			FBox(t, _galv, o, a, n, cs, end, 0.05f, new Vector3(0.1f, 0.1f, 0.1f)); // elbow into the wall
		}

		/// <summary>
		/// The east arm of Main Street (between the crossroads and the BarE road block, closed off by houses) is a
		/// parking lot instead of a dead-end road: no centre line, perpendicular stalls (2.7 m) along both kerbs with
		/// concrete wheel stops, a few parked cars (carved like every vehicle) with free stalls between them; the stalls
		/// stop ~6 m short of the road block so its mob gaps stay clear.
		/// </summary>
		private static void ParkingLot(Level l, Transform decor, GroundPainter paint)
		{
			const float stallW = 2.7f, from = -112f, kerb = 7f, depth = 4.7f;
			const int stalls = 5;
			for (int k = 0; k <= stalls; k++)
				foreach (float side in new[] { 1f, -1f })
					paint.Line(_lineWhite, LyLine, new Vector2(from + k * stallW, side * kerb), new Vector2(from + k * stallW, side * (kerb - depth)), 0.1f);
			foreach (float side in new[] { 1f, -1f })
			{
				paint.Line(_lineWhite, LyLine, new Vector2(from, side * (kerb - depth)), new Vector2(from + stalls * stallW, side * (kerb - depth)), 0.1f);
				for (int k = 0; k < stalls; k++)
					Primitive(PrimitiveType.Cube, "WheelStop", decor, _curb,
						new Vector3(from + (k + 0.5f) * stallW, FloorY + 0.06f, side * (kerb - 0.7f)), Quaternion.identity, new Vector3(1.7f, 0.12f, 0.18f));
			}
			var parked = Child(l.Props, "ParkedCars");
			foreach (var (name, k, side, yaw) in new[]
			         {
				         ("PickupOld_Teal", 0, 1f, 2f), ("Sedan_Silver", 3, 1f, 177f), ("Truck_Mail", 1, -1f, 182f), ("Sedan_Red", 3, -1f, -3f),
			         })
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{name}.prefab");
				if (prefab == null) continue;
				var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parked);
				go.name = name;
				go.transform.SetPositionAndRotation(new Vector3(from + (k + 0.5f) * stallW, FloorY, side * (kerb - 2.55f)),
					Quaternion.Euler(0f, yaw, 0f));
			}
		}

		private static void StreetDressing(Level l, Transform decor, GroundPainter paint)
		{
			// Sidewalks (3 m) with curbs, crosswalks, lane lines, manholes, storm grates.
			const float h = LySidewalk;
			paint.Rect(_sidewalk, h, -150f, -138f, 7f, 10f);
			paint.Rect(_sidewalk, h, -118f, -96f, 7f, 10f);
			paint.Rect(_sidewalk, h, -118f, -96f, -10f, -7f);
			paint.Rect(_sidewalk, h, -138f, -135f, 10f, 40f);
			paint.Rect(_sidewalk, h, -121f, -118f, 10f, 40f);
			paint.Rect(_sidewalk, h, -121f, -118f, -40f, -10f);
			paint.Rect(_sidewalk, h, -138f, -135f, -40f, -10f);
			paint.Rect(_sidewalk, h, -150f, -138f, -10f, -7f); // west Main St, along the vacant lot
			// Through the barricade aprons (the sidewalks go on beyond the barricades).
			paint.Rect(_sidewalk, h, -157.5f, -150f, 7f, 10f);
			paint.Rect(_sidewalk, h, -157.5f, -150f, -10f, -7f);
			paint.Rect(_sidewalk, h, -96f, -89f, 7f, 10f);
			paint.Rect(_sidewalk, h, -96f, -89f, -10f, -7f);
			paint.Rect(_sidewalk, h, -138f, -135f, 40f, 47.5f);
			paint.Rect(_sidewalk, h, -121f, -118f, 40f, 47.5f);
			paint.Rect(_sidewalk, h, -138f, -135f, -47.5f, -40f);
			paint.Rect(_sidewalk, h, -121f, -118f, -47.5f, -40f);
			foreach (var (x0, x1, z0, z1) in new[]
			         {
				         (-157.5f, -135f, 6.85f, 7f), (-121f, -89f, 6.85f, 7f), (-121f, -89f, -7f, -6.85f), (-135f, -134.85f, 7f, 47.5f),
				         (-121.15f, -121f, 7f, 47.5f), (-121.15f, -121f, -47.5f, -7f), (-135f, -134.85f, -47.5f, -7f),
				         (-157.5f, -135f, -7f, -6.85f),
			         })
				paint.Rect(_curb, LyCurb, x0, x1, z0, z1);
			// Double yellow centre lines and white edge dashes.
			foreach (float off in new[] { -0.12f, 0.12f })
			{
				// Centre lines stop short of the crosswalks (overlapping at one height they flickered).
				paint.Line(_lineYellow, LyLine, new Vector2(-150f, off), new Vector2(-143.2f, off), 0.12f);
				paint.Line(_lineYellow, LyLine, new Vector2(-128f + off, 14.2f), new Vector2(-128f + off, 40f), 0.12f);
				paint.Line(_lineYellow, LyLine, new Vector2(-128f + off, -14.2f), new Vector2(-128f + off, -40f), 0.12f);
			}
			// Crosswalks (zebra) on all four arms + stop bars.
			for (int i = 0; i < 9; i++)
			{
				float z = -6.2f + i * 1.55f;
				paint.Rect(_lineWhite, LyLine, -142.5f, -139.5f, z - 0.35f, z + 0.35f);
				paint.Rect(_lineWhite, LyLine, -116.5f, -113.5f, z - 0.35f, z + 0.35f);
				float x = -134.2f + i * 1.55f;
				if (x > -121.5f) continue;
				paint.Rect(_lineWhite, LyLine, x - 0.35f, x + 0.35f, 10.5f, 13.5f);
				paint.Rect(_lineWhite, LyLine, x - 0.35f, x + 0.35f, -13.5f, -10.5f);
			}
			foreach (var (x, z) in new[] { (-140f, 15f), (-123f, -20f), (-104f, 2f), (-131f, 28f), (-145f, -3f), (-127f, -33f) })
				Manhole(paint, x, z);
			// Storm grates in the gutters, against the curbs (Main St kerbs at z ±7, Elm St at x −135 / −121).
			foreach (var (x, z) in new[] { (-148f, 7f), (-152f, -7f), (-104f, 7f), (-97f, -7f), (-110f, -7f) })
				StormGrate(paint, x, z, 0f);
			foreach (var (x, z) in new[] { (-135f, 20f), (-135f, -25f), (-121f, 33f), (-121f, -15f) })
				StormGrate(paint, x, z, 90f);

			// Abandoned cars across the crossroads (cover), carved; misleading gaps removed.
			var cars = Child(l.Props, "AbandonedCars");
			foreach (var (n, x, z, yaw) in new[]
			         {
				         ("Sedan_Red", -124f, 3.5f, 32f), ("Pickup_Teal", -133.5f, -4f, -62f),
				         ("Sedan_Navy", -144f, 2.5f, 80f), ("Truck_IceCream", -124.5f, 25f, 168f), ("Sedan_Silver", -131.5f, -29f, 8f),
				         ("Sedan_Silver", -129f, 18f, -20f), ("Pickup_Red", -122.5f, -16f, 200f),
			         })
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{n}.prefab");
				if (prefab == null) continue;
				var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, cars);
				go.name = n;
				go.transform.SetPositionAndRotation(new Vector3(x, FloorY, z), Quaternion.Euler(0f, yaw, 0f));
			}
			int dropped = VehicleGapFixer.Resolve(l.Props, t => t.parent != null && t.parent.name == "AbandonedCars");
			if (dropped > 0)
				Debug.Log($"{Log} {dropped} abandoned cars dropped: misleading gaps.");
			ParkingLot(l, decor, paint);

			// Street lamps, traffic lights, trash cans, mailboxes.
			var lamp = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_StreetLamp.prefab");
			var props = Child(l.Props, "Street");
			if (lamp != null)
				foreach (var (x, z, yaw) in new[]
				         {
					         // All on the curb side of the sidewalk (0.45 m in from the curb), arms over the road.
					         (-147f, 7.45f, 180f), (-112f, 7.45f, 180f), (-101f, -7.45f, 0f), (-112f, -7.45f, 0f), (-135.45f, 20f, 90f),
					         (-135.45f, 31f, 90f), (-120.55f, 30f, -90f), (-120.55f, -32f, -90f), (-135.45f, -30f, 90f),
				         })
					Place(props, lamp, new Vector3(x, FloorY, z), yaw);
			foreach (var (x, z, yaw) in new[] { (-135.4f, 7.4f, 135f), (-120.6f, 7.4f, 225f), (-120.6f, -7.4f, 315f), (-135.4f, -7.4f, 45f) })
				TrafficLight(decor, props, new Vector2(x, z), yaw);
			var cans = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_TrashCans.prefab");
			if (cans != null)
				foreach (var (x, z) in new[] { (-136.6f, 26.5f), (-106f, -9f), (-98f, -9f), (-119.4f, 15f) })
					Place(props, cans, new Vector3(x, FloorY, z), 0f);
			var mailbox = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_Mailbox.prefab");
			if (mailbox != null)
				Place(props, mailbox, new Vector3(-136.5f, FloorY, 22.5f), 90f);
			// Biohazard waste bags against the walls (their stench zone poisons the player: keep off the walls).
			var bags = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_HazmatBags.prefab");
			if (bags != null)
				foreach (var (x, z, yaw) in new[] { (-119.4f, 26f, -90f), (-100f, 9.2f, 180f), (-108f, -9.2f, 0f), (-136.6f, -36f, 90f) })
					Place(props, bags, new Vector3(x, FloorY, z), yaw);
			// Dumpsters with loot around the crossroads, crates and pallets as cover.
			var dumps = Child(l.Props, "Dumpsters");
			DumpsterBuilder.Place(dumps, new Vector3(-120.1f, FloorY, 37f), -90f, "Dumpster_ElmN");
			DumpsterBuilder.Place(dumps, new Vector3(-110f, FloorY, 8.6f), 180f, "Dumpster_MainE");
			DumpsterBuilder.Place(dumps, new Vector3(-146f, FloorY, -9.3f), 0f, "Dumpster_MainW");
			Crates(l.Props, (-126f, 13f), (-141f, -6.5f), (-114f, 6.5f), (-131f, -22f));
			Pallets(l.Props, (-135.5f, 1.5f, 12f), (-119f, -3.5f, -20f));
		}

		private static void AlleyDressing(Level l, Transform decor, GroundPainter paint)
		{
			// Drains in the alleys.
			foreach (var (x, z) in new[] { (-15f, 0f), (-34f, -10f), (-58f, 0f), (-80f, -22f), (-104f, -22f) })
				AlleyDrain(paint, x, z);
			// Yard: dirt + weeds; lot: gravel, weeds, an old pickup, tyres.
			paint.Rect(_dirt, LyDirt, Yard.xMin + 0.3f, Yard.xMax - 0.3f, Yard.yMin + 0.3f, Yard.yMax - 0.3f);
			paint.Rect(_dirt, LyDirt, Lot.xMin + 0.3f, Lot.xMax - 0.3f, Lot.yMin + 0.3f, Lot.yMax - 0.3f);
			var navy = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/Sedan_Navy.prefab");
			if (navy != null)
				Place(l.Props, navy, new Vector3(3.2f, FloorY, 0.5f), 84f); // beyond the start fence (camera side)
			var old = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/PickupOld_Rust.prefab");
			if (old != null)
				Place(l.Props, old, new Vector3(-146f, FloorY, -33f), 20f);
			foreach (var (x, z) in new[] { (-141.5f, -37f), (-142.6f, -36.4f), (-148f, -19f) })
				Primitive(PrimitiveType.Cylinder, "Tyre", decor, _roofTar, new Vector3(x, FloorY + 0.12f, z), Quaternion.identity, new Vector3(0.75f, 0.24f, 0.75f));

			// Dumpsters (loot) in the pockets and along the walls; crates and pallets.
			var dumps = Child(l.Props, "AlleyDumpsters");
			DumpsterBuilder.Place(dumps, new Vector3(-14.5f, FloorY, 10.9f), 180f, "Dumpster_Yard");
			DumpsterBuilder.Place(dumps, new Vector3(-8f, FloorY, -3.2f + 0f), 0f, "Dumpster_S1");
			DumpsterBuilder.Place(dumps, new Vector3(-34f, FloorY, 20.9f), 180f, "Dumpster_S2_NE");
			DumpsterBuilder.Place(dumps, new Vector3(-61.25f, FloorY, 17.5f), 90f, "Dumpster_S2_NW");
			DumpsterBuilder.Place(dumps, new Vector3(-44f, FloorY, -25.2f), 0f, "Dumpster_S2_S");
			DumpsterBuilder.Place(dumps, new Vector3(-86f, FloorY, -25.2f), 0f, "Dumpster_S3");
			Crates(l.Props, (-21.5f, -2.6f), (-10.5f, 2.7f), (-36.5f, -16f), (-31.5f, 16f), (-55.5f, -8f), (-60.5f, 1f), (-74f, -19f), (-100f, -24.6f));
			Pallets(l.Props, (-17f, -2.7f, 0f), (-49f, -23.8f, 90f), (-60.6f, -14.5f, 0f), (-96f, -19.3f, 90f));
			var cans = AssetDatabase.LoadAssetAtPath<GameObject>($"{SuburbFolder}/Prop_TrashCans.prefab");
			if (cans != null)
				foreach (var (x, z) in new[] { (-12f, -3.4f), (-23.2f, 3.3f), (-37.3f, 2f), (-61f, -3f), (-79f, -25.3f) })
					Place(l.Props, cans, new Vector3(x, FloorY, z), 0f);
		}

		private static void Crates(Transform parent, params (float x, float z)[] spots)
		{
			var crate = AssetDatabase.LoadAssetAtPath<GameObject>(CratePrefabPath);
			if (crate == null)
				return;
			int i = 0;
			foreach (var (x, z) in spots)
			{
				var c = (GameObject)PrefabUtility.InstantiatePrefab(crate, parent);
				c.name = $"Crate_{++i}";
				c.transform.SetPositionAndRotation(new Vector3(x, FloorY, z), Quaternion.Euler(0f, 17f + i * 37f, 0f));
				c.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			}
		}

		private static void Pallets(Transform parent, params (float x, float z, float yaw)[] spots)
		{
			var pallet = AssetDatabase.LoadAssetAtPath<GameObject>(PalletPath);
			if (pallet == null)
				return;
			foreach (var (x, z, yaw) in spots)
				Place(parent, pallet, new Vector3(x, FloorY, z), yaw);
		}

		private static GameObject Place(Transform parent, GameObject prefab, Vector3 pos, float yaw)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
			return go;
		}

		// Traffic light: pole on the corner, mast arm over the road, three-lamp head (amber flashing), solid base.
		private static void TrafficLight(Transform decor, Transform props, Vector2 p, float yaw)
		{
			var rot = Quaternion.Euler(0f, yaw, 0f);
			var c = new Vector3(p.x, FloorY, p.y);
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cylinder, "Pole", decor, _signalBody, c + Vector3.up * 3f, id, new Vector3(0.2f, 6f, 0.2f));
			Primitive(PrimitiveType.Cube, "Arm", decor, _signalBody, c + rot * new Vector3(0f, 5.8f, 2.6f), rot, new Vector3(0.12f, 0.12f, 5.2f));
			var head = c + rot * new Vector3(0f, 5.2f, 4.6f);
			Primitive(PrimitiveType.Cube, "Head", decor, _signalBody, head, rot, new Vector3(0.4f, 1.1f, 0.35f));
			Primitive(PrimitiveType.Cube, "Red", decor, _signalBody, head + Vector3.up * 0.34f, rot, new Vector3(0.42f, 0.24f, 0.24f));
			Primitive(PrimitiveType.Cube, "Green", decor, _signalBody, head - Vector3.up * 0.34f, rot, new Vector3(0.42f, 0.24f, 0.24f));
			var s = Child(props, "TrafficLight");
			s.position = c;
			// Out of service: flashing amber (BlinkingLamp keeps it out of the static merge).
			var amber = Primitive(PrimitiveType.Cube, "Amber", s, _lampAmber, head - c, rot, new Vector3(0.42f, 0.24f, 0.24f));
			amber.AddComponent<BlinkingLamp>().Setup(_lampAmber, _signalBody, 1.2f, 0.5f);
			VenueKit.Solid(s.gameObject, new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 1.2f, 0.5f), blocksBullets: true);
		}

		// ================================================================== mission

		private static void BuildMission(Level l)
		{
			foreach (var (id, r) in new[] { (Z1, S1), (Z2, S2), (Z3, S3) })
				Zone(l.Mission, id, new Vector3(r.center.x, FloorY, r.center.y), new Vector3(r.width - 2f, 2f, r.height - 2f));
			// Crossroads: Main St + Elm St as two zones would be two ids — one box over the junction core and arms is enough
			// for "entered the crossroads" (the alley mouth opens onto Elm St at z −22).
			Zone(l.Mission, Z4, new Vector3(-128f, FloorY, -10f), new Vector3(18f, 2f, 56f));
			var exitAt = new Vector3(ExitGate.x - 8f, FloorY, 0f); // out on the open road beyond the west road block
			Zone(l.Mission, ZExit, exitAt, new Vector3(8f, 2f, 18f));
			Primitive(PrimitiveType.Cylinder, "ExitMarker", l.Mission, _exitMark, exitAt + Vector3.up * 0.03f,
				Quaternion.identity, new Vector3(4f, 0.01f, 4f)).AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var marker = AssetDatabase.LoadAssetAtPath<GameObject>(MarkerArrowPath);
			if (marker != null)
			{
				var arrows = Child(l.Root.transform, "Arrows");
				var go = (GameObject)PrefabUtility.InstantiatePrefab(marker, arrows);
				go.name = "Marker_ExitWest";
				go.transform.SetPositionAndRotation(new Vector3(ExitGate.x - 2f, FloorY, ExitGate.y), Quaternion.identity);
				var so = new SerializedObject(go.GetComponent<TutorialArrow>());
				var stages = so.FindProperty("_stages");
				stages.arraySize = 1;
				stages.GetArrayElementAtIndex(0).intValue = (int)DifficultyLevel.boss;
				so.ApplyModifiedPropertiesWithoutUndo();
				go.SetActive(false);
			}

			StageLootPoint(l.Loot, "S1_Start", new Vector3(-7f, FloorY, 1.5f), DifficultyLevel.level1, 1f, Ammo(Caliber.Mm9, 30));
			StageLootPoint(l.Loot, "S2_Entry", new Vector3(-34f, FloorY, -1.5f), DifficultyLevel.level2, 1.5f,
				Weapon("Shotgun"), Ammo(Caliber.Gauge12, 16), Health(25));
			StageLootPoint(l.Loot, "S3_Entry", new Vector3(-67f, FloorY, -22f), DifficultyLevel.level4, 1.4f,
				Grenade(), Grenade(), Ammo(Caliber.None, 30), Health(30));
			StageLootPoint(l.Loot, "S4_Entry", new Vector3(-126f, FloorY, -16f), DifficultyLevel.level6, 1.6f,
				Weapon("AR"), Ammo(Caliber.None, 60), Health(40));
			StageLootPoint(l.Loot, "S4_Centre", new Vector3(-128f, FloorY, 0f), DifficultyLevel.level8, 1.8f,
				Health(50), Grenade(), Grenade(), Ammo(Caliber.None, 80), Bonus("shield"));
			foreach (var p in new[]
			         {
				         V(-10f, 0f), V(-24f, -1f), V(-34f, 6f), V(-48f, -22f), V(-58f, -4f), V(-75f, -22f), V(-100f, -22f),
				         V(-128f, 6f), V(-143f, -2f), V(-128f, 30f), V(-128f, -32f), V(-104f, 3f),
			         })
				FallbackPoint(l, p);
		}

		// Ground outside the playable floor (visual): one asphalt plane, roads beyond the barricades, sidewalks along the
		// backdrop rows. Not baked, no shadows.
		private static void BuildGround(Level l, GroundPainter paint)
		{
			var plane = Primitive(PrimitiveType.Cube, "GroundPlane", l.Root.transform, _asphalt, new Vector3(-90f, FloorY - 0.06f, 0f),
				Quaternion.identity, new Vector3(280f, 0.02f, 220f));
			plane.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var r = plane.GetComponent<MeshRenderer>();
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.renderingLayerMask = FloorRenderingLayers;
			// Sidewalks along the roads beyond the barricades and yellow lines continuing.
			paint.Rect(_sidewalk, LySidewalk, -200f, -157f, 7f, 10f);
			paint.Rect(_sidewalk, LySidewalk, -200f, -157f, -10f, -7f);
			paint.Rect(_sidewalk, LySidewalk, -138f, -135f, -100f, -47f);
			paint.Rect(_sidewalk, LySidewalk, -121f, -118f, -100f, -47f);
			paint.Rect(_sidewalk, LySidewalk, -138f, -135f, 47f, 70f);
			paint.Rect(_sidewalk, LySidewalk, -121f, -118f, 47f, 70f);
			foreach (float off in new[] { -0.12f, 0.12f })
			{
				paint.Line(_lineYellow, LyLine, new Vector2(-210f, off), new Vector2(-158f, off), 0.12f);
				paint.Line(_lineYellow, LyLine, new Vector2(-128f + off, -48f), new Vector2(-128f + off, -100f), 0.12f);
			}
		}

		// ================================================================== sewer covers (Town_Sewer atlas)

		// Atlas cells (ArtSource/make_level_textures.py `sewer`): manhole, square drain, storm grate (157 of 256 px high).
		private static readonly Rect ManholeCell = new(0f, 0f, 0.25f, 1f);
		private static readonly Rect DrainCell = new(0.25f, 0f, 0.25f, 1f);
		private static readonly Rect StormCell = new(0.5f, 50f / 256f, 0.5f, 157f / 256f);

		// Round cast-iron manhole cover, turned per position so the pattern doesn't repeat.
		private static void Manhole(GroundPainter paint, float x, float z) =>
			paint.TexDisc(_sewer, LySewer, new Vector2(x, z), 0.42f, Mathf.Abs(x * 37f + z * 71f) % 360f, ManholeCell);

		// Square rusty drain in an alley: square to the street grid (0° / 90° only, so the grate pattern varies).
		private static void AlleyDrain(GroundPainter paint, float x, float z) =>
			paint.TexRect(_sewer, LySewer, new Vector2(x, z), new Vector2(0.6f, 0.6f), ((int)Mathf.Abs(x + z) & 1) * 90f, DrainCell);

		// Long storm grate in the gutter. (x, z) on the curb line: yaw 0 = curb along X (pushed towards z = 0),
		// yaw 90 = curb along Z (Elm St, pushed towards its centre line x = −128).
		private static void StormGrate(GroundPainter paint, float x, float z, float yaw)
		{
			const float off = 0.32f; // curb strip 0.15 + half the grate 0.14 + a gap
			var c = new Vector2(x, z) + (yaw == 0f ? new Vector2(0f, -Mathf.Sign(z) * off) : new Vector2(x < -128f ? off : -off, 0f));
			paint.TexRect(_sewer, LySewer, c, new Vector2(0.9f, 0.276f), yaw, StormCell);
		}

		// ================================================================== materials

		private static void CreateTownMaterials()
		{
			const string P = "Town_";
			_asphalt = Mat(P + "Asphalt", new Color(0.21f, 0.21f, 0.22f), 0f, 0.12f);
			LevelSurfaces.Tex(_asphalt, LevelTextures.Asphalt, new Color(0.21f, 0.21f, 0.22f), 3f);
			_sidewalk = Mat(P + "Sidewalk", new Color(0.56f, 0.55f, 0.52f), 0f, 0.12f);
			LevelSurfaces.Tex(_sidewalk, LevelTextures.Concrete, new Color(0.56f, 0.55f, 0.52f), 2.5f);
			_curb = Mat(P + "Curb", new Color(0.7f, 0.69f, 0.65f), 0f, 0.15f);
			LevelSurfaces.Tex(_curb, LevelTextures.Concrete, new Color(0.7f, 0.69f, 0.65f), 1.5f);
			_lineYellow = Mat(P + "LineYellow", new Color(0.92f, 0.72f, 0.15f), 0f, 0.25f);
			_lineWhite = Mat(P + "LineWhite", new Color(0.85f, 0.85f, 0.82f), 0f, 0.2f);
			_sewer = Mat(P + "Sewer", Color.white, 0.5f, 0.3f);
			LevelTextures.Apply(_sewer, LevelTextures.TownSewer, new Color(0.66f, 0.66f, 0.66f));
			_dirt = Mat(P + "Dirt", new Color(0.33f, 0.29f, 0.23f), 0f, 0.05f);
			LevelSurfaces.Tex(_dirt, LevelTextures.Concrete, new Color(0.33f, 0.29f, 0.23f), 2f);
			_grass = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/Diner_Grass.mat") ?? Mat("Diner_Grass", new Color(0.22f, 0.36f, 0.16f), 0f, 0.1f);

			// Walls: world-UV brick (2 m per texture; the colour brick keeps its colour, the painted one is tinted).
			_brickRed = Mat(P + "BrickRed", Color.white, 0f, 0.12f);
			LevelTextures.Apply(_brickRed, LevelTextures.BrickRed, new Color(0.95f, 0.92f, 0.9f), 0.5f);
			EnableWorldUv(_brickRed);
			_brickCream = BrickPainted(P + "BrickCream", new Color(0.78f, 0.72f, 0.6f));
			_brickSage = BrickPainted(P + "BrickSage", new Color(0.5f, 0.6f, 0.5f));
			_brickSlate = BrickPainted(P + "BrickSlate", new Color(0.36f, 0.38f, 0.42f));
			_brickTan = BrickPainted(P + "BrickTan", new Color(0.66f, 0.5f, 0.38f));
			_stucco = Mat(P + "Stucco", new Color(0.72f, 0.68f, 0.6f), 0f, 0.1f);
			LevelSurfaces.Tex(_stucco, LevelTextures.Stucco, new Color(0.72f, 0.68f, 0.6f), 2f);
			_trimStone = Mat(P + "TrimStone", new Color(0.82f, 0.79f, 0.7f), 0f, 0.2f);
			LevelSurfaces.Tex(_trimStone, LevelTextures.Concrete, new Color(0.82f, 0.79f, 0.7f), 2f);
			_trimDark = Mat(P + "TrimDark", new Color(0.24f, 0.22f, 0.2f), 0f, 0.25f);
			_roofTar = Mat(P + "RoofTar", new Color(0.36f, 0.355f, 0.34f), 0f, 0.1f); // gravel roof: light enough to read as "not floor"
			LevelSurfaces.Tex(_roofTar, LevelTextures.Concrete, new Color(0.36f, 0.355f, 0.34f), 3f);

			_glassShop = Mat(P + "GlassShop", new Color(0.16f, 0.2f, 0.24f), 0.2f, 0.92f, new Color(0.08f, 0.07f, 0.05f));
			LevelSurfaces.Tex(_glassShop, LevelTextures.GlassFrosted, new Color(0.16f, 0.2f, 0.24f), 1.5f);
			_glassWin = Mat(P + "GlassWindow", new Color(0.1f, 0.12f, 0.15f), 0.2f, 0.9f);
			_glassLit = Mat(P + "GlassLit", new Color(0.9f, 0.75f, 0.45f), 0f, 0.6f, new Color(1.1f, 0.8f, 0.4f));
			_frameWhite = Mat(P + "FrameWhite", new Color(0.86f, 0.85f, 0.8f), 0f, 0.3f);
			_frameDark = Mat(P + "FrameDark", new Color(0.09f, 0.09f, 0.1f), 0.3f, 0.35f);
			_frameGreen = Mat(P + "FrameGreen", new Color(0.12f, 0.25f, 0.18f), 0.1f, 0.3f);
			_doorMetal = Mat(P + "DoorMetal", new Color(0.18f, 0.3f, 0.24f), 0.5f, 0.35f);
			_shutter = Mat(P + "Shutter", new Color(0.55f, 0.56f, 0.57f), 0.5f, 0.35f);
			LevelTextures.Apply(_shutter, LevelTextures.MetalCorrugated, LevelTextures.TintFor(LevelTextures.MetalCorrugated, new Color(0.55f, 0.56f, 0.57f)));
			_awnRed = Mat(P + "AwningRed", new Color(0.62f, 0.1f, 0.1f), 0f, 0.3f);
			_awnGreen = Mat(P + "AwningGreen", new Color(0.12f, 0.36f, 0.22f), 0f, 0.3f);
			_awnBlue = Mat(P + "AwningBlue", new Color(0.14f, 0.26f, 0.5f), 0f, 0.3f);
			_awnCream = Mat(P + "AwningCream", new Color(0.85f, 0.8f, 0.68f), 0f, 0.3f);
			_signBack = Mat(P + "SignBack", new Color(0.12f, 0.12f, 0.13f), 0.3f, 0.3f);
			_stencils = StencilMaterial(P + "Stencils");
			_signs = Mat(P + "Signs", Color.white, 0f, 0.25f, new Color(0.18f, 0.18f, 0.18f));
			LevelTextures.Apply(_signs, LevelTextures.TownSigns, Color.white);
			_signs.SetTexture("_EmissionMap", LevelTextures.Load(LevelTextures.TownSigns));
			_doorsAtlas = Mat(P + "DoorsAtlas", Color.white, 0.3f, 0.3f);
			LevelTextures.Apply(_doorsAtlas, LevelTextures.TownDoors, new Color(0.9f, 0.9f, 0.9f));
			_windowsAtlas = Mat(P + "WindowsAtlas", Color.white, 0f, 0.45f);
			LevelTextures.Apply(_windowsAtlas, LevelTextures.TownWindows, new Color(0.85f, 0.85f, 0.85f));
			_iron = Mat(P + "Iron", new Color(0.07f, 0.07f, 0.075f), 0.6f, 0.3f);
			// Wall utility boxes + rooftop condensers: one atlas (make_level_textures.py utility, UtilityCell).
			_utility = UtilityAtlas.Material(P + "Utility", new Color(0.92f, 0.92f, 0.92f));
			// Conduits, drain pipes, roof vents (mesh UVs: streaks along the pipe).
			_galv = Mat(P + "Galvanized", new Color(0.6f, 0.61f, 0.62f), 0.6f, 0.4f);
			LevelTextures.Apply(_galv, LevelTextures.MetalGalvanized,
				LevelTextures.TintFor(LevelTextures.MetalGalvanized, new Color(0.6f, 0.61f, 0.62f)));
			// Water tank: the old-boards texture tinted brown, grain along V = upright staves, 4 tiles round.
			_tankWood = Mat(P + "TankWood", new Color(0.36f, 0.25f, 0.16f), 0f, 0.15f);
			LevelTextures.Apply(_tankWood, LevelTextures.WoodPaintedWhite,
				LevelTextures.TintFor(LevelTextures.WoodPaintedWhite, new Color(0.36f, 0.25f, 0.16f)));
			_tankWood.SetTextureScale("_BaseMap", new Vector2(4f, 1f));
			_tankWood.SetTextureScale("_MainTex", new Vector2(4f, 1f));

			_chainLink = Mat(P + "ChainLink", new Color(0.62f, 0.64f, 0.66f), 0.6f, 0.4f);
			HockeyLevelBuilder.ConfigureNetMaterial(_chainLink, LoadNetTexture());
			_chainLink.SetTextureScale("_BaseMap", Vector2.one);
			_chainLink.SetTextureScale("_MainTex", Vector2.one);
			_chainLink.SetColor("_BaseColor", new Color(0.62f, 0.64f, 0.66f));
			_postMetal = Mat(P + "PostMetal", new Color(0.55f, 0.57f, 0.58f), 0.7f, 0.45f);
			LevelTextures.Apply(_postMetal, LevelTextures.MetalGalvanized,
				LevelTextures.TintFor(LevelTextures.MetalGalvanized, new Color(0.55f, 0.57f, 0.58f)));
			_corrugated = Mat(P + "Corrugated", new Color(0.46f, 0.47f, 0.46f), 0.4f, 0.3f);
			LevelSurfaces.Tex(_corrugated, LevelTextures.MetalCorrugated, new Color(0.46f, 0.47f, 0.46f), 1.5f);
			_jersey = Mat(P + "Jersey", new Color(0.66f, 0.65f, 0.61f), 0f, 0.12f);
			LevelSurfaces.Tex(_jersey, LevelTextures.Concrete, new Color(0.66f, 0.65f, 0.61f), 2f);
			_sandbag = Mat(P + "Sandbag", new Color(0.52f, 0.47f, 0.36f), 0f, 0.05f);
			LevelSurfaces.Tex(_sandbag, LevelTextures.Sandbags, new Color(0.52f, 0.47f, 0.36f), 1.4f);
			_signalBody = Mat(P + "SignalBody", new Color(0.16f, 0.2f, 0.15f), 0.4f, 0.35f);
			_lampRed = Mat(P + "SignalRed", new Color(1f, 0.15f, 0.1f), 0f, 0.5f, new Color(2.4f, 0.25f, 0.15f));
			_lampAmber = Mat(P + "LampAmber", new Color(1f, 0.7f, 0.3f), 0f, 0.5f, new Color(1.6f, 1.0f, 0.35f));
			_lampGreen = Mat(P + "SignalGreen", new Color(0.2f, 1f, 0.4f), 0f, 0.5f, new Color(0.2f, 1.4f, 0.5f));
			AssetDatabase.SaveAssets();
		}

		// Stencil ads: RGBA atlas (make_level_textures.py stencils), alpha clip = chipped paint showing the brick through;
		// mips keep the alpha coverage so the text doesn't erode with distance.
		private static Material StencilMaterial(string name)
		{
			if (AssetImporter.GetAtPath(StencilsTexture) is TextureImporter importer &&
			    (importer.alphaSource != TextureImporterAlphaSource.FromInput || !importer.mipMapsPreserveCoverage ||
			     importer.maxTextureSize != 1024))
			{
				importer.textureType = TextureImporterType.Default;
				importer.sRGBTexture = true;
				importer.alphaSource = TextureImporterAlphaSource.FromInput;
				importer.alphaIsTransparency = true;
				importer.mipmapEnabled = true;
				importer.mipMapsPreserveCoverage = true;
				importer.alphaTestReferenceValue = 0.5f;
				importer.maxTextureSize = 1024;
				importer.wrapMode = TextureWrapMode.Clamp;
				importer.textureCompression = TextureImporterCompression.Compressed;
				importer.SaveAndReimport();
			}
			var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(StencilsTexture);
			if (texture == null)
				Debug.LogWarning($"[TownLevelBuilder] {StencilsTexture} not found: run ArtSource/make_level_textures.py stencils.");
			var m = Mat(name, Color.white, 0f, 0.08f);
			m.SetTexture("_BaseMap", texture);
			m.SetTexture("_MainTex", texture);
			m.SetFloat("_AlphaClip", 1f);
			m.SetFloat("_Cutoff", 0.5f);
			m.EnableKeyword("_ALPHATEST_ON");
			m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
			EditorUtility.SetDirty(m);
			return m;
		}

		private static Material BrickPainted(string name, Color average)
		{
			var m = Mat(name, average, 0f, 0.12f);
			LevelSurfaces.Tex(m, LevelTextures.BrickPainted, average, 2f);
			return m;
		}

		private static void EnableWorldUv(Material m)
		{
			if (m.shader.keywordSpace.FindKeyword("_CROWDS_WORLD_UV").isValid)
				m.EnableKeyword("_CROWDS_WORLD_UV");
			EditorUtility.SetDirty(m);
		}

		private static Texture2D LoadNetTexture()
		{
			var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{MaterialFolder}/Textures/GoalNet.png");
			return tex != null ? tex : HockeyLevelBuilder.BuildNetTexture();
		}
	}
}
