using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Builds the mobs of the intro level — Tools ▸ Crowds ▸ Content ▸ Build Intro Mobs. Safe to re-run.
	///  • ZombieSoldier: the SoldierUCP body with the zombie texture (Assets/Model/ZombieSoldierUCP: its own copy of the
	///    rigged FBX and of the FastToxic zombie takes, because mobs import them as Generic), VAT-baked, Fast stats.
	///  • NbcZombie: the hazmat zombie (FastToxic visual and VAT) without the toxic part — no gas cloud, no poison, the
	///    plain death effect.
	/// See Docs/WinterLevelFeature.md.
	/// </summary>
	public static class IntroMobsBuilder
	{
		private const string Log = "[IntroMobs]";
		internal const string SoldierId = "ZombieSoldier";
		internal const string NbcId = "NbcZombie";
		internal const string SlowSoldierId = "SlowSoldier";

		private const string ModelFolder = "Assets/Model/ZombieSoldierUCP";
		private const string MobPrefabs = "Assets/_Prefabs/Mobs";
		private const string Configs = "Assets/_Data/Mobs";
		private const string HolderPath = "Assets/_Data/MobConfigHolder.asset";
		private const string PresetPath = "Assets/_Data/Crowd/Setup/ZombieSoldierMob_ModelSetup.asset";
		private const float SoldierHealth = 120f;
		private const float SlowSoldierHealth = 230f; // SlowStrong has 200
		private const float Height = 1.85f;
		// MobConfig.Scale (with the collider). The soldier is drawn smaller than the other mobs.
		private const float SoldierScale = 1.2f, NbcScale = 1.1f;

		[MenuItem("Tools/Crowds/Content/Build Intro Mobs")]
		public static void Build()
		{
			var soldier = BuildSoldier();
			var nbc = BuildNbc();
			if (soldier == null || nbc == null)
				return;
			var slow = BuildSlowSoldier();
			Register(soldier);
			Register(nbc);
			if (slow != null)
				Register(slow);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Done: {SoldierId}, {NbcId}.");
		}

		private static MobConfig BuildSoldier()
		{
			var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/ZombieSoldierUCP.fbx");
			var mob = CopyOnce<GameObject>($"{MobPrefabs}/FastMob.prefab", $"{MobPrefabs}/ZombieSoldierMob.prefab")?.GetComponent<Mob>();
			var config = CopyOnce<MobConfig>($"{Configs}/Fast.asset", $"{Configs}/{SoldierId}.asset");
			if (model == null || mob == null || config == null)
			{
				Debug.LogError($"{Log} The model, FastMob or Fast config is missing.");
				return null;
			}
			Set(config, SoldierId, mob, SoldierHealth);
			var tint = new SerializedObject(config);
			tint.FindProperty("_tint").colorValue = new Color(1.4f, 1.5f, 1.35f); // the texture is dark: lost at dusk
			tint.ApplyModifiedPropertiesWithoutUndo();

			var preset = Preset(PresetPath, model);
			preset.Clips = new List<MobModelSetupPreset.ClipSource>
			{
				Clip("idle", "Zombie Idle", true), Clip("run", "Zombie Running", true),
				Clip("skid", "Wobbling", true), Clip("die", "Zombie Dying", false),
				Clip("eat", "Zombie Biting", true),
			};
			preset.Prefab = mob;
			preset.VisualName = "ZombieSoldier";
			preset.VatSkipStates = new List<string> { "die" };
			preset.Configs = new List<MobConfig> { config };
			EditorUtility.SetDirty(preset);
			AssetDatabase.SaveAssets();
			if (MobModelPipeline.Run(preset))
				return config;
			Debug.LogError($"{Log} MobModelPipeline failed — see [MobModel] errors above.");
			return null;
		}

		// The zombie soldier as a tougher SlowStrong (its stats and loot), for any level: the Slow mob's gait, so its own
		// clips, prefab and VAT.
		private static MobConfig BuildSlowSoldier()
		{
			const string folder = "Assets/Model/SlowSoldier";
			if (!AssetDatabase.IsValidFolder(folder))
				AssetDatabase.CreateFolder("Assets/Model", "SlowSoldier");
			var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/ZombieSoldierUCP.fbx");
			var mob = CopyOnce<GameObject>($"{MobPrefabs}/ZombieSoldierMob.prefab", $"{MobPrefabs}/SlowSoldierMob.prefab")?.GetComponent<Mob>();
			var config = CopyOnce<MobConfig>($"{Configs}/SlowStrong.asset", $"{Configs}/{SlowSoldierId}.asset");
			if (model == null || mob == null || config == null)
			{
				Debug.LogError($"{Log} The model, ZombieSoldierMob or SlowStrong config is missing.");
				return null;
			}
			Set(config, SlowSoldierId, mob, SlowSoldierHealth);
			var so = new SerializedObject(config);
			so.FindProperty("_tint").colorValue = new Color(1.4f, 1.5f, 1.35f);
			so.ApplyModifiedPropertiesWithoutUndo();

			// The pipeline renames the clip inside an FBX after the visual: copies, not the other soldier's files. Both
			// Mixamo rigs have the same bones and almost the same proportions, so the Slow clip fits as it is.
			MobModelSetupPreset.ClipSource Copy(string state, string from, string take) => new()
			{
				State = state, Loop = true, RemoveRootDrift = true,
				Fbx = CopyOnce<GameObject>($"{from}@{take}.fbx", $"{folder}/SlowSoldier@{take}.fbx"),
			};
			const string soldier = ModelFolder + "/ZombieSoldierUCP";
			var preset = Preset("Assets/_Data/Crowd/Setup/SlowSoldierMob_ModelSetup.asset", model);
			preset.Clips = new List<MobModelSetupPreset.ClipSource>
			{
				Copy("idle", soldier, "Zombie Idle"), Copy("run", "Assets/Model/SlowZombie/SlowZombie", "Zombie Run"),
				Copy("skid", soldier, "Wobbling"), Copy("eat", soldier, "Zombie Biting"),
			};
			preset.Prefab = mob;
			preset.VisualName = "SlowSoldier";
			preset.Configs = new List<MobConfig> { config };
			EditorUtility.SetDirty(preset);
			AssetDatabase.SaveAssets();
			if (MobModelPipeline.Run(preset))
				return config;
			Debug.LogError($"{Log} {SlowSoldierId}: MobModelPipeline failed — see [MobModel] errors above.");
			return null;
		}

		// The zombie soldier's look.
		private static MobModelSetupPreset Preset(string path, GameObject model)
		{
			var preset = AssetDatabase.LoadAssetAtPath<MobModelSetupPreset>(path);
			if (preset == null)
			{
				preset = ScriptableObject.CreateInstance<MobModelSetupPreset>();
				AssetDatabase.CreateAsset(preset, path);
			}
			preset.Model = model;
			preset.BaseColor = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ModelFolder}/ZombieSoldierUCP_BaseColor.jpg");
			preset.Normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ModelFolder}/ZombieSoldierUCP_Normal.png");
			preset.MaterialName = "ZombieSoldierMaterial";
			preset.TargetHeight = Height;
			preset.WeaponPrefab = null;
			preset.BakeVat = true;
			return preset;
		}

		// The NBC zombie is drawn with the FastToxic VAT: the eating clip (CorpseEatingSystem) goes in there.
		private static void AddEatToFastToxic()
		{
			var preset = AssetDatabase.LoadAssetAtPath<MobModelSetupPreset>("Assets/_Data/Crowd/Setup/FastToxicMob_ModelSetup.asset");
			if (preset == null)
				return;
			preset.Clips.RemoveAll(x => x.State == "eat");
			preset.Clips.Add(new MobModelSetupPreset.ClipSource
			{
				State = "eat", Loop = true, RemoveRootDrift = true,
				Fbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Model/FastToxic/FastToxicZombie@Zombie Biting.fbx"),
			});
			EditorUtility.SetDirty(preset);
			if (!MobModelPipeline.Run(preset))
				Debug.LogError($"{Log} FastToxic: MobModelPipeline failed — see [MobModel] errors above.");
		}

		private static MobConfig BuildNbc()
		{
			AddEatToFastToxic();
			string path = $"{MobPrefabs}/NbcZombieMob.prefab";
			var config = CopyOnce<MobConfig>($"{Configs}/FastToxic.asset", $"{Configs}/{NbcId}.asset");
			if (config == null || CopyOnce<GameObject>($"{MobPrefabs}/FastToxicMob.prefab", path) == null)
			{
				Debug.LogError($"{Log} FastToxicMob or FastToxic config is missing.");
				return null;
			}
			var root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				var fog = new HashSet<GameObject>(); // the outermost nested prefab of each particle system
				foreach (var system in root.GetComponentsInChildren<ParticleSystem>(true))
				{
					var nested = PrefabUtility.GetOutermostPrefabInstanceRoot(system.gameObject);
					fog.Add(nested != null && nested != root ? nested : system.gameObject);
				}
				foreach (var go in fog)
					if (go != null)
						Object.DestroyImmediate(go);
				PrefabUtility.SaveAsPrefabAsset(root, path);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			Set(config, NbcId, AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Mob>(), 0f);
			var so = new SerializedObject(config);
			so.FindProperty("_crowdLibrary").objectReferenceValue =
				new SerializedObject(AssetDatabase.LoadAssetAtPath<MobConfig>($"{Configs}/FastToxic.asset"))
					.FindProperty("_crowdLibrary").objectReferenceValue;
			so.FindProperty("_attackModifiers").ClearArray();
			so.FindProperty("_deathEffectId").stringValue = "zombie_dead";
			so.ApplyModifiedPropertiesWithoutUndo();
			return config;
		}

		private static void Set(MobConfig config, string id, Mob prefab, float health)
		{
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = id;
			so.FindProperty("_prefab").objectReferenceValue = prefab;
			so.FindProperty("_scale").floatValue = id == NbcId ? NbcScale : SoldierScale;
			if (health > 0f)
				so.FindProperty("_health").floatValue = health;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
		}

		private static void Register(MobConfig config)
		{
			var so = new SerializedObject(AssetDatabase.LoadAssetAtPath<MobConfigHolder>(HolderPath));
			var list = so.FindProperty("_mobConfigs");
			for (int i = 0; i < list.arraySize; i++)
				if (list.GetArrayElementAtIndex(i).objectReferenceValue == config)
					return;
			list.arraySize++;
			list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = config;
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		private static MobModelSetupPreset.ClipSource Clip(string state, string take, bool loop) => new()
		{
			State = state, Loop = loop, RemoveRootDrift = loop,
			Fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/ZombieSoldierUCP@{take}.fbx"),
		};

		private static T CopyOnce<T>(string from, string to) where T : Object
		{
			var asset = AssetDatabase.LoadAssetAtPath<T>(to);
			return asset != null || !AssetDatabase.CopyAsset(from, to) ? asset : AssetDatabase.LoadAssetAtPath<T>(to);
		}
	}
}
