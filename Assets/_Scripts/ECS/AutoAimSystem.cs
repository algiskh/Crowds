using Game.Settings;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ECS
{
	/// <summary>
	/// Auto-aim for touch devices (Docs/AutoAimFeature.md). On when the player enables it (Settings ▸ Gameplay,
	/// <see cref="GameSettings.AutoAim"/>; default on for mobile) and <see cref="AutoAimSettings.Enabled"/>.
	/// Picks the best live mob — in range, on screen, not behind a <see cref="BulletBlocker"/>, scored by distance
	/// and how far the gun has to turn, sticky to the current target — turns a flat aim direction toward it and
	/// writes the matching point at the player's height into <see cref="VirtualAimCursorComponent"/>. Everything
	/// that aims (LookAtCursorSystem → muzzle → bullets, the crosshair, grenade throws) reads that cursor, so nothing
	/// else needs to know about auto-aim. Manual aim (mouse moved, aim stick pushed — a future on-screen stick bound
	/// to the same action included) takes over for <see cref="AutoAimSettings.ManualOverrideTime"/>.
	/// With the on-screen controls the lock is hard (<see cref="AutoAimSettings.LockOnTouch"/>): no manual aim at all, the
	/// right stick is a fire button. Crates and other breakables that bullets can hurt are picked when the player stands
	/// next to one and no enemy is close; bosses that are breakables (the tick nest) from the full range.
	/// Registered right before AimVisualizerSystem, which skips its own device input while <c>Engaged</c>.
	/// </summary>
	public sealed class AutoAimSystem : IEcsInitSystem, IEcsRunSystem
	{
		private readonly EcsCustomInject<PlayerConfig> _playerConfig = default;

		private EcsFilter _mobs, _breakables;
		private EcsPool<BreakableComponent> _breakablePool;
		private EcsPool<MobComponent> _mobPool;
		private EcsPool<TickComponent> _tickPool;
		private EcsPool<BossComponent> _bossPool;
		private EcsPool<HealthComponent> _healthPool;

		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			_mobs = world.Filter<MobComponent>().Inc<HealthComponent>().Exc<FeastComponent>().End();
			_breakables = world.Filter<BreakableComponent>().Inc<HealthComponent>().End();
			_breakablePool = world.GetPool<BreakableComponent>();
			_mobPool = world.GetPool<MobComponent>();
			_healthPool = world.GetPool<HealthComponent>();
			_tickPool = world.GetPool<TickComponent>();
			_bossPool = world.GetPool<BossComponent>();

			ref var state = ref world.CreateSimpleEntity<AutoAimComponent>();
			state.Direction = Vector3.forward;
			if (world.TryGetAsSingleton<PlayerComponent>(out var player) && player.Value != null)
				state.Direction = Flat(player.Value.transform.forward, Vector3.forward);
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			ref var state = ref world.GetAsSingleton<AutoAimComponent>();
			state.Engaged = false;

			var settings = _playerConfig.Value != null ? _playerConfig.Value.AutoAim : null;
			if (settings == null || !settings.Enabled || !GameSettings.AutoAim)
			{
				Release(ref state);
				return;
			}

			if (world.GetAsSingleton<PauseStateComponent>().IsPaused ||
			    (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive))
				return;

			if (!world.TryGetAsSingleton<PlayerComponent>(out var playerComponent) || playerComponent.Value == null ||
			    !world.TryGetAsSingleton<CameraComponent>(out var cameraComponent) || cameraComponent.Value == null)
				return;

			var player = playerComponent.Value.transform;
			var camera = cameraComponent.Value;
			Vector3 origin = player.position;
			float dt = Time.deltaTime;
			_overCover = world.TryGetOverCover(out float over) ? over : float.NegativeInfinity;

			// Manual aim wins for a while; the aim direction keeps following the player's real facing so auto-aim
			// resumes from there instead of snapping back.
			if (MobileInput.Enabled && settings.LockOnTouch)
				state.ManualOverride = 0f;
			else if (ManualAimThisFrame(world, settings))
				state.ManualOverride = settings.ManualOverrideTime;
			if (state.ManualOverride > 0f)
			{
				state.ManualOverride -= dt;
				state.Direction = Flat(player.forward, state.Direction);
				state.HasTarget = false;
				state.CanFire = false;
				state.Target = default;
				state.RetargetTimer = 0f;
				return;
			}

			// --- Target: validate the lock every frame, re-score the crowd on a timer.
			int target = -1;
			if (state.HasTarget && state.Target.Unpack(world, out int locked) &&
			    (_breakablePool.Has(locked)
				    ? IsBreakableValid(locked, origin, camera, settings, settings.KeepRangeFactor, out _)
				    : IsValid(locked, origin, camera, settings, settings.Range * settings.KeepRangeFactor, out _)))
				target = locked;

			state.RetargetTimer -= dt;
			if (target < 0 || state.RetargetTimer <= 0f)
			{
				state.RetargetTimer = settings.RetargetInterval;
				target = PickTarget(origin, camera, settings, state.Direction, target, out float mobDistance);
				int breakable = PickBreakable(origin, camera, settings, mobDistance);
				if (breakable >= 0)
					target = breakable;
			}

			state.HasTarget = target >= 0;
			state.CanFire = false;
			state.Target = state.HasTarget ? world.PackEntity(target) : default;

			// --- Desired direction and aim point distance.
			Vector3 desired = state.Direction;
			float aimDistance = settings.IdleAimDistance;
			if (state.HasTarget)
			{
				Vector3 toTarget = (_breakablePool.Has(target)
					? BreakablePoint(target, origin)
					: _mobPool.Get(target).Value.transform.position) - origin;
				toTarget.y = 0f;
				float distance = toTarget.magnitude;
				if (distance > 0.001f)
					desired = toTarget / distance;
				aimDistance = Mathf.Max(settings.MinAimDistance, distance);
				// Auto-fire: at enemies and bosses; crates cost ammo, so they wait for the fire button.
				state.CanFire = (!_breakablePool.Has(target) || IsBoss(target)) &&
				                Vector3.Angle(Flat(player.forward, desired), desired) <= settings.AutoFireAngle &&
				                distance <= Reach(world, settings);
			}
			else if (settings.FollowMoveWithoutTarget && world.TryGetAsSingleton<PlayerInputComponent>(out var input) &&
			         input.Move.sqrMagnitude > 0.01f)
			{
				desired = Flat(input.Move, desired);
			}

			state.Direction = Vector3.RotateTowards(state.Direction, desired, settings.TurnSpeed * Mathf.Deg2Rad * dt, 0f);
			state.Direction = Flat(state.Direction, desired);

			// --- Drive the shared virtual cursor: the ray through this screen point hits the player-height plane at the
			// aim point (LookAtCursorSystem / AimVisualizer / grenades all raycast that plane).
			Vector3 aimPoint = origin + state.Direction * aimDistance;
			Vector3 screen = camera.WorldToScreenPoint(aimPoint);
			if (screen.z <= 0f)
				return;

			ref var cursor = ref world.GetAsSingleton<VirtualAimCursorComponent>();
			cursor.ScreenPosition = new Vector2(screen.x, screen.y);
			state.Engaged = true;
		}

		private static float Reach(EcsWorld world, AutoAimSettings settings)
		{
			var gun = world.GetAsSingleton<WeaponComponent>().GunConfig;
			if (gun == null)
				return 0f;
			float reach = gun.BulletSpeed * gun.BulletLifeTime;
			return gun.ProjectilesNumber > 1 ? reach * settings.AutoFirePelletReach : reach;
		}

		private static void Release(ref AutoAimComponent state)
		{
			state.CanFire = false;
			state.HasTarget = false;
			state.Target = default;
			state.ManualOverride = 0f;
		}

		// Mouse moved past the dead zone, or the aim stick (gamepad / on-screen stick on the Look action) pushed.
		private static bool ManualAimThisFrame(EcsWorld world, AutoAimSettings settings)
		{
			// On-screen sticks: only a deflected aim stick counts. Holding it still (a tap-and-hold fires) keeps the
			// auto target, and the mouse is ignored (in the editor it drags the sticks).
			if (MobileInput.Enabled)
				return MobileInput.Aim.sqrMagnitude > settings.StickDeadZone * settings.StickDeadZone;

			var mouse = Mouse.current;
			if (mouse != null && mouse.delta.ReadValue().sqrMagnitude > settings.MouseDeadZone * settings.MouseDeadZone)
				return true;

			if (world.TryGetAsSingleton<AimInputComponent>(out var aimInput) && aimInput.AimAction != null)
			{
				var action = aimInput.AimAction.action;
				if (action != null && action.activeControl?.device is not Mouse && action.activeControl?.device is not Pointer)
				{
					var stick = action.ReadValue<Vector2>();
					if (stick.sqrMagnitude > settings.StickDeadZone * settings.StickDeadZone)
						return true;
				}
			}
			return false;
		}

		private int PickTarget(Vector3 origin, Camera camera, AutoAimSettings settings, Vector3 aimDirection, int current,
			out float bestDistance)
		{
			bestDistance = float.MaxValue;
			int best = -1;
			float bestScore = float.MaxValue;
			foreach (int entity in _mobs)
			{
				if (!IsInRange(entity, origin, settings.Range, out Vector3 toTarget, out float distance))
					continue;

				float angle = distance > 0.001f ? Vector3.Angle(aimDirection, toTarget / distance) : 0f;
				float score = distance * (1f + settings.AngleWeight * angle / 180f);
				if (entity == current)
					score *= settings.StickyFactor;
				if (score >= bestScore)
					continue;

				// The costly checks only for a would-be improvement.
				if (!IsValid(entity, origin, camera, settings, settings.Range, out _))
					continue;
				// Behind a crate or a dumpster: it would take the bullets, so anyone in the open goes first.
				if (BehindBreakable(origin, _mobPool.Get(entity).Value.transform.position))
				{
					score *= settings.CoveredFactor;
					if (score >= bestScore)
						continue;
				}
				best = entity;
				bestScore = score;
				bestDistance = distance;
			}
			return best;
		}

		// The nearest breakable next to the player, unless an enemy is closer than the threat distance.
		private int PickBreakable(Vector3 origin, Camera camera, AutoAimSettings settings, float mobDistance)
		{
			int best = -1;
			float bestDistance = float.MaxValue;
			foreach (int entity in _breakables)
			{
				if (!IsBreakableValid(entity, origin, camera, settings, 1f, out float distance) || distance >= bestDistance)
					continue;
				if (mobDistance < (IsBoss(entity) ? settings.BossThreatRange : settings.ThreatRange))
					continue;
				best = entity;
				bestDistance = distance;
			}
			return best;
		}

		private bool IsBoss(int entity) => _bossPool.Has(entity);

		private bool IsBreakableValid(int entity, Vector3 origin, Camera camera, AutoAimSettings settings, float rangeFactor,
			out float distance)
		{
			distance = 0f;
			if (!_healthPool.Has(entity) || _healthPool.Get(entity).CurrentHealth <= 0f)
				return false;
			ref var breakable = ref _breakablePool.Get(entity);
			var view = breakable.Value;
			if (view == null || view.IsBroken || view.Collider == null || !view.Collider.enabled || !view.gameObject.activeInHierarchy ||
			    breakable.Config == null || !breakable.Config.CanBeDamagedBy(BreakableDamageSources.Bullet))
				return false;
			Vector3 to = view.Collider.bounds.ClosestPoint(origin) - origin;
			to.y = 0f;
			distance = to.magnitude;
			if (distance > (IsBoss(entity) ? settings.Range : settings.BreakableRange) * rangeFactor)
				return false;
			Vector3 point = BreakablePoint(entity, origin);
			return OnScreen(point, camera, settings) && !(settings.RequireLineOfSight && Blocked(origin, point, SightHeight(origin, settings)));
		}

		// Where to shoot: between the nearest side and the middle (a long fence is hit in front of the player).
		private Vector3 BreakablePoint(int entity, Vector3 origin)
		{
			var view = _breakablePool.Get(entity).Value;
			var bounds = view.Collider.bounds;
			// Cargo in a truck bed: its side only, the middle is inside the truck (blocks the line of sight).
			Vector3 point = view.OnVehicle ? view.Collider.ClosestPoint(origin)
				: Vector3.Lerp(bounds.ClosestPoint(origin), bounds.center, 0.5f);
			point.y = origin.y;
			return point;
		}

		private bool BehindBreakable(Vector3 origin, Vector3 target)
		{
			Vector3 to = target - origin;
			to.y = 0f;
			float distance = to.magnitude;
			if (distance < 0.5f)
				return false;
			foreach (int entity in _breakables)
			{
				var view = _breakablePool.Get(entity).Value;
				if (view == null || view.IsBroken || view.Collider == null || !view.Collider.enabled)
					continue;
				var bounds = view.Collider.bounds;
				if (bounds.IntersectRay(new Ray(new Vector3(origin.x, bounds.center.y, origin.z), to), out float hit) && hit < distance)
					return true;
			}
			return false;
		}

		private static bool OnScreen(Vector3 position, Camera camera, AutoAimSettings settings)
		{
			Vector3 viewport = camera.WorldToViewportPoint(position);
			float margin = settings.ScreenMargin;
			return viewport.z > 0f && viewport.x >= margin && viewport.x <= 1f - margin &&
			       viewport.y >= margin && viewport.y <= 1f - margin;
		}

		private bool IsInRange(int entity, Vector3 origin, float range, out Vector3 toTarget, out float distance)
		{
			toTarget = default;
			distance = 0f;
			if (!_mobPool.Has(entity) || !_healthPool.Has(entity))
				return false;
			var mob = _mobPool.Get(entity).Value;
			if (mob == null || !mob.gameObject.activeInHierarchy || _healthPool.Get(entity).CurrentHealth <= 0f)
				return false;
			// Ticks (Docs/TickMobFeature.md): never the one on the player's back; one waiting on a wall only once it
			// winds up — otherwise auto-aim would clear every ambush by itself.
			if (_tickPool.Has(entity))
			{
				var state = _tickPool.Get(entity).State;
				if (state == TickState.Latched || state == TickState.Perched)
					return false;
			}
			toTarget = mob.transform.position - origin;
			toTarget.y = 0f;
			float sqr = toTarget.sqrMagnitude;
			if (sqr > range * range)
				return false;
			distance = Mathf.Sqrt(sqr);
			return true;
		}

		private bool IsValid(int entity, Vector3 origin, Camera camera, AutoAimSettings settings, float range, out float distance)
		{
			if (!IsInRange(entity, origin, range, out _, out distance))
				return false;

			Vector3 position = _mobPool.Get(entity).Value.transform.position;
			if (!OnScreen(position, camera, settings))
				return false;

			if (settings.RequireLineOfSight && Blocked(origin, position, SightHeight(origin, settings)))
				return false;
			return true;
		}

		// Behind a low cover he gets up to shoot: from over its edge.
		private float SightHeight(Vector3 origin, AutoAimSettings settings) =>
			_overCover > 0f ? Mathf.Max(settings.SightHeight, _overCover - origin.y) : settings.SightHeight;

		private float _overCover = float.NegativeInfinity; // world height

		private static bool Blocked(Vector3 from, Vector3 to, float height)
		{
			var blockers = BulletBlocker.Active;
			if (blockers.Count == 0)
				return false;
			from.y += height;
			to.y = from.y;
			for (int i = 0; i < blockers.Count; i++)
			{
				var blocker = blockers[i];
				if (blocker != null && blocker.Intersects(from, to, out _))
					return true;
			}
			return false;
		}

		private static Vector3 Flat(Vector3 direction, Vector3 fallback)
		{
			direction.y = 0f;
			return direction.sqrMagnitude > 0.0001f ? direction.normalized : fallback;
		}
	}
}
