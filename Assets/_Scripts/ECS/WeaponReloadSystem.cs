using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	public class WeaponReloadSystem : IEcsRunSystem
	{
		// Injected by ecslite-di in EntryPoint.RegisterSystems (Docs/tasks/T-001.md).
		private readonly EcsWorldInject _world = default;
		private readonly EcsCustomInject<SoundHolder> _sounds = default;

		public void Run(IEcsSystems systems)
		{
			var world = _world.Value;

			#region Check pause  
			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			if (pauseState.IsPaused)
			{
				return;
			}
			#endregion

			#region GettingPoolsAndSingletons
			// Weapon/reload state stays in the world (game state, not a service) — T-001 step 6.
			ref var weapon = ref world.GetAsSingleton<WeaponComponent>();
			ref var reloading = ref world.GetAsSingleton<ReloadingComponent>();
			var soundHolder = _sounds.Value;
			#endregion

			var capacity = world.MagazineCapacity(weapon.GunConfig); // + MagazineSize perk
			// Handle fire requests
			var reloadFilter = world.Filter<RequestReloadComponent>().End();
			var isFiring = weapon.IsFiring;
			var hasFiringRequest = world.Filter<RequestFireComponent>().End().GetEntitiesCount() > 0;
			var hasReloadRequest = reloadFilter.GetEntitiesCount() > 0;

			if (weapon.GunConfig.SingleLoad && isFiring && hasReloadRequest && weapon.CurrentMagazineCount > 0 && reloading.ReloadTime == 0)
			{
				world.DeleteAllWith<RequestReloadComponent>();
				return;
			}

			if (reloading.ShutteringTime > 0)
			{
				// Clamp: a negative remainder would break the UI progress and the next reload cycle.
				reloading.ShutteringTime = Mathf.Max(0f, reloading.ShutteringTime - Time.deltaTime);
			}

			if (reloading.ReloadTime > 0)
			{
				reloading.ReloadTime -= Time.deltaTime;

				if (reloading.ReloadTime <= 0)
				{
					if (weapon.GunConfig.SingleLoad)
					{
						ReloadSingleAmmo(world, ref weapon, ref reloading, capacity , hasFiringRequest, soundHolder);
					}
					else
					{
						ReloadMagazine(world, ref weapon, ref reloading, capacity);
						StartShuttering(world, ref weapon, ref reloading, soundHolder);
					}
				}
				else
				{
					world.DeleteAllWith<RequestReloadComponent>();
				}
				ref var changeAmmoTextRequest = ref world.CreateSimpleEntity<UpdateAmmoViewRequestComponent>();
			}
			else
			if (hasReloadRequest)
			{
				// Reload only when it makes sense: the magazine isn't full and the reserve has rounds of this caliber.
				// Delete the request either way — otherwise a "spurious" R press would hang until the next shot
				// and start a reload the player no longer asked for.
				var reserveAmmo = world.GetAsSingleton<AmmoInventoryComponent>().Get(weapon.GunConfig.Caliber);
				if (weapon.CurrentMagazineCount >= capacity || reserveAmmo <= 0)
				{
					world.DeleteAllWith<RequestReloadComponent>();
					return;
				}

				soundHolder.TryGetClip(weapon.GunConfig.ReloadSoundId, out var sound);
				if (sound == null)
				{
					sound = soundHolder.GetClip("Reload");
				}
				weapon.Weapon.AudioSource.PlayOneShot(sound);
				reloading.ReloadTime = weapon.GunConfig.ReloadTime * world.ReloadTimeFactor(weapon.GunConfig);
				world.DeleteAllWith<RequestReloadComponent>();
			}
		}

		private void ReloadSingleAmmo(EcsWorld world, ref WeaponComponent weapon, ref ReloadingComponent reloading, int capacity, bool hasFireRequest, SoundHolder soundHolder)
		{
			var inventory = world.GetAsSingleton<AmmoInventoryComponent>();
			var caliber = weapon.GunConfig.Caliber;

			if (weapon.CurrentMagazineCount < capacity && inventory.Get(caliber) > 0)
			{
				weapon.CurrentMagazineCount += inventory.Spend(caliber, 1);
				reloading.ReloadTime = 0;
			}
			else
			{
				Debug.LogWarning("Cannot reload, magazine is full or no ammo left.");
				reloading.ReloadTime = 0;
				return;
			}

			if (weapon.CurrentMagazineCount >= capacity || inventory.Get(caliber) <= 0 || hasFireRequest)
			{
				StartShuttering(world, ref weapon, ref reloading, soundHolder);
			}
			else
			if (weapon.CurrentMagazineCount < capacity && !hasFireRequest)
			{
				ref var additionalReloadRequest = ref world.CreateSimpleEntity<RequestReloadComponent>();
			}
		}

		private void ReloadMagazine(EcsWorld world, ref WeaponComponent weapon, ref ReloadingComponent reloading, int capacity)
		{
			var inventory = world.GetAsSingleton<AmmoInventoryComponent>();
			var ammoNeeded = capacity - weapon.CurrentMagazineCount;

			var ammoToLoadCount = inventory.Spend(weapon.GunConfig.Caliber, ammoNeeded);

			weapon.CurrentMagazineCount += ammoToLoadCount;
			reloading.ReloadTime = 0;
			world.DeleteAllWith<RequestReloadComponent>();
		}

		private void StartShuttering(EcsWorld world, ref WeaponComponent weapon, ref ReloadingComponent reloading, SoundHolder soundHolder)
		{
			Debug.Log($"Start shuttering weapon {weapon.GunConfig.Id}");
			if (!string.IsNullOrEmpty(weapon.GunConfig.ReloadEndSoundId) &&
			    soundHolder.TryGetClip(weapon.GunConfig.ReloadEndSoundId, out var sound))
			{
				weapon.Weapon.AudioSource.PlayOneShot(sound);
			}
			reloading.ShutteringTime = weapon.GunConfig.ShutterTime;
		}
	}
}
