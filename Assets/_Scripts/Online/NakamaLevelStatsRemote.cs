using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Campaign level stats in Nakama storage: collection "levels", key = LevelDefinition.Id, owner read/write.
/// Conflicts are resolved by LevelProgress.SyncAsync (newer UpdatedAtUtc wins). See Docs/OnlineBackendFeature.md.
/// </summary>
public sealed class NakamaLevelStatsRemote : ILevelStatsRemote
{
	public const string Collection = "levels";

	private readonly NakamaRestClient _client;

	public NakamaLevelStatsRemote(NakamaRestClient client) => _client = client;

	public async UniTask<IReadOnlyList<LevelStats>> FetchAsync(IReadOnlyList<string> levelIds)
	{
		var objects = await _client.ReadStorageAsync(Collection, levelIds);
		var result = new List<LevelStats>(objects.Count);
		foreach (var obj in objects)
		{
			if (string.IsNullOrEmpty(obj.Value))
				continue;
			var stats = JsonUtility.FromJson<LevelStats>(obj.Value);
			if (stats == null)
				continue;
			stats.LevelId = obj.Key;
			result.Add(stats);
		}
		return result;
	}

	public UniTask PushAsync(LevelStats stats) =>
		_client.WriteStorageAsync(new[]
		{
			new NakamaStorageWrite
			{
				Collection = Collection,
				Key = stats.LevelId,
				Value = JsonUtility.ToJson(stats),
				PermissionRead = 1,
				PermissionWrite = 1,
			},
		});
}
