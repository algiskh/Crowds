using UnityEngine;

/// <summary>
/// "[Boot]" lines: how long the launch took to reach a point, each point once per app session. Two clocks on Android: since the engine
/// started and since the process was created (a black screen before the engine shows only in the second).
/// </summary>
public static class BootLog
{
	private static bool s_preloader, s_ready;

	/// <summary>The preloader's first frame is on the screen.</summary>
	public static void PreloaderShown() => Mark(ref s_preloader, "preloader on screen");

	/// <summary>The first real picture (menu or level): the curtain starts to lift.</summary>
	public static void Ready(string what) => Mark(ref s_ready, what + " ready");

	private static void Mark(ref bool done, string what)
	{
		if (done)
			return;
		done = true;
		Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "[Boot] {0}: {1:0.00} s since engine start{2}",
			what, Time.realtimeSinceStartup, ProcessTime());
	}

	private static string ProcessTime()
	{
#if UNITY_ANDROID && !UNITY_EDITOR
		try
		{
			using var process = new AndroidJavaClass("android.os.Process");
			using var clock = new AndroidJavaClass("android.os.SystemClock");
			long ms = clock.CallStatic<long>("elapsedRealtime") - process.CallStatic<long>("getStartElapsedRealtime");
			return $", {ms / 1000f:0.00} s since process start";
		}
		catch (System.Exception e)
		{
			return $", process time unknown ({e.Message})";
		}
#else
		return string.Empty;
#endif
	}
}
