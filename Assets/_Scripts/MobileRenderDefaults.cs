using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Phone-only camera settings that the shared scenes can't carry (PC keeps them): on mobile platforms every camera
/// with TAA switches to FXAA when its scene loads. TAA cost ≈ 25 ms per frame on a Mali-G52 (Docs/MobilePerf.md ▸
/// Benchmark results). The upscaler is set in Mobile_RPAsset itself (Linear; FSR cost ≈ 29 ms).
/// </summary>
public static class MobileRenderDefaults
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Init()
	{
		if (!Application.isMobilePlatform)
			return;
		SceneManager.sceneLoaded += (_, _) => Apply();
		Apply(); // the first scene is already loaded here
	}

	private static void Apply()
	{
		foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
		{
			if (cam.TryGetComponent<UniversalAdditionalCameraData>(out var data) && data.antialiasing == AntialiasingMode.TemporalAntiAliasing)
				data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
		}
	}
}
