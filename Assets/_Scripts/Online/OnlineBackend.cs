using System;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Online backend entry: boots itself before the first scene (like Analytics), reads Resources/BackendConfig and,
/// when enabled, plugs the Nakama remotes into LevelProgress (campaign stats + survival leaderboard), then logs in
/// in the background. Offline-first: no config, no network or a server error never blocks the game.
/// A static facade rather than an ECS service: it serves the menu and lives across scenes.
/// See Docs/OnlineBackendFeature.md, plan Docs/tasks/T-005.md.
/// </summary>
public static class OnlineBackend
{
	private static NakamaRestClient _client;
	private static SurvivalLeaderboard _survival;

	public static bool IsEnabled => _client != null;

	/// <summary>Null when the backend is off.</summary>
	public static NakamaRestClient Client => _client;

	/// <summary>Null when the backend is off.</summary>
	public static SurvivalLeaderboard Survival => _survival;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Boot() => Init(BackendConfig.Load());

	/// <summary>(Re)starts the backend with <paramref name="config"/>; null or disabled → offline.</summary>
	public static void Init(BackendConfig config)
	{
		Shutdown();
		if (config == null || !config.Enabled)
			return;
		var profile = config.ActiveProfile;
		if (profile == null || string.IsNullOrEmpty(profile.Host))
		{
			Debug.LogWarning($"[Online] Backend enabled but profile '{config.ActiveProfileId}' is missing — staying offline.");
			return;
		}

		_client = new NakamaRestClient(profile, config.VerboseLog);
		_survival = new SurvivalLeaderboard(_client);
		LevelProgress.SetRemote(new NakamaLevelStatsRemote(_client));
		LevelProgress.SetSurvivalRemote(_survival);
		if (config.VerboseLog)
			Debug.Log($"[Online] Backend '{profile.Id}' → {profile.BaseUrl}");
		WarmUpAsync(_client, _survival).Forget();
	}

	public static void Shutdown()
	{
		LevelProgress.SetRemote(null);
		LevelProgress.SetSurvivalRemote(null);
		_client = null;
		_survival = null;
	}

	// Log in early so the first menu sync doesn't wait for it, and send records queued while offline.
	private static async UniTaskVoid WarmUpAsync(NakamaRestClient client, SurvivalLeaderboard survival)
	{
		try
		{
			await client.EnsureSessionAsync();
			await survival.FlushAsync();
		}
		catch (Exception e)
		{
			Debug.LogWarning($"[Online] Backend unavailable, playing offline: {e.Message}");
		}
	}
}
