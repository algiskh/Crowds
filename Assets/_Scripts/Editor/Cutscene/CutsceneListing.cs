using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// What the campaign list shows of a cutscene (CutsceneRow), stored on the LevelDefinition it stands before: the menu can't
	/// look into the scene. Names: the table below, only into empty fields (rename in the inspector). Length: from the scene,
	/// on every save of it. Tools ▸ Crowds ▸ Cutscenes ▸ Update Campaign List fills everything at once; also a part of
	/// CampaignSetup.Apply. Docs/CutsceneFeature.md.
	/// </summary>
	[InitializeOnLoad]
	internal static class CutsceneListing
	{
		private static readonly Dictionary<string, (string Ru, string En)> Titles = new()
		{
			["Cutscene_Call"] = ("Звонок", "The Call"),
			["Cutscene_Diner"] = ("Закусочная", "The Diner"),
			["Cutscene_NightShift"] = ("Ночная смена", "Night Shift"),
			["Cutscene_Counter1"] = ("Счётчик: 9-й час", "The Count: Hour 9"),
			["Cutscene_Counter2"] = ("Счётчик: 19-й час", "The Count: Hour 19"),
			["Cutscene_Counter3"] = ("Счётчик: 29-й час", "The Count: Hour 29"),
			["Cutscene_Counter4"] = ("Счётчик: 41-й час", "The Count: Hour 41"),
			["Cutscene_Roof"] = ("Крыша", "The Roof"),
			["Cutscene_Keys"] = ("Ключи Боба", "Bob's Keys"),
			["Cutscene_Dose"] = ("Сорок восьмой час", "Hour 48"),
		};

		static CutsceneListing() => EditorSceneManager.sceneSaved += scene => WriteLength(scene);

		[MenuItem("Tools/Crowds/Cutscenes/Update Campaign List (Names + Lengths)")]
		private static void UpdateAll() => Apply(measureAll: true);

		/// <param name="measureAll">Opens every cutscene; otherwise only those without a length yet.</param>
		internal static void Apply(bool measureAll = false)
		{
			var report = new List<string>();
			foreach (var level in Levels())
			foreach (var entry in new List<LevelDefinition.Cutscene>(level.Cutscenes))
			{
				string cutscene = entry.Scene;
				if (Titles.TryGetValue(cutscene, out var title))
				{
					var so = new SerializedObject(level);
					var (ru, en, _) = Fields(so, cutscene);
					Fill(ru, title.Ru);
					Fill(en, title.En);
					if (so.ApplyModifiedPropertiesWithoutUndo())
						Save(level);
				}
				string path = "Assets/Scenes/" + cutscene + ".unity";
				if ((measureAll || entry.Seconds <= 0f) && File.Exists(path))
				{
					var scene = EditorSceneManager.OpenPreviewScene(path);
					try
					{
						WriteLength(scene, cutscene);
					}
					finally
					{
						EditorSceneManager.ClosePreviewScene(scene);
					}
				}
				foreach (var now in level.Cutscenes)
					if (now.Scene == cutscene)
						report.Add($"{level.name}: {now.Title}, {now.Seconds:0.0} s");
			}
			Debug.Log("[CutsceneListing] " + string.Join("; ", report));
		}

		private static void WriteLength(UnityEngine.SceneManagement.Scene scene, string name = null)
		{
			name ??= scene.name;
			CutscenePlayer player = null;
			foreach (var root in scene.GetRootGameObjects())
				if (player == null)
					player = root.GetComponentInChildren<CutscenePlayer>(true);
			if (player == null)
				return;
			foreach (var level in Levels())
			{
				bool here = false;
				foreach (var cutscene in level.Cutscenes)
					here |= cutscene.Scene == name && !Mathf.Approximately(cutscene.Seconds, player.Duration);
				if (!here)
					continue;
				var so = new SerializedObject(level);
				Fields(so, name).seconds.floatValue = player.Duration;
				so.ApplyModifiedPropertiesWithoutUndo();
				Save(level);
			}
		}

		/// <summary>Puts a cutscene that ends the previous level in front of the one the level has already.</summary>
		internal static void SetEarlier(string definition, string scenePath)
		{
			var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"Assets/_Data/Levels/Definitions/{definition}.asset");
			var so = new SerializedObject(level);
			so.FindProperty("_cutsceneEarlier.Scene").stringValue = Path.GetFileNameWithoutExtension(scenePath);
			so.ApplyModifiedPropertiesWithoutUndo();
			Save(level);
			Apply();
		}

		// The first of the two cutscenes a level may have is a struct, the second lies in the fields that were there before it.
		private static (SerializedProperty ru, SerializedProperty en, SerializedProperty seconds) Fields(SerializedObject level, string scene) =>
			level.FindProperty("_cutsceneEarlier.Scene").stringValue == scene
				? (level.FindProperty("_cutsceneEarlier.TitleRu"), level.FindProperty("_cutsceneEarlier.TitleEn"), level.FindProperty("_cutsceneEarlier.Seconds"))
				: (level.FindProperty("_cutsceneTitle"), level.FindProperty("_cutsceneTitleEn"), level.FindProperty("_cutsceneSeconds"));

		private static void Fill(SerializedProperty text, string value)
		{
			if (string.IsNullOrEmpty(text.stringValue))
				text.stringValue = value;
		}

		private static void Save(LevelDefinition level)
		{
			EditorUtility.SetDirty(level);
			AssetDatabase.SaveAssetIfDirty(level);
		}

		private static IEnumerable<LevelDefinition> Levels()
		{
			foreach (var guid in AssetDatabase.FindAssets("t:LevelDefinition"))
				yield return AssetDatabase.LoadAssetAtPath<LevelDefinition>(AssetDatabase.GUIDToAssetPath(guid));
		}
	}
}
