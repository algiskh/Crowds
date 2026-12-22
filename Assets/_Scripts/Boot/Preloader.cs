using System.Collections;
using Crowds.Bench;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The only script of the first scene of the build (Preloader.unity: a camera and this, no references to game assets, so it is
/// up at once). Puts the loading curtain on the screen, then loads what comes next under it: the main menu, or on the very
/// first launch the story intro without the menu. Whoever is loaded lifts the curtain: MainMenuController / ECS.EntryPoint.
/// Built by Tools ▸ Crowds ▸ Content ▸ Build Preloader. Docs/LoadingScreenFeature.md.
/// </summary>
public sealed class Preloader : MonoBehaviour
{
	// The intro is the first row of the campaign (analytics; the real place is looked up once the library is loaded).
	private const int IntroIndex = 0;
	private const float IntroShare = 0.2f; // of the bar; EntryPoint goes on from here

	private IEnumerator Start()
	{
		LoadingScreen.Show();
		// The curtain has to be drawn before anything heavy starts.
		yield return null;
		yield return new WaitForEndOfFrame();
		BootLog.PreloaderShown();

		// Nothing is played under the curtain: give loading more of each frame. Back to normal with the next scene.
		var priority = Application.backgroundLoadingPriority;
		Application.backgroundLoadingPriority = ThreadPriority.High;
		void Restore(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode) // "Scene" alone is a namespace of ours
		{
			SceneManager.sceneLoaded -= Restore;
			Application.backgroundLoadingPriority = priority;
		}
		SceneManager.sceneLoaded += Restore;

		// A benchmark request (bench.txt) is started by the menu, which knows all levels.
		if (!BenchConfig.TryConsume() && !IntroLevel.Seen)
		{
			var request = BootAssets.LoadIntroAsync();
			while (!request.isDone)
			{
				LoadingScreen.SetProgress(request.progress * IntroShare);
				yield return null;
			}
			var intro = BootAssets.Target<LevelDefinition>(request);
			if (intro != null)
			{
				GameSession.Select(GameMode.Campaign, intro, IntroIndex);
				LevelLauncher.Load();
				yield break;
			}
			// MainMenuController then starts the intro itself.
			Debug.LogWarning($"[Boot] Resources/{BootAssets.IntroPath} not found: run Tools ▸ Crowds ▸ Content ▸ Build Preloader.");
		}

		var load = SceneManager.LoadSceneAsync(ECS.PauseMenuSystem.MainMenuScene);
		while (load != null && !load.isDone)
		{
			LoadingScreen.SetProgress(load.progress);
			yield return null;
		}
	}
}
