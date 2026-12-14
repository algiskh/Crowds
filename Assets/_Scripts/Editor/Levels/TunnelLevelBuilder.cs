using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// The tutorial "Тоннель под шоссе" (Level_00_Tunnel) — Tools ▸ Crowds ▸ Levels ▸ Build Tunnel Level. A jammed road
	/// tunnel, 156 × 14 m, running toward −X = up the screen, with a night street in front of it (TunnelLevelBuilder.Street.cs).
	/// The first playable level of the story, right after cutscene K1 (LevelDefinition.CutsceneBefore). One lesson per stage, with a
	/// separate objective line for touch (DifficultyStage.ObjectiveTouch):
	///   tutorial  the street: Ray gets out of his pickup unarmed, takes the pistol at the sheriff's car (LootCollected: Pistol)
	///   level1    into the tunnel (PlayerInZone)
	///   level2    the way in caves in (TunnelCollapse); walk between the cars (PlayerInZone)
	///   level3    3 Slow out of a service door: shoot (quota + MobsCleared)
	///   level4    ammo behind an open car (LootCollected: Ammo), reload
	///   level5    parcels of a mail truck block the gap: strike them (BreakablesCleared: TunnelParcels, melee only)
	///   level6    overturned ice cream truck: ice, Fast slide toward the player
	///   level7    overturned pickup: oil + grenades, a Slow crowd wades through it
	///   level8    the lights go out (TunnelLights), a horde comes from behind: shotgun, speed boost, run to the exit
	/// A medkit and a shield lie on the way without stages of their own. Three chain-link fences (LevelGate, folding into the walls) keep the player
	/// from outrunning the lessons; they open on their stage and stay open. Mob doors are only in the −Z wall (the far
	/// one for the camera). Safe to re-run. See Docs/TutorialLevelFeature.md ▸ Tunnel.
	/// </summary>
	public static partial class TunnelLevelBuilder
	{
		private const string Log = "[TunnelLevelBuilder]";
		private const string Name = "Level_00_Tunnel";
		internal const string PrefabPath = "Assets/_Prefabs/Levels/" + Name + ".prefab";
		private const string ConfigPath = "Assets/_Data/Levels/Configs/Level_Tunnel.asset";
		private const string DefinitionName = "Level_Tunnel";
		private const string DisplayName = "Тоннель под шоссе";
		private const string VehicleFolder = "Assets/_Prefabs/Vehicles";
		private const string ParcelsPrefabPath = "Assets/_Prefabs/Breakables/PalletBoxes.prefab";
		private const string ParcelsConfigSource = "Assets/_Data/Breakables/PalletBoxes.asset";
		private const string ParcelsConfigPath = "Assets/_Data/Breakables/TunnelParcels.asset";
		private const string ParcelsId = "TunnelParcels";

		private const float HalfW = 7f, XStart = 0f, XEnd = -156f;
		private const float Face = HalfW - WallThickness * 0.5f;  // inner wall face
		private const float FarWallH = 3.2f, NearWallH = 2.2f;     // −Z (seen), +Z (between the camera and the road)
		private const float G1 = -41f, G2 = -84f, G3 = -113f;
		private const float TruckX = -51f;                         // the mail truck and its parcels
		private const float DoorW = 3f, DoorH = 2.6f;
		private const float DoorShoot = -33f, DoorIce = -80f, DoorOilA = -101f, DoorOilB = -108.5f, DoorRun = -133f;
		private const float IceX0 = -76f, IceX1 = -62f, IceZ0 = -5.6f, IceZ1 = 5.6f, IceCorner = 3.5f, IceGrip = 3f;

		private static Material _asphalt, _tiles, _tilesCap, _band, _white, _yellow, _lampOn, _lampOff, _housing, _signGreen,
			_daylight, _kerb, _rubble, _ice, _scoopPink, _scoopMint, _scoopCream, _box, _melee, _bagBrown, _bagBlue, _bagRed;
		private static MeshRenderer _lampGlass;

		[MenuItem("Tools/Crowds/Levels/Build Tunnel Level")]
		public static void Build()
		{
			Init();
			EnsureFolder(PropFolder);
			TutorialLevelBuilder.CreateTutorialMaterials();
			CreateLevelMaterials();
			CreateStreetMaterials();
			BuildCollapseEffects();

			var gate = BuildFenceGate();
			var oil = AssetDatabase.LoadAssetAtPath<GameObject>(PropFolder + "/OilSlick.prefab") ?? BuildOilSlickPrefab();
			var floorArrow = AssetDatabase.LoadAssetAtPath<GameObject>(TutorialLevelBuilder.ArrowFloorPath) ??
			                 TutorialLevelBuilder.BuildFloorArrowPrefab();
			var marker = AssetDatabase.LoadAssetAtPath<GameObject>(TutorialLevelBuilder.ArrowMarkerPath) ??
			             TutorialLevelBuilder.BuildMarkerArrowPrefab();
			var parcels = BuildParcelsConfig();

			var config = BuildConfig();
			var l = Begin(Name, _asphalt, new Rect(XEnd, -HalfW, XStart - XEnd, HalfW * 2f),
				new Rect(XStart, StreetZ0, StreetFloorEnd, StreetZ1 - StreetZ0));
			BuildShell(l);
			BuildStreet(l);
			BuildGates(l, gate);
			BuildZones(l);
			BuildLoot(l);
			BuildSpawns(l);
			BuildCars(l);
			BuildParcels(l, parcels);
			BuildIce(l);
			BuildOil(l, oil);
			BuildArrows(l, floorArrow, marker);
			BuildLight(l);
			int dropped = VehicleGapFixer.Resolve(l.Props, t => t.parent != null && t.parent.name == "Cars");
			if (dropped > 0)
				Debug.LogWarning($"{Log} {dropped} car(s) dropped: misleading gaps.");

			var prefab = VenueKit.Finish(l, config, V(PickupX + 0.2f, PickupZ - 2.1f), -90f, PrefabPath);
			Definition(prefab, DefinitionName, DisplayName);
			var definition = new SerializedObject(AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/{DefinitionName}.asset"));
			definition.FindProperty("_cutsceneBefore").stringValue = System.IO.Path.GetFileNameWithoutExtension(CallCutsceneBuilder.ScenePath);
			definition.ApplyModifiedPropertiesWithoutUndo();
			AndroidBuild.ApplyScenes(); // the cutscene must be in the build settings
			LevelSurfaces.ApplyLevel(PrefabPath); // void mask, then the render pass + minimap
			FootstepSurfaceBaker.Bake(PrefabPath);
			TireTracks.Apply(PrefabPath);
			TruckCargo.Apply(PrefabPath);
			AssetDatabase.SaveAssets();
			CampaignSetup.Apply();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {PrefabPath}");
		}

		// ================================================================== config

		private static LevelConfig BuildConfig()
		{
			var cleared = new[] { MobsCleared() };
			var pistol = TutorialLevelBuilder.LootCollected("LootCollected_Pistol", LootType.Weapon, "Pistol");
			var inside = Condition<PlayerInZoneConditionWrapper>("PlayerInZone_TunnelInside", "_zoneId", "tn_inside");
			var moved = Condition<PlayerInZoneConditionWrapper>("PlayerInZone_TunnelMove", "_zoneId", "tn_move");
			var exit = Condition<PlayerInZoneConditionWrapper>("PlayerInZone_TunnelExit", "_zoneId", "tn_exit");
			var ammo = TutorialLevelBuilder.LootCollected("LootCollected_Ammo", LootType.Ammo, null);
			var parcels = Condition<BreakablesClearedConditionWrapper>("BreakablesCleared_TunnelParcels", "_configId", ParcelsId);

			var stages = new List<DifficultyStage>
			{
				Lines(Step(DifficultyLevel.tutorial, 0f, new[] { pistol }, null),
					"Пробка до самого тоннеля. Подойди к машине шерифа: {Move} — ходить",
					"Пробка до самого тоннеля. Подойди к машине шерифа: веди левым пальцем, чтобы идти", ArrivalLines(), 0.7f),
				Lines(Step(DifficultyLevel.level1, 0f, new[] { inside }, null), "Джоди ждёт на том конце. Заходи в тоннель", null, PistolLines(), 0.3f),
				Lines(Step(DifficultyLevel.level2, 0f, new[] { moved }, null),
					"Въезд завалило. Выбирайся к свету на другом конце тоннеля: {Move} — ходить, мышь — целиться",
					"Въезд завалило. Выбирайся к свету на другом конце тоннеля: веди левым пальцем, чтобы идти",
					CaveInLines(), 1.7f),
				Lines(TutorialLevelBuilder.Quota(DifficultyLevel.level3, 1.5f, 1.4f, cleared, null, ("Slow", 3)),
					"Зомби из служебной двери! Наведи прицел и стреляй — {Attack}. Не подпускай их вплотную",
					"Зомби из служебной двери! Герой целится и стреляет сам, а ты отходи и держи дистанцию"),
				Lines(Step(DifficultyLevel.level4, 0f, new[] { ammo }, null),
					"В машине остались патроны, забери. Перезарядка — {Reload}",
					"В машине остались патроны, забери. Мало в магазине — нажми кнопку с патронами"),
				Lines(Step(DifficultyLevel.level5, 0f, new[] { parcels }, null),
					"Проход завален посылками, пули их не берут. Подойди вплотную и бей — {Melee}",
					"Проход завален посылками, пули их не берут. Подойди вплотную и нажми кнопку удара"),
				Lines(TutorialLevelBuilder.Quota(DifficultyLevel.level6, 2f, 1.2f, cleared, null, ("Fast", 4)),
					"Мороженое растаяло и застыло льдом. На нём заносит и тебя, и зомби — стреляй, пока они скользят", null),
				Lines(TutorialLevelBuilder.Quota(DifficultyLevel.level7, 3.5f, 0.45f, cleared, null, ("Slow", 10)),
					"Толпа вязнет в масле. Подбери гранаты, зажми {Throw}, наведи на толпу и отпусти",
					"Толпа вязнет в масле. Подбери гранаты, зажми кнопку гранаты, наведи на толпу и отпусти"),
				Lines(new DifficultyStage
					{
						// The chase: the timer only limits the spawning, the stage ends at the exit.
						DifficultyLevel = DifficultyLevel.level8,
						DifficultyTimer = 16f,
						SpeedMultiplier = 1.8f,
						InterSpawnCooldown = 0.35f,
						RestTime = 1.5f,
						EndConditions = new[] { exit },
						ShowTimer = false,
						SpawnOnlyWhileTimer = true,
						EndOnConditions = true,
					},
					"Свет погас, сзади орда! Хватай дробовик и ускорение — и беги к выходу", null),
				VenueKit.Finish(),
			};
			var config = Config(ConfigPath, stages, new Vector2(2.5f, 42f), new[] { "__none__" },
				new[] { "shield", "speedup", "rage" });
			SetField(config, "_allowBloodPools", false); // the ice and oil lessons need a clean floor
			SetField(config, "_allowPerkCards", false);  // lessons first
			SetField(config, "_startUnarmed", true);     // the pistol lies at the sheriff's car
			EditorUtility.SetDirty(config);
			return config;
		}

		private static DifficultyStage Lines(DifficultyStage stage, string keys, string touch, DialogueConfig dialogue = null, float delay = 0.5f)
		{
			stage.Dialogue = dialogue;
			stage.DialogueDelay = delay;
			stage.Objective = keys;
			stage.ObjectiveTouch = touch;
			return stage;
		}

		// Melee-only copy of the cardboard pallet stack: two strikes each.
		private static BreakableConfig BuildParcelsConfig()
		{
			if (AssetDatabase.LoadAssetAtPath<BreakableConfig>(ParcelsConfigPath) == null &&
			    !AssetDatabase.CopyAsset(ParcelsConfigSource, ParcelsConfigPath))
			{
				Debug.LogError($"{Log} Can't copy {ParcelsConfigSource} → {ParcelsConfigPath}");
				return null;
			}
			var config = AssetDatabase.LoadAssetAtPath<BreakableConfig>(ParcelsConfigPath);
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = ParcelsId;
			so.FindProperty("_maxHealth").floatValue = 50f;
			so.FindProperty("_damageableBy").intValue = (int)BreakableDamageSources.Melee;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			return config;
		}

		// ================================================================== shell

		private static readonly float[] Doors = { DoorShoot, DoorIce, DoorOilA, DoorOilB, DoorRun };

		private static void BuildShell(Level l)
		{
			// −Z wall with the service doors; the rest is solid.
			WallWithGaps(l.Walls, "Far", new Vector2(XStart, -HalfW), new Vector2(XEnd, -HalfW), FarWallH, _tiles, _tilesCap, DoorW,
				-DoorShoot, -DoorIce, -DoorOilA, -DoorOilB, -DoorRun);
			WallSeg(l.Walls, "Near", new Vector2(XStart, HalfW), new Vector2(XEnd, HalfW), NearWallH, _tiles, _tilesCap);
			WallSeg(l.Walls, "ExitEnd", new Vector2(XEnd, -HalfW), new Vector2(XEnd, HalfW), FarWallH, _tiles, _tilesCap);

			// Road paint: lane lines (one-way tube), edge lines, hazard stripes under the fences.
			var paint = new GroundPainter();
			foreach (float z in new[] { -2.2f, 2.2f })
				for (float x = XStart - 2f; x > XEnd + 3f; x -= 5f)
					paint.Rect(_white, 0.012f, x - 2f, x, z - 0.07f, z + 0.07f);
			foreach (float z in new[] { -5.9f, 5.9f })
				paint.Rect(_yellow, 0.012f, XEnd + 1f, XStart - 0.4f, z - 0.07f, z + 0.07f);
			foreach (float g in new[] { G1, G2, G3 })
				for (int i = 0; i < 20; i++)
				{
					float w = Face / 10f, z = -Face + w * i;
					paint.Rect(i % 2 == 0 ? _hazard : _hazardDark, 0.022f, g - 0.45f, g + 0.45f, z, z + w);
				}
			paint.Build(l.Props, Name + "_Paint");

			var temp = new GameObject("Dressing");
			var id = Quaternion.identity;
			float len = XStart - XEnd, mid = (XStart + XEnd) * 0.5f;
			foreach (float side in new[] { -1f, 1f })
				Primitive(PrimitiveType.Cube, "Kerb", temp.transform, _kerb, new Vector3(mid, FloorY + 0.04f, side * (Face - 0.2f)), id,
					new Vector3(len - 1f, 0.08f, 0.4f));
			// Orange band and cable tray on the far wall, skipping the doors.
			float from = XStart - 0.5f;
			foreach (float d in Doors)
			{
				WallBand(temp.transform, from, d + DoorW * 0.5f + 0.35f);
				from = d - DoorW * 0.5f - 0.35f;
			}
			WallBand(temp.transform, from, XEnd + 0.5f);

			// Lamps: the housings go into the dressing, the glasses into one mesh that TunnelLights switches off.
			var glow = new GameObject("Glow");
			for (float x = XStart - 4f; x > XEnd + 3f; x -= 6f)
			{
				if (NearDoor(x, 1.2f))
					continue;
				Primitive(PrimitiveType.Cube, "Housing", temp.transform, _housing, new Vector3(x, FloorY + 2.75f, -Face + 0.1f), id,
					new Vector3(2.2f, 0.24f, 0.2f));
				Primitive(PrimitiveType.Cube, "Glass", glow.transform, _lampOn, new Vector3(x, FloorY + 2.73f, -Face + 0.22f), id,
					new Vector3(2f, 0.16f, 0.06f));
			}

			// Evacuation signs: a white arrow toward the exit on green.
			foreach (float x in new[] { -15f, -45f, -70f, -92f, -120f, -142f })
			{
				Primitive(PrimitiveType.Cube, "SignBox", temp.transform, _housing, new Vector3(x, FloorY + 1.9f, -Face + 0.05f), id,
					new Vector3(1.3f, 0.5f, 0.1f));
				Primitive(PrimitiveType.Cube, "Sign", temp.transform, _signGreen, new Vector3(x, FloorY + 1.9f, -Face + 0.11f), id,
					new Vector3(1.2f, 0.4f, 0.04f));
				Primitive(PrimitiveType.Cube, "Shaft", temp.transform, _white, new Vector3(x + 0.05f, FloorY + 1.9f, -Face + 0.14f), id,
					new Vector3(0.7f, 0.07f, 0.02f));
				foreach (float s in new[] { -1f, 1f })
					Primitive(PrimitiveType.Cube, "Head", temp.transform, _white,
						new Vector3(x - 0.25f, FloorY + 1.9f + s * 0.07f, -Face + 0.14f), Quaternion.Euler(0f, 0f, s * 45f),
						new Vector3(0.24f, 0.07f, 0.02f));
			}

			// The way out: a wall of daylight in a portal frame.
			Primitive(PrimitiveType.Cube, "Daylight", temp.transform, _daylight, new Vector3(XEnd + 0.46f, FloorY + 1.45f, 0f), id,
				new Vector3(0.08f, 2.9f, 10f));
			foreach (float side in new[] { -1f, 1f })
				Primitive(PrimitiveType.Cube, "Jamb", temp.transform, _kerb, new Vector3(XEnd + 0.6f, FloorY + 1.5f, side * 5.3f), id,
					new Vector3(0.5f, 3f, 0.6f));
			Primitive(PrimitiveType.Cube, "Lintel", temp.transform, _hazard, new Vector3(XEnd + 0.6f, FloorY + 3.05f, 0f), id,
				new Vector3(0.5f, 0.3f, 11.2f));

			// Parcels thrown out of the mail truck, loose on the road.
			for (int i = 0; i < 12; i++)
			{
				float s = 0.28f + Rnd(i * 4.7f) * 0.32f;
				Primitive(PrimitiveType.Cube, "Parcel", temp.transform, _box,
					new Vector3(TruckX + 2.2f + Rnd(i * 6.1f) * 3.2f, FloorY + s * 0.35f, 5.4f - Rnd(i * 2.9f) * 10f),
					Quaternion.Euler(0f, Rnd(i * 8.3f) * 360f, 0f), new Vector3(s * 1.3f, s * 0.7f, s));
			}
			Luggage(temp.transform);
			Combine(temp, l.Props, Name + "_Dressing", false);
			_lampGlass = Combine(glow, l.Props, Name + "_Lamps", false).GetComponent<MeshRenderer>();
		}

		// What the people dropped on the run: suitcases (a body, two straps, a handle) and traffic cones at the wrecks.
		private static void Luggage(Transform parent)
		{
			int i = 0;
			foreach (var (x, z, yaw) in new[]
			         {
				         (23.4f, -2.6f, 25f), (15.8f, -2.3f, 110f), (9.2f, 2.6f, 60f), (-8.6f, 3.6f, 15f), (-14.5f, 2.2f, 20f), (-15.3f, 2.9f, 75f), (-16.5f, -3.9f, 140f), (-22.6f, -2.8f, 30f), (-24f, 5.6f, 100f),
				         (-30.5f, 5.7f, 15f), (-40f, 4.6f, 60f), (-48.5f, 5.7f, 160f), (-57f, 5.2f, 45f), (-82.5f, 5.4f, 10f),
				         (-86f, -5.6f, 120f), (-94f, -5.5f, 70f), (-111f, 4.9f, 35f), (-118f, 1.9f, 95f), (-123.5f, -5.4f, 25f),
				         (-131f, 5.6f, 130f), (-140.5f, 5.3f, 50f), (-142f, -5.3f, 80f),
			         })
			{
				var bag = Child(parent, "Bag");
				float s = 0.8f + Rnd(i * 3.3f) * 0.4f;
				bag.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
				var body = (i++ % 4) switch { 0 => _bagBrown, 1 => _bagBlue, 2 => _bagRed, _ => _bagBrown };
				Primitive(PrimitiveType.Cube, "Body", bag, body, new Vector3(0f, 0.12f * s, 0f), Quaternion.identity, new Vector3(0.72f, 0.24f, 0.46f) * s);
				foreach (float k in new[] { -0.2f, 0.2f })
					Primitive(PrimitiveType.Cube, "Strap", bag, _housing, new Vector3(k * s, 0.12f * s, 0f), Quaternion.identity,
						new Vector3(0.06f, 0.26f, 0.48f) * s);
				Primitive(PrimitiveType.Cube, "Handle", bag, _housing, new Vector3(0f, 0.14f * s, 0.26f * s), Quaternion.identity,
					new Vector3(0.22f, 0.05f, 0.06f) * s);
			}
			foreach (var (x, z) in new[] { (-57f, -1.2f), (-58.6f, -0.6f), (-60.4f, -0.4f), (-90.4f, 2.2f), (-92.2f, 1.8f), (-94.4f, 6f), (-9.2f, 1.4f), (7.2f, -1.9f), (7.6f, 2.5f), (2f, -2.2f), (1.8f, 2.6f) })
			{
				Primitive(PrimitiveType.Cube, "ConeBase", parent, _band, new Vector3(x, FloorY + 0.03f, z), Quaternion.Euler(0f, x * 40f, 0f),
					new Vector3(0.4f, 0.05f, 0.4f));
				for (int k = 0; k < 3; k++)
					Primitive(PrimitiveType.Cylinder, "Cone", parent, k == 1 ? _white : _band, new Vector3(x, FloorY + 0.14f + k * 0.17f, z),
						Quaternion.identity, new Vector3(0.28f - k * 0.08f, 0.09f, 0.28f - k * 0.08f));
			}
		}

		private static bool NearDoor(float x, float margin)
		{
			foreach (float d in Doors)
				if (Mathf.Abs(x - d) < DoorW * 0.5f + margin)
					return true;
			return false;
		}

		private static void WallBand(Transform parent, float x0, float x1)
		{
			float len = x0 - x1;
			if (len < 0.4f)
				return;
			float mid = (x0 + x1) * 0.5f;
			Primitive(PrimitiveType.Cube, "Band", parent, _band, new Vector3(mid, FloorY + 1.15f, -Face + 0.02f), Quaternion.identity,
				new Vector3(len, 0.35f, 0.04f));
			Primitive(PrimitiveType.Cube, "Tray", parent, _housing, new Vector3(mid, FloorY + 2.45f, -Face + 0.13f), Quaternion.identity,
				new Vector3(len, 0.08f, 0.26f));
		}

		// ================================================================== mission

		private static void BuildGates(Level l, GameObject gate)
		{
			var gates = Child(l.Root.transform, "Gates");
			TutorialLevelBuilder.TunnelGate(gate, gates, G1, "tng1", DifficultyLevel.level5, "Ограждение раздвинулось");
			TutorialLevelBuilder.TunnelGate(gate, gates, G2, "tng2", DifficultyLevel.level7, "Ограждение раздвинулось");
			TutorialLevelBuilder.TunnelGate(gate, gates, G3, "tng3", DifficultyLevel.level8, "Последнее ограждение раздвинулось!");
		}

		// A chain-link fence across the whole road: two leaves that fold into the side walls when their stage comes. Bullets
		// pass, like through every other fence; the housings at the walls and the floor rail stay.
		private static GameObject BuildFenceGate()
		{
			const float fenceH = 2.4f, length = Face + 0.04f;
			TownLevelBuilder.PrepareFences();
			var temp = new GameObject("Leaf");
			var scrap = new GameObject("Scrap");
			Mesh mesh;
			Material[] materials;
			try
			{
				TownLevelBuilder.ChainFence(temp.transform, scrap.transform, Vector2.zero, new Vector2(length, 0f), fenceH);
				var baked = Combine(temp, scrap.transform, "TunnelFence_Leaf", false);
				mesh = baked.GetComponent<MeshFilter>().sharedMesh;
				materials = baked.GetComponent<MeshRenderer>().sharedMaterials;
			}
			finally
			{
				Object.DestroyImmediate(scrap);
			}

			return SavePrefab(PropFolder + "/TunnelFence.prefab", root =>
			{
				root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var gate = root.AddComponent<LevelGate>();
				var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
				obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
				obstacle.center = new Vector3(0f, 1f, 0f);
				obstacle.size = new Vector3(HalfW * 2f, 2f, 0.6f);
				obstacle.carving = true;
				obstacle.carveOnlyStationary = false;

				var id = Quaternion.identity;
				Primitive(PrimitiveType.Cube, "Rail", root.transform, _housing, new Vector3(0f, 0.035f, 0f), id, new Vector3(Face * 2f, 0.03f, 0.14f));
				var panel = Child(root.transform, "Panel");
				var leaves = new Transform[2];
				for (int i = 0; i < 2; i++)
				{
					float side = i == 0 ? -1f : 1f;
					Primitive(PrimitiveType.Cube, "Housing", root.transform, _band, new Vector3(side * (Face - 0.12f), fenceH * 0.5f + 0.05f, 0f), id,
						new Vector3(0.3f, fenceH + 0.1f, 0.42f));
					var leaf = leaves[i] = Child(panel, i == 0 ? "LeafA" : "LeafB");
					// The mesh runs along +X from its pivot at the wall, with its foot at FloorY.
					leaf.SetLocalPositionAndRotation(new Vector3(side * Face, -FloorY, 0f), Quaternion.Euler(0f, side < 0f ? 0f : 180f, 0f));
					leaf.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
					var r = leaf.gameObject.AddComponent<MeshRenderer>();
					r.sharedMaterials = materials;
					r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
					r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
					r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				}

				var so = new SerializedObject(gate);
				so.FindProperty("_panel").objectReferenceValue = panel;
				so.FindProperty("_obstacle").objectReferenceValue = obstacle;
				so.FindProperty("_openTime").floatValue = 1.6f;
				var fold = so.FindProperty("_foldLeaves");
				fold.arraySize = 2;
				for (int i = 0; i < 2; i++)
					fold.GetArrayElementAtIndex(i).objectReferenceValue = leaves[i];
				so.ApplyModifiedPropertiesWithoutUndo();
			});
		}

		private static void BuildZones(Level l)
		{
			void Across(string id, float x0, float x1) =>
				Zone(l.Mission, id, V((x0 + x1) * 0.5f, 0f), new Vector3(Mathf.Abs(x0 - x1), 2f, HalfW * 2f)); // wall to wall
			Across("tn_street", StreetEnd, XStart + 0.5f);
			Across("tn_inside", -8.6f, -11.6f);
			Across("tn_move", -21f, -25f);
			Across("tn_a", XStart - 0.5f, G1 + 0.5f);
			Across("tn_b", G1 - 0.5f, G2 + 0.5f);
			Across("tn_c", G2 - 0.5f, G3 + 0.5f);
			Across("tn_d", G3 - 0.5f, XEnd + 0.5f);
			Across("tn_exit", XEnd + 7.5f, XEnd + 0.5f);

			foreach (var p in new[]
			         {
				         V(-26f, 2.5f), V(-37f, 0f), V(-46f, 0f), V(-59f, 3.5f), V(-78f, 2f), V(-87f, 2f), V(-98f, 0f), V(-110f, 3f),
				         V(-118f, 0f), V(-140f, 0f),
			         })
				FallbackPoint(l, p);
		}

		private static void BuildLoot(Level l)
		{
			StageLootPoint(l.Loot, "Pistol", V(PistolX, PistolZ), DifficultyLevel.tutorial, 0f, Weapon("Pistol"));
			StageLootPoint(l.Loot, "Ammo", V(-33.4f, 3.6f), DifficultyLevel.level4, 0.6f, Ammo(Caliber.Mm9, 30));
			StageLootPoint(l.Loot, "Medkit", V(-55f, 3f), DifficultyLevel.level6, 0.5f, Health(40));
			StageLootPoint(l.Loot, "Grenades", V(-87.5f, -1.5f), DifficultyLevel.level7, 1f, Grenade(), Grenade(), Grenade());
			StageLootPoint(l.Loot, "OilAmmo", V(-87.5f, 2.2f), DifficultyLevel.level7, 0.6f, Ammo(Caliber.Mm9, 30));
			StageLootPoint(l.Loot, "Shield", V(-110f, 0f), DifficultyLevel.level8, 0.5f, Bonus("shield"));
			StageLootPoint(l.Loot, "Run", V(-116f, 0.6f), DifficultyLevel.level8, 1f,
				Weapon("Shotgun"), Ammo(Caliber.Gauge12, 24), Bonus("speedup"));
		}

		private static void BuildSpawns(Level l)
		{
			var doors = Child(l.Props, "ServiceDoors");
			void Door(string area, float x, params MobEntry[] mobs) =>
				Spawn(l.Spawns, area, MobDoor(doors, $"Door_{area}", new Vector3(x, FloorY, -HalfW), Vector3.forward, DoorW, 4f, DoorH,
					_tilesCap, fatmen: false), mobs);
			Door("Shoot", DoorShoot, Mob("Slow", 1, (DifficultyLevel.level3, 1.5f)));
			Door("Ice", DoorIce, Mob("Fast", 1, (DifficultyLevel.level6, 1.5f)));
			// The oil doors are also where the horde comes from at the end.
			var oil = new[]
			{
				Mob("Slow", 3, (DifficultyLevel.level7, 0.9f), (DifficultyLevel.level8, 2f)),
				Mob("Fast", 2, (DifficultyLevel.level8, 0.9f)),
				Mob("CheerZombie", 1, (DifficultyLevel.level8, 2.4f)),
			};
			Door("OilA", DoorOilA, oil);
			Door("OilB", DoorOilB, oil);
			Door("Run", DoorRun, Mob("Fast", 1, (DifficultyLevel.level8, 4f)));
		}

		// ================================================================== cars

		private static void BuildCars(Level l)
		{
			var cars = Child(l.Props, "Cars");
			// (vehicle, footprint centre x, z, yaw). Pile-ups: the cars of a pair touch, so the pair reads as one block (a
			// narrow gap would look open but be shut) and the free side alternates — the way winds.
			foreach (var (name, x, z, yaw) in new[]
			         {
				         ("Sedan_Red", -11.5f, 4.45f, 6f), ("Pickup_Teal", -12.2f, -0.2f, 172f),            // pass on −Z
				         ("Sedan_Silver", -19.6f, -5.3f, 95f), ("PickupOld_Teal", -19.2f, -1.9f, 12f),     // pass on +Z
				         ("Sedan_Red", -26f, -5.2f, 88f), ("Sedan_Navy", -28f, 5.1f, 92f),
				         ("PickupOld_Rust", -37f, 4.9f, 266f),                                            // the ammo is at its tail
				         ("Pickup_Teal", -45.5f, 5.1f, 265f),
				         ("Sedan_Silver", -71f, 5.1f, 283f), ("PickupOld_Rust", -79f, 5f, 88f),            // the first is stuck in the ice
				         ("Sedan_Navy", -90f, -5.1f, 91f), ("Sedan_Silver", -107f, 5.1f, 268f),
				         ("Pickup_Red", -120f, 4.2f, 10f), ("Sedan_Navy", -120.8f, -0.35f, 178f),          // run: pass on −Z
				         ("Truck_Mail", -127.5f, -4.2f, 352f), ("Sedan_Red", -127f, 0.15f, 12f),          // pass on +Z
				         ("PickupOld_Teal", -138f, 4.1f, 170f), ("Sedan_Silver", -137.4f, -0.45f, 6f),     // pass on −Z
				         ("Sedan_Navy", -145.5f, -5f, 268f), ("Pickup_Teal", -147f, 5f, 92f),
			         })
				Car(cars, name, x, z, yaw);

			// Fixed: the gap fixer must not remove these.
			var wrecks = Child(l.Props, "Wrecks");
			Car(wrecks, "Truck_Mail", TruckX, -4.35f, 2f);
			Car(wrecks, "Sedan_Silver", TruckX - 0.2f, 4.6f, 4f);
			Overturned(wrecks, "Truck_IceCream", -60f, -4.4f, 262f, 1f);
			Overturned(wrecks, "Pickup_Red", -93f, 4.6f, 278f, -1f);
		}

		internal static GameObject Car(Transform parent, string name, float x, float z, float yaw)
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{name}.prefab");
			if (prefab == null)
			{
				Debug.LogError($"{Log} {name} is missing in {VehicleFolder}.");
				return new GameObject(name);
			}
			var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
			go.name = name;
			go.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			// (x, z) is the centre of the footprint: the pickups' pivots are off centre.
			if (go.TryGetComponent<UnityEngine.AI.NavMeshObstacle>(out var obstacle))
			{
				var centre = go.transform.TransformPoint(obstacle.center);
				go.transform.position += new Vector3(x - centre.x, 0f, z - centre.z);
			}
			return go;
		}

		// On its side (side = which one, ±1); (x, z) = the centre of the footprint it lies on.
		private static void Overturned(Transform parent, string name, float x, float z, float yaw, float side)
		{
			var go = Car(parent, name, x, z, yaw);
			go.name = name + "_Overturned";
			var obstacle = go.GetComponent<UnityEngine.AI.NavMeshObstacle>();
			if (obstacle == null)
				return;
			go.transform.rotation = Quaternion.Euler(0f, yaw, 90f * side);
			var centre = go.transform.TransformPoint(obstacle.center);
			// The obstacle box is padded by 0.1 m a side, so the body touches the road with the half width less that.
			go.transform.position += new Vector3(x, FloorY + obstacle.size.x * 0.5f - 0.13f, z) - centre;
		}

		// The gap between the mail truck and the sedan across the road: two parcel stacks, melee only.
		private static void BuildParcels(Level l, BreakableConfig config)
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ParcelsPrefabPath);
			if (prefab == null || config == null)
			{
				Debug.LogError($"{Log} {ParcelsPrefabPath} or its config is missing — the melee lesson can't end.");
				return;
			}
			int n = 0;
			foreach (var (z, yaw) in new[] { (-1.05f, 94f), (1.1f, 84f) })
			{
				var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, l.Props);
				go.name = $"Parcels_{++n}";
				go.transform.SetPositionAndRotation(V(TruckX, z), Quaternion.Euler(0f, yaw, 0f));
				go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var so = new SerializedObject(go.GetComponent<Breakable>());
				so.FindProperty("_config").objectReferenceValue = config;
				so.FindProperty("_overrideLoot").boolValue = true;
				so.FindProperty("_lootCount").intValue = 0;
				so.FindProperty("_lootTable").arraySize = 0;
				so.ApplyModifiedPropertiesWithoutUndo();
				Primitive(PrimitiveType.Cylinder, "MeleeMark", l.Props, _melee, new Vector3(TruckX + 1.5f, FloorY + 0.02f, z),
					Quaternion.identity, new Vector3(1.6f, 0.01f, 1.6f)).AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			}
		}

		// Melted and refrozen ice cream: an IceRink zone with rounded corners, the same shape painted, scoops near the truck.
		private static void BuildIce(Level l)
		{
			float cx = (IceX0 + IceX1) * 0.5f, cz = (IceZ0 + IceZ1) * 0.5f;
			var paint = new GroundPainter();
			var shape = new List<Vector2>();
			foreach (var (sx, sz, a0) in new[] { (1f, 1f, 0f), (-1f, 1f, 90f), (-1f, -1f, 180f), (1f, -1f, 270f) })
			{
				var c = new Vector2(cx + sx * ((IceX1 - IceX0) * 0.5f - IceCorner), cz + sz * ((IceZ1 - IceZ0) * 0.5f - IceCorner));
				for (int i = 0; i <= 8; i++)
					shape.Add(c + Dir(a0 + i * 90f / 8f) * IceCorner);
			}
			paint.Poly(_ice, 0.032f, shape);
			int k = 0;
			foreach (var (x, z, r) in new[]
			         {
				         (-62.6f, -3.6f, 1.1f), (-63.8f, -2.3f, 0.8f), (-62.4f, -1.5f, 0.7f), (-64.9f, -4.1f, 0.9f), (-61.8f, -0.2f, 0.5f),
				         (-65.6f, -2.4f, 0.5f),
			         })
			{
				var scoop = (k % 3) switch { 0 => _scoopPink, 1 => _scoopMint, _ => _scoopCream };
				paint.Disc(scoop, 0.045f + k * 0.011f, new Vector2(x, z), r, 20);
				k++;
			}
			paint.Build(l.Props, Name + "_Ice");

			var zone = Child(l.Props, "IceZone");
			zone.position = V(cx, cz);
			var rink = zone.gameObject.AddComponent<IceRink>();
			SetField(rink, "_size", new Vector2(IceX1 - IceX0, IceZ1 - IceZ0));
			SetField(rink, "_cornerRadius", IceCorner);
			SetField(rink, "_linger", 0.1f);
			SetField(rink, "_modifiers", new Modifier[]
			{
				new TractionModifier { Id = ModifierConstants.TractionIce, Source = BuffSource.Environment, Value = IceGrip },
			});
			EditorUtility.SetDirty(rink);
		}

		private static void BuildOil(Level l, GameObject prefab)
		{
			int n = 0;
			foreach (var (x, z, radius, seed, yaw) in new[]
			         {
				         (-95.5f, 3f, 2.2f, 5, 0f), (-97f, -1.2f, 2.6f, 17, 70f), (-96f, -4.6f, 1.7f, 29, 140f),
				         (-101.5f, 2.6f, 2.5f, 41, 30f), (-102.5f, -2.6f, 2.3f, 53, 200f),
			         })
			{
				var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, l.Props);
				go.name = $"OilSlick_{++n}";
				go.transform.SetPositionAndRotation(new Vector3(x, FloorY + 0.03f, z), Quaternion.Euler(0f, yaw, 0f));
				var so = new SerializedObject(go.GetComponent<OilSlick>());
				so.FindProperty("_radius").floatValue = radius;
				so.FindProperty("_seed").intValue = seed;
				so.ApplyModifiedPropertiesWithoutUndo();
			}
		}

		// ================================================================== arrows, light

		private static void BuildArrows(Level l, GameObject floor, GameObject marker)
		{
			var arrows = Child(l.Root.transform, "Arrows");
			void Path(DifficultyLevel stage, params (float x, float z)[] points)
			{
				for (int i = 0; i < points.Length; i++)
				{
					// Each chevron points at the next one (the last keeps the direction of the last leg).
					var from = points[Mathf.Min(i, points.Length - 2)];
					var to = points[Mathf.Min(i + 1, points.Length - 1)];
					float yaw = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
					var go = (GameObject)PrefabUtility.InstantiatePrefab(floor, arrows);
					go.name = $"Arrow_{stage}_{i + 1}";
					go.transform.SetPositionAndRotation(new Vector3(points[i].x, FloorY + 0.1f, points[i].z), Quaternion.Euler(0f, yaw, 0f));
					TutorialLevelBuilder.SetupArrow(go, stage, i * 0.18f);
				}
			}
			void Mark(DifficultyLevel stage, float x, float z, float lift = 0f) =>
				TutorialLevelBuilder.Marker(marker, arrows, stage, new Vector3(x, FloorY + lift, z));

			Path(DifficultyLevel.tutorial, (24f, -1.6f), (20.5f, -2.1f), (17f, -2f), (13.5f, -2.1f), (10f, -1.6f));
			Mark(DifficultyLevel.tutorial, PistolX, PistolZ);
			Path(DifficultyLevel.level1, (4.2f, 0.4f), (1f, 0f), (-2.5f, -0.4f), (-6f, -1.2f));
			Path(DifficultyLevel.level2, (-8.5f, -2f), (-11.5f, -4.5f), (-15f, -3.5f), (-17f, 0.6f), (-19.5f, 3.6f), (-23f, 2.6f));
			Mark(DifficultyLevel.level4, -33.4f, 3.6f);
			Path(DifficultyLevel.level5, (-38f, 0f), (-41.5f, 0f), (-45f, 0f));
			Mark(DifficultyLevel.level5, TruckX, -1.05f, 0.6f);
			Mark(DifficultyLevel.level5, TruckX, 1.1f, 0.6f);
			Path(DifficultyLevel.level6, (-54f, 0.5f), (-57.5f, 1.5f));
			Path(DifficultyLevel.level7, (-81f, 0f), (-84.5f, 0f));
			Mark(DifficultyLevel.level7, -87.5f, -1.5f);
			Mark(DifficultyLevel.level8, -116f, 0.6f);
			Path(DifficultyLevel.level8, (-110f, 0f), (-113.5f, 0f), (-117.5f, -3f), (-121f, -4.4f), (-124f, 0.5f), (-126.5f, 4.3f),
				(-130.5f, 3.6f), (-134f, -2f), (-137.5f, -4.4f), (-141.5f, -2.5f), (-145f, 0f), (-149f, 0.5f));
		}

		private static void BuildLight(Level l)
		{
			// Sodium-lamp gloom; the same post volume as the menu (bloom on the lamps).
			var light = l.Root.AddComponent<NightLighting>();
			SetField(light, "_sunColor", new Color(1f, 0.83f, 0.62f));
			SetField(light, "_sunIntensity", 0.8f);
			SetField(light, "_ambientSky", new Color(0.42f, 0.37f, 0.31f));
			SetField(light, "_ambientEquator", new Color(0.30f, 0.26f, 0.22f));
			SetField(light, "_ambientGround", new Color(0.12f, 0.11f, 0.11f));
			SetField(light, "_fogColor", new Color(0.03f, 0.03f, 0.035f));
			SetField(light, "_fogDensity", 0.009f);
			SetField(light, "_playerLightIntensity", 1.6f);
			SetField(light, "_profile", AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(NeonUiBuilder.VolumeProfilePath));

			StreetLight(l, light);

			var lamps = l.Root.AddComponent<TunnelLights>();
			SetField(lamps, "_blackoutStage", DifficultyLevel.level8);
			SetField(lamps, "_lamps", _lampGlass);
			SetField(lamps, "_offMaterial", _lampOff);
			SetField(lamps, "_lighting", light);

			// Daylight falling in through the exit: the only real light of the level.
			var sun = Child(l.Mission, "ExitLight");
			sun.position = new Vector3(XEnd + 3f, FloorY + 2.6f, 0f);
			var point = sun.gameObject.AddComponent<Light>();
			point.type = LightType.Point;
			point.color = new Color(0.9f, 0.95f, 1f);
			point.intensity = 14f;
			point.range = 17f;
			point.shadows = LightShadows.None;
		}

		// ================================================================== materials

		private static Material Lvl(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{name}.mat");

		private static Material Textured(string name, string texture, Color average, float smoothness, float metres)
		{
			var m = Mat(name, average, 0f, smoothness);
			LevelSurfaces.Tex(m, texture, average, metres);
			return m;
		}

		private static void CreateLevelMaterials()
		{
			_asphalt = Textured("Tunnel_Asphalt", LevelTextures.Asphalt, new Color(0.25f, 0.25f, 0.26f), 0.25f, 3f);
			_tiles = Textured("Tunnel_Tiles", LevelTextures.TileWhite, new Color(0.62f, 0.58f, 0.48f), 0.35f, 3f);
			_kerb = Textured("Tunnel_Kerb", LevelTextures.Concrete, new Color(0.5f, 0.5f, 0.48f), 0.15f, 2f);
			_rubble = Textured("Tunnel_Rubble", LevelTextures.Concrete, new Color(0.42f, 0.41f, 0.39f), 0.1f, 2f);
			_tilesCap = Mat("Tunnel_Cap", new Color(0.22f, 0.22f, 0.22f), 0f, 0.15f);
			_band = Mat("Tunnel_Band", new Color(0.78f, 0.34f, 0.08f), 0f, 0.3f);
			_lampOn = Mat("Tunnel_LampOn", new Color(1f, 0.86f, 0.6f), 0f, 0.2f, new Color(2.6f, 1.9f, 1f));
			_lampOff = Mat("Tunnel_LampOff", new Color(0.16f, 0.15f, 0.13f), 0f, 0.3f);
			_signGreen = Mat("Tunnel_SignGreen", new Color(0.05f, 0.5f, 0.2f), 0f, 0.2f, new Color(0.05f, 0.9f, 0.35f));
			_daylight = Mat("Tunnel_Daylight", new Color(0.95f, 0.97f, 1f), 0f, 0f, new Color(2.2f, 2.35f, 2.6f));
			_ice = Textured("Tunnel_Ice", LevelTextures.Ice, new Color(1f, 0.92f, 0.8f), 0.6f, 5f);
			_bagBrown = Mat("Tunnel_BagBrown", new Color(0.36f, 0.22f, 0.12f), 0f, 0.3f);
			_bagBlue = Mat("Tunnel_BagBlue", new Color(0.14f, 0.24f, 0.42f), 0f, 0.3f);
			_bagRed = Mat("Tunnel_BagRed", new Color(0.5f, 0.1f, 0.1f), 0f, 0.3f);
			_scoopPink = Mat("Tunnel_ScoopPink", new Color(0.95f, 0.6f, 0.68f), 0f, 0.45f);
			_scoopMint = Mat("Tunnel_ScoopMint", new Color(0.62f, 0.88f, 0.74f), 0f, 0.45f);
			_scoopCream = Mat("Tunnel_ScoopCream", new Color(0.95f, 0.89f, 0.74f), 0f, 0.45f);
			_white = Lvl("Tutorial_PaintWhite");
			_yellow = Lvl("Tutorial_PaintYellow");
			_housing = Lvl("Tutorial_LampHousing");
			_melee = Lvl("Tutorial_MeleeMark");
			_box = Lvl("Mall_BoxKraftDark");
		}

		private static float Rnd(float seed) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f + 3.7f) * 43758.5453f, 1f);
	}
}
