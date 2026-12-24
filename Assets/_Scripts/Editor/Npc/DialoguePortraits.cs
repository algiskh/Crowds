using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Content ▸ Setup Dialogue Portraits: imports Assets/Sprites/Portraits/Portrait_*.png as sprites and puts them on
	/// the speakers of the dialogues. A portrait picked by hand stays. The pictures: ArtSource/Persons/Avatars.
	/// </summary>
	public static class DialoguePortraits
	{
		private const string PictureFolder = "Assets/Sprites/Portraits", SpeakerFolder = "Assets/_Data/Dialogues";

		private static readonly (string speaker, string portrait)[] Table =
		{
			("Hero", "Ray"), ("HeroWinter", "RayWinter"), ("Jody", "Jody"), ("Private", "Pete"), ("Sergeant", "Doyle"),
			("Cheerleader", "Cheerleader"), ("Soldier", "Soldier"), ("Medic", "Soldier"), ("MedicWounded", "Soldier"), ("Liquidator", "Liquidator"), ("Tape", "Tape"),
		};

		[MenuItem("Tools/Crowds/Content/Setup Dialogue Portraits")]
		public static void Setup()
		{
			int set = 0;
			foreach (var (name, portrait) in Table)
			{
				var speaker = AssetDatabase.LoadAssetAtPath<DialogueSpeaker>($"{SpeakerFolder}/Speaker_{name}.asset");
				var sprite = Load(portrait);
				if (speaker == null || sprite == null)
				{
					Debug.LogWarning($"[DialoguePortraits] {name}: {(speaker == null ? "no speaker" : $"no Portrait_{portrait}.png")}.");
					continue;
				}
				if (Assign(speaker, sprite))
					set++;
			}
			AssetDatabase.SaveAssets();
			Debug.Log($"[DialoguePortraits] {set} speakers got a portrait, the rest had one.");
		}

		/// <summary>Imported as Portrait_Ray.png: 512, clamped, transparent.</summary>
		internal static Sprite Load(string name)
		{
			string path = $"{PictureFolder}/Portrait_{name}.png";
			if (!File.Exists(path) || AssetImporter.GetAtPath(path) is not TextureImporter importer)
				return null;
			if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single)
			{
				importer.textureType = TextureImporterType.Sprite;
				importer.spriteImportMode = SpriteImportMode.Single;
				importer.alphaIsTransparency = true;
				importer.wrapMode = TextureWrapMode.Clamp;
				importer.mipmapEnabled = true;
				importer.npotScale = TextureImporterNPOTScale.None;
				importer.maxTextureSize = 512;
				importer.textureCompression = TextureImporterCompression.CompressedHQ;
				importer.SaveAndReimport();
			}
			return AssetDatabase.LoadAssetAtPath<Sprite>(path);
		}

		private static bool Assign(DialogueSpeaker speaker, Sprite sprite)
		{
			var so = new SerializedObject(speaker);
			var field = so.FindProperty("_portrait");
			if (field.objectReferenceValue != null)
				return false;
			field.objectReferenceValue = sprite;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(speaker);
			return true;
		}
	}
}
