using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Phone-only camera settings that the shared scenes can't carry (PC keeps them), applied when a scene loads on
/// mobile platforms (Docs/MobilePerf.md):
/// • every camera with TAA switches to FXAA — TAA ≈ 25 ms per frame on a Mali-G52;
/// • the game camera (MainCamera outside the main menu) renders without post-processing
///   (<see cref="GamePostProcessing"/>) — the post pass itself (intermediate target + full-resolution uber/FXAA pass)
///   cost 6–9 ms even with no volume effects, while Bloom/Vignette/Tonemapping alone were free. Edge smoothing then
///   comes from MSAA ×2 in Mobile_RPAsset (free on the Mali-G52; ×4 costs ~4 ms on Night). The main menu keeps post (its neon look leans on bloom).
/// The upscaler is set in Mobile_RPAsset itself (Linear; FSR cost ≈ 29 ms).
/// </summary>
public static class MobileRenderDefaults
{
	/// <summary>Post-processing on the game camera on mobile. Off except at high graphics quality (GraphicsQuality); set before a level loads.</summary>
	public static bool GamePostProcessing;

	private const string MenuScene = "MainMenu";

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Init()
	{
		if (!Application.isMobilePlatform)
			return;
		SceneManager.sceneLoaded += (scene, _) => Apply(scene);
		for (int i = 0; i < SceneManager.sceneCount; i++) // the first scene is already loaded here
			Apply(SceneManager.GetSceneAt(i));
	}

	private static void Apply(UnityEngine.SceneManagement.Scene scene)
	{
		bool gameScene = scene.name != MenuScene;
		foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
		{
			if (cam.gameObject.scene != scene || !cam.TryGetComponent<UniversalAdditionalCameraData>(out var data))
				continue;
			if (data.antialiasing == AntialiasingMode.TemporalAntiAliasing)
				data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
			if (gameScene && cam.CompareTag("MainCamera") && cam.targetTexture == null)
				data.renderPostProcessing = GamePostProcessing;
		}
	}
}
