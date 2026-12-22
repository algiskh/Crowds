using Game.Settings;
using UnityEngine;

/// <summary>
/// Short phone vibration (hits on the player, explosions nearby): Settings ▸ Gameplay ▸ Вибрация (<see cref="GameSettings.Vibration"/>).
/// Does nothing outside Android. A new pulse cuts the running one, so a weaker one waits until it is over.
/// See Docs/DamageFeedbackFeature.md.
/// </summary>
public static class Haptics
{
	private const float MinInterval = 0.08f; // s between the starts of two pulses

	private static float s_until, s_strength;

	/// <param name="seconds">Length of the pulse.</param>
	/// <param name="strength">0..1; phones without amplitude control ignore it.</param>
	public static void Pulse(float seconds, float strength)
	{
		if (!GameSettings.Vibration || seconds <= 0f || strength <= 0f)
			return;
		strength = Mathf.Clamp01(strength);
		float now = Time.realtimeSinceStartup;
		if (now < s_until && strength <= s_strength)
			return;
		s_until = now + Mathf.Max(seconds, MinInterval);
		s_strength = strength;
		Vibrate((long)(seconds * 1000f), Mathf.Clamp(Mathf.RoundToInt(strength * 255f), 1, 255));
	}

#if UNITY_ANDROID && !UNITY_EDITOR
	private static AndroidJavaObject s_vibrator;
	private static AndroidJavaClass s_effects; // null below Android 8
	private static bool s_ready, s_failed;

	private static void Vibrate(long milliseconds, int amplitude)
	{
		if (s_failed)
			return;
		try
		{
			if (!s_ready)
			{
				s_ready = true;
				using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
				using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
				s_vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
				using var version = new AndroidJavaClass("android.os.Build$VERSION");
				if (version.GetStatic<int>("SDK_INT") >= 26)
					s_effects = new AndroidJavaClass("android.os.VibrationEffect");
				if (s_vibrator == null || !s_vibrator.Call<bool>("hasVibrator"))
				{
					s_failed = true;
					return;
				}
			}
			if (s_effects == null)
			{
				s_vibrator.Call("vibrate", milliseconds);
				return;
			}
			using var effect = s_effects.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, amplitude);
			s_vibrator.Call("vibrate", effect);
		}
		catch (System.Exception e)
		{
			s_failed = true;
			Debug.LogWarning($"[Haptics] No vibration: {e.Message}");
		}
	}

	// Never called: Unity adds the VIBRATE permission to the manifest only when a script uses Handheld.Vibrate.
	[UnityEngine.Scripting.Preserve]
	private static void KeepPermission() => Handheld.Vibrate();
#else
	private static void Vibrate(long milliseconds, int amplitude) { }
#endif
}
