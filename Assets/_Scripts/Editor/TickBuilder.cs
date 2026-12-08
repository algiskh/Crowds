using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tick jumper mob (Docs/TickMobFeature.md). <b>Tools ▸ Crowds ▸ Build Tick</b>:
	/// <list type="bullet">
	/// <item>imports <c>Assets/Model/Tick/Tick.fbx</c> (rigged + animated in Blender by <c>ArtSource/Models/tick_rig.py</c>)
	/// as Generic with clips idle/move/jump/fallen/parasite, a URP Lit material (albedo, normal, metal-AO-smoothness mask);</item>
	/// <item><c>Assets/_Animations/Mob/Tick.controller</c>: states idle, run + walk (the move clip, speed by the
	/// MoveSpeed parameter), jump, fallen, parasite;</item>
	/// <item><c>_Prefabs/Mobs/Tick.prefab</c> from Mob.prefab (humanoid removed), the telegraph ring
	/// <c>_Prefabs/Props/TickTarget.prefab</c>, config <c>_Data/Mobs/Tick.asset</c> in MobConfigHolder.</item>
	/// </list>
	/// <b>Tools ▸ Crowds ▸ Add Tick To Levels</b> puts it into the spawn lists (and wave quotas) of Dinery, Night Street,
	/// Key, Mall and Cold Storage. Main Street gets it from its own builder (waves + wall perches). Both idempotent.
	/// </summary>
	public static class TickBuilder
	{
		private const string Log = "[Tick]";
		internal const string Id = "Tick";
		private const string Folder = "Assets/Model/Tick";
		private const string FbxPath = Folder + "/Tick.fbx";
		private const string ControllerPath = "Assets/_Animations/Mob/Tick.controller";
		private const string PrefabPath = "Assets/_Prefabs/Mobs/Tick.prefab";
		private const string RingPrefabPath = "Assets/_Prefabs/Props/TickTarget.prefab";
		private const string ConfigPath = "Assets/_Data/Mobs/Tick.asset";
		private const string MobTemplatePath = "Assets/_Prefabs/Mobs/Mob.prefab";
		private const string MobHolderPath = "Assets/_Data/MobConfigHolder.asset";
		private const int LootHealth = 1;
		private const int LootBonus = 4;

		/// <summary>Replaces the drop table of <paramref name="config"/> with exactly these entries.</summary>
		private static void SetLoot(MobConfig config, params (int type, string id, int count, float chance)[] loot)
		{
			var so = new SerializedObject(config);
			var list = so.FindProperty("_possibleLoots");
			list.arraySize = loot.Length;
			for (int i = 0; i < loot.Length; i++)
			{
				var e = list.GetArrayElementAtIndex(i);
				e.FindPropertyRelative("LootType").intValue = loot[i].type;
				e.FindPropertyRelative("Id").stringValue = loot[i].id;
				e.FindPropertyRelative("Count").intValue = loot[i].count;
				e.FindPropertyRelative("Chance").floatValue = loot[i].chance;
				e.FindPropertyRelative("AmmoCaliber").intValue = 0;
			}
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
		}

		// Clip name in the FBX ("TickRig|idle") → loop.
		private static readonly Dictionary<string, bool> Clips = new()
		{
			{ "idle", true }, { "move", true }, { "jump", false }, { "fallen", true }, { "parasite", true },
		};

		[MenuItem("Tools/Crowds/Build Tick")]
		public static void Build()
		{
			var material = Material();
			ImportModel();
			var controller = Controller();
			var ring = RingPrefab();
			var prefab = Prefab(material, controller);
			var config = Config(prefab, ring);
			EliteGrenadierRevolverBuilder.AddToArray(MobHolderPath, "_mobConfigs", config);
			SetupSounds();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} built: {PrefabPath}, {ConfigPath}");
		}

		// ------------------------------------------------------------------ material

		private static Material Material()
		{
			var albedo = Texture($"{Folder}/Tick_Albedo.png", srgb: true, normal: false);
			var normal = Texture($"{Folder}/Tick_Normal.png", srgb: false, normal: true);
			var mask = Texture($"{Folder}/Tick_Mask.png", srgb: false, normal: false); // R metal, G AO, A smoothness
			string path = $"{Folder}/Tick.mat";
			var material = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (material == null)
			{
				material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
				AssetDatabase.CreateAsset(material, path);
			}
			material.SetTexture("_BaseMap", albedo);
			material.SetColor("_BaseColor", Color.white);
			material.SetTexture("_BumpMap", normal);
			material.SetFloat("_BumpScale", 1f);
			material.EnableKeyword("_NORMALMAP");
			material.SetTexture("_MetallicGlossMap", mask);
			material.SetFloat("_Smoothness", 1f); // multiplies the mask alpha
			material.SetFloat("_SmoothnessTextureChannel", 0f);
			material.EnableKeyword("_METALLICSPECGLOSSMAP");
			material.SetTexture("_OcclusionMap", mask);
			material.SetFloat("_OcclusionStrength", 1f);
			material.EnableKeyword("_OCCLUSIONMAP");
			material.enableInstancing = true;
			EditorUtility.SetDirty(material);
			return material;
		}

		private static Texture2D Texture(string path, bool srgb, bool normal)
		{
			var importer = (TextureImporter)AssetImporter.GetAtPath(path);
			if (importer == null)
			{
				Debug.LogError($"{Log} {path} missing");
				return null;
			}
			importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
			importer.textureShape = TextureImporterShape.Texture2D;
			importer.sRGBTexture = srgb;
			importer.maxTextureSize = 1024;
			importer.mipmapEnabled = true;
			importer.alphaSource = path.Contains("_Mask") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
			importer.SaveAndReimport();
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}

		// ------------------------------------------------------------------ model + clips

		private static void ImportModel()
		{
			var importer = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
			importer.animationType = ModelImporterAnimationType.Generic;
			importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
			importer.materialImportMode = ModelImporterMaterialImportMode.None;
			importer.importAnimation = true;
			importer.importBlendShapes = false;
			importer.importCameras = false;
			importer.importLights = false;
			importer.globalScale = 1f;
			importer.useFileScale = true;
			importer.animationCompression = ModelImporterAnimationCompression.Optimal;

			var takes = importer.defaultClipAnimations;
			var clips = new List<ModelImporterClipAnimation>();
			foreach (var take in takes)
			{
				string name = take.takeName;
				int bar = name.LastIndexOf('|');
				if (bar >= 0)
					name = name.Substring(bar + 1);
				if (!Clips.TryGetValue(name, out bool loop))
					continue;
				take.name = name;
				take.loopTime = loop;
				take.loopPose = false;
				take.lockRootRotation = false;
				take.lockRootHeightY = false;
				take.lockRootPositionXZ = false;
				clips.Add(take);
			}
			importer.clipAnimations = clips.ToArray();
			importer.SaveAndReimport();
			Debug.Log($"{Log} model: {clips.Count}/{Clips.Count} clips ({string.Join(", ", clips.ConvertAll(c => c.name))})");
		}

		private static AnimationClip Clip(string name)
		{
			foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
				if (asset is AnimationClip clip && clip.name == name)
					return clip;
			Debug.LogError($"{Log} clip '{name}' not found in {FbxPath}");
			return null;
		}

		private static AnimatorController Controller()
		{
			if (File.Exists(ControllerPath))
				AssetDatabase.DeleteAsset(ControllerPath);
			var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
			controller.AddParameter("MoveSpeed", AnimatorControllerParameterType.Float);
			var parameters = controller.parameters;
			parameters[0].defaultFloat = 1f;
			controller.parameters = parameters;
			var sm = controller.layers[0].stateMachine;
			var move = Clip("move");
			AnimatorState State(string name, AnimationClip clip, bool speedParam, Vector2 at)
			{
				var state = sm.AddState(name, at);
				state.motion = clip;
				state.writeDefaultValues = true;
				if (speedParam)
				{
					state.speedParameterActive = true;
					state.speedParameter = "MoveSpeed";
				}
				return state;
			}
			var idle = State("idle", Clip("idle"), false, new Vector2(300, 0));
			State("run", move, true, new Vector2(300, 80));
			State("walk", move, true, new Vector2(300, 160));
			State("jump", Clip("jump"), false, new Vector2(560, 0));
			State("fallen", Clip("fallen"), false, new Vector2(560, 80));
			State("parasite", Clip("parasite"), false, new Vector2(560, 160));
			sm.defaultState = idle;
			EditorUtility.SetDirty(controller);
			return controller;
		}

		// ------------------------------------------------------------------ prefabs

		private static GameObject RingPrefab()
		{
			string texPath = $"{Folder}/TickTarget.png";
			var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
			importer.textureType = TextureImporterType.Default;
			importer.alphaIsTransparency = true;
			importer.alphaSource = TextureImporterAlphaSource.FromInput;
			importer.wrapMode = TextureWrapMode.Clamp;
			importer.mipmapEnabled = true;
			importer.SaveAndReimport();
			var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

			string matPath = $"{Folder}/TickTarget.mat";
			var material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
			if (material == null)
			{
				material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
				AssetDatabase.CreateAsset(material, matPath);
			}
			material.SetTexture("_BaseMap", texture);
			material.SetColor("_BaseColor", new Color(1f, 0.22f, 0.28f, 0.9f));
			material.SetFloat("_Surface", 1f);
			material.SetFloat("_Blend", 0f);
			material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
			material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
			material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
			material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
			material.SetFloat("_ZWrite", 0f);
			material.SetFloat("_Cull", 2f);
			material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
			material.SetOverrideTag("RenderType", "Transparent");
			material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 40;
			EditorUtility.SetDirty(material);

			var root = new GameObject("TickTarget");
			try
			{
				var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
				quad.name = "Visual";
				Object.DestroyImmediate(quad.GetComponent<Collider>());
				quad.transform.SetParent(root.transform, false);
				quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
				var renderer = quad.GetComponent<MeshRenderer>();
				renderer.sharedMaterial = material;
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				return PrefabUtility.SaveAsPrefabAsset(root, RingPrefabPath);
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		private static GameObject Prefab(Material material, AnimatorController controller)
		{
			var template = AssetDatabase.LoadAssetAtPath<GameObject>(MobTemplatePath);
			var root = (GameObject)PrefabUtility.InstantiatePrefab(template);
			try
			{
				PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
				root.name = "Tick";
				foreach (var humanoid in root.GetComponentsInChildren<SimpleAnimator>(true))
					Object.DestroyImmediate(humanoid.gameObject);
				var capsule = root.transform.Find("Capsule");
				if (capsule != null)
					Object.DestroyImmediate(capsule.gameObject);
				foreach (var c in root.GetComponents<Collider>())
					Object.DestroyImmediate(c);

				// The rigged model (nested FBX prefab, so a re-export just reimports).
				var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
				var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
				model.name = "Body";
				model.transform.localPosition = Vector3.zero;
				model.transform.localRotation = Quaternion.identity;
				model.transform.localScale = Vector3.one;
				// The tick must face +Z: the Head bone in front of the root.
				var head = FindDeep(model.transform, "Head");
				if (head != null && model.transform.InverseTransformPoint(head.position).z < 0f)
				{
					model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
					Debug.Log($"{Log} model turned 180° to face +Z");
				}
				foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
				{
					smr.sharedMaterial = material;
					smr.updateWhenOffscreen = false;
					smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // BlobShadowSystem
				}
				var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
				animator.runtimeAnimatorController = controller;
				animator.applyRootMotion = false;
				animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
				var simple = model.AddComponent<SimpleAnimator>();
				var simpleSo = new SerializedObject(simple);
				simpleSo.FindProperty("_animator").objectReferenceValue = animator;
				simpleSo.FindProperty("_defaultAnimationName").stringValue = "idle";
				simpleSo.ApplyModifiedPropertiesWithoutUndo();

				var colliderGo = new GameObject("Collider");
				colliderGo.transform.SetParent(root.transform, false);
				colliderGo.transform.localPosition = new Vector3(0f, 0.36f, -0.05f);
				colliderGo.layer = root.layer; // mob layer (bullets / cursor pick)
				var collider = colliderGo.AddComponent<SphereCollider>();
				collider.radius = 0.42f;

				var bar = root.GetComponentInChildren<Scene.UI.MeshHealthBar>(true);
				if (bar != null)
					bar.transform.localPosition = new Vector3(0f, 1.1f, 0f);

				var agent = root.GetComponent<NavMeshAgent>();
				if (agent != null)
				{
					agent.radius = 0.45f;
					agent.height = 0.8f;
				}

				var mob = root.GetComponent<Mob>();
				var so = new SerializedObject(mob);
				so.FindProperty("_collider").objectReferenceValue = collider;
				so.FindProperty("_animator").objectReferenceValue = simple;
				so.FindProperty("_weapon").objectReferenceValue = null;
				so.ApplyModifiedPropertiesWithoutUndo();

				var smrBounds = model.GetComponentInChildren<SkinnedMeshRenderer>();
				if (smrBounds != null)
					Debug.Log($"{Log} body bounds {smrBounds.bounds.size}, head at {(head != null ? root.transform.InverseTransformPoint(head.position) : Vector3.zero)}");
				return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		private static Transform FindDeep(Transform t, string name)
		{
			if (t.name == name)
				return t;
			for (int i = 0; i < t.childCount; i++)
			{
				var found = FindDeep(t.GetChild(i), name);
				if (found != null)
					return found;
			}
			return null;
		}

		// ------------------------------------------------------------------ config

		private static TickMobConfig Config(GameObject prefab, GameObject ring)
		{
			var config = AssetDatabase.LoadAssetAtPath<TickMobConfig>(ConfigPath);
			if (config == null)
			{
				config = ScriptableObject.CreateInstance<TickMobConfig>();
				AssetDatabase.CreateAsset(config, ConfigPath);
			}
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = Id;
			so.FindProperty("_health").floatValue = 60f;
			so.FindProperty("_speed").floatValue = 1.5f;
			so.FindProperty("_damage").floatValue = 0f; // hurts by latching on (TickSystem), contact damage is off
			so.FindProperty("_collisionRadius").floatValue = 0.5f;
			so.FindProperty("_hitCooldown").floatValue = 1f;
			so.FindProperty("_prefab").objectReferenceValue = prefab.GetComponent<Mob>();
			so.FindProperty("_targetType").intValue = 1; // like the other mobs
			so.FindProperty("_deathEffectId").stringValue = DeathEffectId; // made by SetupSounds (Build calls it next)
			so.FindProperty("_crowdLibrary").objectReferenceValue = null;
			so.FindProperty("_headwear").objectReferenceValue = null;
			so.FindProperty("_deathAnimationTime").floatValue = 0f;
			so.FindProperty("_scale").floatValue = 1f;
			so.FindProperty("_tint").colorValue = Color.white;
			so.FindProperty("_targetRing").objectReferenceValue = ring;
			so.FindProperty("_moveClipSpeed").floatValue = 0.4f; // the move clip covers ~0.34 m/s at 1x
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			// Rare drops (0.05 in all), the "useful" kind only: health, shield, speed (Docs/TickMobFeature.md).
			SetLoot(config, (LootHealth, "", 15, 0.03f), (LootBonus, "shield", 1, 0.01f), (LootBonus, "speedup", 1, 0.01f));
			return config;
		}

		// ------------------------------------------------------------------ sounds

		// Clips: ArtSource/Sounds/Tick_Idle/*.mp3 → Assets/_Sounds/Tick/*.wav (mono; stunned +22 dB, walk +9 dB,
		// bite2 −2 dB to level them with the rest — the source recordings are much quieter).
		private const string SoundFolder = "Assets/_Sounds/Tick";
		private const string DeathEffectId = "tick_dead";
		private const string DeathEffectPath = "Assets/_Prefabs/Effects/TickDeadEffect.prefab";
		private const string ZombieDeadEffectPath = "Assets/_Prefabs/Effects/ZombieDeadEffect.prefab";

		private static AudioClip SoundClip(string name)
		{
			var path = $"{SoundFolder}/{name}.wav";
			var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
			if (clip == null)
				Debug.LogWarning($"{Log} {path} not found");
			return clip;
		}

		/// <summary>
		/// <b>Tools ▸ Crowds ▸ Setup Tick Sounds</b> (also part of Build Tick): import settings of the tick clips, their
		/// slots in Tick.asset (idle / walk / bites / stunned, played by TickSystem) and the death effect
		/// <c>tick_dead</c> = a ZombieDeadEffect variant screaming one of the two screams (SceneEffect._sounds,
		/// routed through SfxPlayer, so a grenade into several ticks is one scream). Idempotent.
		/// </summary>
		[MenuItem("Tools/Crowds/Setup Tick Sounds")]
		public static void SetupSounds()
		{
			foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { SoundFolder }))
			{
				var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
				importer.forceToMono = true;
				importer.loadInBackground = false;
				var s = importer.defaultSampleSettings;
				s.loadType = AudioClipLoadType.CompressedInMemory;
				s.compressionFormat = AudioCompressionFormat.Vorbis;
				s.quality = 0.5f;
				s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
				importer.defaultSampleSettings = s;
				importer.SaveAndReimport();
			}

			var screams = new[] { SoundClip("tick_scream"), SoundClip("tick_scream2") };
			var effect = DeathEffect(screams);
			if (effect != null)
				KeyLevelBuilder.RegisterEffect(DeathEffectId, effect, 1f);

			var config = AssetDatabase.LoadAssetAtPath<TickMobConfig>(ConfigPath);
			if (config == null)
			{
				Debug.LogWarning($"{Log} {ConfigPath} not found: run Build Tick");
				return;
			}
			var so = new SerializedObject(config);
			so.FindProperty("_idleSound").objectReferenceValue = SoundClip("tick_idle");
			so.FindProperty("_walkSound").objectReferenceValue = SoundClip("tick_walk");
			so.FindProperty("_stunnedSound").objectReferenceValue = SoundClip("tick_stunned");
			var bites = so.FindProperty("_biteSounds");
			bites.arraySize = 2;
			bites.GetArrayElementAtIndex(0).objectReferenceValue = SoundClip("tick_bite");
			bites.GetArrayElementAtIndex(1).objectReferenceValue = SoundClip("tick_bite2");
			if (effect != null)
				so.FindProperty("_deathEffectId").stringValue = DeathEffectId;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} sounds set up: {ConfigPath}, effect '{DeathEffectId}' ({DeathEffectPath})");
		}

		/// <summary>Prefab variant of the zombie death splash with the tick's screams instead of the zombie sound.</summary>
		private static GameObject DeathEffect(AudioClip[] screams)
		{
			var source = AssetDatabase.LoadAssetAtPath<GameObject>(ZombieDeadEffectPath);
			if (source == null)
			{
				Debug.LogWarning($"{Log} {ZombieDeadEffectPath} not found: ticks die with the zombie sound");
				return null;
			}
			var existing = AssetDatabase.LoadAssetAtPath<GameObject>(DeathEffectPath);
			var root = (GameObject)PrefabUtility.InstantiatePrefab(existing != null ? existing : source);
			try
			{
				root.name = "TickDeadEffect";
				var effect = root.GetComponent<SceneEffect>();
				var so = new SerializedObject(effect);
				var sounds = so.FindProperty("_sounds");
				sounds.arraySize = screams.Length;
				for (int i = 0; i < screams.Length; i++)
					sounds.GetArrayElementAtIndex(i).objectReferenceValue = screams[i];
				var audio = so.FindProperty("_audioSource").objectReferenceValue as AudioSource;
				so.ApplyModifiedPropertiesWithoutUndo();
				if (audio != null)
				{
					audio.clip = null;          // the variants in _sounds are played (PlayOneShot)
					audio.playOnAwake = false;  // no zombie sound on activation
				}
				return PrefabUtility.SaveAsPrefabAsset(root, DeathEffectPath);
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		// ------------------------------------------------------------------ levels

		[MenuItem("Tools/Crowds/Add Tick To Levels")]
		public static void AddToLevels()
		{
			const string levels = "Assets/_Prefabs/Levels/";
			const string configs = "Assets/_Data/Levels/Configs/";
			int n = 0;
			// Survival: timed stages, spawn lists only (next to SlowStrong / ToxicHelmet).
			n += Spawns(levels + "Level_S_Dinery.prefab", "SlowStrong", 0.35f, (DifficultyLevel.level3, 16f),
				(DifficultyLevel.level4, 13f), (DifficultyLevel.level5, 11f), (DifficultyLevel.level6, 10f), (DifficultyLevel.level7, 8f));
			n += Spawns(levels + "Level_S_NightScroll.prefab", "ToxicHelmet", 0.35f, (DifficultyLevel.level9, 12f));
			// Key level: timed wave stages (no quotas).
			n += Spawns(levels + "Level_02_Key.prefab", "Fast", 0.5f, (DifficultyLevel.level7, 12f), (DifficultyLevel.level8, 10f));
			// Quota waves: the spawn lists + the quota of the wave.
			n += Spawns(levels + "Level_07_Mall.prefab", "Fast", 0.5f, (DifficultyLevel.level3, 8f), (DifficultyLevel.level5, 7f));
			Quota(configs + "Level_Mall.asset", (DifficultyLevel.level3, 3), (DifficultyLevel.level5, 4));
			n += Spawns(levels + "Level_08_ColdStorage.prefab", "Fast", 0.5f, (DifficultyLevel.level3, 8f),
				(DifficultyLevel.level5, 8f), (DifficultyLevel.level8, 7f));
			Quota(configs + "Level_ColdStorage.asset", (DifficultyLevel.level3, 3), (DifficultyLevel.level5, 3), (DifficultyLevel.level8, 4));
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} spawn lists changed on {n} point(s) (Dinery, Night Street, Key, Mall, Cold Storage)");
		}

		/// <summary>
		/// Every spawn point of the level that spawns <paramref name="neighbour"/> at a listed stage gets the tick with
		/// a preset for that stage (merged into an existing Tick entry). Returns the number of points changed.
		/// </summary>
		private static int Spawns(string prefabPath, string neighbour, float weight, params (DifficultyLevel level, float cooldown)[] presets)
		{
			if (!File.Exists(prefabPath))
			{
				Debug.LogWarning($"{Log} {prefabPath} not found");
				return 0;
			}
			var root = PrefabUtility.LoadPrefabContents(prefabPath);
			int changed = 0;
			try
			{
				foreach (var point in root.GetComponentsInChildren<SpawnPoint>(true))
				{
					var so = new SerializedObject(point);
					var configs = so.FindProperty("_spawnConfigs");
					SerializedProperty tick = null;
					var levels = new HashSet<int>();
					for (int i = 0; i < configs.arraySize; i++)
					{
						var c = configs.GetArrayElementAtIndex(i);
						string id = c.FindPropertyRelative("_mobId").stringValue;
						if (id == Id)
							tick = c;
						if (id != neighbour)
							continue;
						var ps = c.FindPropertyRelative("_spawnPresets");
						for (int j = 0; j < ps.arraySize; j++)
							levels.Add(ps.GetArrayElementAtIndex(j).FindPropertyRelative("DifficultyLevel").intValue);
					}
					bool dirty = false;
					foreach (var (level, cooldown) in presets)
					{
						if (!levels.Contains((int)level))
							continue;
						if (tick == null)
						{
							configs.arraySize++;
							tick = configs.GetArrayElementAtIndex(configs.arraySize - 1);
							tick.FindPropertyRelative("_mobId").stringValue = Id;
							tick.FindPropertyRelative("_weight").floatValue = weight;
							tick.FindPropertyRelative("_spawnPresets").arraySize = 0;
						}
						var list = tick.FindPropertyRelative("_spawnPresets");
						bool has = false;
						for (int j = 0; j < list.arraySize; j++)
							has |= list.GetArrayElementAtIndex(j).FindPropertyRelative("DifficultyLevel").intValue == (int)level;
						if (has)
							continue;
						list.arraySize++;
						var p = list.GetArrayElementAtIndex(list.arraySize - 1);
						p.FindPropertyRelative("DifficultyLevel").intValue = (int)level;
						p.FindPropertyRelative("Cooldown").floatValue = cooldown;
						dirty = true;
					}
					if (!dirty)
						continue;
					so.ApplyModifiedPropertiesWithoutUndo();
					changed++;
				}
				if (changed > 0)
					PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			return changed;
		}

		/// <summary>Adds the tick to the mob quota of the listed quota waves (stages without a quota are left alone).</summary>
		private static void Quota(string configPath, params (DifficultyLevel level, int count)[] waves)
		{
			var config = AssetDatabase.LoadAssetAtPath<LevelConfig>(configPath);
			if (config == null)
			{
				Debug.LogWarning($"{Log} {configPath} not found");
				return;
			}
			var so = new SerializedObject(config);
			var stages = so.FindProperty("_difficultyStages");
			foreach (var w in waves)
				for (int i = 0; i < stages.arraySize; i++)
				{
					var stage = stages.GetArrayElementAtIndex(i);
					if (stage.FindPropertyRelative("DifficultyLevel").intValue != (int)w.level)
						continue;
					var quota = stage.FindPropertyRelative("MobQuota");
					if (quota.arraySize == 0)
						continue;
					bool has = false;
					for (int q = 0; q < quota.arraySize; q++)
						has |= quota.GetArrayElementAtIndex(q).FindPropertyRelative("MobId").stringValue == Id;
					if (has)
						continue;
					quota.arraySize++;
					var e = quota.GetArrayElementAtIndex(quota.arraySize - 1);
					e.FindPropertyRelative("MobId").stringValue = Id;
					e.FindPropertyRelative("Count").intValue = w.count;
					Debug.Log($"{Log} {config.name}: quota {w.level} +{w.count} {Id}");
				}
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
		}
	}
}
