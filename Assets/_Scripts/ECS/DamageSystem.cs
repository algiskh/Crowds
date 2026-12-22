using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using System.Collections.Generic;
using UnityEngine;
namespace ECS
{
	public class DamageSystem : IEcsRunSystem
	{
		// Seconds left of the player's post-hit invulnerability (PlayerConfig.HitInvulnerabilityTime).
		private float _playerInvulnerability;

		// "Атака отражена" line in the UI log (Dodge perk): neon green.
		private static readonly Color DodgeLogColor = new(0.35f, 1f, 0.45f, 1f);

		// Injected by ecslite-di in EntryPoint.RegisterSystems (Docs/tasks/T-001.md). May stay null
		// if MainHolder has no PlayerConfig — handled below.
		private readonly EcsCustomInject<PlayerConfig> _playerConfig = default;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			if (_playerInvulnerability > 0f)
				_playerInvulnerability -= Time.deltaTime;
			var playerConfig = _playerConfig.Value;
			float hitInvulnerabilityTime = playerConfig != null ? playerConfig.HitInvulnerabilityTime : 0f;

			bool won = world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) && difficulty.Won;
			ref var fragCount = ref world.GetAsSingleton<FragCountComponent>();
			var requestDamagePool = world.GetPool<RequestDamageComponent>();
			var mobPool = world.GetPool<MobComponent>();
			var healthPool = world.GetPool<HealthComponent>();
			var playerPool = world.GetPool<PlayerComponent>();
			var modifierPool = world.GetPool<ModifierOwnerComponent>();
			var crowdPool = world.GetPool<CrowdInstanceComponent>();
			var tickPool = world.GetPool<TickComponent>();
			List<int> entitiesWithLoot = new();

			#region Handling DamageRequests
			var filter = world.Filter<RequestDamageComponent>().End();
			foreach (var requestEntity in filter)
			{
				var requestDamageComponent = requestDamagePool.Get(requestEntity);

				// The target could have died/been recycled since the request was created (requests from
				// systems running after DamageSystem live until the next frame). Always delete the request,
				// otherwise it would hang forever and could hit an alien entity after an id recycle.
				if (!requestDamageComponent.Target.Unpack(world, out var target) || !healthPool.Has(target))
				{
					requestDamagePool.Del(requestEntity);
					continue;
				}

				var isPlayer = playerPool.Has(target);

				// Already dead (the fail sequence runs over a live crowd): nothing more to lose. Or the level is won: the pause
				// of the win window doesn't stop game time, latched ticks and poison go on behind it.
				if (isPlayer && (won || healthPool.Get(target).CurrentHealth <= 0f))
				{
					requestDamagePool.Del(requestEntity);
					continue;
				}

				// Post-hit invulnerability: a crowd hitting the player in the same moment deals one hit,
				// not N. DoT ticks neither are blocked by it nor start it (poison must not grant immunity).
				if (isPlayer && !requestDamageComponent.IsPeriodic && requestDamageComponent.Damage > 0f)
				{
					if (!requestDamageComponent.IgnoresInvulnerability)
					{
						if (_playerInvulnerability > 0f)
						{
							requestDamagePool.Del(requestEntity);
							continue;
						}
						_playerInvulnerability = hitInvulnerabilityTime;
					}

					// Dodge perk (Docs/PerkFeature.md): the hit is ignored. The invulnerability window above still
					// starts, so the rest of a crowd's simultaneous hits are dodged with it (one attack, one roll).
					float dodge = world.GetPerk(PerkStat.Dodge);
					if (dodge > 0f && Random.value < dodge)
					{
						ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
						log.Message = "Атака отражена";
						log.Color = DodgeLogColor;
						requestDamagePool.Del(requestEntity);
						continue;
					}
				}

				ref var healthComponent = ref healthPool.Get(target);

				// An active shield bonus cuts incoming damage: ShieldModifier.Value — damage multiplier (0.5 = −50%).
				var damage = requestDamageComponent.Damage;
				if (modifierPool.Has(target))
					damage *= modifierPool.Get(target).GetModifier<ShieldModifier>();
				// Run perks (Docs/PerkFeature.md): armour on the player, damage on mobs (direct hits, not DoT ticks).
				if (isPlayer && damage > 0f)
				{
					damage *= world.GetPerk(PerkStat.DamageTaken);
					if (world.TryGetAsSingleton<CampaignBonusComponent>(out var campaignBonus))
						damage *= campaignBonus.DamageTaken;
				}
				else if (!requestDamageComponent.IsPeriodic && !requestDamageComponent.FriendlyFire && mobPool.Has(target))
					damage *= world.GetPerk(PerkStat.DamageDealt);
				// A tick on its back (missed leap, knocked off a wall) is vulnerable (Docs/TickMobFeature.md).
				if (tickPool.Has(target))
				{
					ref var tick = ref tickPool.Get(target);
					if (tick.State == TickState.Stunned && tick.Config != null)
						damage *= tick.Config.StunDamageMultiplier;
				}

				// Apply damage to health
				healthComponent.CurrentHealth -= damage;
				if (!requestDamageComponent.IsPeriodic && damage > 0f)
					healthComponent.HitCounter++;

				if (isPlayer)
				{
					// Hit feedback (vignette / shake / direction marker) — DamageFeedbackSystem.
					if (damage > 0f)
					{
						CountPlayerDamage(world, requestDamageComponent.Cause, damage);
						ref var hitEvent = ref world.CreateSimpleEntity<PlayerDamagedEventComponent>();
						hitEvent.Damage = damage;
						hitEvent.CurrentHealth = healthComponent.CurrentHealth;
						hitEvent.MaxHealth = healthComponent.MaxHealth;
						hitEvent.IsPeriodic = requestDamageComponent.IsPeriodic;
						hitEvent.HasSource = requestDamageComponent.HasSource;
						hitEvent.SourcePosition = requestDamageComponent.SourcePosition;
					}

					ref var requestUIHealthUpdate = ref world.CreateSimpleEntity<UpdateHealthViewRequestComponent>();
					if (healthComponent.CurrentHealth <= 0)
					{
						Debug.Log($"END_GAME");
						ref var failedRequest = ref world.CreateSimpleEntity<EndGameComponent>();
					}
				}
				else if (mobPool.Has(target))
				{
					ref var mob = ref mobPool.Get(target);
					mob.Value.ValueBar
						.ApplyValue(healthComponent.CurrentHealth);

					//Request for loot
					if (healthComponent.CurrentHealth <= 0 && !entitiesWithLoot.Contains(target))
					{
						entitiesWithLoot.Add(target);
						ref var mobLoot = ref world.CreateSimpleEntity<RequestLootSpawn>();
						++fragCount.Value;
						ref var uiRequest = ref world.CreateSimpleEntity<RequestUpdateFragCountComponent>();
						mobLoot.SourceEntity = target;
						mobLoot.Source = RequestSpawnSource.Mob;
						mobLoot.PossibleLoots = mob.Config.PossibleLoots;
						mobLoot.Position = mob.Value.transform.position;
						// A tick killed on a wall / in a leap / on the player: the drop goes to the floor under it.
						if (tickPool.Has(target))
							mobLoot.Position = TickSystem.GroundSpot(tickPool.Get(target), mobLoot.Position);
						// Elite grenadier: blows up like its grenade (GrenadierMobConfig.ExplodeOnDeath).
						if (mob.Config is GrenadierMobConfig { ExplodeOnDeath: true } grenadier)
							RequestDeathBlast(world, grenadier, mob.Value.transform.position);
					}

				}

				if (requestDamageComponent.DamageModifiers != null)
				{
					var tryapplyModifierPool = world.GetPool<TryApplyModifierComponent>();
					foreach (var modifier in requestDamageComponent.DamageModifiers)
					{
						tryapplyModifierPool.Add(world.NewEntity()) = new TryApplyModifierComponent
						{
							Target = world.PackEntity(target),
							Modifier = modifier
						};
					}
				}

				requestDamagePool.Del(requestEntity);
			}
			#endregion

			#region Handling zombie health
			var mobFilter = world.Filter<MobComponent>().Inc<HealthComponent>().End();
			foreach (var mobEntity in mobFilter)
			{
				if (!mobPool.Has(mobEntity) || !healthPool.Has(mobEntity))
					continue;
				ref var mobComponent = ref mobPool.Get(mobEntity);
				ref var healthComponent = ref healthPool.Get(mobEntity);

				var position = mobComponent.Value.transform.position;

				if (healthComponent.CurrentHealth <= 0)
				{
					var deadMob = mobComponent.Value;
					float deathAnimTime = mobComponent.Config != null ? mobComponent.Config.DeathAnimationTime : 0f;

					// Liquidator (T-013): its own fall, the body stays; never pooled.
					if (world.GetPool<LiquidatorComponent>().Has(mobEntity))
						LiquidatorSystem.Die(world, mobEntity);
					// Skinned mob with a death animation: the entity dies now (below), the view lingers to play
					// "die" and is pooled later by DyingMobSystem. VAT mobs have no live Animator → instant.
					else if (deathAnimTime > 0f && deadMob.Animator != null && !crowdPool.Has(mobEntity))
					{
						if (deadMob.Collider != null)
							deadMob.Collider.enabled = false;
						deadMob.ValueBar?.SetVisible(false);
						deadMob.Animator.SetAnimation(Scene.Animation.AnimationType.Die);

						ref var dying = ref world.GetPool<DyingMobComponent>().Add(world.NewEntity());
						dying.Value = deadMob;
						dying.Timer = deathAnimTime;
						dying.Keep = mobComponent.Config.KeepBody;
						if (dying.Keep && deadMob.TryGetComponent<UnityEngine.AI.NavMeshAgent>(out var agent))
							agent.enabled = false; // nobody walks around the body
						if (deadMob.TryGetComponent<BossCharge>(out var charge))
							charge.HideTelegraph(); // died before the run
					}
					else
					{
						DyingMobSystem.ReturnToPool(world, deadMob);
					}

					// Mold blob: split into smaller blobs / pop into gas (MoldBlobSystem, same frame).
					if (mobComponent.Config is MoldBlobConfig blobConfig)
					{
						ref var split = ref world.CreateSimpleEntity<MoldSplitRequestComponent>();
						split.Config = blobConfig;
						split.Position = position;
						split.Scale = blobConfig.Scale;
						split.Extra = world.GetPool<ExtraMobComponent>().Has(mobEntity);
					}

					//Request Effect (per-mob-type death effect, fallback to the shared "zombie_dead")
					var deathEffectId = mobComponent.Config != null ? mobComponent.Config.DeathEffectId : null;
					ref var effectRequest = ref world.CreateSimpleEntity<RequestEffectComponent>();
					effectRequest.EffectId = string.IsNullOrEmpty(deathEffectId) ? "zombie_dead" : deathEffectId;
					effectRequest.Position = position;

					world.DelEntity(mobEntity);
				}
			}
			#endregion
		}

		private static void CountPlayerDamage(EcsWorld world, string cause, float damage)
		{
			if (!world.TryGetAsSingleton<PlayerDamageStatsComponent>(out _))
				world.CreateSimpleEntity<PlayerDamageStatsComponent>();
			ref var stats = ref world.GetAsSingleton<PlayerDamageStatsComponent>();
			stats.ByCause ??= new Dictionary<string, float>();
			stats.LastCause = string.IsNullOrEmpty(cause) ? "other" : cause;
			stats.ByCause.TryGetValue(stats.LastCause, out float sum);
			stats.ByCause[stats.LastCause] = sum + damage;
		}

		// Death blast of a mob (GrenadierMobConfig.ExplodeOnDeath): the explosion of its grenade, shrapnel of the enemy team.
		private static void RequestDeathBlast(EcsWorld world, GrenadierMobConfig config, Vector3 position)
		{
			var grenade = config.DeathGrenade;
			if (grenade == null)
				return;
			ref var explosion = ref world.CreateSimpleEntity<RequestExplosionComponent>();
			explosion.Position = position;
			explosion.Radius = grenade.Radius;
			explosion.MaxDamage = grenade.MaxDamage;
			explosion.MinDamage = grenade.MinDamage;
			explosion.Delay = config.DeathFuse;
			explosion.EffectId = grenade.ExplosionEffectId;
			explosion.MobDamageScale = grenade.MobDamageScale;
			explosion.PlayerDamageScale = grenade.PlayerDamageScale;
			explosion.ShrapnelGun = grenade.ShrapnelGun;
			explosion.ShrapnelCount = grenade.ShrapnelGun != null ? grenade.ShrapnelCount : 0;
			explosion.ShrapnelTeam = BulletTeam.Enemy;
			explosion.Cause = config.Id;
		}
	}
}
