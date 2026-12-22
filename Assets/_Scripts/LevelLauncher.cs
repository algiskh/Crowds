using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Goes into the level picked in <see cref="GameSession"/>: from the menu, from the win window and at the end of the winter
/// intro. A level with a cutscene (<see cref="LevelDefinition.CutsceneBefore"/>) plays it first; <see cref="CutscenePlayer"/> then
/// comes back here. Docs/CutsceneFeature.md.
/// </summary>
public static class LevelLauncher
{
	public const string GameplayScene = "SampleScene";

	/// <param name="replayCutscene">The campaign flows on from the previous level: the cutscene plays even if it was seen before, and
	/// the caller's picture stays on the screen until its first frame. Otherwise it plays once, after the loading curtain.</param>
	public static void Load(bool replayCutscene = false)
	{
		Time.timeScale = 1f;
		var level = GameSession.SelectedLevel;
		string cutscene = level != null ? level.CutsceneBefore : null;
		if (!string.IsNullOrEmpty(cutscene) && (replayCutscene || !CutscenePlayer.Seen(cutscene)) && Crowds.Bench.BenchConfig.Pending == null)
		{
			if (Application.CanStreamedLevelBeLoaded(cutscene))
			{
				if (!replayCutscene)
					LoadingScreen.Show();
				CutscenePlayer.PlayBeforeLevel(cutscene);
				return;
			}
			Debug.LogWarning($"[LevelLauncher] Scene {cutscene} isn't in the build settings — the level starts without it.");
		}
		LoadGameplay();
	}

	/// <summary>A cutscene on its own, from the campaign list: ends in the main menu, starts no level and changes no progress.</summary>
	/// <returns>False = the scene isn't in the build settings, nothing was started.</returns>
	public static bool ReplayCutscene(string scene)
	{
		if (!Application.CanStreamedLevelBeLoaded(scene))
		{
			Debug.LogWarning($"[LevelLauncher] Scene {scene} isn't in the build settings.");
			return false;
		}
		Time.timeScale = 1f;
		LoadingScreen.Show();
		SceneManager.LoadSceneAsync(scene);
		return true;
	}

	/// <summary>The level itself, under the loading curtain (EntryPoint lifts it once the level is ready and drawn).</summary>
	internal static void LoadGameplay()
	{
		Time.timeScale = 1f;
		LoadingScreen.Show();
		SceneManager.LoadSceneAsync(GameplayScene);
	}
}
