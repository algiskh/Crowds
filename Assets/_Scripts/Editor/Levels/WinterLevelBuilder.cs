using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Winter level (Level_11_Winter) — Tools ▸ Crowds ▸ Levels ▸ Build Winter Level. A snow field at dusk,
	/// falling snow (<see cref="Snowfall"/>) and, in the middle, a wrecked MRAP under snow with its headlights on.
	/// The story intro (<see cref="IntroLevel"/>): the unarmed player walks up to two soldiers there, then zombie soldiers
	/// come from all sides in a growing blizzard until the player dies. Played instead of the menu on the first launch
	/// (the campaign library's Intro), not in the campaign list; play it with Tools ▸ Crowds ▸ Levels ▸ Play Winter Level.
	/// Needs the vehicle prefabs (Build Street Vehicles) and Neon UI ▸ Build Main Menu (bloom profile). Safe to re-run.
	/// See Docs/WinterLevelFeature.md.
	/// </summary>
	public static class WinterLevelBuilder
	{
		private const string Log = "[WinterLevelBuilder]";
		private const string Name = "Level_11_Winter";
		private const string AssetName = "Level_Winter";
		private const string PrefabPath = LevelFolder + "/" + Name + ".prefab";
		internal const string ConfigPath = VenueKit.ConfigFolder + "/" + AssetName + ".asset";
		private const string LibraryPath = "Assets/_Data/Levels/CampaignLevelLibrary.asset";
		private const string GunPath = "Assets/_Data/Weapons/ARConfig.asset";
		private const string WreckPath = "Assets/_Prefabs/Vehicles/Mrap_Wreck.prefab";
		private const string MrapPath = "Assets/_Prefabs/Vehicles/Mrap_Snow.prefab";
		private const string VehicleMeshes = "Assets/_Prefabs/Vehicles/Meshes";
		private const string ScenePath = "Assets/Scenes/SampleScene.unity";

		private const float Half = 60f;        // playable field: ±60 m
		private const float HalfVisual = 140f; // the snow goes on into the fog past the edge

		// Roof and hood of the MRAP (VehicleBuilder.MrapMesh).
		private const float Roof = 2.95f, RearZ = -3.2f, WindTopZ = 1.32f, HoodZ = 1.7f, NoseZ = 3.37f;

		private static Material _snow, _snowCap, _lamp, _beam, _fall, _drift;

		[MenuItem("Tools/Crowds/Levels/Build Winter Level")]
		public static void Build()
		{
			Init();
			CreateWinterMaterials();
			var mrap = BuildMrap();
			if (mrap == null)
				return;
			var prefab = BuildLevel(mrap, BuildConfig());
			VenueKit.Definition(prefab, AssetName, "Зимняя дорога");
			SetField(AssetDatabase.LoadAssetAtPath<LevelLibrary>(LibraryPath), "_intro",
				AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/{AssetName}.asset"));
			EditorUtility.SetDirty(AssetDatabase.LoadAssetAtPath<LevelLibrary>(LibraryPath));
			LevelRenderOptimizer.Optimize(PrefabPath);
			FootstepSurfaceBaker.Bake(PrefabPath);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Level built: {PrefabPath}");
		}

		// ================================================================== play

		private const string PlayKey = "Crowds.PlayWinterLevel";

		/// <summary>Starts Play mode on this level, without the menu; its end goes on into cutscene K1 and the tunnel.</summary>
		[MenuItem("Tools/Crowds/Levels/Play Winter Level")]
		public static void Play()
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			SessionState.SetBool(PlayKey, true);
			EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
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
			var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/{AssetName}.asset");
			if (level == null)
				Debug.LogError($"{Log} {AssetName} isn't built yet.");
			else
			{
				var library = AssetDatabase.LoadAssetAtPath<LevelLibrary>(CampaignSetup.LibraryPath);
				GameSession.Select(GameMode.Campaign, level, System.Linq.Enumerable.ToList(library.Levels).IndexOf(level), library);
			}
		}

		// ================================================================== materials

		private static void CreateWinterMaterials()
		{
			var cold = new Color(0.84f, 0.88f, 0.95f);
			_snow = Mat("Snow_Ground", cold, 0f, 0.12f);
			LevelSurfaces.Tex(_snow, LevelTextures.Snow, cold, 7f);
			_snowCap = Mat("Snow_Cap", cold, 0f, 0.12f);
			LevelSurfaces.Tex(_snowCap, LevelTextures.Snow, cold, 2.5f);
			_lamp = Mat("Snow_Headlight", Color.white, 0f, 0.6f, new Color(1f, 0.88f, 0.66f) * 6f);
			_beam = ShaderMat("Snow_LightBeam", "Crowds/Light Beam");
			_fall = ShaderMat("Snow_Fall", "Crowds/Snowfall");
			_drift = ShaderMat("Snow_Drift", "Crowds/Snow Drift");
		}

		private static Material ShaderMat(string name, string shader)
		{
			string path = $"{MaterialFolder}/{name}.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m != null)
				return m;
			m = new Material(Shader.Find(shader)) { name = name };
			AssetDatabase.CreateAsset(m, path);
			return m;
		}

		// ================================================================== level

		// 1. walk up to the soldiers (IntroSystem: cutscene → they join); 2–4. an ever denser horde, until the player dies.
		private static LevelConfig BuildConfig()
		{
			DifficultyStage Horde(DifficultyLevel level, float seconds, float interSpawn, string objective) => new()
			{
				DifficultyLevel = level,
				DifficultyTimer = seconds,
				SpeedMultiplier = 1f,
				InterSpawnCooldown = interSpawn,
				EndConditions = Array.Empty<SmartConditionWrapper>(),
				ShowTimer = false,
				Objective = objective,
				NoLootDrops = true,
			};
			var walk = Horde(DifficultyLevel.level1, 0.5f, 0.5f, "Подойди к товарищам у броневика");
			walk.EndConditions = new[] { (SmartConditionWrapper)Condition<AlliesJoinedConditionWrapper>("AlliesJoined", null, null) };
			var stages = new List<DifficultyStage>
			{
				walk,
				Horde(DifficultyLevel.level2, 14f, 0.25f, "Они со всех сторон! Держитесь вместе"),
				Horde(DifficultyLevel.level3, 14f, 0.12f, "Метель усиливается"),
				Horde(DifficultyLevel.level4, 100000f, 0.06f, "Держись до конца"),
			};
			var config = Config($"{ConfigFolder}/{AssetName}.asset", stages, new Vector2(22f, 42f),
				Array.Empty<string>(), Array.Empty<string>());
			SetField(config, "_allowPerkCards", false);
			SetField(config, "_allowBloodPools", false); // they look like holes in the snow
			SetField(config, "_allowCheckpoints", false);
			// The player wears the soldier's uniform here (Tools ▸ Crowds ▸ Content ▸ Build Player Skins).
			var body = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerSkinBuilder.SoldierPrefab);
			SetField(config, "_playerBody", body != null ? body.GetComponent<PlayerAnimator>() : null);
			EditorUtility.SetDirty(config);
			return config;
		}

		private static GameObject BuildLevel(GameObject mrapPrefab, LevelConfig config)
		{
			var l = Begin(Name, new Rect(-Half, -Half, Half * 2f, Half * 2f), _snow);

			// The field goes on past the playable edge, into the fog (visual only).
			const float w = HalfVisual - Half;
			var far = BuildFloorMesh(new[]
			{
				new Rect(-HalfVisual, Half, HalfVisual * 2f, w), new Rect(-HalfVisual, -HalfVisual, HalfVisual * 2f, w),
				new Rect(-HalfVisual, -Half, w, Half * 2f), new Rect(Half, -Half, w, Half * 2f),
			}, $"{MeshFolder}/{Name}_FarField.asset");
			Attach(l.Props, "FarField", far, _snow).AddComponent<NavMeshModifier>().ignoreFromBuild = true;

			// Low swells, so the headlights have something to rake over.
			var swells = new SnowMesh();
			var random = new System.Random(77);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			for (int i = 0; i < 70; i++)
			{
				var at = new Vector3(R(-58f, 58f), FloorY, R(-58f, 58f));
				float rx = R(2f, 5f), rz = R(1.4f, 3f), h = R(0.1f, 0.22f), yaw = R(0f, 180f);
				if (new Vector2(at.x, at.z).magnitude > 9f)
					swells.Mound(at, rx, rz, h, yaw, i);
			}
			Attach(l.Props, "SnowSwells", swells.Save($"{MeshFolder}/{Name}_Swells.asset", $"{Name}_Swells"), _snow)
				.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

			// The wreck in the middle, nose to the right and a bit toward the camera (screen up = −X, right = +Z).
			var mrap = (GameObject)PrefabUtility.InstantiatePrefab(mrapPrefab, l.Props);
			mrap.transform.SetPositionAndRotation(V(0f, 0f), Quaternion.Euler(0f, 35f, 0f));

			var fall = new GameObject("Snowfall");
			fall.transform.SetParent(l.Root.transform, false);
			fall.AddComponent<NavMeshModifier>().ignoreFromBuild = true; // with the drift quad under it
			var snow = fall.AddComponent<Snowfall>(); // brings its MeshFilter + MeshRenderer
			var so = new SerializedObject(snow);
			so.FindProperty("_material").objectReferenceValue = _fall;
			var beams = so.FindProperty("_beams");
			var lights = mrap.GetComponentsInChildren<Light>();
			beams.arraySize = lights.Length;
			for (int i = 0; i < lights.Length; i++)
				beams.GetArrayElementAtIndex(i).objectReferenceValue = lights[i];
			so.ApplyModifiedPropertiesWithoutUndo();

			so.FindProperty("_flakes").intValue = 8000; // all of them only in the storm
			so.ApplyModifiedPropertiesWithoutUndo();

			// Snow blown along the ground.
			var blizzard = new SerializedObject(fall.AddComponent<Blizzard>());
			blizzard.FindProperty("_snowfall").objectReferenceValue = snow;
			var drift = BuildFloorMesh(new[] { new Rect(-HalfVisual, -HalfVisual, HalfVisual * 2f, HalfVisual * 2f) },
				$"{MeshFolder}/{Name}_Drift.asset");
			var driftQuad = Attach(fall.transform, "GroundDrift", drift, _drift);
			driftQuad.transform.localPosition = new Vector3(0f, 0.3f, 0f);
			blizzard.FindProperty("_groundDrift").objectReferenceValue = driftQuad.GetComponent<MeshRenderer>();
			blizzard.ApplyModifiedPropertiesWithoutUndo();

			var squad = Allies(l, mrap.transform);
			HordeSpawns(l);
			Intro(l, squad, (Blizzard)blizzard.targetObject);
			Atmosphere(l.Root);
			// Out in the dark beyond the headlights, facing the wreck.
			Dusk(l.Root);
			return VenueKit.Finish(l, config, Start, -104f, PrefabPath);
		}

		// On the screen: 23 m from the wreck at azimuth 170 (almost straight below it; the camera looks at yaw -98).
		private static readonly Vector3 Start = V(21.9f, 7.1f);

		// Created once, then edited in the Inspector (Docs/DialogueFeature.md).
		private static DialogueConfig IntroDialogue()
		{
			var ray = WinterHero();
			var doyle = Speaker($"{DialogueFolder}/Speaker_Sergeant.asset", "Дойл", NeonPalette.Ammo, false);
			var pete = Speaker($"{DialogueFolder}/Speaker_Private.asset", "Пит", NeonPalette.PinkLight, false);
			return Dialogue($"{DialogueFolder}/Intro.asset",
				(doyle, "Живой, Малой! А мы уж думали, тебя совсем замело."),
				(ray, "Дорогу впереди завалило, не пройти. Что с машиной?"),
				(doyle, "Села намертво. Рация молчит. Ждём рассвета и держимся вместе."),
				(pete, "Тихо… Слышите? Там, в метели, кто-то есть."),
				(doyle, "Это не наши. Держи автомат. Спина к спине!"));
		}

		private const string DialogueFolder = "Assets/_Data/Dialogues";

		/// <summary>The player's lines.</summary>
		internal static DialogueSpeaker Hero() => Speaker($"{DialogueFolder}/Speaker_Hero.asset", "Рэй", NeonPalette.Cyan, true);

		// Ray in the uniform: only the intro, the other levels show him in his jacket.
		private static DialogueSpeaker WinterHero()
		{
			const string portrait = "Assets/Sprites/Portraits/Portrait_RayWinter.png";
			if (AssetImporter.GetAtPath(portrait) is TextureImporter imp && imp.textureType != TextureImporterType.Sprite)
			{
				imp.textureType = TextureImporterType.Sprite;
				imp.spriteImportMode = SpriteImportMode.Single;
				imp.alphaIsTransparency = true;
				imp.wrapMode = TextureWrapMode.Clamp;
				imp.mipmapEnabled = true;
				imp.maxTextureSize = 512;
				imp.SaveAndReimport();
			}
			var speaker = Speaker($"{DialogueFolder}/Speaker_HeroWinter.asset", "Рэй", NeonPalette.Cyan, true);
			var so = new SerializedObject(speaker);
			if (so.FindProperty("_portrait").objectReferenceValue == null)
			{
				so.FindProperty("_portrait").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(portrait);
				so.ApplyModifiedPropertiesWithoutUndo();
			}
			return speaker;
		}

		/// <summary>Ray's lines of the intro said by the winter speaker; the texts stay as they are.</summary>
		internal static void UseWinterHero()
		{
			var dialogue = AssetDatabase.LoadAssetAtPath<DialogueConfig>($"{DialogueFolder}/Intro.asset");
			if (dialogue == null)
				return;
			DialogueSpeaker usual = Hero(), winter = WinterHero();
			var so = new SerializedObject(dialogue);
			var lines = so.FindProperty("_lines");
			for (int i = 0; i < lines.arraySize; i++)
			{
				var speaker = lines.GetArrayElementAtIndex(i).FindPropertyRelative("Speaker");
				if (speaker.objectReferenceValue == usual)
					speaker.objectReferenceValue = winter;
			}
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		/// <summary>The dialogue asset at the path; made of the script if there is none yet.</summary>
		internal static DialogueConfig Dialogue(string path, params (DialogueSpeaker who, string text)[] script) =>
			Asset<DialogueConfig>(path, so =>
			{
				var lines = so.FindProperty("_lines");
				lines.arraySize = script.Length;
				for (int i = 0; i < script.Length; i++)
				{
					var line = lines.GetArrayElementAtIndex(i);
					line.FindPropertyRelative("Speaker").objectReferenceValue = script[i].who;
					line.FindPropertyRelative("Text").stringValue = script[i].text;
				}
			});

		internal static DialogueSpeaker Speaker(string path, string name, Color color, bool right) => Asset<DialogueSpeaker>(path, so =>
		{
			so.FindProperty("_name").stringValue = name;
			so.FindProperty("_color").colorValue = color;
			so.FindProperty("_onTheRight").boolValue = right;
		});

		private static T Asset<T>(string path, System.Action<SerializedObject> fill) where T : ScriptableObject
		{
			var asset = AssetDatabase.LoadAssetAtPath<T>(path);
			if (asset != null)
				return asset;
			System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
			asset = ScriptableObject.CreateInstance<T>();
			var so = new SerializedObject(asset);
			fill(so);
			so.ApplyModifiedPropertiesWithoutUndo();
			AssetDatabase.CreateAsset(asset, path);
			return asset;
		}

		// The intro script and the arrows from the start to the soldiers (ECS.IntroSystem).
		private static void Intro(Level l, AllySquad squad, Blizzard blizzard)
		{
			if (squad == null)
				return;
			var soldiers = squad.GetComponentsInChildren<AllySoldier>();
			var so = new SerializedObject(l.Root.AddComponent<IntroLevel>());
			so.FindProperty("_squad").objectReferenceValue = squad;
			so.FindProperty("_lookout").objectReferenceValue = soldiers[^1];
			so.FindProperty("_blizzard").objectReferenceValue = blizzard;
			so.FindProperty("_gun").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GunConfig>(GunPath);
			so.FindProperty("_dialogue").objectReferenceValue = IntroDialogue();
			so.ApplyModifiedPropertiesWithoutUndo();

			var floor = AssetDatabase.LoadAssetAtPath<GameObject>(TutorialLevelBuilder.ArrowFloorPath);
			var marker = AssetDatabase.LoadAssetAtPath<GameObject>(TutorialLevelBuilder.ArrowMarkerPath);
			if (floor == null || marker == null)
			{
				Debug.LogWarning($"{Log} Tutorial arrows missing (Build Tutorial Level).");
				return;
			}
			var target = (soldiers[0].transform.position + soldiers[^1].transform.position) * 0.5f;
			TutorialLevelBuilder.Marker(marker, l.Mission, DifficultyLevel.level1, target + Vector3.up * 0.6f);
			var way = target - Start;
			way.y = 0f;
			var facing = Quaternion.LookRotation(way);
			const float first = 2.5f, step = 2.8f;
			for (int i = 0; first + i * step < way.magnitude - 3f; i++)
			{
				var go = (GameObject)PrefabUtility.InstantiatePrefab(floor, l.Mission);
				go.name = $"Arrow_{i + 1}";
				go.transform.SetPositionAndRotation(Start + way.normalized * (first + i * step) + Vector3.up * 0.15f, facing);
				TutorialLevelBuilder.SetupArrow(go, DifficultyLevel.level1, i * 0.18f);
			}
		}

		// The storm's sound and the footprints.
		private static void Atmosphere(GameObject root)
		{
			const string sounds = "Assets/_Sounds/Winter";
			var audio = root.GetComponentInChildren<Blizzard>().gameObject.AddComponent<StormAudio>();
			var so = new SerializedObject(audio);
			void Clip(string field, string file) => so.FindProperty(field).objectReferenceValue =
				AssetDatabase.LoadAssetAtPath<AudioClip>($"{sounds}/{file}.ogg");
			Clip("_loop", "snowstorm_loop");
			Clip("_turn", "snowstorm_turn");
			Clip("_gust", "snowstorm_gust");
			Clip("_roar", "inhuman_roar");
			Clip("_cry", "human_cry");
			so.ApplyModifiedPropertiesWithoutUndo();
			if (root.TryGetComponent<IntroLevel>(out var intro))
				SetField(intro, "_stormAudio", audio);

			var prints = new GameObject("SnowPrints");
			prints.transform.SetParent(root.transform, false);
			prints.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			so = new SerializedObject(prints.AddComponent<SnowPrints>());
			so.FindProperty("_material").objectReferenceValue = ShaderMat("Snow_Print", "Crowds/Snow Print");
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		// Two soldiers at the hood of the wreck, waiting for the player (AllySquad; Docs/AllySoldierFeature.md).
		private static AllySquad Allies(Level l, Transform mrap)
		{
			Zone(l.Mission, "WN_hood", mrap.position, new Vector3(12f, 2f, 12f)); // a mission object: turns the objective banner on
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AllySoldierBuilder.PrefabPath);
			if (prefab == null)
			{
				Debug.LogWarning($"{Log} {AllySoldierBuilder.PrefabPath} missing (Build Ally Soldier) — no allies.");
				return null;
			}
			var squad = Child(l.Mission, "AllySquad");
			var allySquad = squad.gameObject.AddComponent<AllySquad>();
			var squadSo = new SerializedObject(allySquad);
			squadSo.FindProperty("_joinOnApproach").boolValue = false; // after the cutscene (IntroSystem)
			squadSo.ApplyModifiedPropertiesWithoutUndo();
			// Local to the wreck: (right of the hood), (ahead of the bumper); yaw is local too.
			var spots = new[] { (at: new Vector3(2.35f, 0f, 2.5f), yaw: 55f), (at: new Vector3(-0.3f, 0f, 4.5f), yaw: 105f) };
			for (int i = 0; i < spots.Length; i++)
			{
				var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, squad);
				go.name = $"AllySoldier_{i + 1}";
				var at = mrap.TransformPoint(spots[i].at);
				go.transform.SetPositionAndRotation(V(at.x, at.z), mrap.rotation * Quaternion.Euler(0f, spots[i].yaw, 0f));
				var soldier = new SerializedObject(go.GetComponent<AllySoldier>());
				soldier.FindProperty("_reloadVoice").objectReferenceValue =
					AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/_Sounds/Winter/reload_voice_{i + 1}.ogg");
				soldier.ApplyModifiedPropertiesWithoutUndo();
			}
			return allySquad;
		}

		// A grid of points over the whole field: only those 22–42 m from the player spawn, so wherever the fight moves
		// the horde comes from every side, out of the fog.
		private static void HordeSpawns(Level l)
		{
			MobEntry Entry(string id, float weight) => Mob(id, weight,
				(DifficultyLevel.level2, 3f), (DifficultyLevel.level3, 1.5f), (DifficultyLevel.level4, 0.8f));
			var mobs = new[] { Entry(IntroMobsBuilder.SoldierId, 3f), Entry(IntroMobsBuilder.NbcId, 1f) };
			for (int x = -56; x <= 56; x += 14)
				for (int z = -56; z <= 56; z += 14)
				{
					if (Mathf.Abs(x) >= 14 || Mathf.Abs(z) >= 14)
						Spawn(l.Spawns, "WN", V(x, z), mobs);
					if ((x / 14 + z / 14) % 4 == 0 && (x != 0 || z != 0))
						FallbackPoint(l, V(x + 4f, z + 3f));
				}
		}

		// Blue hour: the sun is down, the sky still lights the snow. NightLighting with dusk values.
		private static void Dusk(GameObject root)
		{
			var so = new SerializedObject(root.AddComponent<NightLighting>());
			void C(string field, float r, float g, float b) => so.FindProperty(field).colorValue = new Color(r, g, b);
			void F(string field, float v) => so.FindProperty(field).floatValue = v;
			C("_sunColor", 0.68f, 0.72f, 0.95f);
			F("_sunIntensity", 0.5f);
			C("_ambientSky", 0.34f, 0.4f, 0.55f);
			C("_ambientEquator", 0.32f, 0.33f, 0.45f);
			C("_ambientGround", 0.2f, 0.21f, 0.29f);
			C("_fogColor", 0.29f, 0.32f, 0.44f);
			F("_fogDensity", 0.022f);
			F("_playerLightIntensity", 0.9f);
			F("_mobileLightRangeScale", 0.8f);
			var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NeonUiBuilder.VolumeProfilePath);
			so.FindProperty("_profile").objectReferenceValue = profile;
			if (profile == null)
				Debug.LogWarning($"{Log} {NeonUiBuilder.VolumeProfilePath} missing (Neon UI ▸ Build Main Menu) — no bloom.");
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		// ================================================================== snowed-in MRAP

		// Mrap_Wreck (nested prefab: obstacle, bullet blocker and mesh stay shared) sunk and tilted, with a snow mesh on
		// everything that faces up, working headlights and drifts against the hull.
		private static GameObject BuildMrap()
		{
			var wreckPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WreckPath);
			if (wreckPrefab == null)
			{
				Debug.LogError($"{Log} {WreckPath} not found — run Build Street Vehicle Models Only first.");
				return null;
			}
			return SavePrefab(MrapPath, root =>
			{
				// Snow, drifts and beams are visual only (the wreck's own obstacle cuts the navmesh).
				root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var body = Child(root.transform, "Body");
				body.SetLocalPositionAndRotation(new Vector3(0f, -0.26f, 0f), Quaternion.Euler(2.5f, 0f, -4f));
				PrefabUtility.InstantiatePrefab(wreckPrefab, body);

				var snow = new SnowMesh();
				snow.Caps(wreckPrefab.GetComponent<MeshFilter>().sharedMesh);
				// Roof (with the turret floor); hood from the windshield to the nose; a bank against the windshield.
				snow.Pad(-1.16f, 1.16f, RearZ + 0.02f, WindTopZ + 0.02f, _ => Roof - 0.015f, 0.25f, 1);
				snow.Pad(-1.17f, 1.17f, HoodZ - 0.06f, NoseZ - 0.28f, HoodTop, 0.2f, 2);
				snow.Pad(-1.1f, 1.1f, HoodZ - 0.2f, HoodZ + 0.35f, HoodTop, 0.34f, 3);
				Attach(body, "Snow", snow.Save($"{VehicleMeshes}/Mrap_Snow.asset", "Mrap_Snow"), _snowCap);

				foreach (float side in new[] { -1f, 1f })
					Headlight(body, side);

				// Drifts: a big one along the windward (left rear) side, small ones round the wheels and under the open door.
				var drifts = new SnowMesh();
				drifts.Mound(new Vector3(-1.5f, 0f, -1.9f), 2.5f, 1.25f, 1.0f, 90f, 11);
				drifts.Mound(new Vector3(-0.6f, 0f, -3.6f), 1.9f, 1.2f, 0.8f, 10f, 12);
				drifts.Mound(new Vector3(1.4f, 0f, -2.2f), 1.5f, 0.8f, 0.5f, 85f, 13);
				drifts.Mound(new Vector3(1.35f, 0f, 1.7f), 1.3f, 0.75f, 0.5f, 100f, 14);
				drifts.Mound(new Vector3(-1.4f, 0f, 1.95f), 1.4f, 0.8f, 0.55f, 80f, 15);
				drifts.Mound(new Vector3(-1.7f, 0f, 0.6f), 1.3f, 0.8f, 0.4f, 60f, 16);
				drifts.Mound(new Vector3(0.1f, 0f, 3.3f), 1.5f, 0.7f, 0.35f, 5f, 17);
				Attach(root.transform, "Drifts", drifts.Save($"{VehicleMeshes}/Mrap_SnowDrifts.asset", "Mrap_SnowDrifts"), _snowCap);
			});
		}

		private static float HoodTop(float z) => z < 2.7f ? 2.19f : z < 3.2f
			? Mathf.Lerp(2.19f, 2.04f, (z - 2.7f) / 0.5f) : Mathf.Lerp(2.04f, 1.94f, (z - 3.2f) / 0.17f);

		private static void Headlight(Transform body, float side)
		{
			var pivot = Child(body, side < 0f ? "Headlight_L" : "Headlight_R");
			pivot.SetLocalPositionAndRotation(new Vector3(side * 0.98f, 2.14f, 3.18f), Quaternion.Euler(7f, side * 4f, 0f));
			var disc = Primitive(PrimitiveType.Cylinder, "Lens", pivot, _lamp, Vector3.zero, Quaternion.Euler(90f, 0f, 0f),
				new Vector3(0.26f, 0.05f, 0.26f));
			disc.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			Attach(pivot, "Beam", BeamMesh(), _beam);

			var light = Child(pivot, "Light").gameObject.AddComponent<Light>();
			light.transform.localPosition = new Vector3(0f, 0f, 0.1f);
			light.type = LightType.Spot;
			light.color = new Color(1f, 0.87f, 0.64f);
			light.intensity = 90f;
			light.range = 30f;
			light.spotAngle = 52f;
			light.innerSpotAngle = 18f;
			light.shadows = LightShadows.None;
		}

		// Open cone, 11 m along +Z; UV.y 0 at the lamp → 1 at the far end (Crowds/Light Beam).
		internal static Mesh BeamMesh()
		{
			const int seg = 24, rings = 4;
			const float length = 11f, r0 = 0.1f, r1 = 2.6f;
			var v = new List<Vector3>();
			var n = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			const float slope = (r1 - r0) / length;
			for (int j = 0; j <= rings; j++)
				for (int i = 0; i <= seg; i++)
				{
					float a = Mathf.PI * 2f * i / seg, k = (float)j / rings;
					var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
					v.Add(d * Mathf.Lerp(r0, r1, k) + Vector3.forward * (length * k));
					n.Add((d - Vector3.forward * slope).normalized);
					uv.Add(new Vector2((float)i / seg, k));
				}
			for (int j = 0; j < rings; j++)
				for (int i = 0; i < seg; i++)
				{
					int a = j * (seg + 1) + i, b = a + seg + 1;
					t.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
				}
			var mesh = new Mesh { name = "LightBeam" };
			mesh.SetVertices(v);
			mesh.SetNormals(n);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateBounds();
			return SuburbBuilder.SaveMesh(mesh, $"{VehicleMeshes}/LightBeam.asset");
		}

		private static GameObject Attach(Transform parent, string name, Mesh mesh, Material material)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = material;
			r.shadowCastingMode = ShadowCastingMode.Off;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			return go;
		}

		/// <summary>Low-poly snow: lumpy pads on flat roofs, caps on every small upward face of a mesh, ground mounds.</summary>
		private sealed class SnowMesh
		{
			private sealed class Patch
			{
				public Vector3 Normal;
				public readonly List<(Vector3 a, Vector3 b, Vector3 c)> Tris = new();
				public readonly HashSet<(Vector3Int, Vector3Int)> Edges = new();
			}

			private readonly List<Vector3> _v = new();
			private readonly List<int> _t = new();

			private static float Noise(float x, float z, int seed) =>
				Mathf.PerlinNoise(x * 1.4f + seed * 17.3f, z * 1.4f + seed * 5.1f);

			/// <summary>Snow lying on x0..x1 × z0..z1 over baseY(z), up to <paramref name="h"/> thick, rounded off at the rim.</summary>
			public void Pad(float x0, float x1, float z0, float z1, Func<float, float> baseY, float h, int seed)
			{
				const float step = 0.16f, rim = 0.2f;
				int nx = Mathf.Max(3, Mathf.CeilToInt((x1 - x0) / step)), nz = Mathf.Max(3, Mathf.CeilToInt((z1 - z0) / step));
				Grid(nx, nz, (i, j) =>
				{
					float x = Mathf.Lerp(x0, x1, (float)i / nx), z = Mathf.Lerp(z0, z1, (float)j / nz);
					float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(x - x0, x1 - x), Mathf.Min(z - z0, z1 - z)) / rim);
					float round = Mathf.Sqrt(1f - (1f - edge) * (1f - edge));
					return new Vector3(x, baseY(z) + h * round * (0.55f + 0.45f * Noise(x, z, seed)), z);
				});
			}

			/// <summary>Elliptic mound (half axes rx × rz, turned by yaw) on the ground at <paramref name="c"/>.</summary>
			public void Mound(Vector3 c, float rx, float rz, float h, float yaw, int seed)
			{
				const int rings = 6, seg = 18;
				var q = Quaternion.Euler(0f, yaw, 0f);
				Grid(seg, rings, (i, j) =>
				{
					float a = Mathf.PI * 2f * (i % seg) / seg, k = (float)j / rings;
					float wobble = 0.85f + 0.3f * Noise(Mathf.Cos(a), Mathf.Sin(a), seed);
					var flat = q * new Vector3(Mathf.Cos(a) * rx * k * wobble, 0f, Mathf.Sin(a) * rz * k * wobble);
					float s = 1f - k * k;
					return c + flat + Vector3.up * (h * s * s * (0.8f + 0.4f * Noise(flat.x, flat.z, seed)) - 0.03f);
				});
			}

			// Grid of points, facing up whatever the direction of the axes.
			private void Grid(int nx, int nz, Func<int, int, Vector3> at)
			{
				int first = _v.Count;
				for (int j = 0; j <= nz; j++)
					for (int i = 0; i <= nx; i++)
						_v.Add(at(i, j));
				for (int j = 0; j < nz; j++)
					for (int i = 0; i < nx; i++)
					{
						int a = first + j * (nx + 1) + i;
						Up(a, a + 1, a + nx + 2);
						Up(a, a + nx + 2, a + nx + 1);
					}
			}

			private void Up(int a, int b, int c)
			{
				if (Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]).y < 0f)
					(b, c) = (c, b);
				_t.Add(a); _t.Add(b); _t.Add(c);
			}

			/// <summary>
			/// A snow cap on every small upward face of a vehicle mesh (fenders, door top, shields, mirrors, bumper).
			/// Big faces (roof, hood: <see cref="Pad"/>), glass, lamps, tyres, decals and anything low are skipped.
			/// </summary>
			public void Caps(Mesh mesh)
			{
				var v = mesh.vertices;
				var uv = mesh.uv;
				var t = mesh.triangles;
				var skip = new HashSet<Vector2>();
				foreach (var s in new[] { Sw.Tire, Sw.Under, Sw.Glass, Sw.Head, Sw.Amber, Sw.Rim, Sw.Hub })
					skip.Add(VehicleMesh.SlotUV(s));
				static Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 1000f);

				// Flat patches: upward triangles joined over shared edges with the same normal.
				var patches = new List<Patch>();
				for (int i = 0; i < t.Length; i += 3)
				{
					if (uv[t[i]] != uv[t[i + 1]] || uv[t[i]] != uv[t[i + 2]] || skip.Contains(uv[t[i]]))
						continue; // a decal, or no place for snow
					Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
					var n = Vector3.Cross(b - a, c - a).normalized;
					if (n.y < 0.6f || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < 0.95f)
						continue;
					var edges = new[] { (Key(a), Key(b)), (Key(b), Key(c)), (Key(c), Key(a)) };
					var patch = patches.Find(p => Vector3.Dot(p.Normal, n) > 0.999f &&
						Array.Exists(edges, e => p.Edges.Contains((e.Item2, e.Item1))));
					if (patch == null)
						patches.Add(patch = new Patch { Normal = n });
					patch.Tris.Add((a, b, c));
					foreach (var e in edges)
						patch.Edges.Add(e);
				}

				foreach (var patch in patches)
				{
					float area = 0f;
					var centre = Vector3.zero;
					foreach (var (a, b, c) in patch.Tris)
					{
						area += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
						centre += (a + b + c) / (3f * patch.Tris.Count);
					}
					if (area < 0.02f || area > 1f)
						continue;
					float h = Mathf.Min(0.1f, 0.03f + 0.12f * Mathf.Sqrt(area));
					Vector3 Top(Vector3 p) => Vector3.Lerp(p, centre, 0.06f) + Vector3.up * h;
					Vector3 Foot(Vector3 p) => p + (p - centre).normalized * 0.015f - Vector3.up * 0.01f;
					foreach (var (a, b, c) in patch.Tris)
					{
						Flat(Top(a), Top(b), Top(c));
						foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) })
						{
							if (patch.Edges.Contains((Key(q), Key(p))))
								continue; // inner edge
							Flat(Foot(p), Top(q), Top(p));
							Flat(Foot(p), Foot(q), Top(q));
						}
					}
				}
			}

			private void Flat(Vector3 a, Vector3 b, Vector3 c)
			{
				int i = _v.Count;
				_v.Add(a); _v.Add(b); _v.Add(c);
				_t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
			}

			public Mesh Save(string path, string name)
			{
				var mesh = new Mesh { name = name };
				if (_v.Count > 65000)
					mesh.indexFormat = IndexFormat.UInt32;
				mesh.SetVertices(_v);
				mesh.SetUVs(0, new Vector2[_v.Count]); // world UVs in the shader
				mesh.SetTriangles(_t, 0);
				mesh.RecalculateNormals();
				mesh.RecalculateBounds();
				Debug.Log($"{Log} {name}: {_t.Count / 3} triangles.");
				return SuburbBuilder.SaveMesh(mesh, path);
			}
		}
	}
}
