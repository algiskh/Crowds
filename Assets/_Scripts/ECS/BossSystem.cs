using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Bosses (BossComponent on an entity with HealthComponent; now the tick nest, a Breakable):
	///  • engagement — the player is on the boss's platform: inside its LevelZone (Boss.ZoneId) or, without one, within
	///    Boss.EngageRadius;
	///  • the top boss bar (BossBar): name + health of the engaged boss (nearest if several), drops to 0 and fades out
	///    when it dies, hidden during the fail sequence;
	///  • tentacle attacks (BossTentacleComponent): Idle → Windup (rears up, ground telegraph tracks the player, the
	///    last BossTentacle.CommitTime s the aim is locked: the dodge window) → Strike (whip slam; the player inside the
	///    strip takes BossTentacle.Damage) → Down → Retract → Idle with a cooldown. A tentacle strikes only while its
	///    boss is engaged and the player is within reach. When the boss entity is gone (destroyed) its tentacles
	///    shrivel (BossTentacle.Die) and their entities are deleted.
	/// Registered with the mob attackers (after TickSystem, before MoveSystem); damage requests are packed and resolve
	/// in DamageSystem the same frame. See Docs/BossFeature.md.
	/// </summary>
	public sealed class BossSystem : IEcsRunSystem
	{
		private const float PlayerRadius = 0.4f;
		private const float BarTopWithBanner = 132f;
		private const float BarTopAlone = 24f;
		private const int TrailEffects = 3;

		private BossBar _bar;
		private EcsPackedEntity _shown;
		private bool _hasShown;

		/// <summary>
		/// Attaches the boss state to <paramref name="entity"/> (must have HealthComponent) and creates one entity per
		/// tentacle of <paramref name="boss"/>. Called on registration of the boss's body (BreakableSpawnSystem).
		/// </summary>
		public static void Register(EcsWorld world, int entity, Boss boss)
		{
			var bossPool = world.GetPool<BossComponent>();
			ref var component = ref bossPool.Has(entity) ? ref bossPool.Get(entity) : ref bossPool.Add(entity);
			component.View = boss;
			component.Engaged = false;

			if (boss.Tentacles == null)
				return;
			var tentaclePool = world.GetPool<BossTentacleComponent>();
			var packed = world.PackEntity(entity);
			foreach (var view in boss.Tentacles)
			{
				if (view == null)
					continue;
				view.ResetView();
				ref var tentacle = ref tentaclePool.Add(world.NewEntity());
				tentacle.View = view;
				tentacle.Boss = packed;
				tentacle.Phase = BossTentaclePhase.Idle;
				tentacle.Cooldown = view.FirstDelay;
				tentacle.Direction = view.transform.forward;
			}
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var bossFilter = world.Filter<BossComponent>().Inc<HealthComponent>().End();
			var tentacleFilter = world.Filter<BossTentacleComponent>().End();
			if (bossFilter.GetEntitiesCount() == 0 && tentacleFilter.GetEntitiesCount() == 0 && !_hasShown &&
			    (_bar == null || !_bar.IsShowing))
				return;

			_bar ??= new BossBar();
			_bar.EnsureCreated();
			_bar.Tick(Time.unscaledDeltaTime);
			_bar.SetTop(world.TryGetAsSingleton<MissionComponent>(out _) ? BarTopWithBanner : BarTopAlone);

			if (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
			{
				_bar.HideNow();
				_hasShown = false;
				foreach (var e in tentacleFilter)
					world.GetPool<BossTentacleComponent>().Get(e).View?.HideTelegraph();
				return;
			}

			if (world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
				return;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			Vector3 playerPos = player.Value.transform.position;

			var bossPool = world.GetPool<BossComponent>();
			var healthPool = world.GetPool<HealthComponent>();
			UpdateEngagement(world, bossFilter, bossPool, playerPos);
			UpdateBar(world, bossFilter, bossPool, healthPool, playerPos);
			UpdateTentacles(world, tentacleFilter, bossPool, healthPool, player.Value.Entity, playerPos);
		}

		// ------------------------------------------------------------------ engagement + bar

		private static void UpdateEngagement(EcsWorld world, EcsFilter filter, EcsPool<BossComponent> pool, Vector3 playerPos)
		{
			world.TryGetAsSingleton<MissionComponent>(out var mission);
			foreach (var entity in filter)
			{
				ref var boss = ref pool.Get(entity);
				var view = boss.View;
				if (view == null || !view.isActiveAndEnabled)
				{
					boss.Engaged = false;
					continue;
				}
				var zone = FindZone(mission, view.ZoneId);
				boss.Engaged = zone != null
					? zone.Contains(playerPos)
					: FlatDistance(playerPos, view.transform.position) <= view.EngageRadius;
			}
		}

		private void UpdateBar(EcsWorld world, EcsFilter filter, EcsPool<BossComponent> pool, EcsPool<HealthComponent> healthPool,
			Vector3 playerPos)
		{
			// The shown boss is gone → it was destroyed this frame or earlier: the bar drops to zero and fades.
			if (_hasShown && (!_shown.Unpack(world, out int shownEntity) || !pool.Has(shownEntity)))
			{
				_hasShown = false;
				_bar.Defeated();
			}

			int best = -1;
			float bestDistance = float.MaxValue;
			foreach (var entity in filter)
			{
				ref var boss = ref pool.Get(entity);
				if (!boss.Engaged || healthPool.Get(entity).CurrentHealth <= 0f)
					continue;
				float d = FlatDistance(playerPos, boss.View.transform.position);
				if (d < bestDistance)
				{
					bestDistance = d;
					best = entity;
				}
			}

			if (best < 0)
			{
				if (_hasShown)
				{
					_hasShown = false;
					_bar.Hide();
				}
				return;
			}

			ref var health = ref healthPool.Get(best);
			_shown = world.PackEntity(best);
			_hasShown = true;
			_bar.Show(pool.Get(best).View.DisplayName,
				health.MaxHealth > 0f ? health.CurrentHealth / health.MaxHealth : 0f);
		}

		// ------------------------------------------------------------------ tentacles

		private static void UpdateTentacles(EcsWorld world, EcsFilter filter, EcsPool<BossComponent> bossPool,
			EcsPool<HealthComponent> healthPool, int playerEntity, Vector3 playerPos)
		{
			var pool = world.GetPool<BossTentacleComponent>();
			float dt = world.GameDeltaTime();
			foreach (var entity in filter)
			{
				ref var tentacle = ref pool.Get(entity);
				var view = tentacle.View;
				bool alive = tentacle.Boss.Unpack(world, out int bossEntity) && bossPool.Has(bossEntity) &&
				             healthPool.Get(bossEntity).CurrentHealth > 0f;
				if (view == null || !alive)
				{
					if (view != null)
						view.Die();
					world.DelEntity(entity);
					continue;
				}

				bool engaged = bossPool.Get(bossEntity).Engaged;
				Vector3 toPlayer = playerPos - view.FloorBase;
				toPlayer.y = 0f;
				float distance = toPlayer.magnitude;
				Vector3 dirToPlayer = distance > 0.01f ? toPlayer / distance : tentacle.Direction;

				switch (tentacle.Phase)
				{
					case BossTentaclePhase.Idle:
						view.SetPose(BossTentaclePhase.Idle, 0f, dirToPlayer, dt);
						if (!engaged)
						{
							// Not on the platform: no strikes; the first one after (re)entering waits FirstDelay.
							tentacle.Cooldown = Mathf.Max(tentacle.Cooldown, view.FirstDelay);
							break;
						}
						tentacle.Cooldown -= dt;
						if (tentacle.Cooldown <= 0f && distance <= view.Reach + PlayerRadius)
						{
							tentacle.Phase = BossTentaclePhase.Windup;
							tentacle.Timer = view.Windup;
							tentacle.Direction = dirToPlayer;
						}
						break;

					case BossTentaclePhase.Windup:
					{
						bool locked = tentacle.Timer <= view.CommitTime;
						if (!locked)
							tentacle.Direction = dirToPlayer; // tracks the player until the aim locks
						tentacle.Timer -= dt;
						float t = 1f - Mathf.Clamp01(tentacle.Timer / view.Windup);
						float fill = view.CommitTime > 0f ? 1f - Mathf.Clamp01(tentacle.Timer / view.CommitTime) : 1f;
						view.SetPose(BossTentaclePhase.Windup, t, tentacle.Direction, dt);
						view.ShowTelegraph(tentacle.Direction, locked, fill);
						if (tentacle.Timer <= 0f)
						{
							tentacle.Phase = BossTentaclePhase.Strike;
							tentacle.Timer = view.StrikeTime;
						}
						break;
					}

					case BossTentaclePhase.Strike:
						tentacle.Timer -= dt;
						view.SetPose(BossTentaclePhase.Strike, 1f - Mathf.Clamp01(tentacle.Timer / view.StrikeTime),
							tentacle.Direction, dt);
						view.ShowTelegraph(tentacle.Direction, true, 1f);
						if (tentacle.Timer <= 0f)
						{
							Impact(world, view, tentacle.Direction, playerEntity, playerPos);
							view.HideTelegraph();
							tentacle.Phase = BossTentaclePhase.Down;
							tentacle.Timer = view.DownTime;
						}
						break;

					case BossTentaclePhase.Down:
						tentacle.Timer -= dt;
						view.SetPose(BossTentaclePhase.Down,
							view.DownTime > 0f ? 1f - Mathf.Clamp01(tentacle.Timer / view.DownTime) : 1f, tentacle.Direction, dt);
						if (tentacle.Timer <= 0f)
						{
							tentacle.Phase = BossTentaclePhase.Retract;
							tentacle.Timer = view.RetractTime;
						}
						break;

					case BossTentaclePhase.Retract:
						tentacle.Timer -= dt;
						view.SetPose(BossTentaclePhase.Retract, 1f - Mathf.Clamp01(tentacle.Timer / view.RetractTime),
							tentacle.Direction, dt);
						if (tentacle.Timer <= 0f)
						{
							tentacle.Phase = BossTentaclePhase.Idle;
							tentacle.Cooldown = view.NextCooldown();
						}
						break;
				}
			}
		}

		// The slam lands: the player inside the strip (root → reach, ± half width) takes the hit; effects along the line.
		private static void Impact(EcsWorld world, BossTentacle view, Vector3 direction, int playerEntity, Vector3 playerPos)
		{
			Vector3 origin = view.FloorBase;
			Vector3 rel = playerPos - origin;
			rel.y = 0f;
			float along = Vector3.Dot(rel, direction);
			float lateral = (rel - direction * along).magnitude;
			if (along >= 0f && along <= view.Reach + PlayerRadius && lateral <= view.Width * 0.5f + PlayerRadius &&
			    view.Damage > 0f)
			{
				ref var damage = ref world.CreateSimpleEntity<RequestDamageComponent>();
				damage.Target = world.PackEntity(playerEntity);
				damage.Damage = view.Damage;
				damage.HasSource = true;
				damage.SourcePosition = origin + direction * Mathf.Max(0f, along);
			}

			if (!string.IsNullOrEmpty(view.ImpactEffectId))
				Effect(world, view.ImpactEffectId, origin + direction * (view.Reach * 0.9f));
			if (!string.IsNullOrEmpty(view.TrailEffectId))
				for (int i = 0; i < TrailEffects; i++)
					Effect(world, view.TrailEffectId, origin + direction * (view.Reach * (0.3f + 0.2f * i)));
		}

		private static void Effect(EcsWorld world, string id, Vector3 position)
		{
			ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
			fx.EffectId = id;
			fx.Position = position + Vector3.up * 0.1f;
		}

		private static LevelZone FindZone(MissionComponent mission, string id)
		{
			if (string.IsNullOrEmpty(id) || mission.Zones == null)
				return null;
			foreach (var zone in mission.Zones)
				if (zone != null && zone.Id == id)
					return zone;
			return null;
		}

		private static float FlatDistance(Vector3 a, Vector3 b)
		{
			a.y = b.y = 0f;
			return Vector3.Distance(a, b);
		}
	}
}
