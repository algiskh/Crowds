using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// One-off packs of mobs bursting out of the ground (LevelEventEntry.Bursts): the ground at a free GroundBurstPoint
	/// near the player trembles and smokes for WarnTime, then blows up and the whole pack climbs out at once
	/// (WadeSystem raises their visuals from under the floor). The blast itself doesn't hurt.
	/// Registered after LevelEventSystem, which creates the requests. See Docs/LevelEventsFeature.md.
	/// </summary>
	public sealed class GroundBurstSystem : IEcsRunSystem
	{
		// The grave is chosen close enough to be on the screen, but never under the player's feet.
		private const float MinDistance = 5.5f;
		private const float PreferredDistance = 9f;
		private const float RumbleInterval = 0.28f;
		private const float SpawnRadius = 0.9f;
		private const float BuriedDepth = 2.4f;
		private const float ShakeDistance = 22f;
		private const float OffScreenPenalty = 100f;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var filter = world.Filter<MobBurstComponent>().End();
			if (filter.GetEntitiesCount() == 0 || world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;

			Vector3 playerPos = player.Value.transform.position;
			var pool = world.GetPool<MobBurstComponent>();
			foreach (var entity in filter)
			{
				ref var burst = ref pool.Get(entity);
				var action = burst.Action;

				if (burst.Delay > 0f)
				{
					burst.Delay -= Time.deltaTime;
					continue;
				}

				if (burst.Point == null)
				{
					burst.Point = PickPoint(action.Points, playerPos,
						world.TryGetAsSingleton<CameraComponent>(out var camera) ? camera.Value : null);
					if (burst.Point == null)
					{
						if (HitchMonitor.Enabled)
							Debug.Log($"[Burst] t={Time.timeSinceLevelLoad:0}s: no free point, the pack of {action.MobIds.Length} is dropped");
						world.DelEntity(entity); // every grave is already open
						continue;
					}
					burst.Point.Reserve();
					burst.Timer = action.WarnTime;
				}

				Vector3 position = burst.Point.transform.position;
				burst.Timer -= Time.deltaTime;
				if (burst.Timer > 0f)
				{
					burst.RumbleTimer -= Time.deltaTime;
					if (burst.RumbleTimer <= 0f)
					{
						burst.RumbleTimer = RumbleInterval;
						var jitter = Random.insideUnitCircle * 0.5f;
						Effect(world, action.RumbleEffectId, position + new Vector3(jitter.x, 0f, jitter.y));
					}
					continue;
				}

				burst.Point.Open();
				Effect(world, action.BurstEffectId, position);
				float near = 1f - Vector3.Distance(position, playerPos) / ShakeDistance;
				if (near > 0f)
					CameraShakeSystem.Shake(world, 0.35f, 0.28f * near);
				int spawned = SpawnPack(world, action.MobIds, position);
				if (HitchMonitor.Enabled)
				{
					string wave = world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) ? difficulty.Stage.DifficultyLevel.ToString() : "?";
					Debug.Log($"[Burst] t={Time.timeSinceLevelLoad:0}s {wave}: {burst.Point.name}, {spawned}/{action.MobIds.Length} mobs, " +
					          $"{Vector3.Distance(position, playerPos):0.0} m from the player");
					HitchMonitor.Note($"grave burst ({spawned} mobs)");
				}
				world.DelEntity(entity);
			}
		}

		private static int SpawnPack(EcsWorld world, string[] mobIds, Vector3 position)
		{
			var holder = world.GetAsSingleton<MainHolderComponent>().Value.MobConfigHolder;
			var wadePool = world.GetPool<WadeComponent>();
			float turn = Random.Range(0f, 360f);
			int spawned = 0;
			for (int i = 0; i < mobIds.Length; i++)
			{
				var config = holder.GetConfigById(mobIds[i]);
				if (config == null)
					continue;
				var slot = position + Quaternion.Euler(0f, turn + i * 360f / mobIds.Length, 0f) * Vector3.forward * SpawnRadius;
				if (NavMesh.SamplePosition(slot, out var hit, 2f, NavMesh.AllAreas))
					slot = hit.position;
				int mob = MobSpawnSystem.CreateMob(world, config, slot);
				ref var wade = ref wadePool.Has(mob) ? ref wadePool.Get(mob) : ref wadePool.Add(mob);
				wade.Depth = BuriedDepth * config.Scale;
				spawned++;
			}
			return spawned;
		}

		// The free point on the screen whose distance is closest to PreferredDistance (a little noise: not always the
		// same grave); one off the screen only when there is no other.
		private static GroundBurstPoint PickPoint(IReadOnlyList<GroundBurstPoint> points, Vector3 playerPos, Camera camera)
		{
			GroundBurstPoint best = null;
			float bestScore = float.MaxValue;
			for (int i = 0; i < points.Count; i++)
			{
				var point = points[i];
				if (point == null || point.IsUsed)
					continue;
				var delta = point.transform.position - playerPos;
				delta.y = 0f;
				float distance = delta.magnitude;
				if (distance < MinDistance)
					continue;
				float score = Mathf.Abs(distance - PreferredDistance) + Random.Range(0f, 2.5f);
				if (camera != null && !IsOnScreen(camera, point.transform.position))
					score += OffScreenPenalty;
				if (score >= bestScore)
					continue;
				bestScore = score;
				best = point;
			}
			return best;
		}

		private static bool IsOnScreen(Camera camera, Vector3 position)
		{
			var v = camera.WorldToViewportPoint(position);
			return v.z > 0f && v.x > 0.08f && v.x < 0.92f && v.y > 0.1f && v.y < 0.9f;
		}

		private static void Effect(EcsWorld world, string id, Vector3 position)
		{
			if (string.IsNullOrEmpty(id))
				return;
			ref var request = ref world.CreateSimpleEntity<RequestEffectComponent>();
			request.EffectId = id;
			request.Position = position;
			request.Rotation = Random.Range(0f, 360f);
		}
	}
}
