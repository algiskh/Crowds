using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Stats of one campaign level for the menu: completed or not + the last winning run (kills, time, weapon).
/// UpdatedAtUtc (Unix seconds) decides which copy wins when local and remote data are merged.
/// See Docs/LevelProgressFeature.md.
/// </summary>
[Serializable]
public class LevelStats
{
	public string LevelId;
	public bool Completed;
	public int Kills;
	public float TimeSeconds;
	public string WeaponId;
	public int Completions;
	public long UpdatedAtUtc;

	public LevelStats Clone() => (LevelStats)MemberwiseClone();
}

/// <summary>Local storage of level stats (default: PlayerPrefs). Swap via LevelProgress.SetStore.</summary>
public interface ILevelStatsStore
{
	LevelStats Load(string levelId);
	void Save(LevelStats stats);
	void Clear(string levelId);
}

/// <summary>
/// Remote source of level stats (backend / cloud save) — not implemented yet. Plug one in with
/// LevelProgress.SetRemote: the menu then pulls on open (LevelProgress.SyncAsync) and every win is pushed.
/// </summary>
public interface ILevelStatsRemote
{
	UniTask<IReadOnlyList<LevelStats>> FetchAsync(IReadOnlyList<string> levelIds);
	UniTask PushAsync(LevelStats stats);
}

/// <summary>
/// Remote survival leaderboard (Docs/OnlineBackendFeature.md). Gets every new local best; keeps what it couldn't
/// send and retries in FlushAsync (called from LevelProgress.SyncAsync).
/// </summary>
public interface ISurvivalRecordRemote
{
	void Submit(LevelStats best);
	UniTask FlushAsync();
}

/// <summary>
/// One JSON string per level under "&lt;prefix&gt;&lt;LevelId&gt;": "progress.level.v1." for the campaign,
/// "progress.survival.v1." for the survival records.
/// </summary>
public sealed class PlayerPrefsLevelStatsStore : ILevelStatsStore
{
	public const string KeyPrefix = "progress.level.v1.";
	public const string SurvivalKeyPrefix = "progress.survival.v1.";

	private readonly string _prefix;

	public PlayerPrefsLevelStatsStore(string prefix = KeyPrefix) => _prefix = prefix;

	public LevelStats Load(string levelId)
	{
		if (string.IsNullOrEmpty(levelId))
			return null;
		string json = PlayerPrefs.GetString(_prefix + levelId, string.Empty);
		if (string.IsNullOrEmpty(json))
			return null;
		try
		{
			var stats = JsonUtility.FromJson<LevelStats>(json);
			if (stats != null)
				stats.LevelId = levelId;
			return stats;
		}
		catch (Exception e)
		{
			Debug.LogWarning($"[LevelProgress] Broken stats for '{levelId}': {e.Message}");
			return null;
		}
	}

	public void Save(LevelStats stats)
	{
		if (stats == null || string.IsNullOrEmpty(stats.LevelId))
			return;
		PlayerPrefs.SetString(_prefix + stats.LevelId, JsonUtility.ToJson(stats));
		PlayerPrefs.Save();
	}

	public void Clear(string levelId)
	{
		PlayerPrefs.DeleteKey(_prefix + levelId);
		PlayerPrefs.Save();
	}
}

/// <summary>
/// Facade over the level stats: read for the menu (Get), write on a campaign win (RecordWin), merge with a
/// remote source when one is plugged in (SyncAsync; newer UpdatedAtUtc wins). See Docs/LevelProgressFeature.md.
/// </summary>
public static class LevelProgress
{
	private static ILevelStatsStore _store = new PlayerPrefsLevelStatsStore();
	private static ILevelStatsStore _survivalStore = new PlayerPrefsLevelStatsStore(PlayerPrefsLevelStatsStore.SurvivalKeyPrefix);
	private static ILevelStatsRemote _remote;
	private static ISurvivalRecordRemote _survivalRemote;

	public static ILevelStatsStore Store => _store;
	public static ILevelStatsStore SurvivalStore => _survivalStore;
	public static ILevelStatsRemote Remote => _remote;

	public static void SetStore(ILevelStatsStore store)
	{
		if (store != null)
			_store = store;
	}

	public static void SetSurvivalStore(ILevelStatsStore store)
	{
		if (store != null)
			_survivalStore = store;
	}

	/// <summary>Plug in (or remove with null) a remote source.</summary>
	public static void SetRemote(ILevelStatsRemote remote) => _remote = remote;

	/// <summary>Plug in (or remove with null) the remote survival leaderboard.</summary>
	public static void SetSurvivalRemote(ISurvivalRecordRemote remote) => _survivalRemote = remote;

	public static LevelStats Get(string levelId) => _store.Load(levelId);

	public static bool IsCompleted(string levelId) => _store.Load(levelId)?.Completed == true;

	/// <summary>A campaign level was won: remember this run as the last one and push it to the remote, if any.</summary>
	public static LevelStats RecordWin(string levelId, int kills, float timeSeconds, string weaponId)
	{
		if (string.IsNullOrEmpty(levelId))
			return null;
		var stats = _store.Load(levelId) ?? new LevelStats { LevelId = levelId };
		stats.Completed = true;
		stats.Kills = kills;
		stats.TimeSeconds = timeSeconds;
		stats.WeaponId = weaponId;
		stats.Completions++;
		stats.UpdatedAtUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		_store.Save(stats);
		PushAsync(stats.Clone()).Forget();
		return stats;
	}

	/// <summary>Best survival run of a level (null = never played). Completed = has a record.</summary>
	public static LevelStats GetSurvivalBest(string levelId) => _survivalStore.Load(levelId);

	/// <summary>True when the run (time, then kills) beats <paramref name="best"/>.</summary>
	public static bool IsBetterSurvival(LevelStats best, float timeSeconds, int kills) =>
		best == null || !best.Completed || timeSeconds > best.TimeSeconds + 0.01f ||
		(Mathf.Abs(timeSeconds - best.TimeSeconds) <= 0.01f && kills > best.Kills);

	/// <summary>
	/// A survival run ended (death, or the last stage of a finite survival level). The best run is kept: longer
	/// survival time wins, kills break a tie. Completions counts every finished run. A new record also goes to the
	/// survival remote (leaderboard), if one is plugged in. Returns true for a new record.
	/// </summary>
	public static bool RecordSurvival(string levelId, int kills, float timeSeconds, string weaponId)
	{
		if (string.IsNullOrEmpty(levelId))
			return false;
		var best = _survivalStore.Load(levelId) ?? new LevelStats { LevelId = levelId };
		bool record = IsBetterSurvival(best, timeSeconds, kills);
		best.Completions++;
		if (record)
		{
			best.Completed = true;
			best.Kills = kills;
			best.TimeSeconds = timeSeconds;
			best.WeaponId = weaponId;
			best.UpdatedAtUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		}
		_survivalStore.Save(best);
		if (record)
			_survivalRemote?.Submit(best.Clone());
		return record;
	}

	/// <summary>
	/// Pulls the stats of <paramref name="levelIds"/> from the remote and keeps the newer copy of each level
	/// locally. Returns true if anything changed. No remote → false at once.
	/// </summary>
	public static async UniTask<bool> SyncAsync(IReadOnlyList<string> levelIds)
	{
		if (_survivalRemote != null)
		{
			try
			{
				await _survivalRemote.FlushAsync();
			}
			catch (Exception e)
			{
				Debug.LogWarning($"[LevelProgress] Survival flush failed: {e.Message}");
			}
		}
		if (_remote == null || levelIds == null || levelIds.Count == 0)
			return false;
		IReadOnlyList<LevelStats> remote;
		try
		{
			remote = await _remote.FetchAsync(levelIds);
		}
		catch (Exception e)
		{
			Debug.LogWarning($"[LevelProgress] Remote fetch failed: {e.Message}");
			return false;
		}
		if (remote == null)
			return false;

		bool changed = false;
		foreach (var incoming in remote)
		{
			if (incoming == null || string.IsNullOrEmpty(incoming.LevelId))
				continue;
			var local = _store.Load(incoming.LevelId);
			if (local != null && local.UpdatedAtUtc >= incoming.UpdatedAtUtc)
				continue;
			_store.Save(incoming);
			changed = true;
		}
		return changed;
	}

	private static async UniTaskVoid PushAsync(LevelStats stats)
	{
		if (_remote == null)
			return;
		try
		{
			await _remote.PushAsync(stats);
		}
		catch (Exception e)
		{
			Debug.LogWarning($"[LevelProgress] Remote push failed: {e.Message}");
		}
	}

	/// <summary>"m:ss" (or "h:mm:ss") for the menu.</summary>
	public static string FormatTime(float seconds)
	{
		var t = TimeSpan.FromSeconds(Mathf.Max(0f, seconds));
		return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
	}
}
