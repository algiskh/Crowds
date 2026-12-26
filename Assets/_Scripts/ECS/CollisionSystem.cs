using Leopotam.EcsLite;
using System.Collections.Generic;
using UnityEngine;

namespace ECS
{
	public class CollisionSystem : IEcsRunSystem
	{
		// Reused between frames. Local to the system — not a singleton component.
		private readonly List<Modifier> _modifierScratch = new List<Modifier>(8);

		public void Run(IEcsSystems systems)
		{
			#region GettingPools
			var world = systems.GetWorld();
			ref var mainHolder = ref world.GetAsSingleton<MainHolderComponent>();
			ref var muzzle = ref world.GetAsSingleton<WeaponComponent>();
			var bulletOverlapPool = world.GetPool<BulletOverlapComponent>();
			var disposedPool = world.GetPool<DisposableComponent>();
			var movePool = world.GetPool<MoveComponent>();
			var bulletPool = world.GetPool<BulletComponent>();
			var lootPool = world.GetPool<LootComponent>();
			var mobPool = world.GetPool<MobComponent>();
			var breakablePool = world.GetPool<BreakableComponent>();

			ref var player = ref world.GetAsSingleton<PlayerComponent>();
			var playerTransform = player.Value.transform;
			var playerPos = playerTransform.position;

			var healthPool = world.GetPool<HealthComponent>();
			#endregion

			#region Check pause
			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			if (pauseState.IsPaused)
				return;
			#endregion

			#region BulletVsMob
			var bulletFilter = world.Filter<BulletComponent>()
				.Inc<MoveComponent>()
				.Inc<ModifierOwnerComponent>()
				.Inc<BulletOverlapComponent>()
				.Inc<DisposableComponent>()
				.End();

			foreach (var bulletEntity in bulletFilter)
			{
				ref var bulletComponent = ref bulletPool.Get(bulletEntity);
				// Player bullets hit mobs. Enemy bullets (ranged mobs) have an empty MobHits — their hits on the player
				// are handled in BulletVsPlayer — unless their gun has friendly fire (elite grenadier shrapnel): reduced damage.
				bool friendly = bulletComponent.Team != BulletTeam.Player;
				float damageScale = 1f;
				if (friendly)
				{
					damageScale = bulletComponent.Gun != null ? bulletComponent.Gun.FriendlyFireScale : 0f;
					if (damageScale <= 0f)
						continue;
				}

				ref var overlap = ref bulletOverlapPool.Get(bulletEntity);
				ref var disposed = ref disposedPool.Get(bulletEntity);

				var bulletTransform = bulletComponent.Bullet.transform;
				int hitsLen = overlap.MobHits.Length;

				for (int i = 0; i < hitsLen; i++)
				{
					int mobEntity = overlap.MobHits[i];

					// The entity could have been deleted (died/returned to pool) between frames.
					if (!mobPool.Has(mobEntity))
						continue;

					int maxPierce = bulletComponent.MaxPierce;
					bool passedThrough = false;
					if (maxPierce > 1 && bulletComponent.PiercedTargets.Length < maxPierce - 1)
					{
						if (bulletComponent.PiercedTargets.ContainsFixed(mobEntity))
							continue;
						bulletComponent.PiercedTargets.Add(mobEntity);
						passedThrough = true;
					}
					else
					{
						disposed.IsDisposed = true;
					}

					ref var damage = ref world.CreateSimpleEntity<RequestDamageComponent>();
					damage.Target = world.PackEntity(mobEntity);
					damage.Damage = bulletComponent.Damage * damageScale;
					damage.DamageModifiers = friendly ? null : BuildShotDebuffs(bulletComponent.Modifiers);
					damage.FriendlyFire = friendly;

					ref var move = ref movePool.Get(bulletEntity);
					ref var hitMob = ref mobPool.Get(mobEntity);
					var hitMobConfig = hitMob.Config;

					if (passedThrough && bulletComponent.Gun != null && bulletComponent.Gun.PierceBloodTrail)
					{
						// Shot clean through: a blood trail behind the mob along the shot instead of a single splat.
						var exitPoint = hitMob.Value != null ? hitMob.Value.transform.position : bulletTransform.position;
						exitPoint.y = bulletTransform.position.y;
						string trailId = hitMobConfig != null ? hitMobConfig.GetDecalId(DamageSourceType.Bullet) : null;
						world.RequestPierceBloodTrail(bulletComponent.Gun, string.IsNullOrEmpty(trailId) ? "Blood" : trailId,
							exitPoint, move.Direction);
					}
					else
					{
						world.RequestDamageDecal(hitMobConfig, DamageSourceType.Bullet, bulletTransform.position, move.Direction, alignToDirection: true);
					}

					ref var bloodEffect = ref world.CreateSimpleEntity<RequestEffectComponent>();
					bloodEffect.EffectId = "blood";
					bloodEffect.Position = bulletTransform.position;

					if (disposed.IsDisposed) break;
				}
			}
			#endregion

			#region BulletVsBreakable
			// A bullet hits a breakable object: if it accepts bullet damage — deal damage and
			// kill the bullet (block & consume — the object acts as cover). The bullet map is built by BulletOverlapSystem.
			foreach (var bulletEntity in bulletFilter)
			{
				ref var disposed = ref disposedPool.Get(bulletEntity);
				if (disposed.IsDisposed) continue;

				ref var overlap = ref bulletOverlapPool.Get(bulletEntity);
				int hitsLen = overlap.BreakableHits.Length;
				if (hitsLen == 0) continue;

				ref var bulletComponent = ref bulletPool.Get(bulletEntity);
				ref var bulletMove = ref movePool.Get(bulletEntity);

				for (int i = 0; i < hitsLen; i++)
				{
					int breakableEntity = overlap.BreakableHits[i];
					if (!breakablePool.Has(breakableEntity)) continue;

					ref var breakable = ref breakablePool.Get(breakableEntity);
					if (breakable.Config == null || !breakable.Config.CanBeDamagedBy(BreakableDamageSources.Bullet))
						continue;

					// Piercing rounds (MaxPierce > 1) go through the prop like through a mob: damage it once, spend
					// one pierce, fly on. Otherwise the prop is cover — the bullet stops on it.
					int maxPierce = bulletComponent.MaxPierce;
					bool passedThrough = false;
					if (maxPierce > 1 && bulletComponent.PiercedTargets.Length < maxPierce - 1)
					{
						if (bulletComponent.PiercedTargets.ContainsFixed(breakableEntity))
							continue;
						bulletComponent.PiercedTargets.Add(breakableEntity);
						passedThrough = true;
					}

					ref var damage = ref world.CreateSimpleEntity<RequestDamageComponent>();
					damage.Target = world.PackEntity(breakableEntity);
					damage.Damage = bulletComponent.Damage;

					// Hit feedback point for BreakableSystem (wobble direction + VFX position).
					breakable.HasHitPoint = true;
					breakable.HitPoint = overlap.BreakableHitPoint;
					breakable.HitDirection = bulletMove.Direction;

					if (passedThrough)
						continue;
					disposed.IsDisposed = true;
					break;
				}
			}
			#endregion

			#region BulletVsPlayer
			// Enemy bullets (ranged mobs, RangedAttackerSystem): a hit on the player — damage + bullet kill.
			// PlayerHit is set by BulletOverlapSystem via distance (the player has no collider map).
			foreach (var bulletEntity in bulletFilter)
			{
				ref var bulletComponent = ref bulletPool.Get(bulletEntity);
				if (bulletComponent.Team != BulletTeam.Enemy)
					continue;

				ref var disposed = ref disposedPool.Get(bulletEntity);
				if (disposed.IsDisposed)
					continue;

				ref var overlap = ref bulletOverlapPool.Get(bulletEntity);
				if (!overlap.PlayerHit)
					continue;

				// Enemy bullets die on the player, unless the gun explicitly pierces (GunConfig.PierceCount > 1):
				// then the bullet goes through once (PiercedTargets keeps it from hitting again next frame).
				int playerEntity = player.Value.Entity;
				var gun = bulletComponent.Gun;
				bool passedThrough = false;
				if (gun != null && gun.PierceCount > 1 &&
				    bulletComponent.PiercedTargets.Length < bulletComponent.MaxPierce - 1)
				{
					if (bulletComponent.PiercedTargets.ContainsFixed(playerEntity))
						continue;
					bulletComponent.PiercedTargets.Add(playerEntity);
					passedThrough = true;
				}

				ref var damage = ref world.CreateSimpleEntity<RequestDamageComponent>();
				damage.Target = world.PackEntity(player.Value.Entity);
				damage.Damage = bulletComponent.Damage;
				damage.DamageModifiers = BuildShotDebuffs(bulletComponent.Modifiers);
				damage.Cause = "bullet";
				damage.IgnoresInvulnerability = gun != null && gun.IgnoresInvulnerability;
				// Hit marker points back along the bullet's flight (toward the shooter).
				damage.HasSource = true;
				damage.SourcePosition = playerPos - movePool.Get(bulletEntity).Direction * 5f;

				ref var effectRequest = ref world.CreateSimpleEntity<RequestEffectComponent>();
				effectRequest.EffectId = "playerHit";
				effectRequest.Position = bulletComponent.Bullet.transform.position;

				var bulletDir = movePool.Get(bulletEntity).Direction;
				if (passedThrough && gun.PierceBloodTrail)
				{
					var exitPoint = playerPos;
					exitPoint.y = bulletComponent.Bullet.transform.position.y;
					world.RequestPierceBloodTrail(gun, "Blood", exitPoint, bulletDir);
				}
				else
				{
					ref var bloodDecal = ref world.CreateSimpleEntity<RequestDecalComponent>();
					bloodDecal.Position = playerPos;
					bloodDecal.Id = "Blood";
					bloodDecal.Direction = playerTransform.forward;
					bloodDecal.AlignToDirection = false; // EcsLite doesn't reset a reused component
					bloodDecal.Scale = 1f;
				}

				if (!passedThrough)
					disposed.IsDisposed = true;
			}
			#endregion

			#region PlayerVsMob
			var meleeAttackerPool = world.GetPool<MeleeAttackerComponent>();
			var rangedAttackerPool = world.GetPool<RangedAttackerComponent>();
			var tickPool = world.GetPool<TickComponent>();
			var liquidatorPool = world.GetPool<LiquidatorComponent>();
			var mobFilter = world.Filter<MobComponent>().End();
			bool playerDead = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
			foreach (var mobEntity in mobFilter)
			{
				// Melee mobs (MeleeAttackerSystem) and ranged mobs (RangedAttackerSystem) deal damage
				// with their telegraphed attack/shot, not by contact — otherwise player damage would double.
				if (meleeAttackerPool.Has(mobEntity) || rangedAttackerPool.Has(mobEntity) || tickPool.Has(mobEntity) ||
				    liquidatorPool.Has(mobEntity))
					continue; // ticks (TickSystem) hurt by latching on, liquidators (LiquidatorSystem) shoot — not by contact

				ref var mob = ref mobPool.Get(mobEntity);
				var distance = mob.Value.transform.position.DistanceTo(playerPos);
				if (!playerDead && distance < mob.Config.HitRadius && mob.Cooldown <= 0)
				{
					ref var requestDamage = ref world.CreateSimpleEntity<RequestDamageComponent>();
					requestDamage.Target = world.PackEntity(player.Value.Entity);
					requestDamage.Damage = mob.Config.Damage;
					requestDamage.Cause = mob.Config.Id;
					requestDamage.HasSource = true;
					requestDamage.SourcePosition = mob.Value.transform.position;

					var attackMods = mob.Config.AttackModifiers;
					if (attackMods != null && attackMods.Length > 0)
					{
						_modifierScratch.Clear();
						for (int i = 0; i < attackMods.Length; i++)
						{
							var modifier = attackMods[i];
							if (modifier is DamageModifier dmgMod)
							{
								if (Random.value > dmgMod.Chance)
									continue;
							}
							_modifierScratch.Add(modifier.Clone<Modifier>());
						}
						if (_modifierScratch.Count > 0)
						{
							// Copy into a new list: RequestDamage outlives the scratch.
							requestDamage.DamageModifiers = new List<Modifier>(_modifierScratch);
						}
					}

					mob.Cooldown = mob.Config.HitCooldown;

					ref var effectRequest = ref world.CreateSimpleEntity<RequestEffectComponent>();
					effectRequest.EffectId = "playerHit";
					effectRequest.Position = playerPos;

					ref var bloodDecal = ref world.CreateSimpleEntity<RequestDecalComponent>();
					bloodDecal.Position = playerPos;
					bloodDecal.Id = "Blood";
					bloodDecal.Direction = playerTransform.forward;
					bloodDecal.AlignToDirection = false; // EcsLite doesn't reset a reused component
					bloodDecal.Scale = 1f;
				}
				else if (mob.Cooldown > 0)
				{
					mob.Cooldown -= Time.deltaTime;
				}
			}
			#endregion

			#region PlayerVsLoot
			var lootFilter = world.Filter<LootComponent>().Inc<DisposableComponent>().End();
			float lootRadius = mainHolder.Value.LootRadius * world.GetPerk(PerkStat.PickupRadius);
			float lootRadiusSqr = lootRadius * lootRadius;
			// Optional mode (PlayerConfig.WeaponPickupRequiresInteract, off by default — future perk):
			// a different weapon is picked up only on Interact (hold). Interact is set by InputSystem
			// the previous frame. Off → weapons are picked up on contact like any loot.
			var playerConfig = mainHolder.Value.PlayerConfig;
			bool pickupRequiresInteract = playerConfig != null && playerConfig.WeaponPickupRequiresInteract;
			bool interactPressed = world.GetAsSingleton<PlayerInputComponent>().InteractPressed;
			bool weaponTaken = false;
			foreach (var lootEntity in lootFilter)
			{
				ref var loot = ref lootPool.Get(lootEntity);
				ref var disposable = ref disposedPool.Get(lootEntity);
				if (disposable.IsDisposed) continue;

				if ((playerTransform.position - loot.Loot.transform.position).sqrMagnitude <= lootRadiusSqr)
				{
					// Grenades are capped (GrenadeConfigHolder.MaxCarried × the GrenadeCapacity perk): at the limit the
					// grenade stays on the ground, with a one-time hint.
					if (loot.LootType == LootType.Grenade &&
					    world.GetAsSingleton<GrenadeStateComponent>().Count >= world.GrenadeCapacity(mainHolder.Value.GrenadeConfigHolder))
					{
						if (!loot.PickupHintShown)
						{
							loot.PickupHintShown = true;
							ref var fullRequest = ref world.CreateSimpleEntity<RequestUILogComponent>();
							fullRequest.Message = "Гранат больше не унести";
						}
						continue;
					}

					// A medkit at full health stays on the ground for later.
					if (loot.LootType == LootType.Health)
					{
						ref var currentHealth = ref healthPool.Get(player.Value.Entity);
						if (currentHealth.CurrentHealth >= currentHealth.MaxHealth)
							continue;
					}

					if (pickupRequiresInteract && loot.LootType == LootType.Weapon && !IsCurrentWeapon(loot, muzzle))
					{
						// One weapon per press: with several guns underfoot the first one wins.
						if (!interactPressed || weaponTaken)
						{
							if (!loot.PickupHintShown)
							{
								loot.PickupHintShown = true;
								ref var hintRequest = ref world.CreateSimpleEntity<RequestUILogComponent>();
								hintRequest.Message = LootLogFormatter.FormatPickupHint(loot, mainHolder.Value, GetInteractKeyName(world));
							}
							continue;
						}
						weaponTaken = true;
					}

					disposable.IsDisposed = true;
					MissionSystem.OnLootTaken(world, loot);

					ref var logRequest = ref world.CreateSimpleEntity<RequestUILogComponent>();
					logRequest.Message = LootLogFormatter.Format(loot, muzzle, mainHolder.Value);

					switch (loot.LootType)
					{
						case LootType.Ammo:
							// Caliber from the loot; None means ammo for the current weapon.
							var ammoInventory = world.GetAsSingleton<AmmoInventoryComponent>();
							var ammoCaliber = loot.AmmoCaliber == Caliber.None ? muzzle.GunConfig.Caliber : loot.AmmoCaliber;
							ammoInventory.Add(ammoCaliber, Mathf.RoundToInt(loot.Count * world.GetPerk(PerkStat.AmmoPickup)));
							world.CreateSimpleEntity<UpdateAmmoViewRequestComponent>();
							break;
						case LootType.Weapon:
							var newConfig = mainHolder.Value.GunConfigHolder.GetConfig(loot.Id);
							if (newConfig == null) continue;
							// Empty hands (LevelConfig.StartUnarmed): the first gun, whichever it is, comes with its full magazine.
							if (muzzle.GunConfig == newConfig && (!world.IsUnarmed() || world.IsCarrying()))
							{
								// The same gun as in hands: its magazine goes into the reserve. The magazine in hands and a
								// reload in progress stay as they are (a full magazine here skipped the reload for free).
								int rounds = Mathf.RoundToInt(world.MagazineCapacity(newConfig) * world.GetPerk(PerkStat.AmmoPickup));
								logRequest.Message = $"Picked up {newConfig.Caliber.ToDisplay()} Ammo ({rounds})";
								world.GetAsSingleton<AmmoInventoryComponent>().Add(newConfig.Caliber, rounds);
								world.CreateSimpleEntity<UpdateAmmoViewRequestComponent>();
								break;
							}
							world.DeleteAllWith<UnarmedComponent>();
							muzzle.GunConfig = newConfig;
							muzzle.CurrentMagazineCount = world.MagazineCapacity(newConfig);
							// Another gun comes with a full magazine: the old gun's reload ends with it.
							ref var reloading = ref world.GetAsSingleton<ReloadingComponent>();
							reloading.ReloadTime = 0f;
							reloading.ShutteringTime = 0f;
							world.DeleteAllWith<RequestReloadComponent>();
							world.CreateSimpleEntity<UpdateWeaponViewRequestComponent>();
							break;
						case LootType.Health:
							ref var healthComponent = ref healthPool.Get(player.Value.Entity);
							healthComponent.CurrentHealth += loot.Count * world.GetPerk(PerkStat.HealthPickup);
							if (healthComponent.CurrentHealth > healthComponent.MaxHealth)
								healthComponent.CurrentHealth = healthComponent.MaxHealth;
							world.CreateSimpleEntity<UpdateHealthViewRequestComponent>();
							break;
						case LootType.Grenade:
							ref var grenadeState = ref world.GetAsSingleton<GrenadeStateComponent>();
							var grenadeHolder = mainHolder.Value.GrenadeConfigHolder;
							if (grenadeHolder != null)
							{
								var pickedConfig = string.IsNullOrEmpty(loot.Id)
									? grenadeHolder.Default
									: grenadeHolder.GetConfig(loot.Id);
								if (pickedConfig != null)
									grenadeState.CurrentConfig = pickedConfig;
							}
							grenadeState.Count = Mathf.Min(grenadeState.Count + loot.Count,
								Mathf.Max(grenadeState.Count, world.GrenadeCapacity(grenadeHolder)));
							world.CreateSimpleEntity<UpdateGrenadeViewRequestComponent>();
							break;
						case LootType.Bonus:
							if (mainHolder.Value.BonusConfigHolder != null)
							{
								ref var bonusRequest = ref world.CreateSimpleEntity<RequestApplyBonusComponent>();
								bonusRequest.ConfigId = loot.Id;
							}
							break;
						case LootType.PerkCard:
							world.CreateSimpleEntity<RequestPerkOfferComponent>(); // PerkSystem opens the cards
							break;
					}
				}
			}
			#endregion
		}

		/// <summary>The same gun as in hands: picked up automatically (its magazine goes into the reserve).</summary>
		private static bool IsCurrentWeapon(in LootComponent loot, in WeaponComponent muzzle)
			=> muzzle.GunConfig != null && muzzle.GunConfig.Id == loot.Id;

		/// <summary>Display name of the Interact binding for the active control scheme ("E", "Y"...).</summary>
		private static string GetInteractKeyName(EcsWorld world)
		{
			if (!world.TryGetAsSingleton<InputActionsComponent>(out var inputActions) || inputActions.InteractAction == null)
				return null;
			// Called statically: a `using UnityEngine.InputSystem` here would clash with ECS.InputSystem.
			return UnityEngine.InputSystem.InputActionRebindingExtensions.GetBindingDisplayString(
				inputActions.InteractAction,
				UnityEngine.InputSystem.InputBinding.DisplayStringOptions.DontIncludeInteractions);
		}

		/// <summary>
		/// Clones the bullet's on-shot debuffs (GunConfig.ShotDebuffs) into a fresh list for RequestDamage.
		/// DamageSystem applies them to the target via TryApplyModifierComponent. Cloning is mandatory —
		/// Modifiers are shared SO instances, and the damage model can be stateful (DoT timers). Empty set → null.
		/// </summary>
		private static List<Modifier> BuildShotDebuffs(Modifier[] shotDebuffs)
		{
			if (shotDebuffs == null || shotDebuffs.Length == 0)
				return null;

			var result = new List<Modifier>(shotDebuffs.Length);
			for (int i = 0; i < shotDebuffs.Length; i++)
			{
				if (shotDebuffs[i] != null)
					result.Add(shotDebuffs[i].Clone<Modifier>());
			}
			return result.Count > 0 ? result : null;
		}
	}
}
