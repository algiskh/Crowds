using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Drives the player's <see cref="PlayerAnimator"/> from ECS state (read-only: it changes no gameplay data).
	/// Runs after PlayerMovementSystem, so this frame's input, shots (WeaponFireSystem), reload state,
	/// grenade throw (GrenadeThrowSystem) and damage (DamageSystem) are all already applied.
	///
	///   movement  PlayerInputComponent.Move (world) → player-local → MoveX/MoveY + MoveSpeed
	///             pushed by a crowd against or without input → walks where it is really being moved (Pushed)
	///   weapon    WeaponComponent.GunConfig.AnimationSet → WeaponSet (Rifle/Pistol)
	///   firing    WeaponComponent.IsFiring → IsFiring;  ShotCounter changed → Fire trigger
	///   reload    ReloadingComponent.ReloadTime > 0 → IsReloading (+ ReloadSpeed from GunConfig.ReloadTime);
	///             single-load guns (shotgun) → SetShellReload: procedural left-hand shell loading + pump, no clip
	///   melee     PlayerInputComponent.IsMeleeing (one frame) → Melee trigger
	///   grenade   GrenadeStateComponent.IsCharging → IsChargingThrow;  ThrowCounter changed → Throw trigger
	///   hit       player health went down (and still alive) → Hit trigger
	///   death     health ≤ 0 or the fail sequence started → IsDead (keeps playing through the pause)
	///   pause     PauseStateComponent.IsPaused → Animator.speed 0
	/// No player model / no PlayerAnimator assigned → the system does nothing.
	/// </summary>
	public sealed class PlayerAnimationSystem : IEcsRunSystem
	{
		private bool _initialized;
		private int _lastShotCounter;
		private int _lastThrowCounter;
		private int _lastHitCounter;
		private float _hitCooldown;

		// Walking under a crowd's push: speed (m/s) at which it starts and stops, smoothing and teleport guard.
		private const float PushStart = 0.45f, PushStop = 0.2f;
		private const float PushSmoothing = 0.12f;
		private const float MaxPushSpeed = 12f;
		private const float CarryStride = 0.6f; // length of the steps with a load in the hands (world.IsCarrying)
		private Vector3 _lastPosition, _push;
		private bool _pushed;

		// Min interval between hit flinches (a crowd lands many hits in a row).
		private const float HitReactionInterval = 0.5f;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			var view = player.Value.BodyAnimator;
			if (view == null)
				return;

			int playerEntity = player.Value.Entity;
			var healthPool = world.GetPool<HealthComponent>();
			float health = healthPool.Has(playerEntity) ? healthPool.Get(playerEntity).CurrentHealth : 1f;
			int hitCounter = healthPool.Has(playerEntity) ? healthPool.Get(playerEntity).HitCounter : 0;
			ref var weapon = ref world.GetAsSingleton<WeaponComponent>();
			world.TryGetAsSingleton<GrenadeStateComponent>(out var grenade);

			if (!_initialized)
			{
				_initialized = true;
				_lastShotCounter = weapon.ShotCounter;
				_lastThrowCounter = grenade.ThrowCounter;
				_lastHitCounter = hitCounter;
				_lastPosition = player.Value.transform.position;
			}

			// --- Death: plays even while the game is paused by the fail sequence ---
			bool failing = world.TryGetAsSingleton<FailSequenceComponent>(out var fail)
			               && fail.Phase != FailSequencePhase.Inactive;
			if (health <= 0f || failing)
			{
				view.SetPaused(false);
				view.SetDead(true);
				return;
			}

			// --- Pause (flag, not timeScale) ---
			bool paused = world.GetAsSingleton<PauseStateComponent>().IsPaused;
			view.SetPaused(paused);
			if (paused)
			{
				_lastPosition = player.Value.transform.position;
				return;
			}

			// --- Locomotion: world move → player-local (the player faces the cursor, so it strafes) ---
			var input = world.GetAsSingleton<PlayerInputComponent>();
			Vector3 move = input.Move;
			Vector3 local = player.Value.transform.InverseTransformDirection(move);
			var localMove = Vector2.ClampMagnitude(new Vector2(local.x, local.z), 1f);

			float speed = 0f;
			if (move.sqrMagnitude > 0.01f)
			{
				var movePool = world.GetPool<MoveComponent>();
				var modifierPool = world.GetPool<ModifierOwnerComponent>();
				float baseSpeed = movePool.Has(playerEntity) ? movePool.Get(playerEntity).Speed : 0f;
				float speedMod = modifierPool.Has(playerEntity) ? modifierPool.Get(playerEntity).GetModifier<SpeedModifier>() : 1f;
				speed = baseSpeed * speedMod * world.GetPerk(PerkStat.MoveSpeed);
			}
			if (Pushed(world, player.Value, move.normalized * speed, out var walk))
			{
				// Short steps at a low speed: the blend's stride shrinks with its length, the playback makes up the rest.
				float length = Mathf.Clamp(walk.magnitude / 3f, 0.4f, 1f);
				Vector3 side = player.Value.transform.InverseTransformDirection(walk.normalized);
				localMove = new Vector2(side.x, side.z).normalized * length;
				speed = walk.magnitude / length;
			}
			else if (world.IsCarrying() && speed > 0f)
			{
				// A heavy load: the same short steps, not a run in slow motion.
				localMove *= CarryStride;
				speed /= CarryStride;
			}
			view.SetLocomotion(localMove, speed);

			view.SetCrouched(world.TryGetAsSingleton<CrouchComponent>(out var crouch) && crouch.Down);

			// --- Weapon set / firing ---
			view.SetUnarmed(world.IsUnarmed(), speed > 0f ? 1f : 0f, armedLegs: world.IsCarrying()); // the intro starts with empty hands
			view.SetWeapon(weapon.GunConfig);

			view.SetFiring(weapon.IsFiring);
			if (weapon.ShotCounter != _lastShotCounter)
			{
				_lastShotCounter = weapon.ShotCounter;
				view.TriggerFire();
			}

			// --- Reload ---
			bool hasReload = world.TryGetAsSingleton<ReloadingComponent>(out var reload);
			bool reloading = hasReload && reload.ReloadTime > 0f;
			var gun = weapon.GunConfig;
			if (view.UsesProceduralReload(gun))
			{
				// Shotgun: no reload clip, the left hand loads shell by shell (IK) and pumps at the end. Between two
				// shells ReloadTime is 0 for a frame while the next RequestReloadComponent waits — still loading.
				bool queued = world.Filter<RequestReloadComponent>().End().GetEntitiesCount() > 0;
				bool shell = reloading || (queued && hasReload && reload.ShutteringTime <= 0f);
				float shellProgress = reloading && gun.ReloadTime > 0.01f ? 1f - reload.ReloadTime / gun.ReloadTime : 0f;
				float pump = hasReload && reload.ShutteringTime > 0f && gun.ShutterTime > 0.01f
					? 1f - reload.ShutteringTime / gun.ShutterTime
					: -1f;
				view.SetReloading(false, 0f);
				view.SetShellReload(shell, shellProgress, pump);
			}
			else
			{
				view.SetShellReload(false, 0f, -1f);
				view.SetReloading(reloading, gun != null ? gun.ReloadTime : 0f);
			}

			// --- Melee ---
			if (input.IsMeleeing)
			{
				var meleeModifiers = world.GetPool<ModifierOwnerComponent>();
				view.TriggerMelee(meleeModifiers.Has(playerEntity) ? meleeModifiers.Get(playerEntity).GetMeleeAttackSpeed() : 1f);
			}

			// --- Grenade ---
			view.SetChargingThrow(grenade.IsCharging && grenade.Count > 0);
			if (grenade.ThrowCounter != _lastThrowCounter)
			{
				_lastThrowCounter = grenade.ThrowCounter;
				view.TriggerThrow();
			}

			// --- Hit reaction ---
			if (_hitCooldown > 0f)
				_hitCooldown -= Time.deltaTime;
			// Direct hits only: DoT ticks (poison) lower the health but don't count as hits.
			if (hitCounter != _lastHitCounter && _hitCooldown <= 0f)
			{
				view.TriggerHit();
				_hitCooldown = HitReactionInterval;
			}
			_lastHitCounter = hitCounter;
		}

		/// <summary>
		/// The crowd (NavMeshAgent avoidance) moves the player more than the input does: standing, or losing ground while
		/// walking into it. Then the legs follow the real movement instead of the stick. Not on ice: there one slides.
		/// </summary>
		private bool Pushed(EcsWorld world, Player player, Vector3 own, out Vector3 velocity)
		{
			var position = player.transform.position;
			var step = position - _lastPosition;
			_lastPosition = position;
			step.y = 0f;
			float dt = Time.deltaTime;
			velocity = default;
			if (dt <= 0f || step.magnitude > MaxPushSpeed * dt || world.GetPool<InertiaComponent>().Has(player.Entity))
			{
				_push = Vector3.zero;
				_pushed = false;
				return false;
			}
			own.y = 0f;
			_push = Vector3.Lerp(_push, step / dt - own, 1f - Mathf.Exp(-dt / PushSmoothing));
			velocity = own + _push;
			bool against = own.sqrMagnitude < 0.01f || Vector3.Dot(velocity, own) < 0f;
			_pushed = against && velocity.magnitude > (_pushed ? PushStop : PushStart);
			return _pushed;
		}
	}
}
