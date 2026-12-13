using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.TutorialLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Second tutorial level "Учебный полигон" (Level_00b_Tutorial2) — Tools ▸ Crowds ▸ Levels ▸ Build Tutorial 2 Level. The same
	/// 10 m service tunnel kit as the first tutorial (runs toward −X = up the screen, gated lesson rooms, objective
	/// banner + scene arrows), teaching what the first one doesn't:
	///   tutorial  S0 — walk to the first gate (PlayerInZone)
	///   level1    R1 — ice: cross the slippery patch (PlayerInZone past it), ammo waits behind it
	///   level2    R1 — oil slows everyone: shoot 3 Fast zombies while they wade through it (quota + MobsCleared)
	///   level3    R2 — pick up grenades (LootCollected: Grenade)
	///   level4    R2 — a crate barricade only explosions break: throw (BreakablesCleared: TutorialBarricade);
	///                  a NoGrenades fallback hands out a new grenade if every one missed (no softlock)
	///   level5    R3 — toxic zombies: rifle + medkit, 3 Toxic (quota + MobsCleared)
	///   level6    R4 — pick up Rage (LootCollected: Bonus 'rage')
	///   level7    R4 — a Slow crowd: strike them down with melee under Rage (quota + MobsCleared)
	///   level8    exit — walk out (PlayerInZone 'exit') → finish
	/// Gates open on their stage and stay open. The level gets the void (LevelSurfaces) like the other closed levels.
	/// See Docs/TutorialLevelFeature.md ▸ Tutorial 2.
	/// </summary>
	public static class Tutorial2LevelBuilder
	{
		private const string Log = "[Tutorial2LevelBuilder]";
		internal const string PrefabPath = "Assets/_Prefabs/Levels/Level_00b_Tutorial2.prefab";
		private const string FloorMesh = "Assets/_Prefabs/Levels/Meshes/Level_00b_Tutorial2_Floor.asset";
		internal const string ConfigPath = "Assets/_Data/Levels/Configs/Level_Tutorial2.asset";
		internal const string DefinitionPath = "Assets/_Data/Levels/Definitions/Level_Tutorial2.asset";
		private const string CrateConfigSource = "Assets/_Data/Breakables/Crate.asset";
		private const string BarricadeConfigPath = "Assets/_Data/Breakables/TutorialBarricade.asset";
		private const string GatePrefabPath = PropFolder + "/LevelGate.prefab";
		private const string ArrowFloorPath = PropFolder + "/TutorialArrow_Floor.prefab";
		private const string ArrowMarkerPath = PropFolder + "/TutorialArrow_Marker.prefab";

		internal const string DisplayName = "Учебный полигон";
		private const string BarricadeId = "TutorialBarricade";

		// Tunnel along −X; gate lines between the rooms.
		private const float XStart = 0f, XEnd = -170f;
		private const float G1 = -16f, G2 = -56f, G3 = -84f, G4 = -120f, G5 = -156f;
		// R1: ice patch, then oil.
		private const float IceX0 = -34f, IceX1 = -20f, IceHalfZ = 4.4f;
		private const float IceGrip = 3f;          // TractionModifier, m/s² (the hockey rink value)
		// R2: the crate barricade (two staggered rows across the tunnel).
		private const float BarricadeX = -76f;

		private static Material _ice;
		private static readonly Color IceColor = new(0.46f, 0.58f, 0.68f);

		[MenuItem("Tools/Crowds/Levels/Build Tutorial 2 Level")]
		public static void Build()
		{
			EnsureFolder(MaterialFolder);
			EnsureFolder(PropFolder);
			EnsureFolder(ConditionFolder);
			CreateMaterials();
			CreateTutorialMaterials();
			// Cold blue-grey, half-glossy: a near-white glossy slab blew out to pure white under the tunnel's sun.
			_ice = Mat("Tutorial2_Ice", IceColor, 0f, 0.6f);
			_ice.SetColor("_BaseColor", IceColor);
			_ice.SetColor("_Color", IceColor);
			_ice.SetFloat("_Smoothness", 0.6f);
			EditorUtility.SetDirty(_ice);

			var gate = AssetDatabase.LoadAssetAtPath<GameObject>(GatePrefabPath) ?? BuildGatePrefab();
			var floorArrow = AssetDatabase.LoadAssetAtPath<GameObject>(ArrowFloorPath) ?? BuildFloorArrowPrefab();
			var markerArrow = AssetDatabase.LoadAssetAtPath<GameObject>(ArrowMarkerPath) ?? BuildMarkerArrowPrefab();
			var oilSlick = AssetDatabase.LoadAssetAtPath<GameObject>(PropFolder + "/OilSlick.prefab") ?? BuildOilSlickPrefab();
			var barricadeConfig = BuildBarricadeConfig();

			var config = BuildConfig();
			var prefab = BuildLevel(config, gate, floorArrow, markerArrow, oilSlick, barricadeConfig);
			if (prefab != null)
				BuildDefinition(prefab);
			LevelSurfaces.ApplyLevel(PrefabPath); // tiles, broken tiles in the toxic room, void mask

			AssetDatabase.SaveAssets();
			CampaignSetup.Apply();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {PrefabPath}");
		}

		// ================================================================== config

		private static LevelConfig BuildConfig()
		{
			var mobsCleared = Condition<MobsClearedConditionWrapper>("MobsCleared", null, null);
			var atMove = Condition<PlayerInZoneConditionWrapper>("PlayerInZone_Tut2Move", "_zoneId", "t2_move");
			var pastIce = Condition<PlayerInZoneConditionWrapper>("PlayerInZone_Tut2IceExit", "_zoneId", "t2_ice_exit");
			var atExit = Condition<PlayerInZoneConditionWrapper>("PlayerInZone_Tut2Exit", "_zoneId", "t2_exit");
			var grenades = LootCollected("LootCollected_Grenade", LootType.Grenade, null);
			var rage = LootCollected("LootCollected_Rage", LootType.Bonus, "rage");
			var barricade = Condition<BreakablesClearedConditionWrapper>("BreakablesCleared_TutorialBarricade",
				"_configId", BarricadeId);
			var lowAmmo = Condition<NoAmmoAroundConditionWrapper>("LowAmmoNoneAround", p =>
			{
				p.FindPropertyRelative("_sameCaliberOnly").boolValue = true;
				p.FindPropertyRelative("_lowAmmoThreshold").intValue = 3;
			});
			var noGrenades = Condition<NoGrenadesConditionWrapper>("NoGrenades_TutorialBarricade", "_whileBreakableId",
				BarricadeId);

			var config = LoadOrCreate<LevelConfig>(ConfigPath);
			var cleared = new[] { mobsCleared };
			var stages = new List<DifficultyStage>
			{
				Step(DifficultyLevel.tutorial, 0f, new[] { atMove },
					"Учебный полигон. Здесь — гранаты, токсики, ярость и скользкий пол. Иди к воротам"),
				Step(DifficultyLevel.level1, 0f, new[] { pastIce },
					"Лёд! На нём скользишь: разгон и торможение идут с заносом. Перейди каток"),
				Quota(DifficultyLevel.level2, 2f, 1.2f, cleared,
					"Масло замедляет всех — и тебя, и зомби. Перестреляй быстрых, пока они вязнут в масле",
					("Fast", 3)),
				Step(DifficultyLevel.level3, 0f, new[] { grenades },
					"Дальше завал из ящиков — ни пуля, ни кулак его не возьмут. Подбери гранаты"),
				Step(DifficultyLevel.level4, 0f, new[] { barricade },
					"Зажми {Throw}, наведи прицел на ящики и отпусти — граната летит по дуге и взрывается"),
				Quota(DifficultyLevel.level5, 2.5f, 1.8f, cleared,
					"Токсики живучие, а касание отравляет. Возьми автомат и не подпускай их — отходи и стреляй",
					("Toxic", 3)),
				Step(DifficultyLevel.level6, 0f, new[] { rage },
					"Ярость: удар — {Melee} — валит обычного зомби с одного раза. Подбери её"),
				Quota(DifficultyLevel.level7, 0.5f, 0.45f, cleared,
					"Толпа! Бей врукопашную — {Melee}, пока ярость не кончилась", ("Slow", 10)),
				Step(DifficultyLevel.level8, 0f, new[] { atExit },
					"Полигон пройден. Иди к выходу"),
				Step(DifficultyLevel.finish, 0f, null, null),
			};
			SetField(config, "_difficultyStages", stages);

			var fallback = new AdditionalLootConfig();
			fallback.AdditionalLoot[lowAmmo] = new[] { Ammo(Caliber.None, FallbackAmmoCount) };
			fallback.AdditionalLoot[noGrenades] = new[] { Grenade() };
			SetField(config, "_AdditionalLootConfigs", new List<AdditionalLootConfig> { fallback });
			SetField(config, "_sectorMode", SectorMode.Sliding);
			SetField(config, "_activeSectorRadius", 1);
			SetField(config, "_spawnDistance", new Vector2(2.5f, 40f));
			SetField(config, "_allowBloodPools", false); // tight tunnel, and the ice/oil lesson needs a clean floor
			SetField(config, "_allowPerkCards", false); // lessons first: no campaign perk cards
			SetField(config, "_allowedMobWeaponDrops", new[] { "__none__" });
			SetField(config, "_bannedMobBonusIds", new[] { "shield", "speedup", "rage" });
			EditorUtility.SetDirty(config);
			return config;
		}

		// Grenade-only crate: a copy of Crate with its own id. 30 HP = the grenade's edge damage, so every crate inside
		// the 3.5 m blast breaks; bullets / melee / mob contact do nothing.
		private static BreakableConfig BuildBarricadeConfig()
		{
			if (AssetDatabase.LoadAssetAtPath<BreakableConfig>(BarricadeConfigPath) == null &&
			    !AssetDatabase.CopyAsset(CrateConfigSource, BarricadeConfigPath))
			{
				Debug.LogError($"{Log} Can't copy {CrateConfigSource} → {BarricadeConfigPath}");
				return null;
			}
			var config = AssetDatabase.LoadAssetAtPath<BreakableConfig>(BarricadeConfigPath);
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = BarricadeId;
			so.FindProperty("_maxHealth").floatValue = 30f;
			so.FindProperty("_damageableBy").intValue = (int)BreakableDamageSources.Explosion;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			return config;
		}

		// ================================================================== level

		private static GameObject BuildLevel(LevelConfig config, GameObject gate, GameObject floorArrow,
			GameObject markerArrow, GameObject oilSlick, BreakableConfig barricadeConfig)
		{
			var root = new GameObject("Level_00b_Tutorial2");
			try
			{
				var levelRoot = root.AddComponent<LevelRoot>();

				// --- Floor: one sector ---
				var floorGo = new GameObject("Floor");
				floorGo.transform.SetParent(root.transform, false);
				var sector = floorGo.AddComponent<FloorSector>();
				var mesh = BuildFloorMesh(new[] { new Rect(XEnd, -HalfW, XStart - XEnd, HalfW * 2f) }, FloorMesh);
				var slab = new GameObject("FloorMesh");
				slab.transform.SetParent(floorGo.transform, false);
				slab.AddComponent<MeshFilter>().sharedMesh = mesh;
				var slabRenderer = slab.AddComponent<MeshRenderer>();
				slabRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(FloorMaterialPath);
				slabRenderer.renderingLayerMask = FloorRenderingLayers;

				// --- Walls ---
				var gateLines = new[] { G1, G2, G3, G4, G5 };
				var walls = Child(root.transform, "Walls");
				WallX(walls, "North", HalfW, XEnd, XStart);
				WallX(walls, "South", -HalfW, XEnd, XStart);
				WallZ(walls, "StartEnd", XStart, -HalfW, HalfW);
				WallZ(walls, "ExitEnd", XEnd, -HalfW, HalfW);
				foreach (float g in gateLines)
				{
					WallZ(walls, $"Gate{g:0}_S", g, -HalfW, -GateWidth / 2f);
					WallZ(walls, $"Gate{g:0}_N", g, GateWidth / 2f, HalfW);
				}

				// --- Gates (open on their stage, stay open) ---
				var gates = Child(root.transform, "Gates");
				TunnelGate(gate, gates, G1, "t2g1", DifficultyLevel.level1, "Ворота открыты");
				TunnelGate(gate, gates, G2, "t2g2", DifficultyLevel.level3, "Проход открыт");
				TunnelGate(gate, gates, G3, "t2g3", DifficultyLevel.level5, "Проход открыт");
				TunnelGate(gate, gates, G4, "t2g4", DifficultyLevel.level6, "Проход открыт");
				TunnelGate(gate, gates, G5, "t2g5", DifficultyLevel.level8, "Выход открыт!");

				// --- Zones, start, exit ---
				var mission = Child(root.transform, "Mission");
				Zone(mission, "t2_move", new Vector3(-13.5f, FloorY, 0), new Vector3(5f, 2, 9));
				Zone(mission, "t2_ice_exit", new Vector3(IceX0 - 3f, FloorY, 0), new Vector3(4f, 2, 9));
				Zone(mission, "t2_r1", new Vector3((G1 + G2) / 2f, FloorY, 0), new Vector3(G1 - G2 - 1f, 2, 9));
				Zone(mission, "t2_r2", new Vector3((G2 + G3) / 2f, FloorY, 0), new Vector3(G2 - G3 - 1f, 2, 9));
				Zone(mission, "t2_r3", new Vector3((G3 + G4) / 2f, FloorY, 0), new Vector3(G3 - G4 - 1f, 2, 9));
				Zone(mission, "t2_r4", new Vector3((G4 + G5) / 2f, FloorY, 0), new Vector3(G4 - G5 - 1f, 2, 9));
				Zone(mission, "t2_exit", new Vector3((G5 + XEnd) / 2f, FloorY, 0), new Vector3(10f, 2, HalfW * 2f)); // wall to wall
				var exitMark = Primitive(PrimitiveType.Cylinder, "ExitMarker", mission, _exitMark,
					new Vector3((G5 + XEnd) / 2f, FloorY + 0.02f, 0), Quaternion.identity, new Vector3(4f, 0.01f, 4f));
				exitMark.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var start = Child(mission, "PlayerStart");
				start.SetPositionAndRotation(new Vector3(-3f, FloorY, 0f), Quaternion.Euler(0, -90, 0));

				// --- Lesson loot ---
				var loot = Child(root.transform, "StageLoot");
				StageLootPoint(loot, "AmmoPastIce", new Vector3(IceX0 - 3f, FloorY, 0f), DifficultyLevel.level1, 1f,
					Ammo(Caliber.Mm9, 30));
				StageLootPoint(loot, "Grenades", new Vector3(-61f, FloorY, 0f), DifficultyLevel.level3, 1.2f,
					Grenade(), Grenade(), Grenade());
				StageLootPoint(loot, "Rifle", new Vector3(-89f, FloorY, 0f), DifficultyLevel.level5, 1.5f,
					Weapon("AR"), Ammo(Caliber.Cal556, 90), Health(40), Grenade());
				StageLootPoint(loot, "Rage", new Vector3(-125f, FloorY, 0f), DifficultyLevel.level6, 1f, Bonus("rage"));

				// Fallback points (AdditionalSpawn): ammo drops anywhere, the grenade fallback in front of the barricade.
				var fallbackPoints = Child(root.transform, "FallbackPoints");
				foreach (var pos in new[]
				         {
					         new Vector3(-40, FloorY, 3), new Vector3(-62, FloorY, -3), new Vector3(-66, FloorY, 3),
					         new Vector3(-92, FloorY, -3), new Vector3(-100, FloorY, 3), new Vector3(-128, FloorY, -3),
				         })
				{
					var point = Child(fallbackPoints, $"FallbackPoint_{fallbackPoints.childCount + 1}");
					point.position = pos;
					point.gameObject.tag = AdditionalSpawnTag;
				}

				var props = Child(root.transform, "Props");
				var spawns = Child(root.transform, "SpawnPoints");

				// --- R1: ice patch (IceRink zone + a pale glossy slab), then oil slicks in front of the Fast pipes ---
				BuildIce(props);
				int slickIndex = 0;
				foreach (var (pos, radius, seed, yaw) in new[]
				         {
					         (new Vector3(-41.5f, FloorY + 0.012f, 2.3f), 2.2f, 5, 0f),
					         (new Vector3(-42.5f, FloorY + 0.012f, -2.2f), 2.1f, 17, 70f),
					         (new Vector3(-46.5f, FloorY + 0.012f, 0.4f), 2.5f, 29, 140f),
					         (new Vector3(-50.5f, FloorY + 0.012f, -2.4f), 2.0f, 41, 30f),
					         (new Vector3(-50f, FloorY + 0.012f, 2.6f), 1.9f, 53, 200f),
				         })
				{
					var slickGo = (GameObject)PrefabUtility.InstantiatePrefab(oilSlick, props);
					slickGo.name = $"OilSlick_{++slickIndex}";
					slickGo.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
					var sso = new SerializedObject(slickGo.GetComponent<OilSlick>());
					sso.FindProperty("_radius").floatValue = radius;
					sso.FindProperty("_seed").intValue = seed;
					sso.ApplyModifiedPropertiesWithoutUndo();
				}
				var r1 = new[] { Mob("Fast", 1, (DifficultyLevel.level2, 2f)) };
				foreach (var (x, side) in new[] { (-54f, 1f), (-54f, -1f) })
					PipeSpawn(props, spawns, "R1", x, side, r1);

				// --- R2: grenade-only crate barricade across the tunnel ---
				BuildBarricade(props, barricadeConfig);

				// --- R3: toxic zombies out of the far pipes ---
				var r3 = new[] { Mob("Toxic", 1, (DifficultyLevel.level5, 3f)) };
				foreach (var (x, side) in new[] { (-110f, 1f), (-116f, -1f) })
					PipeSpawn(props, spawns, "R3", x, side, r3);

				// --- R4: a Slow crowd from both walls ---
				var r4 = new[] { Mob("Slow", 1, (DifficultyLevel.level7, 1.6f)) };
				foreach (var (x, side) in new[] { (-136f, 1f), (-136f, -1f), (-145f, 1f), (-145f, -1f), (-152f, 1f), (-152f, -1f) })
					PipeSpawn(props, spawns, "R4", x, side, r4);

				// --- Arrows ---
				var arrows = Child(root.transform, "Arrows");
				Chain(floorArrow, arrows, DifficultyLevel.tutorial, -5f, -8f, -11f, -14f);
				Chain(floorArrow, arrows, DifficultyLevel.level1, -15f, -18.5f, -22f, -26f, -30f, -34f);
				Marker(markerArrow, arrows, DifficultyLevel.level1, new Vector3(IceX0 - 3f, FloorY, 0f));
				Chain(floorArrow, arrows, DifficultyLevel.level3, -53f, -56.5f);
				Marker(markerArrow, arrows, DifficultyLevel.level3, new Vector3(-61f, FloorY, 0f));
				Marker(markerArrow, arrows, DifficultyLevel.level4, new Vector3(BarricadeX - 0.6f, FloorY + 0.9f, 0f));
				Chain(floorArrow, arrows, DifficultyLevel.level5, -79f, -83f, -86.5f);
				Marker(markerArrow, arrows, DifficultyLevel.level5, new Vector3(-89f, FloorY, 0f));
				Chain(floorArrow, arrows, DifficultyLevel.level6, -117f, -120.5f);
				Marker(markerArrow, arrows, DifficultyLevel.level6, new Vector3(-125f, FloorY, 0f));
				Chain(floorArrow, arrows, DifficultyLevel.level8, -150f, -153.5f, -157f, -160.5f);

				// --- Dressing ---
				BuildDressing(root.transform, XStart, XEnd, gateLines);

				// --- LevelRoot wiring ---
				var rso = new SerializedObject(levelRoot);
				rso.FindProperty("_levelConfig").objectReferenceValue = config;
				var sectors = rso.FindProperty("_sectors");
				sectors.arraySize = 1;
				sectors.GetArrayElementAtIndex(0).objectReferenceValue = sector;
				rso.FindProperty("_playerStart").objectReferenceValue = start;
				rso.ApplyModifiedPropertiesWithoutUndo();

				var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
				if (!ok)
					Debug.LogError($"{Log} Failed to save {PrefabPath}");
				return saved;
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		// Ice patch: a pale glossy slab 2 cm above the floor (decal-receiving like the floor) + an IceRink zone of the
		// same rectangle → TractionModifier: the player and mobs slide on it (Docs/HockeyLevelFeature.md).
		private static void BuildIce(Transform props)
		{
			float length = IceX1 - IceX0;
			var center = new Vector3((IceX0 + IceX1) / 2f, FloorY + 0.012f, 0f);
			var slab = Primitive(PrimitiveType.Cube, "IcePatch", props, _ice, center, Quaternion.identity,
				new Vector3(length, 0.016f, IceHalfZ * 2f));
			slab.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var renderer = slab.GetComponent<MeshRenderer>();
			renderer.renderingLayerMask = FloorRenderingLayers;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

			// The zone lives on its own unscaled child (IceRink reads its size from _size, not the transform scale).
			var zoneGo = Child(props, "IceZone");
			zoneGo.position = new Vector3(center.x, FloorY, 0f);
			var zone = zoneGo.gameObject.AddComponent<IceRink>();
			SetField(zone, "_size", new Vector2(length, IceHalfZ * 2f));
			SetField(zone, "_cornerRadius", 0.3f);
			SetField(zone, "_linger", 0.1f);
			SetField(zone, "_modifiers", new Modifier[]
			{
				new TractionModifier { Id = ModifierConstants.TractionIce, Source = BuffSource.Environment, Value = IceGrip },
			});
			EditorUtility.SetDirty(zone);
			// Hazard stripes at both ends of the patch: "careful here".
			foreach (float x in new[] { IceX1 + 0.6f, IceX0 - 0.6f })
				for (int i = 0; i < 8; i++)
				{
					float w = IceHalfZ * 2f / 8f;
					Primitive(PrimitiveType.Cube, "IceStripe", props, i % 2 == 0 ? _hazard : _hazardDark,
						new Vector3(x, FloorY + 0.006f, -IceHalfZ + w * (i + 0.5f)), Quaternion.Euler(0, 45f, 0),
						new Vector3(w * 0.72f, 0.01f, w * 0.72f)).AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				}
		}

		// Two staggered rows of grenade-only crates fill the tunnel (carving obstacles: nobody walks through until it's
		// blown up). Scene breakables, excluded from the bake.
		private static void BuildBarricade(Transform props, BreakableConfig barricadeConfig)
		{
			var cratePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CratePrefabPath);
			if (cratePrefab == null || barricadeConfig == null)
			{
				Debug.LogError($"{Log} {CratePrefabPath} or the barricade config is missing — the grenade lesson can't end.");
				return;
			}
			var barricade = Child(props, "Barricade");
			int n = 0;
			void Crate(float x, float z, float yaw)
			{
				var c = (GameObject)PrefabUtility.InstantiatePrefab(cratePrefab, barricade);
				c.name = $"BarricadeCrate_{++n}";
				c.transform.SetPositionAndRotation(new Vector3(x, FloorY, z), Quaternion.Euler(0f, yaw, 0f));
				c.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var so = new SerializedObject(c.GetComponent<Breakable>());
				so.FindProperty("_config").objectReferenceValue = barricadeConfig;
				so.FindProperty("_overrideLoot").boolValue = true;
				so.FindProperty("_lootCount").intValue = 0;
				so.FindProperty("_lootTable").arraySize = 0;
				so.ApplyModifiedPropertiesWithoutUndo();
			}
			foreach (float z in new[] { -3.7f, -1.85f, 0f, 1.85f, 3.7f })
				Crate(BarricadeX, z, Random(z) * 20f - 10f);
			foreach (float z in new[] { -2.8f, -0.9f, 0.9f, 2.8f })
				Crate(BarricadeX - 1.3f, z, Random(z + 7f) * 20f - 10f);
		}

		private static float Random(float seed) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f) * 43758.5453f, 1f);

		// ================================================================== definition

		private static void BuildDefinition(GameObject prefab)
		{
			var definition = LoadOrCreate<LevelDefinition>(DefinitionPath);
			var so = new SerializedObject(definition);
			so.FindProperty("_levelPrefab").objectReferenceValue = prefab;
			so.FindProperty("_displayName").stringValue = DisplayName;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(definition);
			// Campaign slot (after the first tutorial) and the icon are set by CampaignSetup.Apply().
		}
	}
}
