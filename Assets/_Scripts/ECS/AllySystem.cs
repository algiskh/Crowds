using System.Collections.Generic;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Allied soldiers (<see cref="AllySoldier"/>, placed on a level under an <see cref="AllySquad"/>):
	///  • Waiting   — idle on the spot until the squad joins (player close, or <see cref="Join"/>).
	///  • Following — formation slot behind the player (FormationTable.Wedge, like mob squads, but on the navmesh). The
	///    formation looks where the player last moved, not where they aim: otherwise it would swing with the cursor.
	///  • Dead      — one of two deaths; the body stays, but it's no longer an obstacle, a target or a health owner.
	/// No mobs around → gun lowered. Otherwise it fights like the player (faces the target and strafes): player-team
	/// bullets, magazine + reload from its GunConfig, infinite reserve.
	/// Mobs chase the nearest of the player and the allies (<see cref="ZombieTargetComponent.Always"/>), hit them by
	/// contact (here) or with melee strikes (MeleeSpawnSystem, via HealthComponent.TargetType.Player); enemy bullets too.
	/// Registered between CollisionSystem (mob cooldowns) and DamageSystem. See Docs/AllySoldierFeature.md.
	/// </summary>
	public sealed class AllySystem : IEcsInitSystem, IEcsRunSystem
	{
		private const float SlotSpacing = 1.9f;
		private const int MaxSlots = 7;              // leader + followers: the wedge table's size
		private const float StartMoveDistance = 1.1f, StopMoveDistance = 0.35f;
		private const float HeadingTurnSpeed = 90f;  // deg/s: a sharp turn of the player doesn't swing the slots at once
		private const float CatchUpDistance = 2.5f;  // up to here the soldier regroups no faster than the player runs
		private const float CatchUpGain = 1f;        // extra m/s per metre beyond it
		private const float MinRunSpeed = 3f;        // slower the run clip plays in slow motion
		private const float CombatTurnSpeed = 600f, CalmTurnSpeed = 360f;
		private const float RetargetInterval = 0.2f;
		private const float FireAngle = 8f;
		private const float RaiseDelay = 0.25f;      // gun up before the first shot
		private const float SightHeight = 1.2f;
		private const float PointBlank = 1.3f;       // a closer mob stands beside the barrel: the shot starts at the chest
		private const float ContactSlack = 0.2f;
		private const float BodyRadius = 0.4f;
		private const float HitReactionInterval = 0.6f;

		private readonly EcsCustomInject<SfxPlayer> _sfx = default;
		private readonly EcsCustomInject<SoundHolder> _sounds = default;

		private readonly List<AllySquad> _squads = new();
		private Vector3[] _offsets;
		private bool _frozen;
		private Vector3 _heading = Vector3.forward; // where the formation looks
		private Vector3 _lastPlayerPos;
		private float _playerSpeed;

		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var soldiers = Object.FindObjectsByType<AllySoldier>(FindObjectsSortMode.InstanceID);
			if (soldiers.Length == 0)
				return;

			_offsets = FormationTable.ComputeOffsets(FormationType.Wedge, MaxSlots, SlotSpacing, SlotSpacing);
			var player = world.GetAsSingleton<PlayerComponent>().Value.transform;
			_heading = Flat(player.forward, Vector3.forward);
			_lastPlayerPos = player.position;

			int mobOnlyArea = NavMesh.GetAreaFromName("MobOnly");
			foreach (var view in soldiers)
			{
				var squad = view.GetComponentInParent<AllySquad>();
				if (squad != null && !_squads.Contains(squad))
					_squads.Add(squad);

				var agent = view.Agent;
				if (NavMesh.SamplePosition(view.transform.position, out var hit, 3f, NavMesh.AllAreas))
					view.transform.position = hit.position;
				agent.enabled = true;
				agent.updateRotation = false;
				if (mobOnlyArea >= 0)
					agent.areaMask &= ~(1 << mobOnlyArea);
				view.Setup();
				if (view.Indicator != null)
				{
					view.Indicator.Setup(view.MaxHealth);
					ref var looker = ref world.CreateSimpleEntity<LookerAtCamera>();
					looker.Transform = view.Indicator.transform;
					looker.FlatBillboard = true;
				}

				int entity = world.NewEntity();
				ref var ally = ref world.GetPool<AllyComponent>().Add(entity);
				ally.View = view;
				ally.Squad = squad;
				ally.State = squad != null ? AllyState.Waiting : AllyState.Following;
				ally.Magazine = view.Gun.MagazineCapacity;
				ally.HomeRotation = view.transform.rotation;

				ref var health = ref world.GetPool<HealthComponent>().Add(entity);
				health.MaxHealth = view.MaxHealth;
				health.CurrentHealth = view.MaxHealth;
				health.TargetType = TargetType.Player; // mob melee strikes hit it like the player
				// Position for MeleeSpawnSystem's radius test; no ModifierOwnerComponent → MoveSystem leaves it to the agent.
				ref var move = ref world.GetPool<MoveComponent>().Add(entity);
				move.Transform = view.transform;

				ref var target = ref world.GetPool<ZombieTargetComponent>().Add(entity);
				target.Value = view.transform;
				target.Always = true;
				// A living friendly NPC: the fail window opens over a live world, so the fight goes on (FailSequenceSystem).
				world.GetPool<FriendlyNpcComponent>().Add(entity);
			}
		}

		/// <summary>The waiting allies of <paramref name="squad"/> (null = all) fall in behind the player. Cutscene hook.</summary>
		public static void Join(EcsWorld world, AllySquad squad = null)
		{
			var pool = world.GetPool<AllyComponent>();
			bool any = false;
			foreach (var entity in world.Filter<AllyComponent>().End())
			{
				ref var ally = ref pool.Get(entity);
				if (ally.State != AllyState.Waiting || (squad != null && ally.Squad != squad))
					continue;
				ally.State = AllyState.Following;
				any = true;
			}
			if (any && squad != null && !string.IsNullOrEmpty(squad.JoinMessage))
			{
				ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
				log.Message = squad.JoinMessage;
			}
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var filter = world.Filter<AllyComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return;
			var pool = world.GetPool<AllyComponent>();

			bool paused = world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused;
			if (paused != _frozen)
			{
				_frozen = paused;
				// The last ally's fall isn't cut short by the full stop under the fail window.
				bool failing = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
				foreach (var entity in filter)
				{
					ref var ally = ref pool.Get(entity);
					if (!paused || !failing || ally.State != AllyState.Dead)
						SetFrozen(ally.View, paused);
				}
			}
			if (paused || !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;

			float dt = Time.deltaTime;
			Vector3 playerPos = player.Value.transform.position;
			TrackPlayer(playerPos, dt);
			CheckJoin(world, filter, pool, playerPos);
			EnemyBulletsVsAllies(world, filter, pool);

			var healthPool = world.GetPool<HealthComponent>();
			bool playerDead = world.TryGetAsSingleton<FailSequenceComponent>(out var death) && death.Phase != FailSequencePhase.Inactive;
			int slot = 0;
			foreach (var entity in filter)
			{
				ref var ally = ref pool.Get(entity);
				if (ally.State == AllyState.Dead || ally.View == null)
					continue;
				if (ally.View.Indicator != null)
					ally.View.Indicator.Set(ally.State == AllyState.Following && !playerDead, healthPool.Get(entity).CurrentHealth);
				if (healthPool.Get(entity).CurrentHealth <= 0f)
				{
					Die(world, entity, ref ally);
					continue;
				}

				if (ally.Invulnerability > 0f)
					ally.Invulnerability -= dt;
				ScanMobs(world, entity, ref ally, playerPos, dt);
				PickTarget(world, entity, filter, pool, ref ally, dt);
				if (ally.State == AllyState.Following)
					Follow(ref ally, playerPos, ++slot);
				Face(world, ref ally, player.Value.transform, dt);
				Shoot(world, ref ally, dt);
				Animate(ref ally, healthPool.Get(entity).HitCounter, dt);
			}
		}

		// ------------------------------------------------------------------ squad

		private void TrackPlayer(Vector3 playerPos, float dt)
		{
			Vector3 step = playerPos - _lastPlayerPos;
			step.y = 0f;
			_lastPlayerPos = playerPos;
			if (dt <= 0f)
				return;
			float speed = step.magnitude / dt;
			_playerSpeed = Mathf.Lerp(_playerSpeed, Mathf.Min(speed, 10f), 1f - Mathf.Exp(-4f * dt));
			if (speed > 0.5f)
				_heading = Quaternion.RotateTowards(Quaternion.LookRotation(_heading), Quaternion.LookRotation(step),
					HeadingTurnSpeed * dt) * Vector3.forward;
		}

		private void CheckJoin(EcsWorld world, EcsFilter filter, EcsPool<AllyComponent> pool, Vector3 playerPos)
		{
			foreach (var squad in _squads)
			{
				if (squad == null || !squad.JoinOnApproach)
					continue;
				bool near = false;
				foreach (var entity in filter)
				{
					ref var ally = ref pool.Get(entity);
					near |= ally.Squad == squad && ally.State == AllyState.Waiting &&
					        FlatSqr(ally.View.transform.position, playerPos) <= squad.JoinRadius * squad.JoinRadius;
				}
				if (near)
					Join(world, squad);
			}
		}

		private static void SetFrozen(AllySoldier view, bool frozen)
		{
			if (view == null)
				return;
			view.Body.SetPaused(frozen);
			var agent = view.Agent;
			if (!agent.enabled || !agent.isOnNavMesh)
				return;
			agent.isStopped = frozen;
			if (frozen)
				agent.velocity = Vector3.zero;
		}

		private static void Die(EcsWorld world, int entity, ref AllyComponent ally)
		{
			ally.State = AllyState.Dead;
			if (ally.View.Indicator != null)
				ally.View.Indicator.Set(false, 0f);
			ally.View.Agent.enabled = false; // the body no longer pushes anyone
			ally.View.Die(Random.Range(0, AllySoldier.DeathVariants));
			world.GetPool<ZombieTargetComponent>().Del(entity);
			world.GetPool<FriendlyNpcComponent>().Del(entity);
			world.GetPool<MoveComponent>().Del(entity);
			world.GetPool<HealthComponent>().Del(entity);
			Blood(world, ally.View.transform.position, -ally.View.transform.forward);
		}

		// ------------------------------------------------------------------ mobs around

		// Combat alert and contact damage (the same numbers and cooldown mobs use against the player, CollisionSystem).
		private static void ScanMobs(EcsWorld world, int entity, ref AllyComponent ally, Vector3 playerPos, float dt)
		{
			if (ally.AlertTimer > 0f)
				ally.AlertTimer -= dt;

			var mobPool = world.GetPool<MobComponent>();
			var meleePool = world.GetPool<MeleeAttackerComponent>();
			var rangedPool = world.GetPool<RangedAttackerComponent>();
			var tickPool = world.GetPool<TickComponent>();
			Vector3 pos = ally.View.transform.position;
			float alertSqr = ally.View.AlertRange * ally.View.AlertRange;

			foreach (var mobEntity in world.Filter<MobComponent>().End())
			{
				ref var mob = ref mobPool.Get(mobEntity);
				if (mob.Value == null || mob.Config == null || !mob.Value.gameObject.activeInHierarchy)
					continue;
				Vector3 mobPos = mob.Value.transform.position;
				float sqr = FlatSqr(mobPos, pos);
				if (sqr <= alertSqr || FlatSqr(mobPos, playerPos) <= alertSqr)
				{
					if (ally.AlertTimer <= 0f)
						ally.RaiseTimer = RaiseDelay;
					ally.AlertTimer = ally.View.CalmDelay;
				}

				float reach = mob.Config.HitRadius + ContactSlack;
				if (sqr > reach * reach || mob.Cooldown > 0f || meleePool.Has(mobEntity) || rangedPool.Has(mobEntity) ||
				    tickPool.Has(mobEntity))
					continue;
				mob.Cooldown = mob.Config.HitCooldown;
				Hurt(world, entity, ref ally, mob.Config.Damage, pos - mobPos);
			}
		}

		private static void Hurt(EcsWorld world, int entity, ref AllyComponent ally, float damage, Vector3 direction)
		{
			if (ally.Invulnerability > 0f)
				return;
			ally.Invulnerability = ally.View.HitInvulnerability;
			ref var request = ref world.CreateSimpleEntity<RequestDamageComponent>();
			request.Target = world.PackEntity(entity);
			request.Damage = damage;
			Blood(world, ally.View.transform.position, direction);
		}

		private static void Blood(EcsWorld world, Vector3 position, Vector3 direction)
		{
			ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
			fx.EffectId = "blood";
			fx.Position = position + Vector3.up * SightHeight;
			ref var decal = ref world.CreateSimpleEntity<RequestDecalComponent>();
			decal.Position = position;
			decal.Id = "Blood";
			decal.Direction = Flat(direction, Vector3.forward);
			decal.AlignToDirection = false;
			decal.Scale = 1f;
		}

		// Enemy bullets know only the player (BulletOverlapSystem): the same swept test against the soldiers.
		private static void EnemyBulletsVsAllies(EcsWorld world, EcsFilter allies, EcsPool<AllyComponent> pool)
		{
			var bulletPool = world.GetPool<BulletComponent>();
			var movePool = world.GetPool<MoveComponent>();
			var disposePool = world.GetPool<DisposableComponent>();
			float dt = world.GameDeltaTime();
			foreach (var bulletEntity in world.Filter<BulletComponent>().Inc<MoveComponent>().Inc<DisposableComponent>().End())
			{
				ref var bullet = ref bulletPool.Get(bulletEntity);
				if (bullet.Team != BulletTeam.Enemy || disposePool.Get(bulletEntity).IsDisposed)
					continue;
				ref var move = ref movePool.Get(bulletEntity);
				if (move.Transform == null)
					continue;
				Vector3 step = move.Direction * (move.Speed * dt);
				step.y = 0f;
				Vector3 from = move.Transform.position - step;
				foreach (var entity in allies)
				{
					ref var ally = ref pool.Get(entity);
					if (ally.State == AllyState.Dead)
						continue;
					Vector3 d = ally.View.transform.position - from;
					d.y = 0f;
					float t = step.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(d, step) / step.sqrMagnitude) : 0f;
					float reach = bullet.Radius + BodyRadius;
					if ((d - step * t).sqrMagnitude > reach * reach)
						continue;
					Hurt(world, entity, ref ally, bullet.Damage, move.Direction);
					disposePool.Get(bulletEntity).IsDisposed = true;
					break;
				}
			}
		}

		// ------------------------------------------------------------------ movement

		private void Follow(ref AllyComponent ally, Vector3 playerPos, int slot)
		{
			var agent = ally.View.Agent;
			if (!agent.enabled || !agent.isOnNavMesh)
				return;
			Vector3 want = playerPos + Quaternion.LookRotation(_heading) * _offsets[Mathf.Min(slot, _offsets.Length - 1)];
			want = NavMesh.SamplePosition(want, out var hit, 2f, agent.areaMask) ? hit.position : playerPos;

			float distance = Mathf.Sqrt(FlatSqr(want, ally.View.transform.position));
			// Easier to stay in the formation than to get into it (no shuffling on the spot).
			ally.Moving = distance > (ally.Moving ? StopMoveDistance : StartMoveDistance);
			if (!ally.Moving)
			{
				if (agent.hasPath)
					agent.ResetPath();
				return;
			}
			agent.speed = Mathf.Clamp(_playerSpeed + Mathf.Max(0f, distance - CatchUpDistance) * CatchUpGain, MinRunSpeed, ally.View.MaxSpeed);
			if (!agent.pathPending && (!agent.hasPath || (agent.destination - want).sqrMagnitude > 0.04f))
				agent.SetDestination(want);
		}

		private static void Face(EcsWorld world, ref AllyComponent ally, Transform player, float dt)
		{
			var t = ally.View.transform;
			bool combat = ally.AlertTimer > 0f;
			Vector3 look;
			if (combat && TryGetTarget(world, ref ally, out var mob))
				look = Flat(mob.transform.position - t.position, t.forward);
			else if (ally.View.Agent.velocity.sqrMagnitude > 0.2f)
				look = Flat(ally.View.Agent.velocity, t.forward);
			else if (ally.State == AllyState.Waiting)
				look = ally.HomeRotation * Vector3.forward;
			else
				look = combat ? Flat(player.forward, t.forward) : t.forward;
			t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(look),
				(combat ? CombatTurnSpeed : CalmTurnSpeed) * dt);
		}

		private static void Animate(ref AllyComponent ally, int hitCounter, float dt)
		{
			var view = ally.View;
			view.SetPose(view.Agent.enabled ? view.Agent.velocity : Vector3.zero, ally.AlertTimer > 0f, ally.ReloadTimer > 0f);
			ally.HitReaction -= dt;
			if (hitCounter != ally.LastHitCounter && ally.HitReaction <= 0f)
			{
				view.Body.TriggerHit();
				ally.HitReaction = HitReactionInterval;
			}
			ally.LastHitCounter = hitCounter;
		}

		// ------------------------------------------------------------------ shooting

		private static bool TryGetTarget(EcsWorld world, ref AllyComponent ally, out Mob mob)
		{
			mob = null;
			if (!ally.HasTarget || !ally.Target.Unpack(world, out int entity) || !world.GetPool<MobComponent>().Has(entity))
				return false;
			mob = world.GetPool<MobComponent>().Get(entity).Value;
			return mob != null && mob.gameObject.activeInHierarchy;
		}

		// Nearest visible mob in range; one another soldier already shoots at counts as farther (they spread the fire).
		private static void PickTarget(EcsWorld world, int self, EcsFilter allies, EcsPool<AllyComponent> pool,
			ref AllyComponent ally, float dt)
		{
			ally.RetargetTimer -= dt;
			bool valid = TryGetTarget(world, ref ally, out _);
			if (!valid && ally.HasTarget)
			{
				ally.HasTarget = false;
				ally.RetargetTimer = 0f; // it just died: look for the next one now
			}
			if (ally.RetargetTimer > 0f)
				return;
			ally.RetargetTimer = RetargetInterval;

			var mobPool = world.GetPool<MobComponent>();
			var healthPool = world.GetPool<HealthComponent>();
			var tickPool = world.GetPool<TickComponent>();
			Vector3 pos = ally.View.transform.position;
			float best = ally.View.FireRange;
			int bestEntity = -1;
			foreach (var entity in world.Filter<MobComponent>().Inc<HealthComponent>().End())
			{
				var mob = mobPool.Get(entity).Value;
				if (mob == null || !mob.gameObject.activeInHierarchy || healthPool.Get(entity).CurrentHealth <= 0f)
					continue;
				if (tickPool.Has(entity) && tickPool.Get(entity).State is TickState.Latched or TickState.Perched)
					continue;
				Vector3 mobPos = mob.transform.position;
				float score = Mathf.Sqrt(FlatSqr(mobPos, pos));
				if (score >= ally.View.FireRange)
					continue;
				if (ally.HasTarget && ally.Target.Unpack(world, out int current) && current == entity)
					score *= 0.8f;
				else if (score < best && IsTakenByOther(world, self, entity, allies, pool))
					score = Mathf.Min(score * 1.5f, ally.View.FireRange - 0.01f);
				if (score >= best || IsBlocked(pos, mobPos))
					continue;
				best = score;
				bestEntity = entity;
			}
			ally.HasTarget = bestEntity >= 0;
			if (ally.HasTarget)
				ally.Target = world.PackEntity(bestEntity);
		}

		private static bool IsTakenByOther(EcsWorld world, int self, int mobEntity, EcsFilter allies, EcsPool<AllyComponent> pool)
		{
			foreach (var entity in allies)
			{
				if (entity == self)
					continue;
				ref var other = ref pool.Get(entity);
				if (other.State != AllyState.Dead && other.HasTarget && other.Target.Unpack(world, out int taken) && taken == mobEntity)
					return true;
			}
			return false;
		}

		private static bool IsBlocked(Vector3 from, Vector3 to)
		{
			from.y += SightHeight;
			to.y = from.y;
			var blockers = BulletBlocker.Active;
			for (int i = 0; i < blockers.Count; i++)
				if (blockers[i] != null && blockers[i].Intersects(from, to, out _))
					return true;
			return false;
		}

		private void Shoot(EcsWorld world, ref AllyComponent ally, float dt)
		{
			var gun = ally.View.Gun;
			ally.FireCooldown -= dt;
			if (ally.RaiseTimer > 0f)
				ally.RaiseTimer -= dt;
			if (ally.ReloadTimer > 0f)
			{
				ally.ReloadTimer -= dt;
				if (ally.ReloadTimer <= 0f)
					ally.Magazine = gun.MagazineCapacity;
				return;
			}
			if (ally.Magazine <= 0)
			{
				ally.ReloadTimer = gun.ReloadTime;
				PlaySound(string.IsNullOrEmpty(gun.ReloadSoundId) ? "Reload" : gun.ReloadSoundId, ally.View.transform.position);
				return;
			}
			if (ally.AlertTimer <= 0f || ally.RaiseTimer > 0f || ally.FireCooldown > 0f || !TryGetTarget(world, ref ally, out var mob))
				return;

			var t = ally.View.transform;
			Vector3 toMob = mob.transform.position - t.position;
			toMob.y = 0f;
			if (Vector3.Angle(t.forward, toMob) > FireAngle)
				return;

			var model = ally.View.Body.CurrentGunModel;
			var muzzle = model != null ? model.Muzzle : null;
			Vector3 origin = muzzle != null ? muzzle.position : t.position + Vector3.up * SightHeight;
			if (toMob.magnitude < PointBlank)
				origin = new Vector3(t.position.x, origin.y, t.position.z) + t.forward * 0.3f;

			ref var shot = ref world.CreateSimpleEntity<RequestSpawnBulletComponent>();
			shot.Position = origin;
			shot.Direction = Flat(mob.transform.position - origin, t.forward);
			shot.GunConfig = gun;
			shot.Team = BulletTeam.Player;
			// A low target (small blob): pitched down through it, like WeaponFireSystem.AimAtLowTarget.
			if (mob.Collider != null && mob.Collider.bounds.max.y < origin.y - 0.05f)
			{
				shot.Direction = (mob.Collider.bounds.center - origin).normalized;
				shot.HitsFloor = true;
				shot.FloorY = t.position.y;
			}

			ally.FireCooldown = gun.FireCoolDown;
			ally.Magazine--;
			ally.View.Body.TriggerFire();
			PlaySound(gun.FireSoundId, origin);
			if (muzzle != null && !string.IsNullOrEmpty(model.MuzzleEffectId))
			{
				ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
				fx.EffectId = model.MuzzleEffectId;
				fx.Position = muzzle.position;
				fx.Parent = muzzle;
				fx.Rotation = t.eulerAngles.y;
			}
		}

		private void PlaySound(string id, Vector3 position)
		{
			if (_sounds.Value == null || _sfx.Value == null || string.IsNullOrEmpty(id))
				return;
			var clip = _sounds.Value.GetClip(id);
			if (clip != null)
				_sfx.Value.Play(id, clip, position);
		}

		// ------------------------------------------------------------------ helpers

		private static float FlatSqr(Vector3 a, Vector3 b)
		{
			float x = a.x - b.x, z = a.z - b.z;
			return x * x + z * z;
		}

		private static Vector3 Flat(Vector3 v, Vector3 fallback)
		{
			v.y = 0f;
			return v.sqrMagnitude > 0.0001f ? v.normalized : fallback;
		}
	}
}
