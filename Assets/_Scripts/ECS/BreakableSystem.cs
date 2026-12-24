using System.Collections.Generic;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Breakable environment. Damage arrives via the regular RequestDamageComponent (from bullets/explosions/melee —
	/// gated by the source at the damage sites), and this system pass:
	///  1) deals mob contact damage (MobContact source) — on a cooldown, to avoid spamming;
	///  2) at HP<=0 plays out the destruction: staged effects at mesh points, scatters loot with
	///     spread, applies the outcome (Vanish/Debris) and makes nearby mobs repath
	///     (the carving obstacle disappeared/changed — no navmesh rebaking).
	/// Runs right after DamageSystem (HP already applied) and before LootSystem/EffectsSystem
	/// (so their requests are processed the same frame). See Docs/BreakableFeature.md.
	/// </summary>
	public sealed class BreakableSystem : IEcsRunSystem
	{
		private const int CONTACT_BUFFER = 16;
		private const float CONTACT_COOLDOWN = 0.5f;   // seconds between contact-damage ticks per object
		private const float REPATH_RADIUS = 8f;        // radius in which mobs get a force-repath on destruction
		private const float GOLDEN_ANGLE = 2.399963f;  // radians (~137.5°) — even loot spread
		private const float HIT_DURATION = 0.25f;      // wobble of the intact visual after a hit
		private const float HIT_FX_INTERVAL = 0.08f;   // min seconds between hit VFX per object (SMG/shotgun spam)

		private readonly Collider[] _contactBuffer = new Collider[CONTACT_BUFFER];
		private readonly Dictionary<Collider, int> _mobColliderMap = new Dictionary<Collider, int>(64);
		// Loot tables without their weapon entries (cached per table): at most one weapon per broken object.
		private readonly Dictionary<PossibleLoot[], PossibleLoot[]> _noWeaponTables = new();

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			if (pauseState.IsPaused)
				return;

			var breakablePool = world.GetPool<BreakableComponent>();
			var healthPool = world.GetPool<HealthComponent>();
			var mobPool = world.GetPool<MobComponent>();
			var colliderPool = world.GetPool<ColliderComponent>();

			var filter = world.Filter<BreakableComponent>().Inc<HealthComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return;

			int mobMask = ~0;
			if (world.TryGetAsSingleton<MainHolderComponent>(out var mainHolder) && mainHolder.Value != null)
				mobMask = mainHolder.Value.MobLayerMask.value;

			HandleMobContact(world, filter, breakablePool, mobPool, colliderPool, mobMask);
			UpdateHitFeedback(world, filter, breakablePool, healthPool);

			// Destruction: deleting the entity during filter iteration is fine in this EcsLite version
			// (same pattern as in DamageSystem "Handling zombie health").
			foreach (var entity in filter)
			{
				ref var health = ref healthPool.Get(entity);
				if (health.CurrentHealth > 0f)
					continue;

				ref var breakable = ref breakablePool.Get(entity);
				Destroy(world, entity, ref breakable);
			}
		}

		// MobContact source: mobs "breaking through" the object by contact. We check only objects
		// with this source enabled; the mob map is built lazily, once per frame.
		private void HandleMobContact(EcsWorld world, EcsFilter filter, EcsPool<BreakableComponent> breakablePool,
			EcsPool<MobComponent> mobPool, EcsPool<ColliderComponent> colliderPool, int mobMask)
		{
			bool mapBuilt = false;

			foreach (var entity in filter)
			{
				ref var breakable = ref breakablePool.Get(entity);
				if (breakable.Config == null || !breakable.Config.CanBeDamagedBy(BreakableDamageSources.MobContact))
					continue;

				if (breakable.ContactCooldown > 0f)
				{
					breakable.ContactCooldown -= Time.deltaTime;
					continue;
				}

				var view = breakable.Value;
				if (view == null || view.Collider == null)
					continue;

				if (!mapBuilt)
				{
					BuildMobColliderMap(world, mobPool, colliderPool);
					mapBuilt = true;
				}
				if (_mobColliderMap.Count == 0)
					continue;

				var bounds = view.Collider.bounds;
				int hits = Physics.OverlapSphereNonAlloc(
					bounds.center, bounds.extents.magnitude, _contactBuffer, mobMask, QueryTriggerInteraction.Collide);

				for (int i = 0; i < hits; i++)
				{
					var col = _contactBuffer[i];
					if (col == null) continue;
					if (!_mobColliderMap.TryGetValue(col, out var mobEntity)) continue;
					if (!mobPool.Has(mobEntity)) continue;

					ref var mob = ref mobPool.Get(mobEntity);
					float dmg = mob.Config != null ? mob.Config.Damage : 0f;
					if (dmg <= 0f) continue;

					ref var damage = ref world.CreateSimpleEntity<RequestDamageComponent>();
					damage.Target = world.PackEntity(entity);
					damage.Damage = dmg;

					breakable.ContactCooldown = CONTACT_COOLDOWN;
					break;
				}
			}
		}

		// Any damage source (bullet, melee, blast, mob contact) shows the same way: a health drop since last frame
		// starts a short damped wobble of the intact visual (transform only — no material changes, batching intact)
		// and a throttled hit VFX (BreakableConfig.HitEffectId) at the hit point or the object's centre.
		private readonly EcsCustomInject<SfxPlayer> _sfx = default;
		private readonly EcsCustomInject<SoundHolder> _sounds = default;

		private void UpdateHitFeedback(EcsWorld world, EcsFilter filter, EcsPool<BreakableComponent> breakablePool,
			EcsPool<HealthComponent> healthPool)
		{
			float dt = world.GameDeltaTime();
			foreach (var entity in filter)
			{
				ref var breakable = ref breakablePool.Get(entity);
				float hp = healthPool.Get(entity).CurrentHealth;
				if (breakable.LastHealth <= 0f)
					breakable.LastHealth = hp;
				if (breakable.HitFxCooldown > 0f)
					breakable.HitFxCooldown -= dt;

				var view = breakable.Value;
				if (view != null && breakable.Config != null && breakable.Config.Id == "tick_nest" &&
				    (hp <= 0f || hp < breakable.LastHealth && breakable.HitFxCooldown <= 0f))
					_sfx.Value.Play("nest_hit", _sounds.Value.GetClip("nest_hit"), view.transform.position);
				if (hp < breakable.LastHealth - 0.001f && hp > 0f && view != null)
				{
					breakable.HitTimer = HIT_DURATION;
					if (!breakable.HasHitPoint)
						breakable.HitDirection = Vector3.zero;
					var config = breakable.Config;
					if (breakable.HitFxCooldown <= 0f && config != null && !string.IsNullOrEmpty(config.HitEffectId))
					{
						var basePos = view.transform.position;
						var pos = breakable.HasHitPoint ? breakable.HitPoint : basePos;
						pos.y = basePos.y + config.HitEffectHeight;
						ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
						fx.EffectId = config.HitEffectId;
						fx.Position = pos;
						breakable.HitFxCooldown = HIT_FX_INTERVAL;
					}
				}
				breakable.LastHealth = hp;
				breakable.HasHitPoint = false;

				if (breakable.HitTimer > 0f && view != null)
				{
					breakable.HitTimer -= dt;
					if (breakable.HitTimer > 0f)
						view.ApplyHitPose(1f - breakable.HitTimer / HIT_DURATION, breakable.HitDirection);
					else
						view.ResetHitPose();
				}
			}
		}

		private void BuildMobColliderMap(EcsWorld world, EcsPool<MobComponent> mobPool, EcsPool<ColliderComponent> colliderPool)
		{
			_mobColliderMap.Clear();
			var mobFilter = world.Filter<MobComponent>().Inc<ColliderComponent>().End();
			foreach (var mobEntity in mobFilter)
			{
				ref var col = ref colliderPool.Get(mobEntity);
				if (col.CollisionType == CollisionType.Mob && col.Value != null)
					_mobColliderMap[col.Value] = mobEntity;
			}
		}

		private void Destroy(EcsWorld world, int entity, ref BreakableComponent breakable)
		{
			var config = breakable.Config;
			var view = breakable.Value;
			Vector3 center = view != null ? view.transform.position : Vector3.zero;

			// Crate.asset uses an explosion instead of the usual box_break particle.
			if (config != null && config.HitEffectId == "box_hit" &&
			    (config.DestructionEffects == null || !System.Array.Exists(config.DestructionEffects, fx => fx != null && fx.EffectId == "box_break")))
				_sfx.Value.Play("box_break", _sounds.Value.GetClip("box_break"), center);

			// 1) Staged destruction effects (each at its own mesh point, with its own delay).
			if (config != null && config.DestructionEffects != null)
			{
				foreach (var fx in config.DestructionEffects)
				{
					if (fx == null || string.IsNullOrEmpty(fx.EffectId))
						continue;
					ref var effectRequest = ref world.CreateSimpleEntity<RequestEffectComponent>();
					effectRequest.EffectId = fx.EffectId;
					effectRequest.Position = view != null ? view.GetEffectPoint(fx.PointIndex) : center;
					effectRequest.Delay = fx.Delay;
				}
			}

			// 1b) Optional radial damage on destruction (barrels etc.): reuse the explosion
			//     system — damage falls off from center to edge, hits mobs, the player and chains into
			//     other breakables. The entity itself is deleted this frame, so the explosion won't touch it.
			if (config != null && config.DamageOnDestruction && config.DamageRadius > 0f)
			{
				ref var explosion = ref world.CreateSimpleEntity<RequestExplosionComponent>();
				explosion.Position = center;
				explosion.Radius = config.DamageRadius;
				explosion.MaxDamage = config.MaxDamage;
				explosion.MinDamage = config.MinDamage;
				explosion.MobDamageScale = config.MobDamageScale;
				explosion.PlayerDamageScale = config.PlayerDamageScale;
				explosion.EffectId = config.DamageEffectId;
				explosion.Delay = 0f;
			}

			// 2) Loot with spread: the Vogel spiral (r = spread*sqrt(i)) gives a minimum distance of ~spread
			//    between neighboring items. Each request independently passes the drop table to LootSystem.
			//    The table/count may be overridden per instance (Breakable._overrideLoot), e.g. a bonus crate.
			bool lootOverride = view != null && view.OverridesLoot;
			var lootTable = lootOverride ? view.LootTable : config != null ? config.LootTable : null;
			int lootCount = lootOverride ? view.LootCount : config != null ? config.LootCount : 0;
			if (lootTable != null && lootTable.Length > 0 && lootCount > 0)
			{
				float spread = config != null ? Mathf.Max(0f, config.LootSpread) : 0f;
				bool onVehicle = view != null && view.OnVehicle;
				Vector3 lootCenter = onVehicle ? FloorBeside(world, center) : center;
				for (int i = 0; i < lootCount; i++)
				{
					Vector3 pos = lootCenter;
					if (spread > 0f)
					{
						float r = spread * Mathf.Sqrt(i);
						float angle = i * GOLDEN_ANGLE;
						pos += new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
						if (onVehicle) // not back under the truck
							pos = NavMesh.SamplePosition(pos, out var near, 0.6f, NavMesh.AllAreas) ? near.position : lootCenter;
					}

					ref var lootRequest = ref world.CreateSimpleEntity<RequestLootSpawn>();
					lootRequest.Source = RequestSpawnSource.Breakable;
					// The Breakable entity is deleted the same frame — don't attach a source (LootSystem
					// doesn't dereference SourceEntity for non-AdditionalSpawn sources).
					lootRequest.SourceEntity = -1;
					// Only the first roll may give a weapon: several guns out of one crate / dumpster flood the floor.
					lootRequest.PossibleLoots = i == 0 ? lootTable : WithoutWeapons(lootTable);
					lootRequest.Position = pos;
				}
			}

			// 3) Outcome: debris (optionally keeps carving the navmesh) or full disappearance (navmesh is freed).
			if (view != null)
			{
				if (config != null && config.AfterDestruction == AfterDestruction.Debris)
				{
					view.ShowDebris(config.DebrisKeepsObstacle);
				}
				else
				{
					view.Vanish();
					// Runtime objects (from the pool) go back to the pool for reuse; scene ones just go dark.
					if (breakable.Pooled && config != null && !string.IsNullOrEmpty(config.Id))
						ReturnToPool(world, config.Id, view);
				}
			}

			// 4) Force-repath nearby mobs: the carving obstacle disappeared/changed — let them recalculate.
			RequestNearbyRepath(world, center);

			// 5) The entity is no longer needed: the GameObject lives on as debris, deactivated or in the pool.
			world.DelEntity(entity);
		}

		// Where the straight way from the player to a truck's cargo ends: the floor at the truck, on the player's side.
		private static Vector3 FloorBeside(EcsWorld world, Vector3 cargo)
		{
			const float maxDistance = 5f; // farther: something else is in between (a grenade over a wall)
			if (world.TryGetAsSingleton<PlayerComponent>(out var player) && player.Value != null &&
			    NavMesh.SamplePosition(player.Value.transform.position, out var start, 1.5f, NavMesh.AllAreas))
			{
				Vector3 target = new(cargo.x, start.position.y, cargo.z);
				Vector3 end = NavMesh.Raycast(start.position, target, out var edge, NavMesh.AllAreas) ? edge.position : target;
				if ((end - target).sqrMagnitude < maxDistance * maxDistance)
					return end;
			}
			return NavMesh.SamplePosition(cargo, out var near, maxDistance, NavMesh.AllAreas) ? near.position : cargo;
		}

		private static void ReturnToPool(EcsWorld world, string id, Breakable view)
		{
			ref var pool = ref world.GetAsSingleton<BreakablePoolComponent>();
			pool.Pools ??= new Dictionary<string, Stack<Breakable>>();
			if (!pool.Pools.TryGetValue(id, out var stack))
			{
				stack = new Stack<Breakable>();
				pool.Pools[id] = stack;
			}
			if (pool.Parent != null)
				view.transform.SetParent(pool.Parent);
			stack.Push(view);
		}

		// Makes mobs within REPATH_RADIUS repath (a carving obstacle appeared/disappeared).
		// Public static — called both on destruction and on runtime spawn (BreakableSpawnSystem).
		public static void RequestNearbyRepath(EcsWorld world, Vector3 center)
		{
			var mobPool = world.GetPool<MobComponent>();
			var recalcRequestPool = world.GetPool<PathRecalculationRequest>();
			var mobFilter = world.Filter<MobComponent>().Inc<PathRecalculation>().End();
			float sqrRadius = REPATH_RADIUS * REPATH_RADIUS;

			foreach (var mobEntity in mobFilter)
			{
				if (!mobPool.Has(mobEntity)) continue;
				ref var mob = ref mobPool.Get(mobEntity);
				if (mob.Value == null) continue;
				if ((mob.Value.transform.position - center).sqrMagnitude > sqrRadius) continue;
				if (!recalcRequestPool.Has(mobEntity))
					recalcRequestPool.Add(mobEntity);
			}
		}
	
		private PossibleLoot[] WithoutWeapons(PossibleLoot[] table)
		{
			if (_noWeaponTables.TryGetValue(table, out var filtered))
				return filtered;
			var list = new List<PossibleLoot>(table.Length);
			foreach (var loot in table)
				if (loot != null && loot.LootType != LootType.Weapon)
					list.Add(loot);
			filtered = list.Count == table.Length ? table : list.ToArray();
			_noWeaponTables[table] = filtered;
			return filtered;
		}
	}
}
