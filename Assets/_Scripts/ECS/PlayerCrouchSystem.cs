using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// The player ducks behind a low cover by himself, no button on any device: he stands still at a <see cref="BulletBlocker"/> of a
	/// suitable height with somebody who shoots behind it. Moving, striking, aiming a grenade or a zombie nearby = on his feet. Firing
	/// lifts him over the cover (the shot waits for that), releasing the trigger or reloading brings him down. Auto-fire on touch keeps
	/// him up while there is a target, and lets him down for a moment after a hit.
	/// While he is down the bullets that come over his cover miss (BulletOverlapSystem) and the liquidators lose sight of him
	/// (LiquidatorSystem), so they flank and throw grenades. Without shooters near nothing changes. Between InputSystem and PlayerSystem:
	/// it holds the fire back. Settings: PlayerConfig.Crouch. See Docs/CrouchFeature.md.
	/// </summary>
	public sealed class PlayerCrouchSystem : IEcsInitSystem, IEcsRunSystem
	{
		private const float SearchInterval = 0.1f;
		private const float KneeHeight = 0.6f; // the line to the enemy that the cover has to cut
		private const float ReadyToFire = 0.3f; // CrouchComponent.Low

		private readonly EcsCustomInject<PlayerConfig> _config = default;

		private float _search, _still, _fired, _ducked;
		private int _hits;

		public void Init(IEcsSystems systems)
		{
			systems.GetWorld().CreateSimpleEntity<CrouchComponent>();
			_fired = _ducked = float.MaxValue;
		}

		public void Run(IEcsSystems systems)
		{
			var settings = _config.Value.Crouch;
			var world = systems.GetWorld();
			if (!settings.Enabled || world.GetAsSingleton<PauseStateComponent>().IsPaused ||
			    !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			ref var crouch = ref world.GetAsSingleton<CrouchComponent>();
			ref var input = ref world.GetAsSingleton<PlayerInputComponent>();
			float dt = Time.deltaTime;
			Vector3 position = player.Value.transform.position;
			var health = world.GetPool<HealthComponent>();
			bool alive = !health.Has(player.Value.Entity) || health.Get(player.Value.Entity).CurrentHealth > 0f;
			int hits = health.Has(player.Value.Entity) ? health.Get(player.Value.Entity).HitCounter : 0;

			bool still = input.Move.sqrMagnitude < 0.01f;
			_still = still ? _still + dt : 0f;
			_search -= dt;
			if (_search <= 0f || !still)
			{
				_search = SearchInterval;
				crouch.Cover = still && alive && !world.IsUnarmed() && !MeleeNear(world, position, settings.MeleeRange) ? FindCover(world, position, settings) : null;
			}

			ref var weapon = ref world.GetAsSingleton<WeaponComponent>();
			bool busy = input.IsMeleeing || input.MeleeCooldown > 0f || world.TryGetAsSingleton<GrenadeStateComponent>(out var grenade) && grenade.IsCharging;
			// A magazine being changed: nothing to rise for. Shells go in one by one and can be fired in between, but only by hand.
			bool loading = world.TryGetAsSingleton<ReloadingComponent>(out var reload) && (reload.ReloadTime > 0f || reload.ShutteringTime > 0f);
			bool canShoot = weapon.CurrentMagazineCount > 0 && (!loading || weapon.GunConfig.SingleLoad && !input.IsAutoFire);

			if (hits != _hits)
				_ducked = 0f;
			_hits = hits;
			_ducked += dt;
			bool wantsFire = input.IsFiring && canShoot && !(input.IsAutoFire && _ducked < settings.DuckAfterHit);
			_fired = wantsFire ? 0f : _fired + dt;

			bool atCover = crouch.Cover != null;
			crouch.Down = atCover && !busy && _still >= settings.StillTime && _fired > settings.AfterShot * (loading ? 0f : 1f);
			crouch.Low = Mathf.MoveTowards(crouch.Low, crouch.Down ? 1f : 0f, dt / Mathf.Max(0.01f, settings.RiseTime));
			// Not over the cover yet, or hiding after a hit. An empty magazine passes: the request starts the reload.
			if (atCover && input.IsFiring && weapon.CurrentMagazineCount > 0 && (crouch.Low > ReadyToFire || !wantsFire))
				input.IsFiring = false;
		}

		private static bool MeleeNear(EcsWorld world, Vector3 position, float range)
		{
			var mobs = world.GetPool<MobComponent>();
			foreach (int e in world.Filter<MobComponent>().Exc<LiquidatorComponent>().Exc<RangedAttackerComponent>().End())
			{
				var mob = mobs.Get(e).Value;
				if (mob != null && FlatSqr(mob.transform.position, position) < range * range)
					return true;
			}
			return false;
		}

		// The nearest low blocker he stands at, with a shooter on its other side.
		private static BulletBlocker FindCover(EcsWorld world, Vector3 position, CrouchSettings settings)
		{
			BulletBlocker best = null;
			float bestSqr = settings.Reach * settings.Reach;
			var blockers = BulletBlocker.Active;
			for (int i = 0; i < blockers.Count; i++)
			{
				var blocker = blockers[i];
				if (blocker == null)
					continue;
				float top = blocker.Top - position.y;
				if (top < settings.MinHeight || top > settings.MaxHeight)
					continue;
				float sqr = blocker.FlatSqrDistance(position);
				if (sqr >= bestSqr || !ShooterBehind<LiquidatorComponent>(world, blocker, position, settings.EnemyRange) &&
				    !ShooterBehind<RangedAttackerComponent>(world, blocker, position, settings.EnemyRange))
					continue;
				best = blocker;
				bestSqr = sqr;
			}
			return best;
		}

		private static bool ShooterBehind<T>(EcsWorld world, BulletBlocker cover, Vector3 position, float range) where T : struct
		{
			var mobs = world.GetPool<MobComponent>();
			Vector3 knee = position + Vector3.up * KneeHeight;
			foreach (int e in world.Filter<T>().Inc<MobComponent>().End())
			{
				var mob = mobs.Get(e).Value;
				if (mob == null)
					continue;
				Vector3 at = mob.transform.position;
				if (FlatSqr(at, position) < range * range && cover.Intersects(knee, at + Vector3.up * KneeHeight, out _))
					return true;
			}
			return false;
		}

		private static float FlatSqr(Vector3 a, Vector3 b)
		{
			float x = a.x - b.x, z = a.z - b.z;
			return x * x + z * z;
		}
	}

	public static class CrouchExtensions
	{
		private const float CoverThickness = 3.5f; // how far back along the bullet his cover is looked for
		private const float HeadHeight = 0.7f;
		private const float OverCover = 0.15f; // the gun over the edge

		/// <summary>He is down, and a bullet flying along <paramref name="direction"/> has come over his cover.</summary>
		public static bool IsPlayerCovered(this EcsWorld world, Vector3 position, Vector3 direction)
		{
			if (!world.TryGetAsSingleton<CrouchComponent>(out var crouch) || crouch.Low < 0.5f || crouch.Cover == null)
				return false;
			direction.y = 0f;
			Vector3 head = position + Vector3.up * HeadHeight;
			return crouch.Cover.Intersects(head, head - direction.normalized * CoverThickness, out _);
		}

		/// <summary>Up at a low cover: the height his gun is held at to shoot over it.</summary>
		public static bool TryGetOverCover(this EcsWorld world, out float height)
		{
			bool at = world.TryGetAsSingleton<CrouchComponent>(out var crouch) && crouch.Cover != null;
			height = at ? crouch.Cover.Top + OverCover : 0f;
			return at;
		}
	}
}
