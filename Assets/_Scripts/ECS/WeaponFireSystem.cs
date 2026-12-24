using Leopotam.EcsLite;
using UnityEngine;


namespace ECS
{
	public class WeaponFireSystem : IEcsRunSystem
	{
		private bool _emptyClicked;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			#region GettingPoolsAndSingletons
			ref var weapon = ref world.GetAsSingleton<WeaponComponent>();
			ref var bulletPoolPool = ref world.GetAsSingleton<BulletPoolComponent>();
			ref var reloading = ref world.GetAsSingleton<ReloadingComponent>();
			var soundHolder = world.GetAsSingleton<SoundHolderComponent>();
			var ammoInventory = world.GetAsSingleton<AmmoInventoryComponent>();
			#endregion

			var reserveAmmo = ammoInventory.Get(weapon.GunConfig.Caliber);

			var isCoolDownPassed = weapon.CoolDown <= 0;

			// Handle fire requests
			var fireFilter = world.Filter<RequestFireComponent>().End();
			var hasRequest = fireFilter.GetEntitiesCount() > 0;
			if (hasRequest && HoldAutoFire(world, fireFilter, weapon, reloading, reserveAmmo))
			{
				world.DeleteAllWith<RequestFireComponent>();
				hasRequest = false;
				weapon.IsFiring = false; // a burst in progress makes WeaponReloadSystem drop the reload request
			}

			if (!hasRequest || weapon.CurrentMagazineCount > 0) _emptyClicked = false;

			// Spin-up (e.g. machine gun): the trigger must be held SpinUpTime before shots go out.
			weapon.SpinUp = hasRequest ? Mathf.Min(weapon.SpinUp + Time.deltaTime, 60f) : 0f;
			var isSpunUp = weapon.SpinUp >= weapon.GunConfig.SpinUpTime;

			if (reloading.ReloadTime > 0 || reloading.ShutteringTime > 0)
			{
				if (weapon.GunConfig.SingleLoad && weapon.CurrentMagazineCount > 0)
				{
					IterateCooldown(ref weapon);
					return;
				}
			}
			else
			if (hasRequest && weapon.CurrentMagazineCount <= 0 && isCoolDownPassed)
			{
				if (!_emptyClicked && reserveAmmo <= 0 && soundHolder.Value.TryGetClip("empty", out var click))
				{
					weapon.Weapon.AudioSource.PlayOneShot(click);
					_emptyClicked = true;
				}
				if (reserveAmmo > 0)
				{
					ref var requestReload = ref world.CreateSimpleEntity<RequestReloadComponent>();
				}
				weapon.IsFiring = false;
			}
			else if (hasRequest && isCoolDownPassed && isSpunUp)
			{
				ref var requestSpawnBullet = ref world.CreateSimpleEntity<RequestSpawnBulletComponent>();
				var heldModel = GetHeldGunModel(world);
				requestSpawnBullet.Direction = weapon.Weapon.Muzzle.forward;
				requestSpawnBullet.Position = GetBulletOrigin(weapon.Weapon.Muzzle, heldModel);
				if (world.TryGetOverCover(out float over)) // up behind a low cover: over its edge, not into it
					requestSpawnBullet.Position.y = Mathf.Max(requestSpawnBullet.Position.y, over);
				requestSpawnBullet.GunConfig = weapon.GunConfig;
				requestSpawnBullet.Team = BulletTeam.Player;
				requestSpawnBullet.PlayerGun = true; // the Precision perk narrows its spread
				AimAtLowTarget(world, ref requestSpawnBullet);

				// In a burst the part of a frame the shot came late by is kept: otherwise the fire rate is rounded up to whole
				// frames (the SMG lost 25 % of it at 20-30 fps).
				float late = weapon.IsFiring ? Mathf.Min(0f, weapon.CoolDown) : 0f;
				weapon.IsFiring = true;
				weapon.CoolDown = late + weapon.GunConfig.FireCoolDown / Mathf.Max(0.01f, world.GetPerk(PerkStat.FireRate));
				weapon.CurrentMagazineCount--;
				weapon.ShotCounter++;
				SpawnMuzzleFlash(world, weapon.Weapon.Muzzle, heldModel);

				var sound = soundHolder.Value.GetClip(weapon.GunConfig.FireSoundId);
				weapon.Weapon.AudioSource.PlayOneShot(sound);
				ref var changeAmmoTextRequest = ref world.CreateSimpleEntity<UpdateAmmoViewRequestComponent>();
			}
			else if (!hasRequest && isCoolDownPassed)
			{
				weapon.IsFiring = false;
			}


			IterateCooldown(ref weapon);
			world.DeleteAllWith<RequestFireComponent>();
		}

		/// <summary>
		/// A gun loaded shell by shell with auto-fire on: without this every loaded shell is fired at once (the trigger is
		/// "held" as long as there is a target). While such a reload runs, auto-fire waits for a part of the magazine, unless
		/// the locked enemy is already at the player. A fire press of the player's own always goes through.
		/// </summary>
		private static bool HoldAutoFire(EcsWorld world, EcsFilter requests, in WeaponComponent weapon, in ReloadingComponent reloading,
			int reserveAmmo)
		{
			if (!weapon.GunConfig.SingleLoad || weapon.CurrentMagazineCount <= 0 || reserveAmmo <= 0)
				return false;
			// Between two shells there is one frame with only the request for the next one.
			if (reloading.ReloadTime <= 0f && world.Filter<RequestReloadComponent>().End().GetEntitiesCount() == 0)
				return false;
			var requestPool = world.GetPool<RequestFireComponent>();
			foreach (var entity in requests)
				if (!requestPool.Get(entity).Auto)
					return false;

			var player = world.GetAsSingleton<PlayerComponent>().Value;
			var settings = world.GetAsSingleton<MainHolderComponent>().Value.PlayerConfig.AutoAim;
			if (weapon.CurrentMagazineCount >= Mathf.CeilToInt(world.MagazineCapacity(weapon.GunConfig) * settings.AutoFireShellShare))
				return false;

			if (world.TryGetAsSingleton<AutoAimComponent>(out var aim) && aim.HasTarget && aim.Target.Unpack(world, out int target) &&
			    world.GetPool<MobComponent>().Has(target))
			{
				var mob = world.GetPool<MobComponent>().Get(target).Value;
				if (mob != null && player != null)
				{
					var delta = mob.transform.position - player.transform.position;
					delta.y = 0f;
					if (delta.sqrMagnitude < settings.AutoFireShellBreakRange * settings.AutoFireShellBreakRange)
						return false;
				}
			}
			return true;
		}

		// Low-target aim: how far (degrees, flat) the target may be off the barrel line and the cursor pick radius (m).
		private const float LowAimMaxAngle = 20f;
		private const float CursorPickRadius = 0.3f;
		private const float MinLowAimDistance = 0.6f;
		private static readonly RaycastHit[] CursorHits = new RaycastHit[16];

		/// <summary>
		/// Shots at a target lower than the line of fire (small blobs roll under the muzzle-height bullets): when the
		/// auto-aim target, or the mob under the cursor, is wholly below the muzzle and roughly ahead, the shot is pitched
		/// down through its centre (the flat aim stays exact). Such a bullet ends on the floor with a wall-like spark
		/// (BulletOverlapSystem) instead of flying on.
		/// </summary>
		private static void AimAtLowTarget(EcsWorld world, ref RequestSpawnBulletComponent shot)
		{
			var flat = new Vector3(shot.Direction.x, 0f, shot.Direction.z);
			if (flat.sqrMagnitude < 1e-6f || !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			flat.Normalize();

			Collider target = null;
			var mobPool = world.GetPool<MobComponent>();
			if (world.TryGetAsSingleton<AutoAimComponent>(out var auto) && auto.Engaged && auto.HasTarget &&
			    auto.Target.Unpack(world, out int targetEntity) && mobPool.Has(targetEntity))
			{
				var mob = mobPool.Get(targetEntity).Value;
				target = mob != null ? mob.Collider : null;
			}
			else if (world.TryGetAsSingleton<CameraComponent>(out var cam) && cam.Value != null &&
			         world.TryGetAsSingleton<VirtualAimCursorComponent>(out var cursor) &&
			         world.TryGetAsSingleton<MainHolderComponent>(out var holder) && holder.Value != null)
			{
				// The mob mask also holds Default (floors, props): take the nearest hit that belongs to a mob.
				var ray = cam.Value.ScreenPointToRay(cursor.ScreenPosition);
				int hits = Physics.SphereCastNonAlloc(ray, CursorPickRadius, CursorHits, 200f, holder.Value.MobLayerMask,
					QueryTriggerInteraction.Collide);
				float best = float.MaxValue;
				for (int i = 0; i < hits; i++)
				{
					var hit = CursorHits[i];
					if (hit.distance < best && hit.collider.GetComponentInParent<Mob>() != null)
					{
						best = hit.distance;
						target = hit.collider;
					}
				}
			}
			if (target == null || !target.enabled)
				return;

			var bounds = target.bounds;
			// Above the line of fire (a tick on a wall, Docs/TickMobFeature.md): pitch up through its centre. The flag
			// HitsFloor also turns on the path sweep in BulletOverlapSystem; a rising bullet never reaches the floor.
			if (bounds.min.y > shot.Position.y + 0.05f)
			{
				Vector3 up = bounds.center - shot.Position;
				float rise = up.y;
				up.y = 0f;
				float reach = up.magnitude;
				if (reach < MinLowAimDistance || Vector3.Angle(flat, up / reach) > LowAimMaxAngle)
					return;
				shot.Direction = (flat * reach + Vector3.up * rise).normalized;
				shot.HitsFloor = true;
				shot.FloorY = player.Value.transform.position.y;
				return;
			}
			if (bounds.max.y >= shot.Position.y - 0.05f)
				return; // tall enough: the level shot goes through it anyway
			Vector3 to = bounds.center - shot.Position;
			float drop = -to.y;
			to.y = 0f;
			float distance = to.magnitude;
			if (distance < MinLowAimDistance || drop <= 0f || Vector3.Angle(flat, to / distance) > LowAimMaxAngle)
				return;

			shot.Direction = (flat * distance + Vector3.down * drop).normalized;
			shot.HitsFloor = true;
			shot.FloorY = player.Value.transform.position.y;
		}

		// Max rise of the bullet above the gameplay muzzle: guards against odd poses (barrel pointing up mid-clip).
		private const float MaxMuzzleRise = 1f;

		/// <summary>The gun model the player visibly holds (PlayerAnimator's GunConfig.Model), or null.</summary>
		private static WeaponModel GetHeldGunModel(EcsWorld world)
		{
			if (world.TryGetAsSingleton<PlayerComponent>(out var player) && player.Value != null && player.Value.BodyAnimator != null)
				return player.Value.BodyAnimator.CurrentGunModel;
			return null;
		}

		/// <summary>
		/// Bullet spawn point: the gameplay muzzle on the player root (XZ, so the aim line/crosshair stay exact) lifted
		/// to the height of the visible gun's muzzle — the animated body holds the gun higher than the root muzzle,
		/// so without this the bullets come out under the barrel. No body model → the gameplay muzzle as is.
		/// </summary>
		private static Vector3 GetBulletOrigin(Transform gameplayMuzzle, WeaponModel model)
		{
			var origin = gameplayMuzzle.position;
			if (model != null && model.Muzzle != null)
				origin.y = Mathf.Clamp(model.Muzzle.position.y, origin.y, origin.y + MaxMuzzleRise);
			return origin;
		}

		/// <summary>
		/// Muzzle flash on the gun the player visibly holds (its Muzzle and MuzzleEffectId); no body model → at the
		/// gameplay muzzle.
		/// </summary>
		private static void SpawnMuzzleFlash(EcsWorld world, Transform gameplayMuzzle, WeaponModel model)
		{
			var muzzle = model != null && model.Muzzle != null ? model.Muzzle : gameplayMuzzle;
			string effectId = model != null ? model.MuzzleEffectId : DefaultMuzzleEffectId;
			if (muzzle == null || string.IsNullOrEmpty(effectId))
				return;

			ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
			fx.EffectId = effectId;
			fx.Position = muzzle.position;
			fx.Parent = muzzle;
			fx.Rotation = Quaternion.LookRotation(muzzle.forward).eulerAngles.y;
		}

		// Same effect the mobs' WeaponModel uses by default (EffectsHolder id).
		private const string DefaultMuzzleEffectId = "muzzle_flash";

		private void IterateCooldown(ref WeaponComponent muzzle)
		{
			// Below zero by a frame at most: how late the next shot is.
			muzzle.CoolDown = Mathf.Max(muzzle.CoolDown - Time.deltaTime, -Time.deltaTime);
		}
	}
}