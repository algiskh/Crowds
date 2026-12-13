using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Debug ▸ Play Bench Request — a bench run (Docs/BenchmarkFeature.md) in Play mode, for checking gameplay without
	/// a phone: copies <c>Temp/AgentBridge/bench.txt</c> to where the game looks for it and plays from the main menu scene
	/// (the open scene stays as it is). Runs in the background, muted, leaves Play mode by itself; output in persistentDataPath/bench.
	/// Frame rates mean nothing here, render keys don't work.
	/// </summary>
	public static class BenchPlayMode
	{
		private const string Request = "Temp/AgentBridge/bench.txt";
		private const string Key = "Crowds.BenchPlayMode";

		[MenuItem("Tools/Crowds/Debug/Play Bench Request")]
		public static void Play()
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			if (!File.Exists(Request))
			{
				Debug.LogWarning($"[Bench] {Request} not found.");
				return;
			}
			File.Copy(Request, Path.Combine(Application.persistentDataPath, "bench.txt"), true);
			SessionState.SetBool(Key, true);
			EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MainMenu.unity");
			EditorApplication.EnterPlaymode();
		}

		[InitializeOnLoadMethod]
		private static void Hook() => EditorApplication.playModeStateChanged += state =>
		{
			if (!SessionState.GetBool(Key, false))
				return;
			if (state == PlayModeStateChange.EnteredPlayMode)
			{
				SessionState.SetBool(Key + ".Background", Application.runInBackground);
				SessionState.SetBool(Key + ".Muted", EditorUtility.audioMasterMute);
				Application.runInBackground = true;
				EditorUtility.audioMasterMute = true;
			}
			else if (state == PlayModeStateChange.EnteredEditMode)
			{
				SessionState.EraseBool(Key);
				Application.runInBackground = SessionState.GetBool(Key + ".Background", false);
				EditorUtility.audioMasterMute = SessionState.GetBool(Key + ".Muted", false);
				EditorSceneManager.playModeStartScene = null;
			}
		};
	}
}
