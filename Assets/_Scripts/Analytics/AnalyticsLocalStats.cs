using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Local summary of everything <see cref="Analytics"/> saw on this device, kept in PlayerPrefs ("analytics.v1",
/// JSON). Works without any service — read it in the Editor via Tools ▸ Crowds ▸ Debug ▸ Analytics ▸ Log Local Stats,
/// or show it in a debug panel. The services get the same numbers as events / user properties.
/// </summary>
[Serializable]
public class AnalyticsLocalStats
{
	public const string PrefsKey = "analytics.v1";

	public int Launches;
	public int Sessions;
	public double TotalPlaySeconds;      // foreground time over all sessions
	public double LongestSessionSeconds;
	public long FirstLaunchUtc;
	public long LastLaunchUtc;
	// Campaign: furthest level WON, as an index in the campaign library (-1 = none yet).
	public int FurthestCampaignIndex = -1;
	public string FurthestCampaignLevel;
	public List<LevelAnalytics> Levels = new();

	public LevelAnalytics GetLevel(string levelId, GameMode mode)
	{
		foreach (var level in Levels)
			if (level.Mode == mode && level.LevelId == levelId)
				return level;
		var created = new LevelAnalytics { LevelId = levelId, Mode = mode };
		Levels.Add(created);
		return created;
	}

	public static AnalyticsLocalStats Load()
	{
		string json = PlayerPrefs.GetString(PrefsKey, string.Empty);
		if (!string.IsNullOrEmpty(json))
		{
			try
			{
				var stats = JsonUtility.FromJson<AnalyticsLocalStats>(json);
				if (stats != null)
				{
					stats.Levels ??= new List<LevelAnalytics>();
					return stats;
				}
			}
			catch (Exception e)
			{
				Debug.LogWarning($"[Analytics] Broken local stats, starting over: {e.Message}");
			}
		}
		return new AnalyticsLocalStats();
	}

	public void Save()
	{
		PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(this));
		PlayerPrefs.Save();
	}

	/// <summary>Human-readable dump (Console / debug panel).</summary>
	public string Describe()
	{
		var sb = new StringBuilder();
		sb.AppendLine($"Launches {Launches}, sessions {Sessions}, play time {Fmt(TotalPlaySeconds)}, " +
		              $"longest session {Fmt(LongestSessionSeconds)}");
		sb.AppendLine($"Campaign furthest win: {(FurthestCampaignIndex < 0 ? "—" : $"#{FurthestCampaignIndex + 1} {FurthestCampaignLevel}")}");
		foreach (var l in Levels)
		{
			sb.Append($"  [{l.Mode}] {l.LevelId}: starts {l.Starts}, wins {l.Wins}, deaths {l.Deaths}, quits {l.Quits}, " +
			          $"abandoned {l.Abandons}, time {Fmt(l.TotalSeconds)}, best {Fmt(l.BestSeconds)} / {l.BestKills} kills");
			if (!string.IsNullOrEmpty(l.BestStage))
				sb.Append($", best stage {l.BestStage}");
			sb.AppendLine();
		}
		return sb.ToString();
	}

	private static string Fmt(double seconds) => LevelProgress.FormatTime((float)seconds);
}

/// <summary>Per level and mode: how often it was started and how the runs ended.</summary>
[Serializable]
public class LevelAnalytics
{
	public string LevelId;
	public GameMode Mode;
	public int Starts;
	public int Wins;
	public int Deaths;
	public int Quits;       // left from the pause menu
	public int Abandons;    // the app was closed / killed mid-run
	public double TotalSeconds;
	public long TotalKills;
	public float BestSeconds; // longest run (survival: the record)
	public int BestKills;
	public string BestStage;  // furthest DifficultyLevel reached
	public int BestStageIndex = -1;
}
