using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;
using static Crowds.EditorTools.TunnelLevelBuilder;
using D = DifficultyLevel;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Закусочная", right after "Короткий путь" — Tools ▸ Crowds ▸ Levels ▸ Build Diner (Campaign). The diner of the
	/// survival level at night, on a smaller lot: boarded up from the inside, zombies beating at its door, an open way to the
	/// entrance between lamps. Five quota waves, the AR in the third, blood blobs from the fourth on. The cutscene before it
	/// (DinerCutsceneBuilder) is filmed on this very prefab. See Docs/DinerLevelFeature.md.
	/// </summary>
	public static partial class DineryLevelBuilder
	{
		internal const string StoryName = "Level_00_Diner";
		internal const string StoryPath = LevelFolder + "/" + StoryName + ".prefab";
		private const float StoryLotX = 54f, StoryLotZ = 36f, StartX = 25.5f;
		private const string NoWeapons = "__none__"; // no weapon drops from mobs: the guns of this level are laid out

		// The lamps along the way to the entrance, on both its sides.
		private static readonly float[] ApproachLamps = { 24f, 38f };
		private const float ApproachLampZ = 6.6f;

		private static readonly Vector3 CruiserAt = new(21.5f, -8.6f, 58f), RifleAt = new(19.2f, -5.6f, 0f); // x, z, yaw

		/// <summary>Zombies at the diner: mob id, x, z, where it looks (degrees; −90 = at the diner). The first ones beat at the boards.
		/// The cutscene puts the same ones in the same places.</summary>
		internal static readonly (string id, float x, float z, float yaw)[] StoryCrowd =
		{
			("Slow", 12.1f, -0.75f, -90f), ("Fast", 12.15f, 0.1f, -86f), ("Slow", 12.1f, 0.95f, -94f),
			("Slow", 10.1f, -2.9f, -90f), ("Fast", 10.1f, -4.2f, -84f), ("Slow", 10.1f, 4.6f, -96f),
			("Slow", 13.5f, -1.5f, -78f), ("Slow", 13.7f, 0.5f, -97f), ("Fast", 13.4f, 1.9f, -112f), ("Slow", 12.2f, -3.6f, -80f),
			("Slow", 12.4f, 3.9f, -104f), ("Fatman", 15.4f, -0.5f, -90f), ("Slow", 15.2f, 2.6f, -105f), ("Fast", 15.1f, -3.1f, -70f),
			("Slow", 17.1f, 1.1f, -92f),
		};
		internal const int StoryBeating = 6;

		[MenuItem("Tools/Crowds/Levels/Build Diner (Campaign)")]
		public static void BuildStory()
		{
			Init();
			CreateDineryMaterials();
			LevelSurfaces.ApplyMaterials();
			TownLevelBuilder.LoadFenceMaterials();
			(Name, LotX, LotZ) = (StoryName, StoryLotX, StoryLotZ);
			try
			{
				Definition(StoryLevel(StoryConfig()), "Level_Diner", "Закусочная");
			}
			finally
			{
				(Name, LotX, LotZ) = (SurvivalName, SurvivalLotX, SurvivalLotZ);
			}
			var definition = new SerializedObject(AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/Level_Diner.asset"));
			if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DinerCutsceneBuilder.ScenePath) != null)
			{
				definition.FindProperty("_cutsceneBefore").stringValue = System.IO.Path.GetFileNameWithoutExtension(DinerCutsceneBuilder.ScenePath);
				definition.ApplyModifiedPropertiesWithoutUndo();
				AndroidBuild.ApplyScenes();
			}
			AssetDatabase.SaveAssets();
			LevelRenderOptimizer.Optimize(StoryPath);
			FootstepSurfaceBaker.Bake(StoryPath);
			TireTracks.Apply(StoryPath);
			TruckCargo.Apply(StoryPath);
			CampaignShots.Diner();
			AssetDatabase.Refresh();
			CampaignSetup.Apply();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {StoryPath}");
			// Its set is an instance of this prefab: the objects it switches off there are new now.
			DinerCutsceneBuilder.Build();
		}

		private const string PlayKey = "Crowds.PlayDiner";

		/// <summary>The level at once, without the menu and its cutscene (that one: Cutscenes ▸ Play «Закусочная»).</summary>
		[MenuItem("Tools/Crowds/Levels/Play Diner (Campaign)")]
		public static void PlayStory()
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			SessionState.SetBool(PlayKey, true);
			EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/SampleScene.unity");
			EditorApplication.EnterPlaymode();
		}

		[InitializeOnLoadMethod]
		private static void HookPlayMode() => EditorApplication.playModeStateChanged += state =>
		{
			if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(PlayKey, false))
				return;
			SessionState.EraseBool(PlayKey);
			EditorSceneManager.playModeStartScene = null;
		};

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void SelectOnPlay()
		{
			if (!SessionState.GetBool(PlayKey, false))
				return;
			var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/Level_Diner.asset");
			var library = AssetDatabase.LoadAssetAtPath<LevelLibrary>(CampaignSetup.LibraryPath);
			GameSession.Select(GameMode.Campaign, level, library.Levels.ToList().IndexOf(level), library);
		}

		// ================================================================== waves

		private static LevelConfig StoryConfig()
		{
			var cleared = new[] { MobsCleared() };
			DifficultyStage Wave(D stage, float rest, float interSpawn, string objective, params (string, int)[] quota) =>
				TutorialLevelBuilder.Quota(stage, rest, interSpawn, cleared, objective, quota);
			// On top of the crowd at the door (StoryCrowd).
			var first = Wave(D.tutorial, 6f, 0.5f, "Волна 1/5. Отгони зомби от закусочной", ("Slow", 8), ("Fast", 3));
			first.Dialogue = RayLines("Diner_Barricade", "Похоже, выжившие забаррикадировались внутри.", "Надо избавиться от зомбаков.");
			first.DialogueDelay = 0.5f;
			var rifle = Wave(D.level2, 6f, 0.34f, "Волна 3/5. Возьми автомат у патрульной машины", ("Slow", 16), ("Fast", 14), ("Fatman", 2));
			rifle.Dialogue = RayLines("Diner_Rifle", "Автомат в патрульной машине. Сегодня я официально помощник шерифа.");
			rifle.DialogueDelay = 0.6f;
			rifle.DialogueAsBark = true;
			var blobs = Wave(D.level3, 6f, 0.3f, "Волна 4/5. Кровь оживает: не подпускай сгустки", ("Slow", 12), ("Fast", 22), ("Fatman", 2), ("BloodBlob", 2));
			blobs.NearMobId = "BloodBlob";
			blobs.NearMobDistance = 14f;
			blobs.NearMobDialogue = RayLines("Diner_Blob", "Это что, кровь? Почему она катится ко мне?!");
			var door = Step(D.level5, 0f, new[] { Condition<PlayerInZoneConditionWrapper>("PlayerInZone_Diner_Door", "_zoneId", "diner_door") },
				"Подойди к дверям закусочной");
			door.Dialogue = RayLines("Diner_Clear", "Вроде всё. Свет горит. Значит, она там.");
			door.DialogueDelay = 0.8f;
			door.DialogueAsBark = true;
			var stages = new List<DifficultyStage>
			{
				first,
				Wave(D.level1, 5f, 0.4f, "Волна 2/5. Они лезут со всех сторон парковки", ("Slow", 18), ("Fast", 9), ("SlowStrong", 2)),
				rifle,
				blobs,
				Wave(D.level4, 7f, 0.22f, "Волна 5/5. Последний рывок", ("Slow", 10), ("Fast", 34), ("SlowStrong", 3), ("Fatman", 3), ("BloodBlob", 4)),
				door,
				VenueKit.Finish(),
			};
			var config = Config($"{ConfigFolder}/Level_Diner.asset", stages, new Vector2(12f, 75f), new[] { NoWeapons }, System.Array.Empty<string>());
			SetField(config, "_allowPerkCards", true);
			SetField(config, "_scriptedWeapons", true);
			SetField(config, "_bloodBlobsFrom", D.level3);
			SetField(config, "_startGun", AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ShotgunConfig.asset"));
			SetField(config, "_startGunAmmo", 30);
			SetField(config, "_dineryMusic", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/Level/mus_dinery.mp3"));
			EditorUtility.SetDirty(config);
			return config;
		}

		private static MobEntry[] StoryMobs() => new[]
		{
			Mob("Slow", 3f, (D.tutorial, 1.4f), (D.level1, 1.1f), (D.level2, 1.1f), (D.level3, 1.2f), (D.level4, 1.4f)),
			Mob("Fast", 3f, (D.tutorial, 1.8f), (D.level1, 1.2f), (D.level2, 1f), (D.level3, 0.8f), (D.level4, 0.6f)),
			Mob("SlowStrong", 1f, (D.level1, 3f), (D.level4, 3f)),
			Mob("Fatman", 1f, (D.level2, 3f), (D.level3, 3f), (D.level4, 3f)),
			Mob("BloodBlob", 1.5f, (D.level3, 3f), (D.level4, 2f)),
		};

		// ================================================================== level

		private static GameObject StoryLevel(LevelConfig config)
		{
			_spawnCounter = 0;
			var l = Begin(Name, new Rect(-LotX - 1f, -LotZ - 1f, LotX * 2f + 2f, LotZ * 2f + 2f), _asphalt);
			var paint = new GroundPainter();

			// The same barrier with alleys. Nobody comes out of the diner: people are in there.
			const float doorW = 4f;
			float[] longDoors = { -40f, 0f, 40f }, shortDoors = { -25f, 25f };
			WallWithGaps(l.Walls, "Barrier_S", new Vector2(-LotX, -LotZ), new Vector2(LotX, -LotZ), WallHFar, _barrier, _barrierCap, doorW, Along(longDoors, LotX));
			WallWithGaps(l.Walls, "Barrier_N", new Vector2(-LotX, LotZ), new Vector2(LotX, LotZ), WallHNear, _barrier, _barrierCap, doorW, Along(longDoors, LotX));
			WallWithGaps(l.Walls, "Barrier_W", new Vector2(-LotX, -LotZ), new Vector2(-LotX, LotZ), WallHFar, _barrier, _barrierCap, doorW, Along(shortDoors, LotZ));
			WallWithGaps(l.Walls, "Barrier_E", new Vector2(LotX, -LotZ), new Vector2(LotX, LotZ), WallHNear, _barrier, _barrierCap, doorW, Along(shortDoors, LotZ));
			var mobs = StoryMobs();
			void Alley(string side, float x, float z, Vector3 inward)
			{
				Spawn(l.Spawns, "Alley" + side, FenceGap(l.Props, $"Alley_{side}_{x:0}_{z:0}", V(x, z), inward, doorW, AlleyDepth, _asphalt), mobs);
			}
			foreach (float x in longDoors)
			{
				Alley("S", x, -LotZ, Vector3.forward);
				Alley("N", x, LotZ, Vector3.back);
			}
			foreach (float z in shortDoors)
			{
				Alley("W", -LotX, z, Vector3.right);
				Alley("E", LotX, z, Vector3.left);
			}

			Diner(l.Props, paint);
			PineBorder(l.Props, Name, -LotX, LotX, LotZ);
			PylonSign(l.Props, PylonAt);

			var poles = new GameObject("PolesTemp");
			Parking(l.Props, paint, LoadCars(), poles.transform);
			foreach (float x in ApproachLamps)
				foreach (float s in new[] { -1f, 1f })
				{
					LightPole(poles.transform, new Vector2(x, s * ApproachLampZ));
					Solid(Child(l.Props, "Solid_PoleBase").gameObject, new Vector3(x, FloorY + 0.4f, s * ApproachLampZ), new Vector3(0.8f, 0.8f, 0.8f), true);
				}
			Combine(poles, l.Props, $"{Name}_LightPoles", castShadows: true);
			for (float x = 18f; x < 48f; x += 5f) // the way to the entrance
				paint.Line(_lineYellow, 0.02f, new Vector2(x, 0f), new Vector2(x + 2.4f, 0f), 0.14f);
			StoryVehicles(l.Props);
			int removed = VehicleGapFixer.Resolve(l.Props, t => t.parent != null && t.parent.name == "ParkedCars");
			if (removed > 0)
				Debug.Log($"{Log} {removed} parked cars dropped: misleading gaps.");
			for (int i = 0; i < 16; i++)
			{
				float x = Mathf.Lerp(-46f, 46f, Hash(i, 91)), z = Mathf.Lerp(-29f, 29f, Hash(i, 17));
				if (Mathf.Abs(x) < 15f && Mathf.Abs(z) < 10f)
					continue;
				float w = 1.5f + 3f * Hash(i, 5), d = 1.2f + 2f * Hash(i, 29);
				paint.Rect(_asphaltPatch, 0.01f, x - w, x + w, z - d, z + d);
			}
			paint.Build(l.Root.transform, $"{Name}_Paint");
			StoryBlood(l);
			StoryGlass(l.Props);

			StoryMission(l);
			StoryNight(l);
			return VenueKit.Finish(l, config, V(StartX, 0f), -90f, StoryPath);
		}

		private static void StoryVehicles(Transform parent)
		{
			var root = Child(parent, "AbandonedVehicles");
			GameObject Car(string name, float x, float z, float yaw)
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleFolder}/{name}.prefab");
				PlaceCar(root, prefab, new Vector3(x, FloorY, z), yaw);
				return root.GetChild(root.childCount - 1).gameObject;
			}
			Car("Sheriff_Cruiser_Lights", CruiserAt.x, CruiserAt.y, CruiserAt.z); // braked at the entrance
			CarDressing.Hazards(Car("Sedan_Silver", 31f, 11.2f, 101f), 0.3f);
			Car("Truck_IceCream", 16.5f, 11.6f, 84f);
			Car("Sedan_Navy", -27f, -11.8f, 112f);
			Car("PickupOld_Rust", -20f, 29.8f, 77f);
			Car("Truck_Mail", -16f, -10.5f, 90f);
			CarDressing.Hazards(Car("Sedan_Red", 12f, -29.4f, -68f), 0.8f);
		}

		private static void StoryMission(Level l)
		{
			Zone(l.Mission, "lot", V(0f, 0f), new Vector3(LotX * 2f, 2f, LotZ * 2f));
			Zone(l.Mission, "diner_door", V(14.6f, 0f), new Vector3(5.5f, 4f, 7f));

			var crowd = Child(l.Mission, "CrowdAtTheDoor");
			foreach (var (id, x, z, yaw) in StoryCrowd)
				Child(crowd, id).SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			SetField(crowd.gameObject.AddComponent<WaitingCrowd>(), "_beating", StoryBeating);

			StageLootPoint(l.Loot, "Supply2", V(27f, 4f), D.level1, 1.3f, Ammo(Caliber.Gauge12, 20), Health(30));
			StageLootPoint(l.Loot, "Rifle", V(RifleAt.x, RifleAt.y), D.level2, 1f, Weapon("AR"), Ammo(Caliber.Cal556, 90), Health(30));
			SetField(l.Loot.Find("Loot_Rifle").GetComponent<StageLoot>(), "_waitsUntil", D.level4);
			StageLootPoint(l.Loot, "Supply4", V(16.5f, 4.5f), D.level3, 1.4f, Ammo(Caliber.Cal556, 60), Ammo(Caliber.Gauge12, 14), Grenade());
			StageLootPoint(l.Loot, "Supply5", V(24f, 0f), D.level4, 1.6f, Ammo(Caliber.Cal556, 90), Health(50), Grenade(), Bonus("shield"));
			foreach (var p in new[] { V(16f, 7.5f), V(-6f, -7.5f), V(30f, -12f), V(-30f, 12f), V(30f, 28f), V(-30f, -29f), V(44f, 0f) })
				FallbackPoint(l, p);

			var marker = AssetDatabase.LoadAssetAtPath<GameObject>(TutorialLevelBuilder.ArrowMarkerPath);
			TutorialLevelBuilder.Marker(marker, l.Mission, D.level2, V(RifleAt.x, RifleAt.y));
			TutorialLevelBuilder.Marker(marker, l.Mission, D.level5, V(13.6f, 0f));
		}

		private static void StoryNight(Level l)
		{
			var light = l.Root.AddComponent<NightLighting>();
			var look = StreetNight;
			SetField(light, "_sunColor", look.Sun);
			SetField(light, "_sunIntensity", look.SunIntensity);
			SetField(light, "_ambientSky", look.Sky);
			SetField(light, "_ambientEquator", look.Equator);
			SetField(light, "_ambientGround", look.Ground);
			SetField(light, "_fogColor", look.Fog);
			SetField(light, "_fogDensity", look.FogDensity);
			SetField(light, "_playerLightIntensity", 1.6f);
			SetField(light, "_profile", AssetDatabase.LoadAssetAtPath<VolumeProfile>(NeonUiBuilder.VolumeProfilePath));

			var lamps = Child(l.Root.transform, "Lamps");
			void Lamp(float x, float z) => PointLight(lamps, "LampLight", V(x, z) + Vector3.up * 7.2f, LampColor, 85f, 16f);
			foreach (float x in ApproachLamps)
				foreach (float s in new[] { -1f, 1f })
					Lamp(x, s * ApproachLampZ);
			foreach (float x in new[] { -20f, 20f })
				foreach (float s in new[] { -1f, 1f })
					Lamp(x, s * 20.5f);
			Lamp(-LotX + 5.6f, 0f);
			// The diner itself: the windows, the neon of the roof.
			PointLight(lamps, "DoorLight", V(13.6f, 0f) + Vector3.up * 2.4f, new Color(1f, 0.78f, 0.45f), 14f, 9f);
			PointLight(lamps, "NeonLight", V(8.5f, 0f) + Vector3.up * 6f, new Color(1f, 0.22f, 0.18f), 26f, 13f);
			foreach (float s in new[] { -1f, 1f })
				PointLight(lamps, "WindowLight", V(0f, s * 7f) + Vector3.up * 2f, new Color(1f, 0.78f, 0.45f), 12f, 9f);
		}

		/// <summary>The front pane that Jody shot out, at z = <see cref="BrokenWindowZ"/>; the cutscene room has the same one.</summary>
		internal const float BrokenWindowZ = -3.125f;

		// The glass doors as two leaves on hinges (DoorLeaf: the night shift cutscene opens the −Z one a crack). Local space of
		// the diner, its floor at y = 0; dark behind them, where the vestibule is solid.
		private static void StoryDoors(Transform root, float ex)
		{
			var doors = Child(root, "FrontDoors");
			var dark = Mat("Diner_DoorDark", new Color(0.03f, 0.024f, 0.02f), 0f, 0f);
			Primitive(PrimitiveType.Quad, "Dark", doors, dark, new Vector3(ex + 1.103f, 1.15f, 0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(1.9f, 2.1f, 1f));
			foreach (float s in new[] { -1f, 1f })
			{
				var hinge = Child(doors, s > 0f ? "Leaf_N" : "Leaf_S");
				hinge.localPosition = new Vector3(ex + 1.11f, 0f, s * 0.95f);
				hinge.gameObject.AddComponent<DoorLeaf>().Set(-s); // the free edge swings out, toward +X
				var id = Quaternion.identity;
				Primitive(PrimitiveType.Cube, "Glass", hinge, _doorGlass, new Vector3(0f, 1.15f, -s * 0.475f), id, new Vector3(0.04f, 2.1f, 0.94f));
				Primitive(PrimitiveType.Cube, "PushBar", hinge, _chrome, new Vector3(0.04f, 1.14f, -s * 0.47f), id, new Vector3(0.032f, 0.066f, 0.88f));
				Primitive(PrimitiveType.Cube, "Handle", hinge, _chrome, new Vector3(0.09f, 1.07f, -s * 0.806f), id, new Vector3(0.1f, 0.58f, 0.05f));
				Primitive(PrimitiveType.Cube, "KickPlate", hinge, _redTrim, new Vector3(0.044f, 0.251f, -s * 0.47f), id, new Vector3(0.04f, 0.3f, 0.89f));
				if (s > 0f)
				{
					// This leaf is cracked, from the inside too (the night shift cutscene, FrontDoors).
					var cracks = Primitive(PrimitiveType.Quad, "Cracks", hinge, DinerProps.CrackedDoor, new Vector3(0.023f, 1.29f, -0.475f),
						Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(0f, 0f, 90f), new Vector3(1.78f, 0.86f, 1f));
					cracks.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
				}
				if (s > 0f)
					Primitive(PrimitiveType.Cube, "Stile", hinge, _chrome, new Vector3(0.03f, 1.15f, -0.92f), id, new Vector3(0.03f, 2.1f, 0.06f));
			}
		}

		// One front pane knocked out, a table stood on its end behind it. No boards anywhere: the windows are plain.
		private static void StoryWindow(Transform root)
		{
			DinerProps.Ensure();
			DinerProps.BrokenWindow(root, new Vector3(DinerHalfX + 0.04f, 1.3f, BrokenWindowZ), Vector3.right, 1.13f, 1.2f, 1.3f, false, 0.6f);
		}

		/// <summary>Where the glass of that pane lies outside, in the diner's space: x, z, yaw, size, fine.</summary>
		internal static readonly (float x, float z, float yaw, float size, bool fine)[] StoryShards =
		{
			(9.75f, -3.05f, 20f, 1.25f, false), (10.45f, -3.45f, 130f, 0.95f, true), (9.55f, -2.55f, 250f, 0.7f, true), (10.9f, -2.8f, 75f, 0.6f, true),
		};

		private static void StoryGlass(Transform parent)
		{
			var root = Child(parent, "BrokenGlass");
			int i = 0;
			foreach (var (x, z, yaw, size, fine) in StoryShards)
				DinerProps.PutDecal(root, fine ? DinerProps.Decal.GlassFine : DinerProps.Decal.Glass, V(x, z) + Vector3.up * (0.058f + 0.001f * i++), yaw, size, true);
			// A few that got onto the plinth under the window.
			DinerProps.PutDecal(root, DinerProps.Decal.GlassFine, V(DinerHalfX + 0.17f, BrokenWindowZ) + Vector3.up * 0.302f, 40f, 0.32f, true);
		}

		// Dried blood: quads with cells of the game's stain atlas (4 × 4) in one mesh.
		private static void StoryBlood(Level l)
		{
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			foreach (var (x, z, size, column, row) in new[]
			         {
				         (15.4f, -3.6f, 2.4f, 3, 2), (14.8f, -2.1f, 2f, 2, 0), (12.9f, 3.4f, 1.8f, 1, 3), (18.3f, -6.2f, 2.4f, 0, 2), (19.8f, -4.6f, 1.6f, 1, 1),
				         (26.4f, 2.2f, 2f, 2, 2), (33.5f, -1.8f, 1.9f, 0, 0), (40f, 1.4f, 1.6f, 1, 0), (30.2f, 8.8f, 2.1f, 3, 0), (-14f, 4f, 2.2f, 0, 3),
				         (3f, 12.6f, 2f, 2, 1), (-30f, -14f, 2.1f, 1, 2),
			         })
			{
				var turn = Quaternion.Euler(0f, x * 57f, 0f);
				int first = v.Count;
				foreach (var (a, b) in new[] { (-.5f, -.5f), (-.5f, .5f), (.5f, .5f), (.5f, -.5f) })
				{
					v.Add(V(x, z) + turn * new Vector3(a * size, 0f, b * size) + Vector3.up * (0.052f + first * .0001f));
					uv.Add(new Vector2(column + .5f + a, 3 - row + .5f + b) * .25f);
				}
				t.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
			}
			var mesh = new Mesh { name = Name + "_Blood" };
			mesh.SetVertices(v);
			mesh.SetNormals(v.Select(_ => Vector3.up).ToList());
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateBounds();
			var go = Child(l.Props, "Blood").gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(mesh, $"{VenueKit.MeshFolder}/{Name}_Blood.asset");
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = BloodMaterial();
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
		}
	}
}
