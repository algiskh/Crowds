using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Survival level "Night Street" (Level_S_NightScroll) — Tools ▸ Crowds ▸ Levels ▸ Build Night Infinite Scroll. The Infinite
	/// Scroll street (Level_01) at night, lit like the main menu backdrop: violet moonlight + fog + bloom
	/// (<see cref="NightLighting"/> on the LevelRoot) and the menu's cyan/pink street lamps in every sector
	/// (NeonUiBuilder.PlaceLamps).
	/// Balance: the stages of Infinite Scroll (Level1 config copy) up to level8, but instead of the "finish" stage (a win)
	/// comes the endless "night of the dead" stage (level9): a hidden 10 h timer, dry (DifficultyStage.NoLootDrops) and only
	/// the top mobs — CheerZombie, FatmanStrong, helmeted GunnerMob on the street points, ToxicHelmet from the sewer
	/// hatches. Nobody outlasts it; the score is the survival time (LevelProgress.RecordSurvival).
	/// Re-run after rebuilding Level_01 or changing Level1: the prefab and config are re-copied in place (guids kept).
	/// See Docs/NightScrollFeature.md.
	/// </summary>
	public static class NightScrollLevelBuilder
	{
		private const string Log = "[NightScrollLevelBuilder]";
		private const string SourcePrefabPath = "Assets/_Prefabs/Levels/Level_01.prefab";
		private const string SourceConfigPath = "Assets/_Data/Levels/Configs/Level1.asset";
		private const string SourceDefinitionPath = "Assets/_Data/Levels/Definitions/LevelDefinition.asset";
		private const string PrefabPath = "Assets/_Prefabs/Levels/Level_S_NightScroll.prefab";
		private const string ConfigPath = "Assets/_Data/Levels/Configs/Level_NightScroll.asset";
		private const string DefinitionPath = "Assets/_Data/Levels/Definitions/Survival/NightScroll.asset";
		private const string SurvivalLibraryPath = "Assets/_Data/Levels/SurvivalLibrary.asset";
		private const string IconPath = CampaignSetup.IconFolder + "/NightScroll.png";
		internal const string DisplayName = "Night Street";

		// The endless last stage.
		private const DifficultyLevel FinalStage = DifficultyLevel.level9;

		// Top mobs of the final stage: (id, weight, cooldown per spawn point, s).
		private static readonly (string id, float weight, float cooldown)[] StreetMobs =
		{
			("CheerZombie", 1f, 4f),
			("FatmanStrong", 0.8f, 6f),
			("GunnerMob", 0.8f, 5f),
			("GrenadierElite", 0.5f, 9f), // EliteGrenadierRevolverBuilder
		};
		private static readonly (string id, float weight, float cooldown)[] HatchMobs =
		{
			("ToxicHelmet", 1f, 6f),
			(MoldBlobBuilder.BigId, 0.6f, 10f), // Tools ▸ Crowds ▸ Content ▸ Build Mold Blob
		};

		[MenuItem("Tools/Crowds/Levels/Build Night Infinite Scroll")]
		public static void Build()
		{
			var config = BuildConfig();
			if (config == null)
				return;
			var prefab = BuildPrefab(config);
			if (prefab == null)
				return;
			BuildDefinition(prefab);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built {PrefabPath} (survival library: {SurvivalLibraryPath}).");
		}

		// ================================================================== config

		private static LevelConfig BuildConfig()
		{
			var source = AssetDatabase.LoadAssetAtPath<LevelConfig>(SourceConfigPath);
			if (source == null)
			{
				Debug.LogError($"{Log} {SourceConfigPath} not found.");
				return null;
			}
			var config = AssetDatabase.LoadAssetAtPath<LevelConfig>(ConfigPath);
			if (config == null)
			{
				if (!AssetDatabase.CopyAsset(SourceConfigPath, ConfigPath))
				{
					Debug.LogError($"{Log} Can't copy {SourceConfigPath} → {ConfigPath}");
					return null;
				}
				config = AssetDatabase.LoadAssetAtPath<LevelConfig>(ConfigPath);
			}
			else
			{
				// Re-sync with Infinite Scroll (keeps this asset's guid).
				EditorUtility.CopySerialized(source, config);
				config.name = Path.GetFileNameWithoutExtension(ConfigPath);
			}

			// Infinite Scroll's stages, minus the winning "finish", plus the endless top-mob stage.
			// (The copy's own deserialized stage objects — nothing is shared with Level1.)
			var stages = GetStages(config)
				.Where(s => s != null && s.DifficultyLevel != DifficultyLevel.finish && s.DifficultyLevel < FinalStage)
				.ToList();
			stages.Add(new DifficultyStage
			{
				// Night of the dead: never ends (10 h, hidden), only the top mobs, dry — nobody outlasts it.
				DifficultyLevel = FinalStage,
				DifficultyTimer = 36000f,
				SpeedMultiplier = 1f,
				InterSpawnCooldown = 0.2f,
				RestTime = 6f,
				EndConditions = System.Array.Empty<SmartConditionWrapper>(),
				ShowTimer = false,
				SpawnOnlyWhileTimer = false,
				NoLootDrops = true,
				Objective = "НОЧЬ МЕРТВЕЦОВ: идут самые сильные, припасов больше не будет. Сколько вы продержитесь?",
			});
			SetField(config, "_difficultyStages", stages);
			EditorUtility.SetDirty(config);
			return config;
		}

		private static List<DifficultyStage> GetStages(LevelConfig config)
		{
			var field = typeof(LevelConfig).GetField("_difficultyStages",
				System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			return field?.GetValue(config) as List<DifficultyStage> ?? new List<DifficultyStage>();
		}

		// ================================================================== prefab

		private static GameObject BuildPrefab(LevelConfig config)
		{
			if (AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath) == null)
			{
				Debug.LogError($"{Log} {SourcePrefabPath} not found.");
				return null;
			}
			// Fresh copy of Level_01 each run; an existing prefab is overwritten in place so its guid (and the definition's
			// reference) stays.
			if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
				AssetDatabase.CopyAsset(SourcePrefabPath, PrefabPath);
			else
			{
				File.Copy(SourcePrefabPath, PrefabPath, true);
				AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);
			}

			var root = PrefabUtility.LoadPrefabContents(PrefabPath);
			try
			{
				root.name = Path.GetFileNameWithoutExtension(PrefabPath);
				var levelRoot = root.GetComponent<LevelRoot>();
				if (levelRoot == null)
				{
					Debug.LogError($"{Log} {SourcePrefabPath} has no LevelRoot.");
					return null;
				}
				var so = new SerializedObject(levelRoot);
				so.FindProperty("_levelConfig").objectReferenceValue = config;
				so.ApplyModifiedPropertiesWithoutUndo();

				var night = root.GetComponent<NightLighting>();
				if (night == null)
					night = root.AddComponent<NightLighting>();
				var nso = new SerializedObject(night);
				nso.FindProperty("_profile").objectReferenceValue =
					AssetDatabase.LoadAssetAtPath<VolumeProfile>(NeonUiBuilder.VolumeProfilePath);
				nso.ApplyModifiedPropertiesWithoutUndo();
				if (nso.FindProperty("_profile").objectReferenceValue == null)
					Debug.LogWarning($"{Log} {NeonUiBuilder.VolumeProfilePath} missing (Neon UI ▸ Build Main Menu) — no bloom.");

				// Lamps ride with their sector when it is recycled; visual only (navmesh ignores them).
				int lamps = 0;
				foreach (var sector in root.GetComponentsInChildren<FloorSector>(true))
				{
					var group = NeonUiBuilder.PlaceLamps(sector.transform);
					if (group == null)
						break;
					group.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
					lamps += group.childCount;
				}

				int street = 0, hatches = 0;
				foreach (var point in root.GetComponentsInChildren<SpawnPoint>(true))
				{
					bool toxic = point.SpawnConfigs != null && point.SpawnConfigs.Any(c => c != null && c.MobId != null && c.MobId.Contains("Toxic"));
					AddFinalMobs(point, toxic ? HatchMobs : StreetMobs);
					if (toxic)
						hatches++;
					else
						street++;
				}

				PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
				Debug.Log($"{Log} {lamps} lamps, final stage on {street} street + {hatches} hatch spawn points.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		}

		// Appends final-stage-only spawn configs (the point's other configs have no preset for that stage, so only these spawn).
		private static void AddFinalMobs(SpawnPoint point, (string id, float weight, float cooldown)[] mobs)
		{
			var so = new SerializedObject(point);
			var configs = so.FindProperty("_spawnConfigs");
			foreach (var (id, weight, cooldown) in mobs)
			{
				int index = configs.arraySize;
				configs.arraySize++;
				var entry = configs.GetArrayElementAtIndex(index);
				entry.FindPropertyRelative("_mobId").stringValue = id;
				entry.FindPropertyRelative("_weight").floatValue = weight;
				var presets = entry.FindPropertyRelative("_spawnPresets");
				presets.arraySize = 1;
				var preset = presets.GetArrayElementAtIndex(0);
				preset.FindPropertyRelative("DifficultyLevel").intValue = (int)FinalStage;
				preset.FindPropertyRelative("Cooldown").floatValue = cooldown;
			}
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		// ================================================================== definition

		private static void BuildDefinition(GameObject prefab)
		{
			var definition = LoadOrCreate<LevelDefinition>(DefinitionPath);
			var so = new SerializedObject(definition);
			so.FindProperty("_levelPrefab").objectReferenceValue = prefab;
			so.FindProperty("_displayName").stringValue = DisplayName;
			var icon = BuildIcon();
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

		// The Infinite Scroll logo at night: tinted violet, with a pale crescent moon in the top-right corner.
		private static Sprite BuildIcon()
		{
			var source = AssetDatabase.LoadAssetAtPath<LevelDefinition>(SourceDefinitionPath)?.Icon;
			if (source == null)
				return AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);

			var texture = source.texture;
			const int size = 256;
			var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
			var previous = RenderTexture.active;
			Graphics.Blit(texture, rt);
			RenderTexture.active = rt;
			var image = new Texture2D(size, size, TextureFormat.RGBA32, false);
			image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
			image.Apply();
			RenderTexture.active = previous;
			RenderTexture.ReleaseTemporary(rt);

			var pixels = image.GetPixels();
			var moon = new Color(1f, 0.96f, 0.78f);
			Vector2 moonCenter = new(198f, 200f), biteCenter = new(212f, 210f);
			const float moonRadius = 26f;
			for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
			{
				int i = y * size + x;
				var c = pixels[i];
				var tinted = new Color(c.r * 0.42f + 0.04f, c.g * 0.4f + 0.02f, c.b * 0.75f + 0.1f, c.a);
				var p = new Vector2(x + 0.5f, y + 0.5f);
				float inMoon = Mathf.Clamp01(moonRadius - Vector2.Distance(p, moonCenter) + 0.5f);
				float inBite = Mathf.Clamp01(moonRadius - Vector2.Distance(p, biteCenter) + 0.5f);
				float crescent = inMoon * (1f - inBite);
				if (crescent > 0f)
				{
					float alpha = Mathf.Max(c.a, crescent);
					tinted = Color.Lerp(tinted, moon, crescent);
					tinted.a = alpha;
				}
				pixels[i] = tinted;
			}
			image.SetPixels(pixels);
			image.Apply();
			File.WriteAllBytes(IconPath, image.EncodeToPNG());
			Object.DestroyImmediate(image);
			AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);

			if (AssetImporter.GetAtPath(IconPath) is TextureImporter importer)
			{
				importer.textureType = TextureImporterType.Sprite;
				importer.spriteImportMode = SpriteImportMode.Single;
				importer.mipmapEnabled = false;
				importer.alphaIsTransparency = true;
				importer.maxTextureSize = 256;
				importer.textureCompression = TextureImporterCompression.Uncompressed;
				importer.SaveAndReimport();
			}
			return AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
		}
	}
}
