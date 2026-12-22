using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// On-demand explosion: processes RequestExplosionComponent.
	/// While Delay (fuse) > 0 — countdown. On detonation:
	///  - requests the explosion visual effect (RequestEffectComponent);
	///  - deals radial damage to mobs in a circle: maximum at the center,
	///    minimum at the radius edge (linear falloff).
	/// </summary>
	public sealed class ExplosionSystem : IEcsRunSystem
	{
		private const int BUFFER_SIZE = 64;
		// Shrapnel flies at this height above the blast point (mob capsules span the ground up to ~1 m).
		private const float SHRAPNEL_HEIGHT = 0.6f;
		// …and starts this far from the centre, so the bullets fan out instead of all overlapping one spot.
		private const float SHRAPNEL_START_OFFSET = 0.25f;

		// The phone vibrates for a blast this near the player, weaker with the distance.
		private const float HAPTIC_DISTANCE = 16f;

		private readonly Collider[] _overlapBuffer = new Collider[BUFFER_SIZE];
		private readonly Dictionary<Collider, int> _mobColliderMap = new Dictionary<Collider, int>(64);
		private readonly Dictionary<Collider, int> _breakableColliderMap = new Dictionary<Collider, int>(32);

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			if (pauseState.IsPaused)
				return;

			var explosionPool = world.GetPool<RequestExplosionComponent>();
			var filter = world.Filter<RequestExplosionComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return;

			int layerMask = ~0;
			if (world.TryGetAsSingleton<MainHolderComponent>(out var mainHolder) && mainHolder.Value != null)
				layerMask = mainHolder.Value.DamageableLayerMask;

			var mobPool = world.GetPool<MobComponent>();
			var breakablePool = world.GetPool<BreakableComponent>();
			var colliderPool = world.GetPool<ColliderComponent>();

			// collider → mob entity (built once per frame when there are explosions).
			_mobColliderMap.Clear();
			var mobFilter = world.Filter<MobComponent>().Inc<ColliderComponent>().End();
			foreach (var mobEntity in mobFilter)
			{
				ref var col = ref colliderPool.Get(mobEntity);
				if (col.CollisionType == CollisionType.Mob && col.Value != null)
					_mobColliderMap[col.Value] = mobEntity;
			}

			// collider → breakable entity (destructible environment within the explosion radius).
			_breakableColliderMap.Clear();
			var breakableFilter = world.Filter<BreakableComponent>().Inc<ColliderComponent>().End();
			foreach (var breakableEntity in breakableFilter)
			{
				ref var col = ref colliderPool.Get(breakableEntity);
				if (col.CollisionType == CollisionType.Breakable && col.Value != null)
					_breakableColliderMap[col.Value] = breakableEntity;
			}

			foreach (var entity in filter)
			{
				ref var request = ref explosionPool.Get(entity);

				if (request.Delay > 0f)
				{
					request.Delay -= Time.deltaTime;
					if (request.Delay > 0f)
						continue;
				}

				// --- Explosion effect ---
				ref var effectRequest = ref world.CreateSimpleEntity<RequestEffectComponent>();
				effectRequest.EffectId = string.IsNullOrEmpty(request.EffectId) ? "explosion" : request.EffectId;
				effectRequest.Position = request.Position;
				if (world.TryGetAsSingleton<PlayerComponent>(out var feeling) && feeling.Value != null)
					Haptics.Pulse(0.09f, 1f - Vector3.Distance(request.Position, feeling.Value.transform.position) / HAPTIC_DISTANCE);

				// --- Radial damage to mobs (MobDamageScale share) ---
				if (request.MobDamageScale > 0f && request.Radius > 0f)
				{
					int hitCount = Physics.OverlapSphereNonAlloc(
						request.Position, request.Radius, _overlapBuffer, layerMask, QueryTriggerInteraction.Collide);

					for (int i = 0; i < hitCount; i++)
					{
						var col = _overlapBuffer[i];
						if (col == null) continue;

						if (_mobColliderMap.TryGetValue(col, out var mobEntity))
						{
							if (!mobPool.Has(mobEntity)) continue;

							ref var mob = ref mobPool.Get(mobEntity);
							float dist = Vector3.Distance(request.Position, mob.Value.transform.position);
							float t = Mathf.Clamp01(dist / request.Radius);
							float damage = Mathf.Lerp(request.MaxDamage, request.MinDamage, t) * request.MobDamageScale;

							var mobPos = mob.Value.transform.position;
							var mobConfig = mob.Config;

							ref var damageRequest = ref world.CreateSimpleEntity<RequestDamageComponent>();
							damageRequest.Target = world.PackEntity(mobEntity);
							damageRequest.Damage = damage;

							world.RequestDamageDecal(mobConfig, DamageSourceType.Explosion, mobPos, mobPos - request.Position);
						}
						else if (_breakableColliderMap.TryGetValue(col, out var breakableEntity))
						{
							if (!breakablePool.Has(breakableEntity)) continue;

							ref var breakable = ref breakablePool.Get(breakableEntity);
							if (breakable.Config == null || !breakable.Config.CanBeDamagedBy(BreakableDamageSources.Explosion))
								continue;

							float dist = Vector3.Distance(request.Position, breakable.Value.transform.position);
							float t = Mathf.Clamp01(dist / request.Radius);
							float damage = Mathf.Lerp(request.MaxDamage, request.MinDamage, t) * request.MobDamageScale;

							ref var damageRequest = ref world.CreateSimpleEntity<RequestDamageComponent>();
							damageRequest.Target = world.PackEntity(breakableEntity);
							damageRequest.Damage = damage;
						}
					}
				}

				// --- Radial damage to the player (PlayerDamageScale share) ---
				if (request.PlayerDamageScale > 0f && request.Radius > 0f &&
					world.TryGetAsSingleton<PlayerComponent>(out var playerSingleton))
				{
					Vector3 playerPos = playerSingleton.Value.transform.position;
					float dist = Vector3.Distance(request.Position, playerPos);
					if (dist <= request.Radius)
					{
						float t = Mathf.Clamp01(dist / request.Radius);
						float damage = Mathf.Lerp(request.MaxDamage, request.MinDamage, t) * request.PlayerDamageScale;

						ref var damageRequest = ref world.CreateSimpleEntity<RequestDamageComponent>();
						damageRequest.Target = world.PackEntity(playerSingleton.Value.Entity);
						damageRequest.Damage = damage;
						damageRequest.Cause = string.IsNullOrEmpty(request.Cause) ? "explosion" : request.Cause;
						damageRequest.HasSource = true;
						damageRequest.SourcePosition = request.Position;
					}
				}

				SpawnShrapnel(world, request);
				world.DelEntity(entity);
			}
		}

		// Shrapnel: bullets of the given gun in random flat directions — through the regular bullet pipeline
		// (RequestSpawnBulletComponent → BulletSystem), so hits, pierce, walls and colour work like any shot.
		private static void SpawnShrapnel(EcsWorld world, in RequestExplosionComponent request)
		{
			if (request.ShrapnelGun == null || request.ShrapnelCount <= 0)
				return;
			var bulletPool = world.GetPool<RequestSpawnBulletComponent>();
			float step = 360f / request.ShrapnelCount;
			float phase = Random.Range(0f, 360f);
			for (int i = 0; i < request.ShrapnelCount; i++)
			{
				// Evenly spread with jitter: random, but no big empty sectors.
				float angle = phase + step * i + Random.Range(-0.4f, 0.4f) * step;
				var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
				ref var bullet = ref bulletPool.Add(world.NewEntity());
				bullet.Position = request.Position + Vector3.up * SHRAPNEL_HEIGHT + dir * SHRAPNEL_START_OFFSET;
				bullet.Direction = dir;
				bullet.GunConfig = request.ShrapnelGun;
				bullet.Team = request.ShrapnelTeam;
			}
		}
	}
}
