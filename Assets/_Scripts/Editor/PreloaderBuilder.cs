using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Content ▸ Build Preloader: the first scene of the build (Preloader.unity, see <see cref="Preloader"/>), the two
	/// references it needs in Resources/Boot, the scene order and the splash colour. Safe to re-run.
	/// Docs/LoadingScreenFeature.md.
	/// </summary>
	internal static class PreloaderBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Preloader.unity";
		private const string LibraryPath = "Assets/_Data/Levels/CampaignLevelLibrary.asset";
		private const string Folder = "Assets/Resources/Boot";

		[MenuItem("Tools/Crowds/Content/Build Preloader")]
		private static void Build()
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			if (!BuildScene())
				return;
			RefreshReferences();
			AndroidBuild.ApplyScenes();
			AndroidBuild.ApplySplash();
			AssetDatabase.SaveAssets();
			Debug.Log($"[PreloaderBuilder] {ScenePath} built, scene 0 = {EditorBuildSettings.scenes[0].path}.");
		}

		// Next to the open scene, which stays as it is. Unity can't add a scene to an untitled one: that one is replaced.
		private static bool BuildScene()
		{
			var open = EditorSceneManager.GetActiveScene();
			bool replace = string.IsNullOrEmpty(open.path);
			if (replace && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return false;
			var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replace ? NewSceneMode.Single : NewSceneMode.Additive);
			EditorSceneManager.SetActiveScene(scene);

			// Not tagged MainCamera: nothing should take it for the game camera.
			var camera = new GameObject("Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = NeonPalette.Background;
			camera.cullingMask = 0;
			camera.useOcclusionCulling = false;
			var data = camera.GetUniversalAdditionalCameraData();
			data.renderPostProcessing = false;
			data.renderShadows = false;
			new GameObject("Preloader", typeof(Preloader));

			EditorSceneManager.SaveScene(scene, ScenePath);
			if (!replace)
			{
				EditorSceneManager.SetActiveScene(open);
				EditorSceneManager.CloseScene(scene, true);
			}
			return true;
		}

		/// <summary>Resources/Boot follows the campaign library (every Android build calls this).</summary>
		internal static void RefreshReferences()
		{
			var library = AssetDatabase.LoadAssetAtPath<LevelLibrary>(LibraryPath);
			if (library == null || library.Intro == null)
			{
				Debug.LogError($"[PreloaderBuilder] {LibraryPath} not found or has no intro.");
				return;
			}
			if (!AssetDatabase.IsValidFolder(Folder))
				AssetDatabase.CreateFolder("Assets/Resources", "Boot");
			SetReference(BootAssets.IntroPath, library.Intro);
			SetReference(BootAssets.CampaignPath, library);
		}

		private static void SetReference(string resourcePath, Object target)
		{
			string path = $"Assets/Resources/{resourcePath}.asset";
			var reference = AssetDatabase.LoadAssetAtPath<BootAssetRef>(path);
			if (reference == null)
			{
				reference = ScriptableObject.CreateInstance<BootAssetRef>();
				reference.EditorAssign(target);
				AssetDatabase.CreateAsset(reference, path);
			}
			else if (reference.Target != target)
			{
				reference.EditorAssign(target);
				EditorUtility.SetDirty(reference);
			}
		}
	}
}
