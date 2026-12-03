using UnityEngine;

/// <summary>
/// Hidden DontDestroyOnLoad object created by <see cref="Analytics"/> at boot: forwards the app lifecycle
/// (background / foreground / quit) to it. OnApplicationPause only — focus loss (alt-tab in the Editor, a system
/// dialog on top) is not the app going away.
/// </summary>
public sealed class AnalyticsLifecycle : MonoBehaviour
{
	internal static void Create()
	{
		var go = new GameObject("[Analytics]") { hideFlags = HideFlags.HideInHierarchy };
		DontDestroyOnLoad(go);
		go.AddComponent<AnalyticsLifecycle>();
	}

	private void OnApplicationPause(bool paused) => Analytics.OnPause(paused);

	private void OnApplicationQuit() => Analytics.OnQuit();
}
