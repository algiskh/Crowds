using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// Survival leaderboards "survival_&lt;LevelId&gt;" (authoritative: score = time ms, subscore = kills, operator best).
/// New local bests go out through the RPC "submit_survival"; while offline they wait in a PlayerPrefs queue and
/// are retried on FlushAsync (boot, menu sync). Reading: top and "around me". See Docs/OnlineBackendFeature.md.
/// </summary>
public sealed class SurvivalLeaderboard : ISurvivalRecordRemote
{
	public const string SubmitRpc = "submit_survival";
	private const string PendingKeyPrefix = "online.pending_survival.";

	[Serializable]
	private class PendingList
	{
		public List<LevelStats> Items = new();
	}

	private readonly NakamaRestClient _client;
	private readonly string _pendingKey;
	private bool _flushing;

	public SurvivalLeaderboard(NakamaRestClient client)
	{
		_client = client;
		_pendingKey = PendingKeyPrefix + client.Profile.Id;
	}

	public static string LeaderboardId(string levelId) => "survival_" + levelId;

	public int PendingCount => LoadPending().Items.Count;

	/// <summary>Queues the record (one per level, the better one stays) and tries to send it at once.</summary>
	public void Submit(LevelStats best)
	{
		if (best == null || string.IsNullOrEmpty(best.LevelId))
			return;
		var pending = LoadPending();
		int index = pending.Items.FindIndex(s => s.LevelId == best.LevelId);
		if (index < 0)
			pending.Items.Add(best);
		else if (LevelProgress.IsBetterSurvival(pending.Items[index], best.TimeSeconds, best.Kills))
			pending.Items[index] = best;
		SavePending(pending);
		FlushAsync().Forget();
	}

	/// <summary>Sends the queued records. Stops at the first network failure; drops records the server rejects.</summary>
	public async UniTask FlushAsync()
	{
		if (_flushing)
			return;
		_flushing = true;
		try
		{
			var pending = LoadPending();
			while (pending.Items.Count > 0)
			{
				var stats = pending.Items[0];
				try
				{
					await SendAsync(stats);
				}
				catch (NakamaException e) when (e.Status == 0 || e.Status >= 500)
				{
					Debug.LogWarning($"[Online] Survival record for '{stats.LevelId}' kept for later: {e.Message}");
					return;
				}
				catch (NakamaException e)
				{
					Debug.LogWarning($"[Online] Survival record for '{stats.LevelId}' rejected: {e.Message}");
				}
				// Sent or rejected: re-read in case Submit added something meanwhile, then drop this one.
				pending = LoadPending();
				pending.Items.RemoveAll(s => s.LevelId == stats.LevelId && !LevelProgress.IsBetterSurvival(stats, s.TimeSeconds, s.Kills));
				SavePending(pending);
			}
		}
		finally
		{
			_flushing = false;
		}
	}

	public UniTask<List<NakamaLeaderboardRecord>> GetTopAsync(string levelId, int limit = 20) =>
		_client.ListLeaderboardAsync(LeaderboardId(levelId), limit);

	public UniTask<List<NakamaLeaderboardRecord>> GetAroundMeAsync(string levelId, int limit = 11) =>
		_client.ListLeaderboardAroundMeAsync(LeaderboardId(levelId), limit);

	private UniTask<string> SendAsync(LevelStats stats)
	{
		string payload = new JObject
		{
			["level"] = stats.LevelId,
			["timeMs"] = (long)Math.Round(stats.TimeSeconds * 1000.0),
			["kills"] = stats.Kills,
		}.ToString(Newtonsoft.Json.Formatting.None);
		return _client.RpcAsync(SubmitRpc, payload);
	}

	private PendingList LoadPending()
	{
		string json = PlayerPrefs.GetString(_pendingKey, string.Empty);
		if (string.IsNullOrEmpty(json))
			return new PendingList();
		try
		{
			return JsonUtility.FromJson<PendingList>(json) ?? new PendingList();
		}
		catch (Exception)
		{
			return new PendingList();
		}
	}

	private void SavePending(PendingList pending)
	{
		if (pending.Items.Count == 0)
			PlayerPrefs.DeleteKey(_pendingKey);
		else
			PlayerPrefs.SetString(_pendingKey, JsonUtility.ToJson(pending));
		PlayerPrefs.Save();
	}
}
