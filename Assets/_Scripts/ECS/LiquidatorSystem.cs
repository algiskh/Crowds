using System.Collections.Generic;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Liquidators (T-013 probe): few human enemies that fight from cover. Each one is a mob spawned from a
	/// <see cref="LiquidatorPost"/> (MobSpawnSystem.CreateMob: health bar, bullets, auto-aim, kills, loot), but without the
	/// zombie pathfinding — this system moves its NavMeshAgent:
	/// Squads appear with their stages (<see cref="LiquidatorPost.Stage"/>); during a dialogue or a story scene they stand still.
	///  • Idle  — at the post until one of them notices the player (AlertRange, or a hit); then the whole squad wakes.
	///  • Move  — runs to a claimed <see cref="LiquidatorCover"/> spot the player can't see, facing the player (strafe).
	///  • Cover — crouched, waits CoverWait, reloads; a cover the player can see (flanked) or a player too close → another one.
	///  • Peek  — takes one of the squad's MaxShooters "tokens", side-steps to the nearest spot with a line of fire, aims
	///            (AimTime — the player's window), fires a burst of Enemy bullets, goes back.
	///  • Throw — a player who stays in one place for long (CampTime) gets a grenade; then one of them flanks: a cover at
	///            a wide angle from the rest of the squad. Callouts go to the UI log ("Обхожу слева!").
	/// Roles (LiquidatorConfig.Role, T-024):
	///  • Rifleman — in pairs: covers near each other, never both reloading, one flanks and the other follows.
	///  • Gunner — Suppress: stands beside his cover, long bursts, never reloads; a hidden player gets bursts at the edge of
	///            the shelter he was heading for (a small one: both edges in turn).
	///  • Sniper — Snipe: the farthest cover with a line of fire, laser, the aim locks for a moment, one precise shot.
	/// Death: DamageSystem calls <see cref="Die"/> instead of pooling — the body stays. Registered after AllySystem,
	/// before DamageSystem. Contact damage is off for them (CollisionSystem, AllySystem). See Docs/LiquidatorFeature.md.
	/// </summary>
	public sealed class LiquidatorSystem : IEcsInitSystem, IEcsRunSystem
	{
		private const float SightHeight = 1.3f;    // standing chest / gun
		private const float CrouchSight = 0.9f;    // a crouched head
		private const float PlayerChest = 1.2f, PlayerLow = 0.7f, PlayerOverCover = 1.5f; // PlayerCrouchSystem: down / up at a low cover
		private const float RadioRange = 26f, RadioQuiet = 6f;
		private static readonly Vector2 RadioEvery = new(7f, 13f);
		private const string RadioSound = "liquidator_radio";
		private const float ArriveDistance = 0.4f;
		private const float ExposedLimit = 0.4f;   // seconds a cover may be visible before he leaves it
		private const float CheckInterval = 0.25f;
		private const float CampRadius = 4f;
		private const float CalloutInterval = 2.2f;
		private const float Spacing = 2.6f;        // two of them never share a spot
		private const float ThrowWindup = 0.75f, ThrowRecover = 0.55f;
		private const float HitReactionInterval = 0.6f;
		private const float MoveTimeout = 9f, PeekTimeout = 2f, SightPatience = 0.8f;
		private const float FireAngle = 10f;
		private const float FlankMinAngle = 50f, FlankMaxTravel = 24f;
		private const int EarlyReload = 10;        // both partners this low: one reloads ahead of time
		private const float PairComfort = 4f;      // covers farther than this from the partner score worse
		private const float EdgeOut = 0.45f;       // the gunner aims this far outside the shelter's corner
		private const float SniperPassBy = 6f;     // never runs past the player closer than this
		private const float SniperKeepAway = 7f;   // + MinRange: beyond the 14 m of auto-aim
		private const float SniperClearance = 0.5f, Clearance = 0.35f; // clear view this far to both sides: the gun is out too
		private const float GunHalfWidth = 0.1f;
		private const float EdgeAngle = 18f, EdgeReach = 5f; // an edge is worth firing at only this near to the player
		private const float WildAngle = 25f;
		private const float RushNotice = 0.2f, CaughtNotice = 0.5f, CaughtRange = 10f, RushNear = 6f, RushSpeed = 2f; // the player comes at him (LiquidatorConfig.RushRange)
		private const float RushLead = 0.8f;
		private const float StandTime = 2f, RushBurstRest = 0.35f, StepBackRange = 4.5f, StepBackSpeed = 2f;
		private const float DuckSpeed = 2.3f;      // the crouched walk back into cover
		private const float PassBy = 7f; // the others: covers beyond the player are for flanks
		private const float SniperLookout = 5f;    // seconds between looking for a farther spot
		private enum CoverMode { Normal, Flank, Regroup }
		private static readonly float[] PeekOffsets = { 0f, 1.5f, -1.5f, 1.9f, -1.9f, 2.3f, -2.3f, 2.7f, -2.7f, 3.1f, -3.1f };
		private static readonly Color CalloutColor = new(1f, 0.62f, 0.2f, 1f);

		/// <summary>What the squad did since the level started (the play-mode check reads it).</summary>
		public struct SquadStats
		{
			public int Spawned, Shots, Grenades, Flanks, CoverMoves, Deaths, MaxShooters, Peeks;
			public int Reloads, PairReloadOverlaps, GunnerShots, GunnerReloads, EdgeBursts;
			public int WallShots, WildShots; // into an obstacle at the muzzle; more than WildAngle off the player
			public int SniperShots, SniperNoLaser;
			public float SniperMinInterval, SniperMinRange;
		}

		public static SquadStats Stats;

		private readonly EcsCustomInject<SfxPlayer> _sfx = default;
		private readonly EcsCustomInject<SoundHolder> _sounds = default;

		private readonly EcsCustomInject<PlayerConfig> _playerConfig = default;

		private readonly List<LiquidatorCover> _covers = new();
		private readonly List<int> _singles = new();
		private Vector3 _lastPlayerPos, _playerVelocity;
		private float _lastSniperShot;
		private readonly List<LiquidatorPost> _posts = new(); // still to come
		private DifficultyLevel? _stage;
		private bool _restored, _frozen, _aware;
		private static float _chest = PlayerChest;
		private float _radioTimer = 2f;
		private Vector3 _campAnchor;
		private float _campTime, _flankTimer, _grenadeTimer, _calloutTimer;
		private int _shooters, _deathsSeen;

		public void Init(IEcsSystems systems)
		{
			_restored = CheckpointSession.Restoring != null; // cleared by CheckpointSystem before the first Run gets here
			Stats = default;
			Stats.SniperMinInterval = Stats.SniperMinRange = float.MaxValue;
			_lastSniperShot = float.NegativeInfinity;
			_covers.AddRange(Object.FindObjectsByType<LiquidatorCover>(FindObjectsSortMode.InstanceID));
			foreach (var cover in _covers)
				cover.Owner = -1;
			_posts.AddRange(Object.FindObjectsByType<LiquidatorPost>(FindObjectsSortMode.InstanceID));
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (_posts.Count > 0 && world.TryGetAsSingleton<PlayerComponent>(out var first) && first.Value != null &&
			    world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) && difficulty.Stage != null && difficulty.Stage.DifficultyLevel != _stage)
			{
				_stage = difficulty.Stage.DifficultyLevel;
				Spawn(world, difficulty.Stage.DifficultyLevel);
			}
			var filter = world.Filter<LiquidatorComponent>().Inc<MobComponent>().Inc<HealthComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return;
			var pool = world.GetPool<LiquidatorComponent>();

			bool paused = world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused;
			if (paused != _frozen)
			{
				_frozen = paused;
				foreach (int e in filter)
					pool.Get(e).View.SetPaused(paused);
			}
			if (paused || !world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;

			float dt = Time.deltaTime;
			Vector3 playerPos = player.Value.transform.position;
			bool playerDown = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
			var healthPool = world.GetPool<HealthComponent>();

			_chest = !world.TryGetAsSingleton<CrouchComponent>(out var crouch) || crouch.Cover == null ? PlayerChest
				: crouch.Low > 0.5f ? PlayerLow : PlayerOverCover;

			bool talking = world.IsDialogueActive() || world.IsStoryScene();
			if (!talking && !playerDown)
				Radio(filter, pool, playerPos, dt);

			// Counted anew: one who died while shooting never gave his turn back.
			_shooters = 0;
			foreach (int e in filter)
				if (pool.Get(e).HasToken && healthPool.Get(e).CurrentHealth > 0f)
					_shooters++;

			TrackPlayer(playerPos, dt);
			if (!_aware && !talking)
				foreach (int e in filter)
				{
					ref var l = ref pool.Get(e);
					ref var health = ref healthPool.Get(e);
					if (FlatSqr(l.View.transform.position, playerPos) <= l.Config.AlertRange * l.Config.AlertRange ||
					    health.CurrentHealth < health.MaxHealth)
					{
						_aware = true;
						Callout(world, "Контакт! Все в укрытия!");
						break;
					}
				}
			if (Stats.Deaths > _deathsSeen)
			{
				_deathsSeen = Stats.Deaths;
				PairUp(world);
				_calloutTimer = 0f;
				Callout(world, "Минус один! Прикройте!");
			}

			foreach (int e in filter)
			{
				ref var l = ref pool.Get(e);
				ref var health = ref healthPool.Get(e);
				if (l.View == null || health.CurrentHealth <= 0f)
					continue; // DamageSystem kills it later this frame

				l.LaserOn = false;
				if (l.State != LiquidatorState.Suppress && l.State != LiquidatorState.Snipe && l.State != LiquidatorState.Stand)
					l.AimPoint = playerPos;
				l.Hurt = health.CurrentHealth < l.LastHealth;
				if (l.Hurt && l.HitReaction <= 0f)
				{
					l.View.Body.TriggerHit();
					l.HitReaction = HitReactionInterval;
				}
				l.LastHealth = health.CurrentHealth;
				l.HitReaction -= dt;
				l.FireCooldown -= dt;
				if (l.ReloadTimer > 0f)
				{
					l.ReloadTimer -= dt;
					if (l.ReloadTimer <= 0f)
						l.Magazine = l.Config.Gun.MagazineCapacity;
				}

				if (!_aware || playerDown || talking)
				{
					if (l.HasToken)
						Release(ref l);
					Stop(l.View.Agent);
				}
				else
					Think(world, e, ref l, playerPos, dt);

				Face(ref l, dt);
				Laser(ref l, dt);
				var agent = l.View.Agent;
				l.View.SetPose(agent.enabled ? agent.velocity : Vector3.zero,
					l.State == LiquidatorState.Cover || l.State == LiquidatorState.Move && l.Duck,
					l.ReloadTimer > 0f, l.State == LiquidatorState.Throw, l.Config.Gun);
			}
			Stats.MaxShooters = Mathf.Max(Stats.MaxShooters, _shooters);
			foreach (int e in filter)
				if (pool.Get(e).ReloadTimer > 0f && TryPartner(world, e, out int partner) && partner > e &&
				    pool.Get(partner).ReloadTimer > 0f)
					Stats.PairReloadOverlaps++;
		}

		// ------------------------------------------------------------------ spawn / death

		private void Spawn(EcsWorld world, DifficultyLevel stage)
		{
			bool squadLeft = world.Filter<LiquidatorComponent>().Inc<MobComponent>().End().GetEntitiesCount() > 0;
			bool alerted = false;
			int spawned = 0;
			int mobOnly = NavMesh.GetAreaFromName("MobOnly");
			for (int i = _posts.Count - 1; i >= 0; i--)
			{
				var post = _posts[i];
				if (post.Stage > stage)
					continue;
				_posts.RemoveAt(i);
				if (_restored && !post.IsNeededAt(stage))
					continue; // dead before the checkpoint
				var config = post.Config;
				if (config == null || config.Prefab == null || config.Gun == null)
				{
					Debug.LogError($"[Liquidator] Post '{post.name}' has no config / prefab / gun.", post);
					continue;
				}
				Vector3 pos = post.transform.position;
				if (NavMesh.SamplePosition(pos, out var hit, 3f, NavMesh.AllAreas))
					pos = hit.position;
				int entity = MobSpawnSystem.CreateMob(world, config, pos);
				// Not a chasing zombie: no path to the player, no MoveSystem steering (it needs ModifierOwnerComponent).
				world.GetPool<PathRecalculation>().Del(entity);
				world.GetPool<ModifierOwnerComponent>().Del(entity);
				ref var move = ref world.GetPool<MoveComponent>().Get(entity);
				move.Speed = 0f;
				move.Direction = Vector3.zero;

				var mob = world.GetPool<MobComponent>().Get(entity).Value;
				if (!mob.TryGetComponent<Liquidator>(out var view))
				{
					Debug.LogError($"[Liquidator] {config.Prefab.name} has no Liquidator view (re-run Build Liquidator).", mob);
					continue;
				}
				mob.transform.rotation = Quaternion.Euler(0f, post.transform.eulerAngles.y, 0f);
				var agent = view.Agent;
				agent.enabled = true;
				agent.Warp(pos);
				agent.updateRotation = false;
				agent.speed = config.RunSpeed;
				if (mobOnly >= 0)
					agent.areaMask &= ~(1 << mobOnly);
				view.Setup(config.Gun);

				ref var l = ref world.GetPool<LiquidatorComponent>().Add(entity);
				l.View = view;
				l.Config = config;
				l.Squad = post.Stage;
				l.State = LiquidatorState.Idle;
				l.Cover = null;
				l.Goal = pos;
				l.Magazine = config.Gun.MagazineCapacity;
				l.Grenades = config.Grenade != null ? config.Grenades : 0;
				l.LastHealth = config.Health;
				l.Timer = Random.Range(0f, 0.4f); // they don't all react on the same frame
				Stats.Spawned++;
				spawned++;
				alerted |= post.Alerted;
			}
			_restored = false;
			if (spawned == 0)
				return;
			_aware = alerted || squadLeft && _aware; // a new squad doesn't know what happened to the last one
			PairUp(world);
			Debug.Log($"[Liquidator] {stage}: {spawned} spawned, {_covers.Count} cover spots.");
		}

		/// <summary>DamageSystem, instead of pooling the mob: falls, the body stays, the cover is free again.</summary>
		public static void Die(EcsWorld world, int entity)
		{
			ref var l = ref world.GetPool<LiquidatorComponent>().Get(entity);
			if (l.Cover != null && l.Cover.Owner == entity)
				l.Cover.Owner = -1;
			l.Cover = null;
			if (l.View == null)
				return;
			l.View.Die(world.TryGetAsSingleton<PlayerComponent>(out var player) && player.Value != null
				? player.Value.transform.position
				: l.View.transform.position + l.View.transform.forward);
			if (l.View.TryGetComponent<Mob>(out var mob))
				mob.ValueBar?.SetVisible(false);
			Stats.Deaths++;
			var pool = world.GetPool<LiquidatorComponent>();
			var health = world.GetPool<HealthComponent>();
			foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().Inc<HealthComponent>().End())
				if (e != entity && pool.Get(e).Squad == l.Squad && health.Get(e).CurrentHealth > 0f)
					return;
			world.CreateSimpleEntity<SquadFallenComponent>().Position = l.View.transform.position;
		}

		// ------------------------------------------------------------------ squad

		/// <summary>Riflemen without a living partner are paired, the nearest two first. One may stay alone.</summary>
		private void PairUp(EcsWorld world)
		{
			var pool = world.GetPool<LiquidatorComponent>();
			var health = world.GetPool<HealthComponent>();
			_singles.Clear();
			foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().Inc<HealthComponent>().End())
				if (pool.Get(e).Config.Role == LiquidatorRole.Rifleman && health.Get(e).CurrentHealth > 0f && !TryPartner(world, e, out _))
					_singles.Add(e);
			while (_singles.Count > 1)
			{
				int a = 0, b = 1;
				float best = float.MaxValue;
				for (int i = 0; i < _singles.Count; i++)
					for (int j = i + 1; j < _singles.Count; j++)
					{
						float sqr = FlatSqr(pool.Get(_singles[i]).View.transform.position, pool.Get(_singles[j]).View.transform.position);
						if (sqr >= best)
							continue;
						best = sqr;
						a = i;
						b = j;
					}
				int first = _singles[a], second = _singles[b];
				pool.Get(first).Partner = world.PackEntity(second);
				pool.Get(second).Partner = world.PackEntity(first);
				_singles.RemoveAt(b); // b > a
				_singles.RemoveAt(a);
			}
		}

		private static bool TryPartner(EcsWorld world, int self, out int partner)
		{
			var pool = world.GetPool<LiquidatorComponent>();
			var health = world.GetPool<HealthComponent>();
			return pool.Get(self).Partner.Unpack(world, out partner) && pool.Has(partner) && health.Has(partner) &&
			       health.Get(partner).CurrentHealth > 0f;
		}

		/// <summary>An empty magazine, or both partners low: one of them ahead of time. Never while the partner reloads.</summary>
		private static bool ShouldReload(EcsWorld world, int self, ref LiquidatorComponent l)
		{
			if (l.Config.Role != LiquidatorRole.Rifleman || l.ReloadTimer > 0f || l.Magazine > EarlyReload)
				return false;
			if (!TryPartner(world, self, out int partner))
				return l.Magazine <= 0;
			ref var mate = ref world.GetPool<LiquidatorComponent>().Get(partner);
			if (mate.ReloadTimer > 0f)
				return false;
			return l.Magazine <= 0 || (mate.Magazine <= EarlyReload &&
				(l.Magazine < mate.Magazine || (l.Magazine == mate.Magazine && self < partner)));
		}

		private void TrackPlayer(Vector3 playerPos, float dt)
		{
			if (dt > 0f && _lastPlayerPos != Vector3.zero)
				_playerVelocity = Vector3.Lerp(_playerVelocity, (playerPos - _lastPlayerPos) / dt, Mathf.Clamp01(dt * 8f));
			_lastPlayerPos = playerPos;
			if (FlatSqr(playerPos, _campAnchor) > CampRadius * CampRadius)
			{
				_campAnchor = playerPos;
				_campTime = 0f;
			}
			else
				_campTime += dt;
			_flankTimer -= dt;
			_grenadeTimer -= dt;
			_calloutTimer -= dt;
		}

		private void Callout(EcsWorld world, string text)
		{
			if (_calloutTimer > 0f)
				return;
			_calloutTimer = CalloutInterval;
			ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
			log.Message = "Ликвидатор: «" + text + "»";
			log.Color = CalloutColor;
			log.Lifetime = 2.5f;
		}

		private void Release(ref LiquidatorComponent l)
		{
			if (!l.HasToken)
				return;
			l.HasToken = false;
			_shooters = Mathf.Max(0, _shooters - 1);
		}

		// ------------------------------------------------------------------ behaviour

		private void Think(EcsWorld world, int self, ref LiquidatorComponent l, Vector3 playerPos, float dt)
		{
			var config = l.Config;
			var view = l.View;
			var agent = view.Agent;
			Vector3 pos = view.transform.position;
			l.Timer -= dt;
			l.RegroupTimer -= dt;

			if (l.State != LiquidatorState.Stand && l.State != LiquidatorState.Throw && Rushed(ref l, pos, playerPos, dt))
			{
				StartStand(world, ref l);
				return;
			}

			switch (l.State)
			{
				case LiquidatorState.Stand:
					Stand(world, self, ref l, pos, playerPos, dt);
					break;

				case LiquidatorState.Idle:
					if (l.Timer <= 0f)
						TakeCover(world, self, ref l, playerPos);
					break;

				case LiquidatorState.Move:
					l.Check -= dt;
					if (l.Check <= 0f)
					{
						l.Check = CheckInterval * 2f;
						// The spot was seen on the way (the player moved): pick another one.
						if (l.Cover != null && !l.Flanking && !Safe(l.Cover.transform.position, playerPos))
						{
							TakeCover(world, self, ref l, playerPos);
							break;
						}
					}
					if (Arrived(agent, pos, l.Goal))
					{
						Stop(agent);
						l.State = LiquidatorState.Cover;
						l.Timer = l.Flanking ? 0.3f : Random.Range(config.CoverWait.x, config.CoverWait.y) * (l.Duck ? 1f : 0.5f);
						l.Flanking = l.Duck = false;
						l.Exposed = 0f;
					}
					else if (l.Timer <= 0f && !TakeCover(world, self, ref l, playerPos))
						HoldHere(self, ref l); // stuck and nothing better
					else
						Go(agent, l.Goal, l.Duck ? Mathf.Min(config.PeekSpeed, DuckSpeed) : config.RunSpeed);
					break;

				case LiquidatorState.Cover:
					Stop(agent);
					l.Check -= dt;
					if (l.Check <= 0f)
					{
						l.Check = CheckInterval;
						bool safe = l.Cover == null || Safe(l.Cover.transform.position, playerPos);
						l.Exposed = safe ? 0f : l.Exposed + CheckInterval;
						if (l.Cover == null && l.HasToken == false && TakeCover(world, self, ref l, playerPos))
							break; // was fighting in the open: a spot came free
					}
					bool close = FlatSqr(pos, playerPos) < config.MinRange * config.MinRange && !HasSight(pos, playerPos); // in sight: Rushed
					if ((l.Exposed > ExposedLimit || close) && TakeCover(world, self, ref l, playerPos))
					{
						Callout(world, close ? "Он рядом! Отхожу!" : "Меня видят! Меняю позицию!");
						break;
					}
					if (ShouldReload(world, self, ref l))
					{
						StartReload(ref l);
						if (TryPartner(world, self, out _))
							Callout(world, "Перезаряжаюсь! Прикрой!");
					}
					bool paired = TryPartner(world, self, out int partner);
					bool covering = false; // the partner reloads or runs: keep firing, stay put
					if (paired)
					{
						ref var mate = ref world.GetPool<LiquidatorComponent>().Get(partner);
						covering = mate.ReloadTimer > 0f || mate.State == LiquidatorState.Move;
						if (covering)
							l.Timer -= dt; // peeks twice as soon
					}
					if (l.Timer > 0f || l.ReloadTimer > 0f)
						break;
					Vector3 from = l.Cover != null ? l.Cover.transform.position : pos;
					if (config.Role == LiquidatorRole.Gunner)
					{
						if (!StartSuppress(world, ref l, from, playerPos) && !TakeCover(world, self, ref l, playerPos))
							l.Timer = 0.5f;
						break;
					}
					if (config.Role == LiquidatorRole.Sniper)
					{
						if (l.RegroupTimer <= 0f)
						{
							l.RegroupTimer = SniperLookout;
							if (TakeCover(world, self, ref l, playerPos))
								break;
						}
						if (!StartSnipe(ref l, from, playerPos) && !TakeCover(world, self, ref l, playerPos))
							l.Timer = 0.5f;
						break;
					}
					if (l.Magazine <= 0)
					{
						l.Timer = 0.15f; // his turn to reload comes after the partner's
						break;
					}
					if (paired && !covering && l.RegroupTimer <= 0f)
					{
						ref var mate = ref world.GetPool<LiquidatorComponent>().Get(partner);
						bool apart = FlatSqr(pos, mate.View.transform.position) > config.PairRange * config.PairRange;
						if (!apart)
							l.Regroup = false;
						else if (l.Regroup || !mate.Regroup)
						{
							l.RegroupTimer = 2f;
							if (TakeCover(world, self, ref l, playerPos, CoverMode.Regroup))
							{
								l.Regroup = false;
								Callout(world, "Иду к тебе, прикрой!");
								break;
							}
						}
					}

					float distance = Mathf.Sqrt(FlatSqr(pos, playerPos));
					if (CanThrow(ref l, distance))
					{
						StartThrow(world, ref l);
						break;
					}
					if (!covering && _campTime > config.CampTime && _flankTimer <= 0f && TryFlank(world, self, ref l, playerPos))
						break;
					if (_shooters >= config.MaxShooters)
					{
						l.Timer = 0.3f;
						break;
					}
					if (TryPeekSpot(from, playerPos, config, agent.areaMask, out var spot))
					{
						l.HasToken = true;
						_shooters++;
						Stats.Peeks++;
						l.State = LiquidatorState.Peek;
						l.Goal = spot;
						l.Timer = PeekTimeout;
						l.AimTimer = config.AimTime;
						l.BurstLeft = Mathf.Min(l.Magazine, Random.Range(config.Burst.x, config.Burst.y + 1));
						l.SightLost = 0f;
						Go(agent, spot, config.PeekSpeed);
					}
					else if (!TakeCover(world, self, ref l, playerPos))
						l.Timer = 0.5f; // nowhere better: wait for the player to show up
					break;

				case LiquidatorState.Peek:
					Peek(world, ref l, pos, playerPos);
					break;

				case LiquidatorState.Suppress:
					Suppress(world, self, ref l, pos, playerPos, dt);
					break;

				case LiquidatorState.Snipe:
					Snipe(world, self, ref l, pos, playerPos, dt);
					break;

				case LiquidatorState.Throw:
					Stop(agent);
					if (!l.ThrowDone && l.Timer <= ThrowRecover)
					{
						l.ThrowDone = true;
						Vector2 miss = Random.insideUnitCircle * 1.2f;
						Vector3 hand = pos + Vector3.up * 1.7f + view.transform.forward * 0.3f;
						GrenadeLauncher.Launch(world, world.GetAsSingleton<MainHolderComponent>().Value, config.Grenade, hand,
							playerPos + new Vector3(miss.x, 0f, miss.y), BulletTeam.Enemy, cause: config.Id);
						Stats.Grenades++;
					}
					if (l.Timer <= 0f)
					{
						l.State = LiquidatorState.Cover;
						l.Timer = Random.Range(config.CoverWait.x, config.CoverWait.y);
					}
					break;
			}
		}

		private void Peek(EcsWorld world, ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos)
		{
			var config = l.Config;
			var agent = l.View.Agent;
			bool atSpot = l.Timer <= 0f || Arrived(agent, pos, l.Goal);
			bool sight = HasSight(pos, playerPos);
			// Not at the first glimpse: his eyes are past the corner before the gun is.
			if (!atSpot && !ClearSight(pos, playerPos, Clearance))
			{
				Go(agent, l.Goal, config.PeekSpeed);
				return; // still stepping out
			}
			Stop(agent);
			if (!sight || Facing(l.View.transform, l.AimPoint) && !ClearShot(ref l, l.AimPoint))
			{
				l.SightLost += Time.deltaTime;
				if (l.SightLost > SightPatience)
					BackToCover(ref l);
				return;
			}
			l.SightLost = 0f;
			if (l.Hurt && Random.value < 0.5f)
			{
				BackToCover(ref l); // ducks back under fire
				return;
			}
			l.AimTimer -= Time.deltaTime;
			if (l.AimTimer > 0f || l.ReloadTimer > 0f)
				return;
			if (l.Magazine <= 0)
			{
				BackToCover(ref l); // reloads there, when the partner lets him
				return;
			}
			if (l.FireCooldown > 0f || !Facing(l.View.transform, l.AimPoint))
				return;
			Fire(world, ref l, l.AimPoint);
			if (--l.BurstLeft <= 0)
				BackToCover(ref l);
		}

		// ------------------------------------------------------------------ rushed

		// The player comes straight at him in the open, or is already next to him.
		private bool Rushed(ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos, float dt)
		{
			bool coming = Coming(ref l, pos, playerPos);
			// Caught in the open on a run between covers, or behind a cover that hides nothing any more: fires back as well.
			bool caught = !coming && !l.Flanking && !l.Duck && (l.State is LiquidatorState.Move or LiquidatorState.Cover) &&
			              FlatSqr(pos, playerPos) < CaughtRange * CaughtRange;
			l.RushTime = (coming || caught) && HasSight(pos, playerPos) ? l.RushTime + dt : 0f;
			return l.RushTime > (coming ? RushNotice : CaughtNotice);
		}

		private bool Coming(ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos)
		{
			float sqr = FlatSqr(pos, playerPos);
			if (sqr < RushNear * RushNear)
				return true;
			// A flank goes round the player on purpose: only a player right next to him stops it.
			return !l.Flanking && sqr < l.Config.RushRange * l.Config.RushRange &&
			       Vector3.Dot(_playerVelocity, Flat(pos - playerPos, Vector3.forward)) > RushSpeed;
		}

		private void StartStand(EcsWorld world, ref LiquidatorComponent l)
		{
			Release(ref l);
			l.State = LiquidatorState.Stand;
			l.Timer = StandTime;
			l.AimTimer = l.Config.RushAimTime;
			l.BurstLeft = Random.Range(l.Config.Burst.x, l.Config.Burst.y + 1);
			l.BurstRest = l.SightLost = l.LaserTime = 0f;
			l.Flanking = l.Duck = l.Locked = l.OnEdge = false;
			l.Shelter = null;
			l.AimPoint = _lastPlayerPos;
			Stop(l.View.Agent);
			Callout(world, "Прёт напролом! Огонь!");
		}

		// Out of the MaxShooters turn, and a hit neither sends him into cover nor spoils the sniper's aim.
		private void Stand(EcsWorld world, int self, ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos, float dt)
		{
			var config = l.Config;
			bool sniper = config.Role == LiquidatorRole.Sniper;
			float distance = Mathf.Sqrt(FlatSqr(pos, playerPos));
			bool facing = Facing(l.View.transform, l.AimPoint);
			bool clear = HasSight(pos, playerPos) && (!facing || ClearShot(ref l, l.AimPoint));
			l.SightLost = clear ? 0f : l.SightLost + dt;
			if (sniper && !l.Locked)
				l.AimPoint = playerPos;
			else if (!sniper)
				l.AimPoint = playerPos + _playerVelocity * (RushLead * distance / config.Gun.BulletSpeed); // point-blank he leads the target
			if (Coming(ref l, pos, playerPos))
				l.Timer = StandTime;
			if (l.SightLost > SightPatience || l.Timer <= 0f)
			{
				l.RushTime = 0f;
				l.Locked = false;
				if (!TakeCover(world, self, ref l, playerPos))
					BackToCover(ref l);
				return;
			}

			// Steps back, facing the player: riflemen from arm's length, the sniper between two shots. The gunner stands.
			bool back = config.Role != LiquidatorRole.Gunner && !l.Locked &&
			            (sniper ? distance < config.MinRange && l.FireCooldown > config.RushAimTime : distance < StepBackRange);
			Vector3 away = Flat(pos - playerPos, -l.View.transform.forward);
			if (back && !NavMesh.Raycast(pos, pos + away, out _, l.View.Agent.areaMask))
				l.View.Agent.velocity = away * StepBackSpeed;

			if (sniper)
			{
				if (l.Locked)
				{
					l.LaserOn = true;
					l.LockTimer -= dt;
					if (l.LockTimer > 0f)
						return;
					l.Locked = false;
					l.AimTimer = config.RushAimTime;
					if (clear)
						SniperShot(world, ref l, l.AimPoint);
					l.LaserTime = 0f;
					return;
				}
				if (!clear || l.FireCooldown > config.RushAimTime + config.LaserLock)
					return;
				l.LaserOn = true;
				if (facing)
					l.AimTimer -= dt;
				if (l.AimTimer > 0f || l.FireCooldown > config.LaserLock)
					return;
				l.Locked = true;
				l.LockTimer = config.LaserLock;
				return;
			}

			if (l.ReloadTimer > 0f)
				return;
			if (ShouldReload(world, self, ref l))
			{
				StartReload(ref l);
				return;
			}
			if (l.BurstLeft <= 0)
			{
				l.BurstRest -= dt;
				if (l.BurstRest > 0f)
					return;
				l.BurstLeft = Random.Range(config.Burst.x, config.Burst.y + 1);
			}
			l.AimTimer -= dt;
			if (!clear || !facing || l.AimTimer > 0f || l.FireCooldown > 0f || config.Role == LiquidatorRole.Rifleman && l.Magazine <= 0)
				return;
			Fire(world, ref l, l.AimPoint);
			if (config.Role == LiquidatorRole.Gunner)
				Stats.GunnerShots++;
			if (--l.BurstLeft <= 0)
				l.BurstRest = RushBurstRest;
		}

		private void SniperShot(EcsWorld world, ref LiquidatorComponent l, Vector3 target)
		{
			Fire(world, ref l, target);
			Stats.SniperShots++;
			if (l.LaserTime < l.Config.RushAimTime * 0.9f)
				Stats.SniperNoLaser++;
			Stats.SniperMinInterval = Mathf.Min(Stats.SniperMinInterval, Time.time - _lastSniperShot);
			_lastSniperShot = Time.time;
		}

		// ------------------------------------------------------------------ gunner

		// Steps out to a spot that sees the player, or an edge of what the player hides behind.
		private bool StartSuppress(EcsWorld world, ref LiquidatorComponent l, Vector3 from, Vector3 playerPos)
		{
			var config = l.Config;
			int mask = l.View.Agent.areaMask;
			bool sees = TryPeekSpot(from, playerPos, config, mask, out var spot);
			if (sees)
			{
				l.Shelter = null;
				l.OnEdge = false;
				l.AimPoint = playerPos;
			}
			else
			{
				l.Shelter = FindShelter(from, playerPos);
				if (!TryEdgeSpot(ref l, from, playerPos, mask, out spot, out var edge))
					return false;
				l.OnEdge = true;
				l.EdgeBursts = Mathf.Min(l.EdgeBursts, config.EdgeBursts - 1) + 1; // a new spot: one more burst
				l.AimPoint = edge;
			}
			l.State = LiquidatorState.Suppress;
			l.Goal = spot;
			l.InPlace = false;
			l.Timer = PeekTimeout;
			l.AimTimer = config.AimTime;
			l.BurstRest = 0f;
			l.BurstLeft = Random.Range(config.Burst.x, config.Burst.y + 1);
			Go(l.View.Agent, spot, config.PeekSpeed);
			if (l.OnEdge)
				Stats.EdgeBursts++;
			Callout(world, l.OnEdge ? "Он за укрытием! Не дам высунуться!" : "Прижимаю огнём!");
			return true;
		}

		private void Suppress(EcsWorld world, int self, ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos, float dt)
		{
			var config = l.Config;
			var agent = l.View.Agent;
			bool sight = HasSight(pos, playerPos);
			if (!l.InPlace)
			{
				if (l.Timer > 0f && !Arrived(agent, pos, l.Goal) && !ClearSight(pos, playerPos, Clearance))
				{
					Go(agent, l.Goal, config.PeekSpeed);
					return;
				}
				l.InPlace = true;
				l.Timer = config.SuppressTime;
			}
			Stop(agent);
			if (!sight && FlatSqr(pos, playerPos) < config.MinRange * config.MinRange && TakeCover(world, self, ref l, playerPos))
			{
				Callout(world, "Он рядом! Отхожу!");
				return;
			}

			if (sight)
			{
				if (l.OnEdge)
					l.AimTimer = Mathf.Max(l.AimTimer, 0.25f); // swings from the edge to the player: his reaction time
				l.OnEdge = false;
				l.Shelter = null;
				l.EdgeBursts = 0;
				l.AimPoint = playerPos;
				l.Timer = config.SuppressTime;
			}
			else
			{
				bool justLost = l.Shelter == null;
				if (justLost || !l.OnEdge || !NearPlayer(pos, l.AimPoint, playerPos))
				{
					// The player went out of sight, or on to another shelter: the edge nearest to them now, or no fire at all.
					bool finish = justLost && l.BurstLeft > 0 && l.EdgeBursts < config.EdgeBursts;
					if (!TurnToEdge(ref l, pos, playerPos, out _))
					{
						l.OnEdge = false;
						l.AimPoint = playerPos;
						l.Timer = Mathf.Min(l.Timer, 1f); // no edge in sight from here
						finish = false;
					}
					if (finish)
						EdgeBurst(world, ref l, false);
					else
					{
						l.BurstLeft = 0;
						l.BurstRest = Mathf.Max(l.BurstRest, 0.3f);
					}
				}
				if (l.Timer <= 0f)
				{
					// Hidden for long: another spot, or the same one with a fresh look.
					l.Shelter = null;
					if (!TakeCover(world, self, ref l, playerPos))
						BackToCover(ref l);
					return;
				}
			}

			if (l.BurstLeft <= 0)
			{
				l.BurstRest -= dt;
				if (l.BurstRest > 0f)
					return;
				if (!sight)
				{
					if (!l.OnEdge || l.EdgeBursts >= config.EdgeBursts)
						return; // enough lead into the wall: the gun waits on the edge
					if (!TurnToEdge(ref l, pos, playerPos, out bool small))
					{
						l.BurstRest = 0.3f;
						return;
					}
					EdgeBurst(world, ref l, small);
				}
				l.BurstLeft = Random.Range(config.Burst.x, config.Burst.y + 1);
				l.AimTimer = config.AimTime * 0.5f;
			}
			l.AimTimer -= dt;
			if (l.AimTimer > 0f || l.FireCooldown > 0f || !Facing(l.View.transform, l.AimPoint))
				return;
			if (!ClearShot(ref l, l.AimPoint))
			{
				l.BurstLeft = 0;
				l.BurstRest = 0.3f;
				l.SightLost += 0.3f;
				if (l.SightLost > SightPatience)
				{
					l.SightLost = 0f;
					BackToCover(ref l); // the corner is in the way: steps out anew
				}
				return;
			}
			l.SightLost = 0f;
			Fire(world, ref l, l.AimPoint);
			Stats.GunnerShots++;
			if (--l.BurstLeft <= 0)
				l.BurstRest = Random.Range(config.BurstRest.x, config.BurstRest.y);
		}

		private static bool TurnToEdge(ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos, out bool small)
		{
			l.Shelter = FindShelter(pos, playerPos);
			if (!TryEdge(ref l, pos, playerPos, out var edge, out small))
				return false;
			l.OnEdge = true;
			l.AimPoint = edge;
			return true;
		}

		private void EdgeBurst(EcsWorld world, ref LiquidatorComponent l, bool small)
		{
			l.EdgeBursts++;
			Stats.EdgeBursts++;
			Callout(world, small ? "Бью с двух сторон!" : "Держу край!");
		}

		// Seen from his place, the point is close to where the player is: worth a burst.
		private static bool NearPlayer(Vector3 pos, Vector3 point, Vector3 playerPos) =>
			FlatSqr(point, playerPos) <= EdgeReach * EdgeReach &&
			Vector3.Angle(Flat(point - pos, Vector3.forward), Flat(playerPos - pos, Vector3.forward)) <= EdgeAngle;

		/// <summary>The blocker between him and the player that is nearest to the player.</summary>
		private static BulletBlocker FindShelter(Vector3 from, Vector3 playerPos)
		{
			Vector3 a = from + Vector3.up * SightHeight, b = playerPos + Vector3.up * _chest;
			BulletBlocker best = null;
			float bestSqr = -1f;
			var blockers = BulletBlocker.Active;
			for (int i = 0; i < blockers.Count; i++)
			{
				if (blockers[i] == null || !blockers[i].Intersects(a, b, out var hit))
					continue;
				float sqr = FlatSqr(hit, a);
				if (sqr <= bestSqr)
					continue;
				bestSqr = sqr;
				best = blockers[i];
			}
			return best;
		}

		/// <summary>
		/// The point beside the shelter where the player should come out: the side he was moving to when last seen, or the
		/// side he disappeared at; a small shelter: the two sides in turn. The other side when that one can't be hit from here.
		/// </summary>
		private static bool TryEdge(ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos, out Vector3 edge, out bool small)
		{
			edge = default;
			small = false;
			if (l.Shelter == null)
				return false;
			Vector3 dir = Flat((l.Shelter.Corner(0) + l.Shelter.Corner(3)) * 0.5f - pos, Vector3.forward);
			var right = new Vector3(dir.z, 0f, -dir.x);
			float minAngle = float.MaxValue, maxAngle = float.MinValue;
			Vector3 leftCorner = default, rightCorner = default;
			for (int i = 0; i < 4; i++)
			{
				Vector3 corner = l.Shelter.Corner(i);
				float angle = Vector3.SignedAngle(dir, Flat(corner - pos, dir), Vector3.up);
				if (angle < minAngle)
				{
					minAngle = angle;
					leftCorner = corner;
				}
				if (angle > maxAngle)
				{
					maxAngle = angle;
					rightCorner = corner;
				}
			}
			small = Vector3.Dot(rightCorner - leftCorner, right) <= l.Config.SmallCover;
			if (small)
				l.EdgeRight = !l.EdgeRight;
			else
				l.EdgeRight = Vector3.Dot(playerPos - (leftCorner + rightCorner) * 0.5f, right) > 0f; // the way out nearest to the player
			for (int attempt = 0; attempt < 2; attempt++)
			{
				edge = l.EdgeRight ? rightCorner + right * EdgeOut : leftCorner - right * EdgeOut;
				edge.y = pos.y;
				if (NearPlayer(pos, edge, playerPos) && HasSight(pos, edge))
					return true;
				l.EdgeRight = !l.EdgeRight;
			}
			return false;
		}

		private static bool TryEdgeSpot(ref LiquidatorComponent l, Vector3 from, Vector3 playerPos, int mask, out Vector3 spot, out Vector3 edge)
		{
			spot = from;
			edge = default;
			if (l.Shelter == null)
				return false;
			Vector3 dir = Flat(l.Shelter.Corner(0) - from, Vector3.forward);
			var side = new Vector3(dir.z, 0f, -dir.x);
			foreach (float offset in PeekOffsets)
				if (TrySideStep(from, side * offset, mask, out spot) && TryEdge(ref l, spot, playerPos, out edge, out _))
					return true;
			return false;
		}

		// ------------------------------------------------------------------ sniper

		private bool StartSnipe(ref LiquidatorComponent l, Vector3 from, Vector3 playerPos)
		{
			if (!TryPeekSpot(from, playerPos, l.Config, l.View.Agent.areaMask, out var spot))
				return false;
			l.State = LiquidatorState.Snipe;
			l.Goal = spot;
			l.InPlace = false;
			l.Locked = false;
			l.Timer = PeekTimeout;
			l.AimTimer = l.Config.AimTime;
			l.SightLost = 0f;
			l.LaserTime = 0f;
			Go(l.View.Agent, spot, l.Config.PeekSpeed);
			return true;
		}

		private void Snipe(EcsWorld world, int self, ref LiquidatorComponent l, Vector3 pos, Vector3 playerPos, float dt)
		{
			var config = l.Config;
			var agent = l.View.Agent;
			bool sight = HasSight(pos, playerPos);
			if (!l.Locked)
				l.AimPoint = playerPos;
			if (!l.InPlace)
			{
				// All the way out: where he barely sees the player he would lose them again.
				if (l.Timer > 0f && !Arrived(agent, pos, l.Goal))
				{
					Go(agent, l.Goal, config.PeekSpeed);
					return;
				}
				l.InPlace = true;
			}
			Stop(agent);

			if (l.Locked)
			{
				// The shot is coming: the line stays where it was, a step aside dodges it.
				l.LaserOn = true;
				l.LockTimer -= dt;
				if (l.LockTimer > 0f || l.FireCooldown > 0f)
					return;
				if (!ClearShot(ref l, l.AimPoint))
				{
					BackToCover(ref l);
					return;
				}
				SniperShot(world, ref l, l.AimPoint);
				Stats.SniperMinRange = Mathf.Min(Stats.SniperMinRange, Mathf.Sqrt(FlatSqr(pos, playerPos)));
				BackToCover(ref l);
				return;
			}

			if (!sight && FlatSqr(pos, playerPos) < config.MinRange * config.MinRange && TakeCover(world, self, ref l, playerPos))
			{
				Callout(world, "Он рядом! Отхожу!");
				return;
			}
			if (!sight)
			{
				l.SightLost += dt;
				if (l.SightLost > SightPatience)
					BackToCover(ref l);
				return;
			}
			l.SightLost = 0f;
			if (l.Hurt)
			{
				BackToCover(ref l); // a hit spoils the aim
				return;
			}
			l.LaserOn = true;
			if (Facing(l.View.transform, l.AimPoint))
				l.AimTimer -= dt;
			if (l.AimTimer > 0f || l.FireCooldown > config.LaserLock)
				return;
			l.Locked = true;
			l.LockTimer = config.LaserLock;
		}

		private static void Laser(ref LiquidatorComponent l, float dt)
		{
			if (!l.LaserOn)
			{
				l.View.HideLaser();
				return;
			}
			l.LaserTime += dt;
			Vector3 from = Muzzle(ref l, out _);
			Vector3 to = l.AimPoint - from;
			to.y = 0f;
			Vector3 end = from + to.normalized * (l.Locked ? l.Config.FireRange : to.magnitude);
			var blockers = BulletBlocker.Active;
			for (int i = 0; i < blockers.Count; i++)
				if (blockers[i] != null && blockers[i].Intersects(from, end, out var hit))
					end = hit;
			l.View.ShowLaser(from, end, l.Locked);
		}

		// ------------------------------------------------------------------ moves

		private void BackToCover(ref LiquidatorComponent l)
		{
			Release(ref l);
			l.Locked = false;
			var config = l.Config;
			l.Timer = Random.Range(config.CoverWait.x, config.CoverWait.y);
			if (l.Cover != null)
			{
				l.State = LiquidatorState.Move;
				l.Duck = true;
				l.Goal = l.Cover.transform.position;
				l.Timer = MoveTimeout;
				Go(l.View.Agent, l.Goal, Mathf.Min(config.PeekSpeed, DuckSpeed));
			}
			else
				l.State = LiquidatorState.Cover;
		}

		/// <summary>Claims the best cover spot and runs there. False = none better than the current one.</summary>
		private bool TakeCover(EcsWorld world, int self, ref LiquidatorComponent l, Vector3 playerPos,
			CoverMode mode = CoverMode.Normal)
		{
			var cover = PickCover(world, self, ref l, playerPos, mode);
			if (cover == null || cover == l.Cover)
			{
				if (cover == null && l.State == LiquidatorState.Idle)
					HoldHere(self, ref l); // no spot at all: fights from where he stands
				return false;
			}
			Release(ref l);
			if (l.Cover != null && l.Cover.Owner == self)
				l.Cover.Owner = -1;
			if (l.Cover != null)
				Stats.CoverMoves++;
			cover.Owner = self;
			l.Cover = cover;
			l.Goal = cover.transform.position;
			l.State = LiquidatorState.Move;
			l.Timer = MoveTimeout;
			l.Flanking = l.Duck = false;
			l.Locked = false;
			l.Shelter = null;
			l.Check = CheckInterval * 2f;
			Go(l.View.Agent, l.Goal, l.Config.RunSpeed);
			return true;
		}

		private LiquidatorCover PickCover(EcsWorld world, int self, ref LiquidatorComponent l, Vector3 playerPos, CoverMode mode)
		{
			var config = l.Config;
			Vector3 me = l.View.transform.position;
			int mask = l.View.Agent.areaMask;

			// Flank: away from where the rest of the squad shoots from.
			Vector3 centroid = Vector3.zero;
			int others = 0;
			var pool = world.GetPool<LiquidatorComponent>();
			foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().End())
				if (e != self)
				{
					centroid += pool.Get(e).View.transform.position;
					others++;
				}
			bool paired = TryPartner(world, self, out int partner);
			Vector3 mateSpot = paired ? pool.Get(partner).Goal : default;
			Vector3 squadDir = Flat((others > 0 ? centroid / others : me) - playerPos, Vector3.forward);

			LiquidatorCover best = null;
			float bestScore = float.MaxValue;
			foreach (var cover in _covers)
			{
				if (cover == null || (cover.Owner >= 0 && cover.Owner != self))
					continue;
				Vector3 p = cover.transform.position;
				float range = Mathf.Sqrt(FlatSqr(p, playerPos));
				if (range < config.MinRange || range > config.FireRange)
					continue;
				float travel = Mathf.Sqrt(FlatSqr(p, me));
				float score = Mathf.Abs(range - config.PreferredRange) + travel * (config.Role == LiquidatorRole.Gunner ? 1.2f : 0.5f);
				// Only a flank runs past the player.
				if (mode != CoverMode.Flank && config.Role != LiquidatorRole.Sniper &&
				    DistanceToSegment(playerPos, me, p) < Mathf.Min(PassBy, Mathf.Sqrt(FlatSqr(me, playerPos)) * 0.8f))
					continue;
				if (config.Role == LiquidatorRole.Sniper)
				{
					// Waits for the player to show up rather than come within auto-aim; only a retreat takes a nearer spot.
					bool retreat = FlatSqr(me, playerPos) < config.MinRange * config.MinRange;
					if (DistanceToSegment(playerPos, me, p) < SniperPassBy || (!retreat && range < config.MinRange + SniperKeepAway))
						continue;
					score = travel * 0.15f - range;
				}
				float apart = paired ? Mathf.Sqrt(FlatSqr(p, mateSpot)) : 0f;
				if (mode == CoverMode.Regroup)
				{
					if (apart > config.PairRange)
						continue;
				}
				else if (mode == CoverMode.Normal)
					score += Mathf.Max(0f, apart - PairComfort) * 0.7f;
				if (mode == CoverMode.Flank)
				{
					float angle = Vector3.Angle(squadDir, Flat(p - playerPos, squadDir));
					if (angle < FlankMinAngle || travel > FlankMaxTravel)
						continue;
					score -= angle * 0.15f;
				}
				else if (cover == l.Cover)
					score -= 2f; // no shuffling between equal spots
				if (score >= bestScore || Crowded(world, self, p) || !Safe(p, playerPos) ||
				    !TryPeekSpot(p, playerPos, config, mask, out _) && !HoldsEdge(ref l, p, playerPos, mask))
					continue;
				best = cover;
				bestScore = score;
			}
			return best;
		}

		/// <summary>Gunner: the player is hidden from this cover too, but an edge of what hides them can be fired at.</summary>
		private static bool HoldsEdge(ref LiquidatorComponent l, Vector3 from, Vector3 playerPos, int mask)
		{
			if (l.Config.Role != LiquidatorRole.Gunner)
				return false;
			var (shelter, right) = (l.Shelter, l.EdgeRight);
			l.Shelter = FindShelter(from, playerPos);
			bool holds = TryEdgeSpot(ref l, from, playerPos, mask, out _, out _);
			(l.Shelter, l.EdgeRight) = (shelter, right);
			return holds;
		}

		private bool TryFlank(EcsWorld world, int self, ref LiquidatorComponent l, Vector3 playerPos)
		{
			if (l.HasToken)
				return false;
			Vector3 me = l.View.transform.position;
			var cover = PickCover(world, self, ref l, playerPos, CoverMode.Flank);
			if (cover == null || cover == l.Cover)
				return false;
			// Left / right as he sees it, facing the player: cross(forward, right).y > 0 in Unity.
			Vector3 toPlayer = Flat(playerPos - me, Vector3.forward), toCover = Flat(cover.transform.position - me, Vector3.forward);
			bool left = Vector3.Cross(toPlayer, toCover).y < 0f;
			_flankTimer = l.Config.FlankInterval;
			_campTime = 0f;
			_calloutTimer = 0f;
			Callout(world, left ? "Обхожу слева!" : "Обхожу справа!");
			Stats.Flanks++;
			// Claims it like TakeCover, as a flank (no re-pick on the way, peeks right on arrival).
			if (l.Cover != null && l.Cover.Owner == self)
				l.Cover.Owner = -1;
			cover.Owner = self;
			l.Cover = cover;
			l.Goal = cover.transform.position;
			l.State = LiquidatorState.Move;
			l.Timer = MoveTimeout;
			l.Flanking = true;
			l.Duck = false;
			l.Regroup = false;
			if (TryPartner(world, self, out int partner))
				world.GetPool<LiquidatorComponent>().Get(partner).Regroup = true; // covers him now, follows later
			Go(l.View.Agent, l.Goal, l.Config.RunSpeed);
			return true;
		}

		private static void HoldHere(int self, ref LiquidatorComponent l)
		{
			if (l.Cover != null && l.Cover.Owner == self)
				l.Cover.Owner = -1;
			l.Cover = null;
			l.State = LiquidatorState.Cover;
			l.Timer = 0.5f;
			Stop(l.View.Agent);
		}

		private bool CanThrow(ref LiquidatorComponent l, float distance)
		{
			var config = l.Config;
			return config.Grenade != null && l.Grenades > 0 && _grenadeTimer <= 0f && _campTime > config.CampTime * 0.6f &&
			       distance >= config.GrenadeRange.x && distance <= config.GrenadeRange.y;
		}

		private void StartThrow(EcsWorld world, ref LiquidatorComponent l)
		{
			Release(ref l);
			l.State = LiquidatorState.Throw;
			l.Timer = ThrowWindup + ThrowRecover;
			l.ThrowDone = false;
			l.Grenades--;
			_grenadeTimer = l.Config.GrenadeInterval;
			_calloutTimer = 0f;
			Callout(world, "Граната!");
			l.View.Throw();
		}

		private void StartReload(ref LiquidatorComponent l)
		{
			var gun = l.Config.Gun;
			l.ReloadTimer = gun.ReloadTime;
			Stats.Reloads++;
			if (l.Config.Role == LiquidatorRole.Gunner)
				Stats.GunnerReloads++;
			PlaySound(string.IsNullOrEmpty(gun.ReloadSoundId) ? "Reload" : gun.ReloadSoundId, l.View.transform.position);
		}

		private static Vector3 Muzzle(ref LiquidatorComponent l, out Transform muzzle)
		{
			var t = l.View.transform;
			var model = l.View.Body.CurrentGunModel;
			muzzle = model != null ? model.Muzzle : null;
			return muzzle != null ? muzzle.position : t.position + Vector3.up * SightHeight + t.forward * 0.5f;
		}

		private void Fire(EcsWorld world, ref LiquidatorComponent l, Vector3 target)
		{
			var config = l.Config;
			var gun = config.Gun;
			var t = l.View.transform;
			var model = l.View.Body.CurrentGunModel;
			Vector3 origin = Muzzle(ref l, out var muzzle);
			Vector3 dir = Flat(target - origin, t.forward);
			dir = Quaternion.Euler(0f, Random.Range(-l.Config.ExtraSpread, l.Config.ExtraSpread), 0f) * dir;
			Vector3 toPlayer = Flat(_lastPlayerPos - origin, dir);
			if (Vector3.Angle(dir, toPlayer) > WildAngle)
			{
				Stats.WildShots++;
				Debug.Log($"[Liquidator check] wild shot: {l.Config.Role} {l.State}, {Vector3.Angle(dir, toPlayer):0}° off, player {Mathf.Sqrt(FlatSqr(_lastPlayerPos, origin)):0.0} m, target {Mathf.Sqrt(FlatSqr(target, _lastPlayerPos)):0.0} m from the player, burst {l.BurstLeft}, edge {l.OnEdge}");
			}
			if (Blocked(origin, origin + dir * Mathf.Min(2.5f, Mathf.Sqrt(FlatSqr(target, origin)))))
				Stats.WallShots++;

			ref var shot = ref world.CreateSimpleEntity<RequestSpawnBulletComponent>();
			shot.Position = origin;
			shot.Direction = dir;
			shot.GunConfig = gun;
			shot.Team = BulletTeam.Enemy;
			shot.HitsFloor = false;
			shot.PlayerGun = false;
			if (config.Role == LiquidatorRole.Sniper)
			{
				float health = _playerConfig.Value != null ? _playerConfig.Value.MaxHealth : 100f;
				shot.DamageOverride = health * (DifficultyRules.SoftSniper ? config.DamageShareEasy : config.DamageShare);
			}

			if (config.Role == LiquidatorRole.Rifleman)
				l.Magazine--; // the gunner and the sniper never reload
			l.FireCooldown = config.Role == LiquidatorRole.Sniper ? config.ShotInterval : gun.FireCoolDown * config.BurstPause;
			l.View.Body.TriggerFire();
			Stats.Shots++;
			l.LastShot = Time.time;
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

		private void Face(ref LiquidatorComponent l, float dt)
		{
			if (!_aware)
				return;
			var t = l.View.transform;
			var look = Flat(l.AimPoint - t.position, t.forward);
			t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(look), l.Config.TurnSpeed * dt);
		}

		// ------------------------------------------------------------------ geometry

		/// <summary>The nearest spot beside <paramref name="from"/> (standing up in place first) with a line of fire.</summary>
		private static bool TryPeekSpot(Vector3 from, Vector3 playerPos, LiquidatorConfig config, int mask, out Vector3 spot)
		{
			Vector3 dir = Flat(playerPos - from, Vector3.forward);
			Vector3 side = new Vector3(dir.z, 0f, -dir.x) * (Random.value < 0.5f ? 1f : -1f);
			float maxSqr = config.FireRange * config.FireRange;
			foreach (float offset in PeekOffsets)
			{
				if (!TrySideStep(from, side * offset, mask, out var p))
					continue;
				// Not past the very edge of something: the gun needs room, and the sniper aims for long.
				if (FlatSqr(p, playerPos) <= maxSqr &&
				    ClearSight(p, playerPos, config.Role == LiquidatorRole.Sniper ? SniperClearance : Clearance))
				{
					spot = p;
					return true;
				}
			}
			spot = from;
			return false;
		}

		private static bool TrySideStep(Vector3 from, Vector3 step, int mask, out Vector3 spot)
		{
			spot = from + step;
			if (step == Vector3.zero)
				return true;
			if (!NavMesh.SamplePosition(spot, out var hit, 0.6f, mask) || NavMesh.Raycast(from, hit.position, out _, mask))
				return false;
			spot = hit.position;
			return true;
		}

		private static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
		{
			point.y = a.y = b.y = 0f;
			Vector3 ab = b - a;
			float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
			return Vector3.Distance(point, a + ab * t);
		}

		private bool Crowded(EcsWorld world, int self, Vector3 p)
		{
			var pool = world.GetPool<LiquidatorComponent>();
			foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().End())
			{
				if (e == self)
					continue;
				ref var other = ref pool.Get(e);
				if (FlatSqr(other.Goal, p) < Spacing * Spacing || FlatSqr(other.View.transform.position, p) < Spacing * Spacing)
					return true;
			}
			return false;
		}

		/// <summary>A crouched head at <paramref name="spot"/> is hidden from the player by a bullet blocker.</summary>
		private static bool Safe(Vector3 spot, Vector3 playerPos) =>
			Blocked(spot + Vector3.up * CrouchSight, playerPos + Vector3.up * _chest);

		private static bool HasSight(Vector3 from, Vector3 playerPos) =>
			!Blocked(from + Vector3.up * SightHeight, playerPos + Vector3.up * _chest);

		/// <summary>Sight with <paramref name="room"/> metres to spare on both sides.</summary>
		private static bool ClearSight(Vector3 from, Vector3 playerPos, float room)
		{
			Vector3 dir = Flat(playerPos - from, Vector3.forward);
			Vector3 side = new Vector3(dir.z, 0f, -dir.x) * room;
			return HasSight(from, playerPos) && HasSight(from + side, playerPos) && HasSight(from - side, playerPos);
		}

		/// <summary>The bullet's own way is free: from the chest to the muzzle and on, level, to the target.</summary>
		private static bool ClearShot(ref LiquidatorComponent l, Vector3 target)
		{
			Vector3 muzzle = Muzzle(ref l, out _), chest = l.View.transform.position;
			chest.y = target.y = muzzle.y;
			Vector3 dir = Flat(target - muzzle, l.View.transform.forward);
			Vector3 side = new Vector3(dir.z, 0f, -dir.x) * GunHalfWidth;
			return !Blocked(chest, muzzle) && !Blocked(muzzle + side, target + side) && !Blocked(muzzle - side, target - side);
		}

		private static bool Blocked(Vector3 from, Vector3 to)
		{
			var blockers = BulletBlocker.Active;
			for (int i = 0; i < blockers.Count; i++)
				if (blockers[i] != null && blockers[i].Intersects(from, to, out _))
					return true;
			return false;
		}

		private static bool Facing(Transform t, Vector3 playerPos) =>
			Vector3.Angle(t.forward, Flat(playerPos - t.position, t.forward)) <= FireAngle;

		private static bool Arrived(NavMeshAgent agent, Vector3 pos, Vector3 goal) =>
			FlatSqr(pos, goal) <= ArriveDistance * ArriveDistance ||
			(agent.enabled && agent.hasPath && !agent.pathPending && agent.remainingDistance <= ArriveDistance);

		private static void Go(NavMeshAgent agent, Vector3 goal, float speed)
		{
			if (!agent.enabled || !agent.isOnNavMesh)
				return;
			agent.speed = speed;
			agent.isStopped = false;
			if (!agent.pathPending && (!agent.hasPath || FlatSqr(agent.destination, goal) > 0.04f))
				agent.SetDestination(goal);
		}

		private static void Stop(NavMeshAgent agent)
		{
			if (agent.enabled && agent.isOnNavMesh && agent.hasPath)
				agent.ResetPath();
		}

		// A squad nearby that isn't in a fight is heard before it is seen: the radio clicks and mutters.
		private void Radio(EcsFilter filter, EcsPool<LiquidatorComponent> pool, Vector3 playerPos, float dt)
		{
			_radioTimer -= dt;
			if (_radioTimer > 0f)
				return;
			_radioTimer = 1f;
			float best = RadioRange * RadioRange;
			Vector3 at = default;
			bool found = false;
			foreach (int e in filter)
			{
				ref var l = ref pool.Get(e);
				if (l.View == null)
					continue;
				if (_aware && l.LastShot > 0f && Time.time - l.LastShot < RadioQuiet)
					return;
				float sqr = FlatSqr(l.View.transform.position, playerPos);
				if (sqr >= best)
					continue;
				best = sqr;
				at = l.View.transform.position;
				found = true;
			}
			if (!found || _sounds.Value == null || _sfx.Value == null || !_sounds.Value.TryGetClip(RadioSound, out var clip))
				return;
			_radioTimer = Random.Range(RadioEvery.x, RadioEvery.y);
			_sfx.Value.Play(RadioSound, clip, at + Vector3.up * 1.5f);
		}

		private void PlaySound(string id, Vector3 position)
		{
			if (_sounds.Value == null || _sfx.Value == null || string.IsNullOrEmpty(id))
				return;
			var clip = _sounds.Value.GetClip(id);
			if (clip != null)
				_sfx.Value.Play(id, clip, position);
		}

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
