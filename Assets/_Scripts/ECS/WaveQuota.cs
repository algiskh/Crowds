using System.Collections.Generic;
using Leopotam.EcsLite;

namespace ECS
{
	/// <summary>
	/// Runtime side of DifficultyStage.MobQuota ("wave of exactly N mobs"): a WaveQuotaComponent singleton holding how
	/// many mobs of each id are still to spawn in the current stage. <see cref="Sync"/> rebuilds it when the stage
	/// changes (called by SpawnPointSystem, MobsClearedCondition, MissionSystem — whoever runs first).
	/// See Docs/HockeyLevelFeature.md.
	/// </summary>
	public static class WaveQuota
	{
		/// <summary>Brings the quota up to date with <paramref name="stage"/>. Returns false when the stage has no quota.</summary>
		public static bool Sync(EcsWorld world, DifficultyStage stage)
		{
			if (stage == null || !stage.HasMobQuota)
				return false;

			if (!world.TryGetAsSingleton<WaveQuotaComponent>(out _))
				world.CreateSimpleEntity<WaveQuotaComponent>();
			ref var quota = ref world.GetAsSingleton<WaveQuotaComponent>();
			if (quota.Stage == stage && quota.Remaining != null)
				return true;

			quota.Stage = stage;
			quota.Remaining ??= new Dictionary<string, int>();
			quota.Remaining.Clear();
			quota.Extras ??= new HashSet<string>();
			quota.Extras.Clear();
			quota.RemainingTotal = 0;
			quota.RemainingRequired = 0;
			var holder = world.TryGetAsSingleton<MainHolderComponent>(out var main) && main.Value != null
				? main.Value.MobConfigHolder : null;
			foreach (var entry in stage.MobQuota)
			{
				if (entry == null || string.IsNullOrEmpty(entry.MobId) || entry.Count <= 0)
					continue;
				quota.Remaining.TryGetValue(entry.MobId, out int count);
				quota.Remaining[entry.MobId] = count + entry.Count;
				quota.RemainingTotal += entry.Count;
				var config = holder != null ? holder.GetConfigById(entry.MobId) : null;
				if (config != null && !config.CountsTowardClear)
					quota.Extras.Add(entry.MobId);
				else
					quota.RemainingRequired += entry.Count;
			}
			quota.TotalRequired = quota.RemainingRequired;
			return true;
		}

		/// <summary>"Left N of M" of the current wave (extras like ticks not counted); false outside a quota wave.</summary>
		public static bool TryGetProgress(EcsWorld world, DifficultyStage stage, out int left, out int total)
		{
			left = total = 0;
			if (!Sync(world, stage))
				return false;
			ref var quota = ref world.GetAsSingleton<WaveQuotaComponent>();
			total = quota.TotalRequired;
			left = UnityEngine.Mathf.Min(total, quota.RemainingRequired + AliveRequired(world, out int pending) + pending);
			return total > 0;
		}

		/// <summary>
		/// Mobs still to spawn in <paramref name="stage"/> that are needed to clear it (extras like ticks left out).
		/// </summary>
		public static int RemainingRequired(EcsWorld world, DifficultyStage stage)
		{
			if (!Sync(world, stage))
				return 0;
			return world.GetAsSingleton<WaveQuotaComponent>().RemainingRequired;
		}

		/// <summary>
		/// Live mobs needed to clear a wave and pending spawn requests for such mobs (extras like ticks left out).
		/// A boss whose body stays (MobConfig.KeepBody) counts until its fall is over: the level doesn't end in the middle.
		/// </summary>
		public static int AliveRequired(EcsWorld world, out int pending)
		{
			int alive = world.Filter<MobComponent>().Inc<HealthComponent>().Exc<ExtraMobComponent>().End().GetEntitiesCount();
			var dyingPool = world.GetPool<DyingMobComponent>();
			foreach (int e in world.Filter<DyingMobComponent>().End())
				if (dyingPool.Get(e).Keep)
					alive++;
			pending = 0;
			var requestPool = world.GetPool<MobSpawnRequestComponent>();
			foreach (int e in world.Filter<MobSpawnRequestComponent>().End())
			{
				var config = requestPool.Get(e).Config;
				if (config == null || config.CountsTowardClear)
					pending++;
			}
			return alive;
		}

		/// <summary>Mobs still to spawn in <paramref name="stage"/> (0 for stages without a quota).</summary>
		public static int RemainingTotal(EcsWorld world, DifficultyStage stage)
		{
			if (!Sync(world, stage))
				return 0;
			return world.GetAsSingleton<WaveQuotaComponent>().RemainingTotal;
		}

		public static bool HasLeft(in WaveQuotaComponent quota, string mobId) =>
			quota.Remaining != null && quota.Remaining.TryGetValue(mobId, out int count) && count > 0;

		public static void Spend(ref WaveQuotaComponent quota, string mobId)
		{
			if (quota.Remaining == null || !quota.Remaining.TryGetValue(mobId, out int count) || count <= 0)
				return;
			quota.Remaining[mobId] = count - 1;
			quota.RemainingTotal--;
			if (quota.Extras == null || !quota.Extras.Contains(mobId))
				quota.RemainingRequired--;
		}
	}
}
