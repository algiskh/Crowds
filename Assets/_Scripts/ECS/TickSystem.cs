using System.Collections.Generic;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using Scene.Animation;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Tick jumper (Docs/TickMobFeature.md, TickMobConfig). Registered after RangedAttackerSystem, before MoveSystem.
	///
	///  • Crawl       — regular pathfinding. Player within LeapRange with a clear straight line on the navmesh and the
	///                  cooldown over → Windup.
	///  • Windup      — stands, faces the landing point (the player's spot at the windup start, ring on the floor);
	///                  the jump clip starts in its last third (crouch → push-off) → Leap.
	///  • Leap        — kinematic arc (agent off). Lands: player within LandRadius and a free slot → Latched; else
	///                  Stunned (miss). Climb-down leaps just crawl on; knocked-off ones are stunned.
	///  • Latched     — parented to the player's chest (slots 0, 1 — back) or head (slot 2, the last one). Each one
	///                  poisons (LatchDamage / LatchInterval) and slows (LatchSlow, multiplies). A landed player melee
	///                  swing shakes off one (head first); any hit (a grenade) knocks it off; drops off after LatchDuration.
	///  • Stunned     — on its back (fallen clip), damage ×StunDamageMultiplier (DamageSystem) → Crawl.
	///  • Perched     — spawned on a wall by a <see cref="TickPerch"/> when its stage starts (player far away). Above the
	///                  line of fire: plain shots pass under it, aimed ones pitch up (WeaponFireSystem). Player closer than
	///                  PerchTrigger in front of the wall → PerchWindup → Leap. Damaged → falls (Knocked). Waited
	///                  PerchMaxTime → climbs down and crawls (a wave never waits on a forgotten ambush).
	/// Outside Crawl the mob has no path components and its NavMeshAgent is off (else the agent snaps it to the floor).
	/// </summary>
	public sealed class TickSystem : IEcsRunSystem
	{
		private const float JumpPushOff = 0.33f; // s into the jump clip where it pushes off (frame 10 of 30 fps)
		private const float RingHeight = 0.04f;
		private const float WallOffset = 0.3f;   // body centre in front of the wall face, m
		// The contact bite works once the leap cooldown has this much left (or less), s.
		private const float ContactCooldownLeft = 1.5f;

		private readonly EcsCustomInject<SoundHolder> _sounds = default;
		private readonly EcsCustomInject<SfxPlayer> _sfx = default;

		private static readonly int MoveSpeedId = Animator.StringToHash("MoveSpeed");

		private DifficultyStage _lastStage;
		private TickPerch[] _perches;
		private readonly bool[] _slots = new bool[3];
		private readonly Dictionary<GameObject, Stack<GameObject>> _ringPool = new();
		private readonly List<(GameObject prefab, GameObject ring)> _ringsLive = new();
		private readonly HashSet<GameObject> _ringsUsed = new();
		private Transform _ringParent;

		/// <summary>States in which the tick stands on the floor (blob shadow under it).</summary>
		public static bool OnFloor(TickState state) =>
			state == TickState.Crawl || state == TickState.Windup || state == TickState.Stunned;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<PlayerComponent>(out var playerSingleton) || playerSingleton.Value == null)
				return;
			var player = playerSingleton.Value;
			float dt = world.GameDeltaTime();

			SpawnPerched(world, player.transform.position);

			var tickPool = world.GetPool<TickComponent>();
			var filter = world.Filter<TickComponent>().Inc<MobComponent>().End();
			bool strike = ConsumeMeleeStrikes(world);
			if (filter.GetEntitiesCount() == 0)
			{
				ReleaseUnusedRings();
				return;
			}
			if (dt <= 0f)
			{
				KeepRings(world, filter, tickPool);
				PauseAudio(filter, tickPool, true);
				return;
			}
			PauseAudio(filter, tickPool, false);

			var mobPool = world.GetPool<MobComponent>();
			var healthPool = world.GetPool<HealthComponent>();
			var animPool = world.GetPool<AnimationStateComponent>();
			var movePool = world.GetPool<MoveComponent>();
			var playerPos = player.transform.position;
			bool playerDown = IsPlayerDown(world);

			// Occupied slots on the player.
			for (int i = 0; i < _slots.Length; i++)
				_slots[i] = false;
			foreach (int e in filter)
			{
				ref var t = ref tickPool.Get(e);
				if (t.State == TickState.Latched && t.Slot >= 0 && t.Slot < _slots.Length)
					_slots[t.Slot] = true;
			}
			// A landed melee swing shakes off one tick: the head one first, then the back ones.
			int shakeSlot = -1;
			if (strike)
				for (int i = _slots.Length - 1; i >= 0 && shakeSlot < 0; i--)
					if (_slots[i])
						shakeSlot = i;

			_ringsUsed.Clear();
			foreach (int entity in filter)
			{
				ref var tick = ref tickPool.Get(entity);
				ref var mob = ref mobPool.Get(entity);
				if (mob.Value == null || !mob.Value.gameObject.activeSelf || tick.Config == null)
					continue;
				var cfg = tick.Config;
				var t = mob.Value.transform;
				ref var move = ref movePool.Get(entity);

				float health = healthPool.Has(entity) ? healthPool.Get(entity).CurrentHealth : tick.LastHealth;
				bool damaged = health < tick.LastHealth - 0.01f;
				tick.LastHealth = health;
				tick.Cooldown -= dt;

				switch (tick.State)
				{
					case TickState.Crawl:
					{
						UpdateMoveClip(ref tick, move, entity, world);
						Request(animPool, entity, AnimationType.Run);
						if (playerDown)
							break;
						// Contact bite comes back before the leap does (right after a miss / drop the player can walk away).
						if (tick.Cooldown <= ContactCooldownLeft &&
						    TryContactLatch(world, entity, ref tick, ref mob, t, playerPos, animPool))
							break;
						if (tick.Cooldown > 0f)
							break;
						var pos = t.position;
						Vector3 flat = playerPos - pos;
						flat.y = 0f;
						float d = flat.magnitude;
						if (d < cfg.LeapRange.x || d > cfg.LeapRange.y)
							break;
						if (!NavMesh.SamplePosition(playerPos, out var onMesh, 1.5f, NavMesh.AllAreas))
							break;
						if (NavMesh.Raycast(pos, onMesh.position, out _, NavMesh.AllAreas))
							break; // no straight clear line (wall, gap) — keep crawling
						BeginWindup(world, entity, ref tick, t, onMesh.position, cfg.Windup, TickState.Windup, animPool);
						break;
					}

					case TickState.Windup:
					case TickState.PerchWindup:
					{
						Stop(world, entity, ref move);
						tick.Timer -= dt;
						// Walked right into a tick winding up on the ground: it bites on at once.
						if (tick.State == TickState.Windup && !playerDown &&
						    TryContactLatch(world, entity, ref tick, ref mob, t, playerPos, animPool))
							break;
						UseRing(ref tick, cfg, tick.To, 1f - tick.Timer / Mathf.Max(0.01f, WindupOf(tick)));
						if (damaged && tick.State == TickState.PerchWindup)
						{
							KnockOff(ref tick, t);
							break;
						}
						if (tick.Timer <= JumpPushOff)
							Request(animPool, entity, AnimationType.Jump);
						if (tick.Timer <= 0f)
							BeginLeap(ref tick, t, tick.To, cfg.FlightTime, cfg.ArcHeight, TickLanding.Latch);
						break;
					}

					case TickState.Leap:
					{
						Stop(world, entity, ref move);
						if (tick.Landing == TickLanding.Latch)
							UseRing(ref tick, cfg, tick.To, 1f);
						tick.Timer -= dt;
						float k = Mathf.Clamp01(1f - tick.Timer / Mathf.Max(0.01f, tick.FlightTime));
						float arc = tick.Landing == TickLanding.Knocked ? 0.15f : cfg.ArcHeight;
						t.position = Vector3.Lerp(tick.From, tick.To, k) + Vector3.up * (4f * arc * k * (1f - k));
						// The player ran into the arc (toward the leap, on its line): caught in the air.
						if (tick.Landing == TickLanding.Latch && !playerDown && tick.Timer > 0f &&
						    TryAirLatch(world, entity, ref tick, ref mob, t, playerPos, animPool))
							break;
						if (tick.Timer > 0f)
							break;
						t.position = tick.To;
						Land(world, entity, ref tick, ref mob, t, playerPos, playerDown, animPool);
						break;
					}

					case TickState.Latched:
					{
						Stop(world, entity, ref move);
						Request(animPool, entity, AnimationType.Parasite);
						tick.Timer -= dt;
						bool shaken = shakeSlot >= 0 && tick.Slot == shakeSlot;
						if (shaken || damaged || playerDown || tick.Timer <= 0f || !t.IsChildOf(player.transform))
						{
							Detach(world, entity, ref tick, ref mob, playerPos, shaken ? cfg.DropStun + 0.5f : cfg.DropStun, animPool);
							break;
						}
						// Poison + slow, per tick (several multiply / add up).
						tick.DotTimer -= dt;
						if (tick.DotTimer <= 0f)
						{
							tick.DotTimer += cfg.LatchInterval;
							ref var dmg = ref world.CreateSimpleEntity<RequestDamageComponent>();
							dmg.Target = world.PackEntity(player.Entity);
							dmg.Damage = cfg.LatchDamage;
							dmg.IsPeriodic = true;
							dmg.Cause = cfg.Id;
							dmg.HasSource = true;
							dmg.SourcePosition = t.position;
						}
						KeepSlow(world, player, ref tick, cfg);
						break;
					}

					case TickState.Stunned:
					{
						Stop(world, entity, ref move);
						Request(animPool, entity, AnimationType.Fallen);
						tick.Timer -= dt;
						if (tick.Timer <= 0f)
							EnterCrawl(world, entity, ref tick, t);
						break;
					}

					case TickState.Perched:
					{
						Stop(world, entity, ref move);
						Request(animPool, entity, AnimationType.Idle);
						tick.Age += dt;
						if (damaged)
						{
							KnockOff(ref tick, t);
							break;
						}
						Vector3 to = playerPos - t.position;
						to.y = 0f;
						if (to.sqrMagnitude <= cfg.PerchNearDistance * cfg.PerchNearDistance)
							tick.Timer += dt;
						bool inFront = Vector3.Dot(to, tick.WallNormal) > 0.5f;
						if (!playerDown && inFront && to.magnitude <= cfg.PerchTrigger &&
						    NavMesh.SamplePosition(playerPos, out var onMesh, 1.5f, NavMesh.AllAreas))
						{
							BeginWindup(world, entity, ref tick, t, onMesh.position, cfg.PerchWindup, TickState.PerchWindup, animPool,
								faceTarget: false);
							break;
						}
						if ((tick.Timer >= cfg.PerchMaxTime || tick.Age >= cfg.PerchMaxTime * 4f) && FloorBelow(t.position, tick.WallNormal, out var down))
							BeginLeap(ref tick, t, down, 0.6f, 0.3f, TickLanding.Crawl);
						break;
					}
				}
				UpdateAudio(ref tick, mob.Value, move, playerPos, dt);
			}
			ReleaseUnusedRings();
		}

		// ---------------------------------------------------------------- transitions

		private static float WindupOf(in TickComponent tick) =>
			tick.State == TickState.PerchWindup ? tick.Config.PerchWindup : tick.Config.Windup;

		private void BeginWindup(EcsWorld world, int entity, ref TickComponent tick, Transform t, Vector3 target, float time,
			TickState state, EcsPool<AnimationStateComponent> animPool, bool faceTarget = true)
		{
			tick.State = state;
			tick.Timer = time;
			tick.To = target;
			if (state == TickState.Windup)
				ExitCrawl(world, entity, ref tick);
			if (faceTarget)
				Face(t, target - t.position);
			Request(animPool, entity, AnimationType.Idle);
		}

		private void BeginLeap(ref TickComponent tick, Transform t, Vector3 target, float time, float arc, TickLanding landing)
		{
			if (tick.Agent != null && tick.Agent.enabled)
				tick.Agent.enabled = false;
			tick.State = TickState.Leap;
			tick.From = t.position;
			tick.To = target;
			tick.FlightTime = time;
			tick.Timer = time;
			tick.Landing = landing;
			Face(t, target - t.position);
			if (landing == TickLanding.Latch)
				PlayLeapSound(tick.Config, t.position);
		}

		private void KnockOff(ref TickComponent tick, Transform t)
		{
			if (!FloorBelow(t.position, tick.WallNormal, out var floor))
				floor = t.position + tick.WallNormal * 0.8f + Vector3.down * 3f;
			BeginLeap(ref tick, t, floor, 0.45f, 0.15f, TickLanding.Knocked);
		}

		private void Land(EcsWorld world, int entity, ref TickComponent tick, ref MobComponent mob, Transform t, Vector3 playerPos,
			bool playerDown, EcsPool<AnimationStateComponent> animPool)
		{
			var cfg = tick.Config;
			tick.Ring = null; // the ring goes back to the pool (not shown any more)
			if (tick.Agent != null)
			{
				tick.Agent.enabled = true;
				tick.Agent.Warp(t.position);
			}
			Face(t, playerPos - t.position);

			if (tick.Landing == TickLanding.Crawl)
			{
				EnterCrawl(world, entity, ref tick, t);
				return;
			}
			if (tick.Landing == TickLanding.Knocked)
			{
				Stun(ref tick, cfg.KnockStun, animPool, entity);
				return;
			}

			Vector3 flat = playerPos - tick.To;
			flat.y = 0f;
			int slot = -1;
			if (!playerDown && flat.magnitude <= cfg.LandRadius)
				for (int i = 0; i < cfg.MaxLatched && slot < 0; i++)
					if (!_slots[i])
						slot = i;
			if (slot < 0)
			{
				Stun(ref tick, cfg.MissStun, animPool, entity);
				tick.Cooldown = cfg.LeapCooldown;
				return;
			}
			Attach(world, ref tick, ref mob, slot);
			_slots[slot] = true;
			Request(animPool, entity, AnimationType.Parasite);
		}

		/// <summary>
		/// Contact latch: the player stands right next to a tick on the ground → it latches into the first free slot
		/// without a leap (no slot free → nothing happens, it keeps crawling / winding up).
		/// </summary>
		private bool TryContactLatch(EcsWorld world, int entity, ref TickComponent tick, ref MobComponent mob, Transform t,
			Vector3 playerPos, EcsPool<AnimationStateComponent> animPool)
		{
			var cfg = tick.Config;
			if (cfg.ContactRadius <= 0f)
				return false;
			Vector3 flat = playerPos - t.position;
			if (Mathf.Abs(flat.y) > 1f)
				return false;
			flat.y = 0f;
			if (flat.sqrMagnitude > cfg.ContactRadius * cfg.ContactRadius)
				return false;
			int slot = -1;
			for (int i = 0; i < cfg.MaxLatched && slot < 0; i++)
				if (!_slots[i])
					slot = i;
			if (slot < 0)
				return false;
			ExitCrawl(world, entity, ref tick);
			tick.Ring = null;
			Attach(world, ref tick, ref mob, slot);
			_slots[slot] = true;
			Request(animPool, entity, AnimationType.Parasite);
			return true;
		}

		/// <summary>
		/// Mid-air catch: the flying tick passes through the player's body (flat ContactRadius, between the feet and
		/// the head) → it latches now instead of landing behind / in front of them.
		/// </summary>
		private bool TryAirLatch(EcsWorld world, int entity, ref TickComponent tick, ref MobComponent mob, Transform t,
			Vector3 playerPos, EcsPool<AnimationStateComponent> animPool)
		{
			var cfg = tick.Config;
			float radius = Mathf.Max(cfg.ContactRadius, 0.5f);
			Vector3 flat = playerPos - t.position;
			float rise = t.position.y - playerPos.y;
			if (rise < -0.3f || rise > AirLatchHeight)
				return false;
			flat.y = 0f;
			if (flat.sqrMagnitude > radius * radius)
				return false;
			int slot = -1;
			for (int i = 0; i < cfg.MaxLatched && slot < 0; i++)
				if (!_slots[i])
					slot = i;
			if (slot < 0)
				return false; // full: flies on and misses as usual
			tick.Ring = null;
			Attach(world, ref tick, ref mob, slot);
			_slots[slot] = true;
			Request(animPool, entity, AnimationType.Parasite);
			return true;
		}

		// Player body height for the mid-air catch, m.
		private const float AirLatchHeight = 2f;

		private void Stun(ref TickComponent tick, float time, EcsPool<AnimationStateComponent> animPool, int entity)
		{
			tick.State = TickState.Stunned;
			tick.Timer = time;
			Request(animPool, entity, AnimationType.Fallen);
		}

		private void EnterCrawl(EcsWorld world, int entity, ref TickComponent tick, Transform t)
		{
			tick.State = TickState.Crawl;
			if (tick.Agent != null && !tick.Agent.enabled)
			{
				tick.Agent.enabled = true;
				tick.Agent.Warp(t.position);
			}
			var recalcPool = world.GetPool<PathRecalculation>();
			if (!recalcPool.Has(entity))
			{
				ref var recalc = ref recalcPool.Add(entity);
				recalc.Interval = world.GetAsSingleton<MainHolderComponent>().Value.PathRecalculationInterval;
				// Path right away comes from the request below. LastTime must be "now": 0 made MobPathfindingSystem read
				// the whole game time as elapsed → instant "no progress / stranded" → the tick was teleported away.
				recalc.LastTime = Time.time;
				recalc.ProgressAnchor = t.position;
				recalc.NoProgressTime = 0f;
				recalc.StrandedTime = 0f;
			}
			var requestPool = world.GetPool<PathRecalculationRequest>();
			if (!requestPool.Has(entity))
				requestPool.Add(entity);
		}

		/// <summary>Leaves pathfinding: no path, no recalculation (MoveSystem would drive it along an old path).</summary>
		private static void ExitCrawl(EcsWorld world, int entity, ref TickComponent tick)
		{
			var pathPool = world.GetPool<MovePath>();
			if (pathPool.Has(entity))
				pathPool.Del(entity);
			var recalcPool = world.GetPool<PathRecalculation>();
			if (recalcPool.Has(entity))
				recalcPool.Del(entity);
			var requestPool = world.GetPool<PathRecalculationRequest>();
			if (requestPool.Has(entity))
				requestPool.Del(entity);
		}

		private static void Stop(EcsWorld world, int entity, ref MoveComponent move)
		{
			move.Direction = Vector3.zero;
			var pathPool = world.GetPool<MovePath>();
			if (pathPool.Has(entity))
				pathPool.Del(entity);
		}

		// ---------------------------------------------------------------- riding the player

		// How far behind the chest bone a back tick sits (its pivot), m.
		private const float BackOffset = 0.15f;

		private static void Attach(EcsWorld world, ref TickComponent tick, ref MobComponent mob, int slot)
		{
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			var root = player.transform;
			var cfg = tick.Config;
			var t = mob.Value.transform;
			tick.State = TickState.Latched;
			tick.Slot = slot;
			tick.Timer = cfg.LatchDuration;
			tick.DotTimer = cfg.LatchInterval * 0.5f;
			if (tick.Agent != null)
				tick.Agent.enabled = false;
			if (mob.Value.Collider != null)
				mob.Value.Collider.enabled = false; // no bullets into the player's back
			mob.Value.ValueBar?.SetVisible(false);

			Transform chest = null, head = null;
			var body = player.BodyAnimator != null ? player.BodyAnimator.Animator : null;
			if (body != null && body.isHuman)
			{
				chest = body.GetBoneTransform(HumanBodyBones.UpperChest) ?? body.GetBoneTransform(HumanBodyBones.Chest)
					?? body.GetBoneTransform(HumanBodyBones.Spine);
				head = body.GetBoneTransform(HumanBodyBones.Head);
			}
			Vector3 fwd = root.forward, right = root.right, up = Vector3.up;
			Vector3 chestPos = chest != null ? chest.position : root.position + up * 1.3f;
			Vector3 headPos = head != null ? head.position : root.position + up * 1.7f;
			Vector3 position;
			Quaternion rotation;
			Transform parent;
			if (slot < 2)
			{
				// On the back: belly to the player, head up toward the neck; the two sit side by side, one lower.
				float side = slot == 0 ? 0.11f : -0.11f;
				position = chestPos - fwd * BackOffset + right * side + up * (slot == 0 ? 0.04f : -0.16f);
				rotation = Quaternion.LookRotation(up, -fwd) * Quaternion.Euler(0f, 0f, slot == 0 ? 12f : -12f);
				parent = chest != null ? chest : root;
			}
			else
			{
				// On the head, the last slot: jaws forward over the forehead.
				position = headPos + up * 0.12f - fwd * 0.04f;
				rotation = Quaternion.LookRotation(fwd, up);
				parent = head != null ? head : root;
			}
			t.SetPositionAndRotation(position, rotation);
			t.localScale = Vector3.one * cfg.Scale * cfg.LatchedScale;
			t.SetParent(parent, true);
		}

		private void Detach(EcsWorld world, int entity, ref TickComponent tick, ref MobComponent mob, Vector3 playerPos,
			float stun, EcsPool<AnimationStateComponent> animPool)
		{
			var t = mob.Value.transform;
			ref var mobPool = ref world.GetAsSingleton<MobPoolComponent>();
			t.SetParent(mobPool.Parent, true);
			t.localScale = Vector3.one * tick.Config.Scale;
			// Thrown off to the side, back on the navmesh.
			var dir = Random.insideUnitCircle.normalized;
			var spot = playerPos + new Vector3(dir.x, 0f, dir.y) * 1.4f;
			if (NavMesh.SamplePosition(spot, out var hit, 2f, NavMesh.AllAreas) ||
			    NavMesh.SamplePosition(playerPos, out hit, 2f, NavMesh.AllAreas))
				spot = hit.position;
			t.position = spot;
			t.rotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
			if (tick.Agent != null)
			{
				tick.Agent.enabled = true;
				tick.Agent.Warp(spot);
			}
			if (mob.Value.Collider != null)
				mob.Value.Collider.enabled = true;
			mob.Value.ValueBar?.SetVisible(true);
			tick.Slot = -1;
			tick.Cooldown = tick.Config.LeapCooldown;
			if (tick.Slow != null)
				tick.Slow.Lifetime = 0f; // ModifiersSystem drops it
			Stun(ref tick, stun, animPool, entity);
		}

		private static void KeepSlow(EcsWorld world, Player player, ref TickComponent tick, TickMobConfig cfg)
		{
			var modifierPool = world.GetPool<ModifierOwnerComponent>();
			if (!modifierPool.Has(player.Entity))
				return;
			ref var owner = ref modifierPool.Get(player.Entity);
			tick.Slow ??= new SpeedModifier { Id = ModifierConstants.SpeedTickLatch, Source = BuffSource.Mob };
			tick.Slow.Value = cfg.LatchSlow;
			tick.Slow.Lifetime = 0.25f; // refreshed every frame while latched; expires on its own after a detach
			if (owner.Modifiers != null && !owner.Modifiers.Contains(tick.Slow))
				owner.Modifiers.Add(tick.Slow);
		}

		private static bool IsPlayerDown(EcsWorld world)
		{
			if (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
				return true;
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			var healthPool = world.GetPool<HealthComponent>();
			return healthPool.Has(player.Entity) && healthPool.Get(player.Entity).CurrentHealth <= 0f;
		}

		private static bool ConsumeMeleeStrikes(EcsWorld world)
		{
			var filter = world.Filter<PlayerMeleeStrikeEventComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return false;
			world.DeleteAllWith<PlayerMeleeStrikeEventComponent>();
			return true;
		}

		// ---------------------------------------------------------------- wall ambush

		private void SpawnPerched(EcsWorld world, Vector3 playerPos)
		{
			if (!world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) || difficulty.Stage == null)
				return;
			if (ReferenceEquals(difficulty.Stage, _lastStage))
				return;
			_lastStage = difficulty.Stage;
			_perches = Object.FindObjectsByType<TickPerch>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
			if (_perches.Length == 0)
				return;

			var holder = world.GetAsSingleton<MainHolderComponent>().Value.MobConfigHolder;
			var level = difficulty.Stage.DifficultyLevel;
			int spawned = 0, near = 0, noFloor = 0;
			foreach (var perch in _perches)
			{
				if (perch == null || !perch.HasStage(level) || Random.value > perch.Chance)
					continue;
				if (holder.GetConfigById(perch.MobId) is not TickMobConfig cfg)
				{
					Debug.LogWarning($"[Tick] Perch {perch.name}: '{perch.MobId}' is not a TickMobConfig");
					continue;
				}
				var p = perch.transform;
				Vector3 flat = p.position - playerPos;
				flat.y = 0f;
				if (flat.magnitude < cfg.PerchSpawnDistance)
				{
					near++;
					continue;
				}
				if (!FloorBelow(p.position, p.forward, out var floor))
				{
					noFloor++;
					Debug.LogWarning($"[Tick] Perch {perch.name} at {p.position}: no navmesh floor below — skipped");
					continue;
				}

				int entity = MobSpawnSystem.CreateMob(world, cfg, floor);
				ref var tick = ref world.GetPool<TickComponent>().Get(entity);
				ref var mob = ref world.GetPool<MobComponent>().Get(entity);
				ExitCrawl(world, entity, ref tick);
				if (tick.Agent != null)
					tick.Agent.enabled = false;
				Vector3 normal = p.forward;
				normal.y = 0f;
				normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.forward;
				tick.State = TickState.Perched;
				tick.Timer = 0f;
				tick.Age = 0f;
				tick.WallNormal = normal;
				spawned++;
				// Belly to the wall, head down.
				mob.Value.transform.SetPositionAndRotation(p.position + normal * WallOffset,
					Quaternion.LookRotation(Vector3.down, normal));
				ref var anim = ref Animation(world, entity);
				anim.Requested = AnimationType.Idle;
			}
			if (spawned + near + noFloor > 0)
				Debug.Log($"[Tick] stage {level}: {spawned} tick(s) on the walls, {near} perch(es) skipped (player too close), {noFloor} without floor");
		}

		/// <summary>Navmesh point at the foot of the wall under a perch.</summary>
		/// <summary>
		/// Where a tick's loot lands: on the floor under it. A tick on a wall, in the air or on the player dies above
		/// the floor — its drop would hang there (DamageSystem).
		/// </summary>
		public static Vector3 GroundSpot(in TickComponent tick, Vector3 position)
		{
			if (OnFloor(tick.State))
				return position;
			if ((tick.State == TickState.Perched || tick.State == TickState.PerchWindup) &&
			    FloorBelow(position, tick.WallNormal, out var floor))
				return floor;
			var probe = position + Vector3.down * 2f;
			if (NavMesh.SamplePosition(probe, out var hit, 4f, NavMesh.AllAreas))
				return hit.position;
			if (Physics.Raycast(position + Vector3.up * 0.1f, Vector3.down, out var rayHit, 20f, ~0, QueryTriggerInteraction.Ignore))
				return rayHit.point;
			return position;
		}

		private static bool FloorBelow(Vector3 perch, Vector3 normal, out Vector3 floor)
		{
			normal.y = 0f;
			var probe = perch + normal.normalized * 1f;
			probe.y -= 2.5f;
			if (NavMesh.SamplePosition(probe, out var hit, 4f, NavMesh.AllAreas))
			{
				floor = hit.position;
				return true;
			}
			floor = default;
			return false;
		}

		// ---------------------------------------------------------------- view

		private static void UpdateMoveClip(ref TickComponent tick, in MoveComponent move, int entity, EcsWorld world)
		{
			if (tick.Animator == null || !tick.Animator.isActiveAndEnabled)
				return;
			float speed = move.Direction.sqrMagnitude > 1e-4f ? move.Speed : 0f;
			var modifierPool = world.GetPool<ModifierOwnerComponent>();
			if (modifierPool.Has(entity))
				speed *= modifierPool.Get(entity).GetModifier<SpeedModifier>();
			tick.Animator.SetFloat(MoveSpeedId, Mathf.Clamp(speed / tick.Config.MoveClipSpeed, 0.25f, 6f));
		}

		private static void Face(Transform t, Vector3 dir)
		{
			dir.y = 0f;
			if (dir.sqrMagnitude > 1e-4f)
				t.rotation = Quaternion.LookRotation(dir.normalized);
		}

		private static void Request(EcsPool<AnimationStateComponent> pool, int entity, AnimationType type)
		{
			ref var anim = ref pool.Has(entity) ? ref pool.Get(entity) : ref pool.Add(entity);
			anim.Requested = type;
		}

		private static ref AnimationStateComponent Animation(EcsWorld world, int entity)
		{
			var pool = world.GetPool<AnimationStateComponent>();
			return ref pool.Has(entity) ? ref pool.Get(entity) : ref pool.Add(entity);
		}

		private void PlayLeapSound(TickMobConfig cfg, Vector3 position)
		{
			if (string.IsNullOrEmpty(cfg.LeapSoundId) || _sounds.Value == null || _sfx.Value == null)
				return;
			var clip = _sounds.Value.GetClip(cfg.LeapSoundId);
			if (clip != null)
				_sfx.Value.Play(cfg.LeapSoundId, clip, position);
		}

		// ---------------------------------------------------------------- own sounds

		// Per tick two AudioSources on a child of the instance (kept across pool reuse): Loop = walk while crawling,
		// Voice = idle chatter (crawl / wall), bites while latched (first one on latching), stunned on its back (faded
		// out when it gets up). The death scream is the "tick_dead" effect. Few ticks live at once: no voice pool.
		private const string AudioChild = "TickAudio";
		private const int MaxChatter = 2;          // ticks chattering at the same time
		private const float StunFadeTime = 0.3f;   // s, the stunned clip fades when the tick is back on its legs
		private readonly float[] _chatterEnds = new float[MaxChatter];
		private bool _audioPaused;

		private void UpdateAudio(ref TickComponent tick, Mob mob, in MoveComponent move, Vector3 playerPos, float dt)
		{
			var cfg = tick.Config;
			if (tick.Voice == null && !SetUpAudio(ref tick, mob, cfg))
				return;
			var voice = tick.Voice;

			if (tick.State != tick.SoundState)
			{
				tick.SoundState = tick.State;
				switch (tick.State)
				{
					case TickState.Latched:
						tick.VoiceTimer = PlayBite(voice, cfg);
						break;
					case TickState.Stunned:
						Play(voice, cfg.StunnedSound, cfg.VoiceVolume, 1f);
						break;
					case TickState.Crawl:
					case TickState.Perched:
						tick.VoiceTimer = Random.Range(cfg.IdleGap.x, cfg.IdleGap.y) * 0.5f;
						break;
				}
			}

			// Back on its legs: the rest of the stunned clip fades out.
			if (tick.State != TickState.Stunned && voice.isPlaying && voice.clip == cfg.StunnedSound && voice.clip != null)
			{
				voice.volume -= cfg.VoiceVolume * dt / StunFadeTime;
				if (voice.volume <= 0.01f)
					voice.Stop();
			}

			tick.VoiceTimer -= dt;
			switch (tick.State)
			{
				case TickState.Latched:
					if (tick.VoiceTimer <= 0f)
						tick.VoiceTimer = PlayBite(voice, cfg);
					break;
				case TickState.Crawl:
				case TickState.Perched:
				case TickState.PerchWindup:
					if (tick.VoiceTimer > 0f || cfg.IdleSound == null || voice.isPlaying)
						break;
					Vector3 flat = playerPos - mob.transform.position;
					flat.y = 0f;
					if (flat.sqrMagnitude > cfg.SoundMaxDistance * cfg.SoundMaxDistance || !TakeChatterSlot(cfg.IdleSound.length))
					{
						tick.VoiceTimer = 0.5f; // out of earshot / enough chatter around: ask again soon
						break;
					}
					Play(voice, cfg.IdleSound, cfg.VoiceVolume, Random.Range(0.92f, 1.08f));
					tick.VoiceTimer = cfg.IdleSound.length + Random.Range(cfg.IdleGap.x, cfg.IdleGap.y);
					break;
			}

			// Walk loop while crawling and moving; pitch follows the speed.
			var loop = tick.Loop;
			bool walking = tick.State == TickState.Crawl && loop.clip != null &&
			               move.Direction.sqrMagnitude > 1e-4f && move.Speed > 0.05f;
			if (walking)
			{
				loop.pitch = Mathf.Clamp(move.Speed / Mathf.Max(0.1f, cfg.Speed), 0.8f, 1.25f);
				if (!loop.isPlaying)
				{
					loop.time = Random.Range(0f, loop.clip.length * 0.9f); // several ticks don't step in sync
					loop.Play();
				}
			}
			else if (loop.isPlaying)
				loop.Stop();
		}

		private static bool SetUpAudio(ref TickComponent tick, Mob mob, TickMobConfig cfg)
		{
			if (mob == null)
				return false;
			var root = mob.transform;
			var holder = root.Find(AudioChild);
			if (holder == null)
			{
				holder = new GameObject(AudioChild).transform;
				holder.SetParent(root, false);
				holder.gameObject.AddComponent<AudioSource>();
				holder.gameObject.AddComponent<AudioSource>();
			}
			var sources = holder.GetComponents<AudioSource>();
			if (sources.Length < 2)
				return false;
			foreach (var source in sources)
			{
				source.playOnAwake = false;
				source.spatialBlend = 1f;
				source.rolloffMode = AudioRolloffMode.Linear;
				source.minDistance = cfg.SoundMinDistance;
				source.maxDistance = cfg.SoundMaxDistance;
				source.dopplerLevel = 0f;
				source.priority = 160;
				source.Stop();
			}
			tick.Loop = sources[0];
			tick.Loop.loop = true;
			tick.Loop.clip = cfg.WalkSound;
			tick.Loop.volume = cfg.WalkVolume;
			tick.Voice = sources[1];
			tick.Voice.loop = false;
			tick.Voice.volume = cfg.VoiceVolume;
			// A fresh instance (pool reuse): enter the current state's sounds on this frame.
			tick.SoundState = (TickState)(-1);
			return true;
		}

		/// <summary>Plays a random bite; returns the time until the next one.</summary>
		private static float PlayBite(AudioSource voice, TickMobConfig cfg)
		{
			var clips = cfg.BiteSounds;
			if (clips == null || clips.Length == 0)
				return 1f;
			var clip = clips[Random.Range(0, clips.Length)];
			if (clip == null)
				return 1f;
			Play(voice, clip, cfg.VoiceVolume, Random.Range(0.94f, 1.06f));
			return clip.length + Random.Range(cfg.BiteGap.x, cfg.BiteGap.y);
		}

		private static void Play(AudioSource source, AudioClip clip, float volume, float pitch)
		{
			if (clip == null)
				return;
			source.Stop();
			source.clip = clip;
			source.volume = volume;
			source.pitch = pitch;
			source.Play();
		}

		private bool TakeChatterSlot(float length)
		{
			float now = Time.time;
			for (int i = 0; i < _chatterEnds.Length; i++)
				if (_chatterEnds[i] <= now)
				{
					_chatterEnds[i] = now + length;
					return true;
				}
			return false;
		}

		// Pause menu / perk cards: the ticks' own sources hold and resume with the world (SfxPlayer does the same).
		private void PauseAudio(EcsFilter filter, EcsPool<TickComponent> pool, bool paused)
		{
			if (_audioPaused == paused)
				return;
			_audioPaused = paused;
			foreach (int e in filter)
			{
				ref var tick = ref pool.Get(e);
				if (tick.Voice == null)
					continue;
				if (paused)
				{
					tick.Voice.Pause();
					tick.Loop.Pause();
				}
				else
				{
					tick.Voice.UnPause();
					tick.Loop.UnPause();
				}
			}
		}

		// ---------------------------------------------------------------- telegraph ring (pooled)

		/// <summary>Shows the tick's ring at <paramref name="at"/>; <paramref name="grow"/> 0..1 over the windup.</summary>
		private void UseRing(ref TickComponent tick, TickMobConfig cfg, Vector3 at, float grow)
		{
			if (cfg.TargetRing == null || !DifficultyRules.EnemyLandingMarkers)
				return;
			if (tick.Ring == null || !tick.Ring.activeSelf)
				tick.Ring = TakeRing(cfg.TargetRing);
			var ring = tick.Ring;
			_ringsUsed.Add(ring);
			ring.transform.position = at + Vector3.up * RingHeight;
			float size = cfg.LandRadius * 2f * Mathf.Lerp(1.35f, 1f, Mathf.Clamp01(grow));
			ring.transform.localScale = new Vector3(size, size, size);
		}

		private GameObject TakeRing(GameObject prefab)
		{
			if (_ringParent == null)
				_ringParent = new GameObject("TickRings").transform;
			GameObject ring;
			if (_ringPool.TryGetValue(prefab, out var stack) && stack.Count > 0)
				ring = stack.Pop();
			else
				ring = Object.Instantiate(prefab, _ringParent);
			ring.SetActive(true);
			_ringsLive.Add((prefab, ring));
			return ring;
		}

		// While paused rings stay as they are.
		private void KeepRings(EcsWorld world, EcsFilter filter, EcsPool<TickComponent> pool)
		{
			_ringsUsed.Clear();
			foreach (int e in filter)
			{
				var ring = pool.Get(e).Ring;
				if (ring != null)
					_ringsUsed.Add(ring);
			}
			ReleaseUnusedRings();
		}

		// A ring nobody showed this frame (leap over, tick dead) goes back to the pool. The tick's Ring field is cleared
		// lazily: a stale reference is only compared, and TakeRing hands out a fresh one when it is inactive.
		private void ReleaseUnusedRings()
		{
			for (int i = _ringsLive.Count - 1; i >= 0; i--)
			{
				var (prefab, ring) = _ringsLive[i];
				if (ring != null && _ringsUsed.Contains(ring))
					continue;
				_ringsLive.RemoveAt(i);
				if (ring == null)
					continue;
				ring.SetActive(false);
				if (!_ringPool.TryGetValue(prefab, out var stack))
					_ringPool[prefab] = stack = new Stack<GameObject>();
				stack.Push(ring);
			}
		}
	}
}
