using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Goes into the level picked in <see cref="GameSession"/>: from the menu, from the win window and at the end of the winter
/// intro. A level with cutscenes (<see cref="LevelDefinition.Cutscenes"/>) plays them first, one after another; at the end of each
/// <see cref="CutscenePlayer"/> comes back here (<see cref="AfterCutscene"/>). Docs/CutsceneFeature.md.
/// </summary>
public static class LevelLauncher
{
	public const string GameplayScene = "SampleScene";

	/// <param name="replayCutscene">The campaign flows on from the previous level: the cutscene plays even if it was seen before, and
	/// the caller's picture stays on the screen until its first frame. Otherwise it plays once, after the loading curtain.</param>
	public static void Load(bool replayCutscene = false)
	{
		s_replay = replayCutscene;
		Next(null, curtain: !replayCutscene);
	}

	/// <summary>The next cutscene of the picked level, or the level itself.</summary>
	internal static void AfterCutscene(string scene) => Next(scene, curtain: true);

	private static bool s_replay; // for the whole chain

	private static void Next(string after, bool curtain)
	{
		Time.timeScale = 1f;
		var level = GameSession.SelectedLevel;
		if (level != null && Crowds.Bench.BenchConfig.Pending == null)
		{
			bool passed = after == null;
			foreach (var cutscene in level.Cutscenes)
			{
				if (!passed)
				{
					passed = cutscene.Scene == after;
					continue;
				}
				if (!s_replay && CutscenePlayer.Seen(cutscene.Scene))
					continue;
				if (!Application.CanStreamedLevelBeLoaded(cutscene.Scene))
				{
					Debug.LogWarning($"[LevelLauncher] Scene {cutscene.Scene} isn't in the build settings — the level starts without it.");
					continue;
				}
				if (curtain)
					LoadingScreen.Show();
				CutscenePlayer.PlayBeforeLevel(cutscene.Scene);
				return;
			}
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
	private static void LoadGameplay()
	{
		Time.timeScale = 1f;
		LoadingScreen.Show();
		SceneManager.LoadSceneAsync(GameplayScene);
	}
}
