using System;
using System.Collections.Generic;
using UnityEngine;

public enum LevelEndResult
{
	Win,
	Death,
	Quit,      // left from the pause menu
	Abandoned, // the app was closed / killed mid-run (reported on the next launch if it was killed)
}

/// <summary>
/// Analytics facade: the game reports launches, sessions and level runs here; every registered
/// <see cref="IAnalyticsBackend"/> gets them as events, and a local summary is kept in PlayerPrefs
/// (<see cref="AnalyticsLocalStats"/>) so the numbers exist even with no service plugged in.
///
/// Boots itself before the first scene (launch + session), tracks sessions through the app lifecycle
/// (<see cref="AnalyticsLifecycle"/>: background ≥ 30 s starts a new session; a session or run cut short by the OS
/// killing the app is reported on the next launch). Level runs come from EntryPoint (start), CheckEndSystem
/// (win / death, live run time / kills / stage) and PauseMenuSystem (quit). See Docs/AnalyticsFeature.md.
/// </summary>
public static class Analytics
{
	/// <summary>Background longer than this ends the session; a shorter one (a notification, a call) continues it.</summary>
	public const float NewSessionAfterBackgroundSeconds = 30f;

	private const string InstallIdKey = "analytics.install_id";
	private const string PendingSessionKey = "analytics.pending_session";
	private const string PendingRunKey = "analytics.pending_run";
	private const int ReplayCapacity = 32;

	private static readonly List<IAnalyticsBackend> Backends = new();
	// The first events after boot (launch, session start, recovered ones), replayed to a backend added later.
	private static readonly List<(string name, Dictionary<string, object> parameters)> Replay = new();

	private static AnalyticsLocalStats _stats;
	private static string _installId;
	private static bool _booted;

	// Session (foreground time only).
	private static int _sessionIndex;
	private static double _sessionSeconds;
	private static double _segmentStart;
	private static bool _foreground;
	private static DateTime _backgroundSinceUtc;
	private static int _sessionLevels;

	private static RunInfo _run;

	/// <summary>Local summary (launches, sessions, per-level runs). Null before boot.</summary>
	public static AnalyticsLocalStats Stats => _stats;
	public static string InstallId => _installId;
	public static bool IsRunActive => _run is { Active: true };

	/// <summary>
	/// Plugs in a service adapter. Safe at any time: the first events after boot are replayed to it, so adding
	/// it from a later bootstrap (e.g. after an SDK init callback) doesn't lose the launch.
	/// </summary>
	public static void AddBackend(IAnalyticsBackend backend)
	{
		if (backend == null || Backends.Contains(backend))
			return;
		Backends.Add(backend);
		backend.Initialize(_installId);
		foreach (var e in Replay)
			backend.Track(e.name, e.parameters);
		if (_stats != null)
			PushUserProperties(backend);
	}

	public static void RemoveBackend(IAnalyticsBackend backend) => Backends.Remove(backend);

	// ================================================================== boot / session

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Boot()
	{
		// Statics survive Enter Play Mode without a domain reload: start clean.
		Backends.Clear();
		Replay.Clear();
		_run = null;
		_booted = true;

		_installId = PlayerPrefs.GetString(InstallIdKey, string.Empty);
		if (string.IsNullOrEmpty(_installId))
		{
			_installId = Guid.NewGuid().ToString("N");
			PlayerPrefs.SetString(InstallIdKey, _installId);
		}
		_stats = AnalyticsLocalStats.Load();

		if (Application.isEditor || Debug.isDebugBuild)
			AddBackend(new ConsoleAnalyticsBackend());

		RecoverPending();

		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		bool first = _stats.Launches == 0;
		if (first)
			_stats.FirstLaunchUtc = now;
		_stats.Launches++;
		_stats.LastLaunchUtc = now;
		_stats.Save();
		Track("app_launch", new Dictionary<string, object>
		{
			["launch_index"] = _stats.Launches,
			["first_launch"] = first,
			["days_since_first"] = (int)((now - _stats.FirstLaunchUtc) / 86400),
			["platform"] = Application.platform.ToString(),
			["version"] = Application.version,
		});
		foreach (var backend in Backends)
			PushUserProperties(backend);

		StartSession();
		AnalyticsLifecycle.Create();

		// AppMetrica / AppsFlyer for this store, when keys, SDK and consent allow (the events above are replayed to them).
		AnalyticsServices.Register();
	}

	private static double Now => Time.realtimeSinceStartupAsDouble;

	private static void StartSession()
	{
		_sessionIndex = ++_stats.Sessions;
		_sessionSeconds = 0;
		_sessionLevels = 0;
		_segmentStart = Now;
		_foreground = true;
		_stats.Save();
		Track("session_start", new Dictionary<string, object> { ["session_index"] = _sessionIndex });
	}

	private static void EndSession(bool recovered = false)
	{
		if (_foreground)
		{
			_sessionSeconds += Now - _segmentStart;
			_segmentStart = Now;
		}
		_stats.TotalPlaySeconds += _sessionSeconds;
		_stats.LongestSessionSeconds = Math.Max(_stats.LongestSessionSeconds, _sessionSeconds);
		_stats.Save();
		PlayerPrefs.DeleteKey(PendingSessionKey);
		Track("session_end", new Dictionary<string, object>
		{
			["session_index"] = _sessionIndex,
			["duration_s"] = (int)Math.Round(_sessionSeconds),
			["levels_played"] = _sessionLevels,
			["recovered"] = recovered,
		});
		SetUserProperty("longest_session_s", ((int)_stats.LongestSessionSeconds).ToString());
	}

	/// <summary>AnalyticsLifecycle: the app went to the background (true) or came back (false).</summary>
	internal static void OnPause(bool paused)
	{
		if (!_booted)
			return;
		if (paused)
		{
			if (!_foreground)
				return;
			_sessionSeconds += Now - _segmentStart;
			_foreground = false;
			_backgroundSinceUtc = DateTime.UtcNow;
			// The OS may kill us in the background without OnApplicationQuit: leave snapshots for the next launch.
			PlayerPrefs.SetString(PendingSessionKey, JsonUtility.ToJson(new PendingSession
			{
				Index = _sessionIndex, Seconds = _sessionSeconds, Levels = _sessionLevels,
			}));
			if (IsRunActive)
				PlayerPrefs.SetString(PendingRunKey, JsonUtility.ToJson(_run));
			PlayerPrefs.Save();
			foreach (var backend in Backends)
				backend.Flush();
			return;
		}

		if (_foreground)
			return;
		if ((DateTime.UtcNow - _backgroundSinceUtc).TotalSeconds >= NewSessionAfterBackgroundSeconds)
		{
			EndSession();
			StartSession();
		}
		else
		{
			_segmentStart = Now;
			_foreground = true;
		}
	}

	internal static void OnQuit()
	{
		if (!_booted)
			return;
		if (IsRunActive)
			LevelEnded(LevelEndResult.Abandoned);
		EndSession();
		foreach (var backend in Backends)
			backend.Flush();
		_booted = false;
	}

	// The previous process was killed in the background: close its session / run from the snapshots.
	private static void RecoverPending()
	{
		string json = PlayerPrefs.GetString(PendingRunKey, string.Empty);
		if (!string.IsNullOrEmpty(json))
		{
			var run = TryParse<RunInfo>(json);
			if (run is { Active: true })
			{
				_run = run;
				LevelEnded(LevelEndResult.Abandoned, recovered: true);
			}
			PlayerPrefs.DeleteKey(PendingRunKey);
		}

		json = PlayerPrefs.GetString(PendingSessionKey, string.Empty);
		if (!string.IsNullOrEmpty(json))
		{
			var session = TryParse<PendingSession>(json);
			if (session != null)
			{
				_sessionIndex = session.Index;
				_sessionSeconds = session.Seconds;
				_sessionLevels = session.Levels;
				_foreground = false;
				EndSession(recovered: true);
			}
			PlayerPrefs.DeleteKey(PendingSessionKey);
		}
	}

	// ================================================================== level runs

	/// <summary>
	/// A level is ready to play (EntryPoint, after the loading curtain). <paramref name="levelIndex"/> = position
	/// in its library (campaign order), −1 when unknown (scene started directly).
	/// </summary>
	public static void LevelStarted(LevelDefinition level, GameMode mode, int levelIndex, float loadSeconds)
	{
		if (!_booted)
			return;
		if (IsRunActive)
			LevelEnded(LevelEndResult.Abandoned);

		string id = level != null ? level.Id : "scene";
		var la = _stats.GetLevel(id, mode);
		la.Starts++;
		_stats.Save();
		_sessionLevels++;
		_run = new RunInfo
		{
			Active = true, LevelId = id, Mode = mode, LevelIndex = levelIndex, Attempt = la.Starts, StageIndex = -1,
		};
		Track("level_start", new Dictionary<string, object>
		{
			["level_id"] = id,
			["mode"] = ModeName(mode),
			["level_index"] = levelIndex,
			["attempt"] = la.Starts,
			["difficulty"] = Game.Settings.GameSettings.Difficulty.ToString().ToLowerInvariant(),
			["load_s"] = (float)Math.Round(loadSeconds, 1),
		});
	}

	/// <summary>Live run state, every frame (CheckEndSystem; no allocations): game time, kills, current stage.</summary>
	public static void UpdateRun(float timeSeconds, int kills, DifficultyLevel? stage)
	{
		if (_run is not { Active: true })
			return;
		_run.Time = timeSeconds;
		_run.Kills = kills;
		if (stage.HasValue && (int)stage.Value > _run.StageIndex)
			_run.StageIndex = (int)stage.Value;
	}

	/// <summary>
	/// The run is over. Once per run (later calls are ignored). Time / kills / stage come from <see cref="UpdateRun"/>.
	/// </summary>
	public static void LevelEnded(LevelEndResult result, string weaponId = null, bool newRecord = false, bool recovered = false,
		string killer = null, string damageBy = null)
	{
		if (_run is not { Active: true })
			return;
		_run.Active = false;
		PlayerPrefs.DeleteKey(PendingRunKey);

		var run = _run;
		var la = _stats.GetLevel(run.LevelId, run.Mode);
		switch (result)
		{
			case LevelEndResult.Win: la.Wins++; break;
			case LevelEndResult.Death: la.Deaths++; break;
			case LevelEndResult.Quit: la.Quits++; break;
			default: la.Abandons++; break;
		}
		la.TotalSeconds += run.Time;
		la.TotalKills += run.Kills;
		if (run.Time > la.BestSeconds)
			la.BestSeconds = run.Time;
		la.BestKills = Mathf.Max(la.BestKills, run.Kills);
		string stage = run.StageIndex >= 0 ? ((DifficultyLevel)run.StageIndex).ToString() : null;
		if (run.StageIndex > la.BestStageIndex)
		{
			la.BestStageIndex = run.StageIndex;
			la.BestStage = stage;
		}

		bool progressed = result == LevelEndResult.Win && run.Mode == GameMode.Campaign &&
		                  run.LevelIndex > _stats.FurthestCampaignIndex;
		if (progressed)
		{
			_stats.FurthestCampaignIndex = run.LevelIndex;
			_stats.FurthestCampaignLevel = run.LevelId;
		}
		_stats.Save();

		Track("level_end", new Dictionary<string, object>
		{
			["level_id"] = run.LevelId,
			["mode"] = ModeName(run.Mode),
			["level_index"] = run.LevelIndex,
			["result"] = result.ToString().ToLowerInvariant(),
			["duration_s"] = (int)Math.Round(run.Time),
			["kills"] = run.Kills,
			["stage"] = stage ?? string.Empty,
			["weapon"] = weaponId ?? string.Empty,
			["attempt"] = run.Attempt,
			["difficulty"] = Game.Settings.GameSettings.Difficulty.ToString().ToLowerInvariant(),
			["new_record"] = newRecord,
			["recovered"] = recovered,
			["killer"] = killer ?? string.Empty,      // what dealt the last hit (death only)
			["damage_by"] = damageBy ?? string.Empty, // top sources of lost health, "Fast:80,bullet:30"
		});
		if (progressed)
		{
			Track("campaign_progress", new Dictionary<string, object>
			{
				["level_id"] = run.LevelId,
				["level_index"] = run.LevelIndex,
				["levels_completed"] = run.LevelIndex + 1,
			});
			SetUserProperty("campaign_furthest", (run.LevelIndex + 1).ToString());
		}
	}

	// ================================================================== plumbing

	/// <summary>Any custom event (snake_case name, ≤ 40 chars, ≤ 25 parameters keeps every service happy).</summary>
	public static void Track(string eventName, Dictionary<string, object> parameters = null)
	{
		if (Replay.Count < ReplayCapacity)
			Replay.Add((eventName, parameters));
		foreach (var backend in Backends)
		{
			try
			{
				backend.Track(eventName, parameters);
			}
			catch (Exception e)
			{
				Debug.LogWarning($"[Analytics] {backend.GetType().Name}.Track({eventName}) failed: {e.Message}");
			}
		}
	}

	public static void SetUserProperty(string name, string value)
	{
		foreach (var backend in Backends)
		{
			try
			{
				backend.SetUserProperty(name, value);
			}
			catch (Exception e)
			{
				Debug.LogWarning($"[Analytics] {backend.GetType().Name}.SetUserProperty({name}) failed: {e.Message}");
			}
		}
	}

	private static void PushUserProperties(IAnalyticsBackend backend)
	{
		backend.SetUserProperty("launches", _stats.Launches.ToString());
		backend.SetUserProperty("campaign_furthest", (_stats.FurthestCampaignIndex + 1).ToString());
		backend.SetUserProperty("longest_session_s", ((int)_stats.LongestSessionSeconds).ToString());
		backend.SetUserProperty("store", AnalyticsServices.StoreName);
	}

	/// <summary>
	/// A paid ad impression (the ad network's revenue callback, via <see cref="RewardedAds.ReportRevenue"/>).
	/// Backends with an ad revenue API (<see cref="IAdRevenueBackend"/>) get it there, the rest as an `ad_revenue` event.
	/// Ignored for a negative / non-finite value or no currency.
	/// </summary>
	public static void ReportAdRevenue(AdRevenueEvent revenue)
	{
		if (!_booted || !(revenue.Value >= 0) || double.IsInfinity(revenue.Value) || string.IsNullOrEmpty(revenue.Currency))
			return;
		Dictionary<string, object> parameters = null;
		foreach (var backend in Backends)
		{
			try
			{
				if (backend is IAdRevenueBackend adRevenue)
					adRevenue.TrackAdRevenue(revenue);
				else
					backend.Track("ad_revenue", parameters ??= revenue.ToParameters());
			}
			catch (Exception e)
			{
				Debug.LogWarning($"[Analytics] {backend.GetType().Name}.TrackAdRevenue failed: {e.Message}");
			}
		}
	}

	private static string ModeName(GameMode mode) => mode == GameMode.Survival ? "survival" : "campaign";

	private static T TryParse<T>(string json) where T : class
	{
		try
		{
			return JsonUtility.FromJson<T>(json);
		}
		catch (Exception)
		{
			return null;
		}
	}

	/// <summary>Editor tool: forget everything recorded on this device (not while playing).</summary>
	public static void ResetLocalData()
	{
		PlayerPrefs.DeleteKey(AnalyticsLocalStats.PrefsKey);
		PlayerPrefs.DeleteKey(PendingSessionKey);
		PlayerPrefs.DeleteKey(PendingRunKey);
		PlayerPrefs.DeleteKey(InstallIdKey);
		PlayerPrefs.Save();
	}

	[Serializable]
	private class RunInfo
	{
		public bool Active;
		public string LevelId;
		public GameMode Mode;
		public int LevelIndex;
		public int Attempt;
		public float Time;
		public int Kills;
		public int StageIndex;
	}

	[Serializable]
	private class PendingSession
	{
		public int Index;
		public double Seconds;
		public int Levels;
	}
}
