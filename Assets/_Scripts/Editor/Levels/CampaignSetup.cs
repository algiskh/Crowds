using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign order + menu icons — Tools ▸ Crowds ▸ Levels ▸ Update Campaign (Order + Icons). Also run at the end of the
	/// tutorial and suburb-level builders.
	///  • Order: known levels by difficulty (KnownOrder: the winter intro, the tunnel, tutorial, tutorial 2, Key, Baseball, Mall, Hockey, Cul-de-sac, Backyards,
	///    Main Street, Curfew, Cold Storage, Infinite Scroll as the finale) if built, then any other library entries in their current order.
	///  • Icons: <c>Assets/Sprites/LevelIcons/&lt;Definition&gt;.png</c> (256², drawn level logos) — imported as
	///    sprites and assigned to the matching LevelDefinition. Survival levels: crops of in-game shots
	///    (ArtSource/make_survival_icons.py), 512².
	/// See Docs/TutorialLevelFeature.md.
	/// </summary>
	public static class CampaignSetup
	{
		private const string Log = "[CampaignSetup]";
		internal const string LibraryPath = "Assets/_Data/Levels/CampaignLevelLibrary.asset";
		private const string DefinitionFolder = "Assets/_Data/Levels/Definitions";
		internal const string IconFolder = "Assets/Sprites/LevelIcons";

		// Campaign definitions in their intended order (asset names in DefinitionFolder).
		// Campaign order by difficulty: tutorial → Key → Baseball → Mall → Hockey → suburb levels → Cold Storage →
		// Infinite Scroll (the finale; its night survival twin is Docs/NightScrollFeature.md).
		private static readonly string[] KnownOrder =
		{
			"Level_Winter", "Level_Tunnel", "Level_Tutorial", "Level_Tutorial2", "Level_TrailerPark", "Level_Key", "Level_Baseball", "Level_Mall", "Level_Hockey",
			"Level_CulDeSac", "Level_Backyards", "Level_MainStreet", "Level_Curfew", "Level_ColdStorage", "LevelDefinition",
		};

		[MenuItem("Tools/Crowds/Levels/Update Campaign (Order + Icons)")]
		public static void Apply()
		{
			AssignIcons();
			AssignSurvivalIcons();
			Order();
			AssetDatabase.SaveAssets();
		}

		private static void Order()
		{
			var library = AssetDatabase.LoadAssetAtPath<LevelLibrary>(LibraryPath);
			if (library == null)
			{
				Debug.LogWarning($"{Log} {LibraryPath} not found.");
				return;
			}

			// Known levels (already in the library or built) in KnownOrder, then any other library entries as they were.
			var ordered = new List<LevelDefinition>();
			foreach (var name in KnownOrder)
			{
				var level = Load(name);
				if (level != null && (level.LevelPrefab != null || Contains(library, level)))
					ordered.Add(level);
			}
			foreach (var level in library.Levels)
				if (level != null && !ordered.Contains(level))
					ordered.Add(level);

			var so = new SerializedObject(library);
			var levels = so.FindProperty("_levels");
			levels.arraySize = ordered.Count;
			for (int i = 0; i < ordered.Count; i++)
				levels.GetArrayElementAtIndex(i).objectReferenceValue = ordered[i];
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(library);
			Debug.Log($"{Log} Campaign: {string.Join(", ", ordered.ConvertAll(l => l.DisplayName))}");
		}

		private static void AssignIcons()
		{
			foreach (var name in KnownOrder)
			{
				var definition = Load(name);
				string iconPath = $"{IconFolder}/{name}.png";
				if (definition == null || AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath) == null)
					continue;

				if (AssetImporter.GetAtPath(iconPath) is TextureImporter importer &&
				    (importer.textureType != TextureImporterType.Sprite || importer.mipmapEnabled ||
				     importer.spriteImportMode != SpriteImportMode.Single))
				{
					importer.textureType = TextureImporterType.Sprite;
					importer.spriteImportMode = SpriteImportMode.Single;
					importer.mipmapEnabled = false;
					importer.alphaIsTransparency = true;
					importer.maxTextureSize = 256;
					importer.textureCompression = TextureImporterCompression.Uncompressed;
					importer.SaveAndReimport();
				}

				var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
				if (sprite == null)
				{
					Debug.LogWarning($"{Log} {iconPath} is not a sprite.");
					continue;
				}
				var so = new SerializedObject(definition);
				so.FindProperty("_icon").objectReferenceValue = sprite;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(definition);
			}
		}

		private static void AssignSurvivalIcons()
		{
			foreach (var guid in AssetDatabase.FindAssets("t:LevelDefinition", new[] { DefinitionFolder + "/Survival" }))
			{
				var definition = AssetDatabase.LoadAssetAtPath<LevelDefinition>(AssetDatabase.GUIDToAssetPath(guid));
				var sprite = LoadShotIcon($"{IconFolder}/{definition.name}.png");
				if (sprite == null)
					continue;
				var so = new SerializedObject(definition);
				so.FindProperty("_icon").objectReferenceValue = sprite;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(definition);
			}
		}

		/// <summary>A survival icon: a detailed picture shown small, so 512² with mipmaps, compressed.</summary>
		internal static Sprite LoadShotIcon(string path)
		{
			if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
			    (importer.textureType != TextureImporterType.Sprite || !importer.mipmapEnabled ||
			     importer.maxTextureSize != 512 || importer.spriteImportMode != SpriteImportMode.Single))
			{
				importer.textureType = TextureImporterType.Sprite;
				importer.spriteImportMode = SpriteImportMode.Single;
				importer.mipmapEnabled = true;
				importer.alphaIsTransparency = true;
				importer.maxTextureSize = 512;
				importer.textureCompression = TextureImporterCompression.CompressedHQ;
				importer.SaveAndReimport();
			}
			var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
			if (sprite == null)
				Debug.LogWarning($"{Log} {path} missing or not a sprite — the menu shows no icon.");
			return sprite;
		}

		private static bool Contains(LevelLibrary library, LevelDefinition level)
		{
			foreach (var l in library.Levels)
				if (l == level)
					return true;
			return false;
		}

		private static LevelDefinition Load(string name) =>
			AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/{name}.asset");
	}
}
