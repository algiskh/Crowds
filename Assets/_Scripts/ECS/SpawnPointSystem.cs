using Leopotam.EcsLite;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	public class SpawnPointSystem : IEcsInitSystem, IEcsRunSystem
	{
		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			ref var interspanwCooldown = ref world.CreateSimpleEntity<InterSpawnCooldownComponent>();
			interspanwCooldown.Value = 0f; 
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			#region Check pause
			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			if (pauseState.IsPaused)
			{
				return;
			}
			#endregion

			if (world.IsDialogueActive())
				return; // the mobs wait (MobPathfindingSystem)
			IterateSpawnPoints(world);
		}

		// Path checks of spawn points: re-checked this often, at most this many per frame (cached in SpawnPointComponent).
		private const float ReachRecheckInterval = 1.5f;
		private const int ReachChecksPerFrame = 4;
		private const float ReachSnapRadius = 2f;
		private int _reachBudget;
		private readonly NavMeshPath _reachPath = new();

		private void IterateSpawnPoints(EcsWorld world)
		{
			_reachBudget = ReachChecksPerFrame;
			var mainHolder = world.GetAsSingleton<MainHolderComponent>().Value;
			var spawnPointPool = world.GetPool<SpawnPointComponent>();
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			var playerPos = player.transform.position;
			var manager = world.GetAsSingleton<NavMeshManagerComponent>().Value;
			ref var difficulty = ref world.GetAsSingleton<DifficultyComponent>();
			ref var currentLevel = ref world.GetAsSingleton<CurrentLevelConfigComponent>();
			ref var interspawnCooldown = ref world.GetAsSingleton<InterSpawnCooldownComponent>();

			var spawnRequestPool = world.GetPool<MobSpawnRequestComponent>();

			var filter = world.Filter<SpawnPointComponent>().End();
			var mobCount = world.Filter<MobComponent>().Inc<HealthComponent>().End().GetEntitiesCount();

			// Stage breather (DifficultyStage.RestTime) or a finished wave timer (SpawnOnlyWhileTimer): no spawns.
			if (difficulty.Stage != null && !difficulty.Stage.IsSpawning(difficulty.DifficultyTimer))
				return;
			// Wave quota (DifficultyStage.MobQuota): only ids with quota left, stop when it's spent.
			bool hasQuota = WaveQuota.Sync(world, difficulty.Stage);
			System.Collections.Generic.Dictionary<string, int> quotaLeft = null;
			if (hasQuota)
			{
				ref var quota = ref world.GetAsSingleton<WaveQuotaComponent>();
				if (quota.RemainingTotal <= 0)
					return;
				quotaLeft = quota.Remaining;
			}
			currentLevel.Value.GetSpawnDistance(manager.DistanceBetweenSectors, out float minDistance, out float maxDistance);

			if (interspawnCooldown.Value > 0)
			{
				interspawnCooldown.Value -= Time.deltaTime;
				return; // Skip spawning if cooldown is active
			}

			foreach (var entity in filter)
			{
				ref var spawnPoint = ref spawnPointPool.Get(entity);


				if (spawnPoint.Timer > 0 || interspawnCooldown.Value > 0)
				{
					spawnPoint.Timer -= Time.deltaTime;
					continue;
				}

				if (mobCount >= mainHolder.ActiveMobLimit
					|| playerPos.DistanceTo(spawnPoint.Value.transform.position) > maxDistance
					|| playerPos.DistanceTo(spawnPoint.Value.transform.position) < minDistance)
				{
					continue; // Skip spawning
				}

				// No complete path to the player (a closed gate behind them, a sealed-off platform): don't spawn there.
				if (!IsReachable(ref spawnPoint, playerPos))
					continue;

				var stage = difficulty.Stage;
				var level = difficulty.Stage.DifficultyLevel;

				MobSpawnConfig spawnConfig;
				bool picked = hasQuota
					? spawnPoint.Value.TryGetRandomSpawnConfig(level,
						c => quotaLeft.TryGetValue(c.MobId, out int left) && left > 0, out spawnConfig)
					: spawnPoint.Value.TryGetRandomSpawnConfig(level, out spawnConfig);
				if (picked)
				{

					if (spawnConfig == default)
					{
						Debug.LogAssertion($"Spawn point {spawnPoint.Value.name} has no spawn config for level {level}!");
						continue;
					}

					var overallCooldown = spawnConfig.GetCooldown(level);
					var mobConfig = mainHolder.MobConfigHolder.GetConfigById(spawnConfig.MobId);

					var spawnRequestEntity = world.NewEntity();
					ref var spawnRequest = ref spawnRequestPool.Add(spawnRequestEntity);
					spawnRequest.Config = mobConfig;
					spawnRequest.SpawnPoint = mobConfig is MoldBlobConfig { RiseTime: > 0f }
						? MostVisible(world, filter, spawnConfig.MobId, spawnPoint.Value.transform, playerPos, minDistance)
						: spawnPoint.Value.transform;


					// DifficultyTimer counts DOWN: t = 1 at the stage start (base cooldown) → 0 at its end
					// (cooldown / SpeedMultiplier), so spawning accelerates over the stage.
					var newTimer = Mathf.Lerp(overallCooldown / stage.SpeedMultiplier, overallCooldown, difficulty.DifficultyTimer / stage.DifficultyTimer);

					spawnPoint.Timer = newTimer;
					interspawnCooldown.Value = stage.InterSpawnCooldown;

					if (hasQuota)
					{
						ref var quota = ref world.GetAsSingleton<WaveQuotaComponent>();
						WaveQuota.Spend(ref quota, spawnConfig.MobId);
						if (quota.RemainingTotal <= 0)
							break;
					}
				}
			}
		}

		/// <summary>
		/// A boss that surfaces for a while must be seen doing it: of all the points for this mob the one nearest to the middle of
		/// the screen, not right at the player.
		/// </summary>
		private static Transform MostVisible(EcsWorld world, EcsFilter points, string mobId, Transform fallback, Vector3 playerPos, float minDistance)
		{
			if (!world.TryGetAsSingleton<CameraComponent>(out var camera) || camera.Value == null)
				return fallback;
			var pool = world.GetPool<SpawnPointComponent>();
			float best = float.MaxValue;
			foreach (var entity in points)
			{
				var point = pool.Get(entity).Value;
				if (!System.Array.Exists(System.Linq.Enumerable.ToArray(point.SpawnConfigs), c => c.MobId == mobId) ||
				    playerPos.DistanceTo(point.transform.position) < minDistance)
					continue;
				Vector3 view = camera.Value.WorldToViewportPoint(point.transform.position);
				float off = view.z > 0f ? new Vector2(view.x - 0.5f, view.y - 0.5f).sqrMagnitude : float.MaxValue;
				if (off < best)
					(best, fallback) = (off, point.transform);
			}
			return fallback;
		}

		/// <summary>
		/// True when the point has a complete navmesh path to the player (all areas: mobs may use MobOnly). Cached for
		/// <see cref="ReachRecheckInterval"/>; with this frame's check budget spent, an unchecked or stale point waits.
		/// No navmesh under the point or the player → reachable (old behaviour: the spawn decides by itself).
		/// </summary>
		private bool IsReachable(ref SpawnPointComponent point, Vector3 playerPos)
		{
			float now = Time.time;
			if (point.ReachCheckTime > 0f && now - point.ReachCheckTime < ReachRecheckInterval)
				return point.Reachable;
			if (_reachBudget <= 0)
				return point.ReachCheckTime > 0f && point.Reachable;
			_reachBudget--;
			bool was = point.Reachable, first = point.ReachCheckTime <= 0f;
			point.ReachCheckTime = now;
			if (!NavMesh.SamplePosition(point.Value.transform.position, out var from, ReachSnapRadius, NavMesh.AllAreas)
			    || !NavMesh.SamplePosition(playerPos, out var to, ReachSnapRadius, NavMesh.AllAreas))
				point.Reachable = true;
			else
				point.Reachable = NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, _reachPath)
				                  && _reachPath.status == NavMeshPathStatus.PathComplete;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			if (!point.Reachable && (first || was))
				Debug.Log($"[Spawn] {point.Value.name} paused: no path to the player");
#endif
			return point.Reachable;
		}
	}
}
