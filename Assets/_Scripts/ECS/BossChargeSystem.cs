using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using Scene.Animation;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// The charge of a mob boss (BossChargeComponent on a melee mob with Boss + BossCharge; now the trailer park's
	/// fatman): Idle (regular chase and swings of MeleeAttackerSystem) → Windup when the player is in range with nothing
	/// between them: stands, the ground strip tracks the player and then locks → Dash along the strip: hits the player
	/// once, ends at its length → Recover, or stops at a car / wall → Stun (dazed, open to fire) → Idle.
	/// In the second phase (Boss.RageHealth) a run that hit no obstacle ends in Celebrate: the victory dance, during which Boss.Brood comes out. A WreckableVehicle in the way is smashed (VehicleWreckSystem).
	/// While it lasts the swing state machine is held in its Cooldown, which also keeps the mob from walking.
	/// Registered after BossSystem (engagement) and before MoveSystem. See Docs/BossFeature.md ▸ Charge.
	/// </summary>
	public sealed class BossChargeSystem : IEcsRunSystem
	{
		private readonly EcsCustomInject<SfxPlayer> _sfx = default;
		private AudioSource _template; // how the boss's voice and crashes are heard: 3D, but carried over the whole lot

		private const float PlayerRadius = 0.4f;
		private const float FirstDelay = 2.5f;
		// The navmesh ends an agent's radius before the car: look for it this far ahead, this close to the point.
		private const float CrashProbe = 0.8f, CrashReach = 1f;
		// An obstacle this close past the end of the run is still run into: stopping right in front of a fence looks like a hit.
		private const float CrashSlack = 3f;
		private const float EdgeMargin = 0.5f; // navmesh edge → the obstacle itself (the strip ends there)

		/// <summary>Adds the charge to a mob entity that has a melee attack. Called by MobSpawnSystem.</summary>
		public static void Register(EcsWorld world, int entity, BossCharge view)
		{
			ref var charge = ref world.GetPool<BossChargeComponent>().Add(entity);
			charge.View = view;
			charge.Phase = BossChargePhase.Idle;
			charge.Cooldown = FirstDelay;
			view.HideTelegraph();
			view.SetRunning(false);
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var filter = world.Filter<BossChargeComponent>().Inc<BossComponent>().Inc<MobComponent>()
				.Inc<MeleeAttackerComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return;
			if (world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
				return;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			bool failing = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;

			Vector3 playerPos = player.Value.transform.position;
			float dt = world.MoveDeltaTime();
			var chargePool = world.GetPool<BossChargeComponent>();
			var bossPool = world.GetPool<BossComponent>();
			var mobPool = world.GetPool<MobComponent>();
			var attackerPool = world.GetPool<MeleeAttackerComponent>();
			var animationPool = world.GetPool<AnimationStateComponent>();
			var crowdPool = world.GetPool<CrowdInstanceComponent>();

			foreach (var entity in filter)
			{
				ref var charge = ref chargePool.Get(entity);
				ref var attacker = ref attackerPool.Get(entity);
				var view = charge.View;
				var mob = mobPool.Get(entity).Value;
				if (view == null || mob == null)
					continue;
				var body = mob.transform;
				Vector3 toPlayer = playerPos - body.position;
				toPlayer.y = 0f;
				float distance = toPlayer.magnitude;

				if (charge.Phase == BossChargePhase.Idle)
				{
					charge.Cooldown -= dt;
					if (failing || charge.Cooldown > 0f || !bossPool.Get(entity).Engaged ||
					    attacker.State != MeleeAttackerState.Chase || distance < view.MinRange || distance > view.MaxRange ||
					    !IsClear(body.position, playerPos))
						continue;
					charge.Phase = BossChargePhase.Windup;
					charge.Timer = view.Windup;
					charge.Direction = toPlayer / distance;
					Animate(animationPool, entity, AnimationType.Run); // paws the ground
					Play("boss_attack", view.AttackSounds, body.position);
				}

				// Held: no walking and no swings until the charge is over.
				attacker.State = MeleeAttackerState.Cooldown;
				attacker.Timer = 1f;
				charge.Timer -= dt;

				switch (charge.Phase)
				{
					case BossChargePhase.Windup:
					{
						bool locked = charge.Timer <= view.CommitTime;
						if (!locked && distance > 0.1f)
							charge.Direction = toPlayer / distance;
						body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(charge.Direction), 540f * dt);
						charge.Length = RunLength(body.position, charge.Direction, view.Length);
						view.ShowTelegraph(charge.Direction, charge.Length, locked,
							view.CommitTime > 0f ? 1f - Mathf.Clamp01(charge.Timer / view.CommitTime) : 1f);
						if (charge.Timer > 0f)
							break;
						view.HideTelegraph();
						if (Crowds.Bench.BenchRunner.Active)
							Debug.Log($"[Boss] run from {body.position} along {charge.Direction}, {charge.Length:0.0} m");
						charge.Phase = BossChargePhase.Dash;
						charge.Timer = charge.Length / view.Speed;
						charge.HitPlayer = false;
						view.SetRunning(true); // runs over the player, not up to them
						if (MobClips.Has(mob, crowdPool, entity, AnimationType.Sprint)) // otherwise keeps running
							Animate(animationPool, entity, AnimationType.Sprint);
						break;
					}

					case BossChargePhase.Dash:
					{
						body.rotation = Quaternion.LookRotation(charge.Direction);
						bool crashed = Advance(body, charge.Direction, view.Speed * dt);
						if (!charge.HitPlayer && HitsPlayer(body.position, charge.Direction, playerPos, view.Width))
						{
							charge.HitPlayer = true;
							ref var damage = ref world.CreateSimpleEntity<RequestDamageComponent>();
							damage.Target = world.PackEntity(player.Value.Entity);
							damage.Damage = view.Damage;
							damage.Cause = "boss";
							damage.HasSource = true;
							damage.SourcePosition = body.position;
							Effect(world, view.ImpactEffectId, playerPos);
						}
						if (Crowds.Bench.BenchRunner.Active && (crashed || charge.Timer <= 0f))
							Debug.Log($"[Boss] {(crashed ? "ran into an obstacle" : "ran free")} at {body.position}, {charge.Timer * view.Speed:0.0} m left");
						if (crashed)
						{
							Effect(world, view.ImpactEffectId, body.position + charge.Direction);
							var vehicle = WreckableVehicle.FindAt(body.position + charge.Direction * CrashProbe, CrashReach);
							if (vehicle != null) // each car stops it once
							{
								Play("boss_vehicle_hit", view.VehicleHitSounds, vehicle.Center);
								VehicleWreckSystem.Wreck(world, vehicle, charge.Direction);
							}
							view.SetRunning(false);
							charge.Phase = BossChargePhase.Stun;
							charge.Timer = view.StunTime;
							Animate(animationPool, entity, AnimationType.Skid); // off balance
						}
						else if (charge.Timer <= 0f)
						{
							view.SetRunning(false);
							bool celebrates = bossPool.Get(entity).Enraged;
							charge.Phase = celebrates ? BossChargePhase.Celebrate : BossChargePhase.Recover;
							charge.Timer = celebrates ? view.CelebrateTime : view.RecoverTime;
							charge.BroodReleased = false;
							Animate(animationPool, entity, celebrates && MobClips.Has(mob, crowdPool, entity, AnimationType.Victory)
								? AnimationType.Victory : AnimationType.Idle);
						}
						break;
					}

					case BossChargePhase.Stun:
					case BossChargePhase.Recover:
					case BossChargePhase.Celebrate:
						if (charge.Phase == BossChargePhase.Celebrate && distance > 0.1f) // to the player's face
							body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(toPlayer), 360f * dt);
						if (charge.Phase == BossChargePhase.Celebrate && !charge.BroodReleased &&
						    charge.Timer <= view.CelebrateTime - view.BroodDelay)
						{
							charge.BroodReleased = true;
							var boss = bossPool.Get(entity).View;
							if (!failing && boss != null && boss.BroodAfterCharge)
								BossSystem.ReleaseBrood(world, boss, playerPos, boss.BroodBurst);
						}
						if (charge.Timer > 0f)
							break;
						charge.Phase = BossChargePhase.Idle;
						charge.Cooldown = view.NextCooldown();
						attacker.Timer = 0f; // MeleeAttackerSystem goes back to the chase (and repaths) next frame
						break;
				}
			}
		}

		// Straight walkable line: cars, gates and walls are cut out of the navmesh.
		private static bool IsClear(Vector3 from, Vector3 to) =>
			NavMesh.SamplePosition(from, out var start, 1.5f, NavMesh.AllAreas) &&
			NavMesh.SamplePosition(to, out var end, 1.5f, NavMesh.AllAreas) &&
			!Blocked(start.position, end.position, out _);

		// NavMesh.Raycast, but a ray running exactly along a seam of the navmesh doesn't count as stopped: the boss used to be
		// stunned in the open. The holes of real obstacles are wider than SeamStep (they include the agent's radius).
		private static bool Blocked(Vector3 from, Vector3 to, out Vector3 at)
		{
			const float SeamStep = 0.3f;
			at = to;
			Vector3 direction = (to - from).normalized;
			for (int i = 0; i < 8; i++)
			{
				if (!NavMesh.Raycast(from, to, out var hit, NavMesh.AllAreas))
					return false;
				at = hit.position;
				if (hit.distance + SeamStep >= Vector3.Distance(from, to))
					// A short step: look past its end too.
					return !NavMesh.SamplePosition(hit.position + direction * SeamStep, out _, 0.15f, NavMesh.AllAreas);
				if (!NavMesh.SamplePosition(hit.position + direction * SeamStep, out var beyond, 0.15f, NavMesh.AllAreas))
					return true;
				from = beyond.position;
			}
			return true;
		}

		// The run ends at the first obstacle in its way, or after the full length. With an obstacle the length reaches into it, so
		// that the dash always gets there before its timer is over.
		private static float RunLength(Vector3 from, Vector3 direction, float length) =>
			NavMesh.SamplePosition(from, out var start, 1.5f, NavMesh.AllAreas) &&
			Blocked(start.position, start.position + direction * (length + CrashSlack), out var at)
				? Vector3.Distance(start.position, at) + EdgeMargin
				: length;

		// Moves along the navmesh; true = ran into its edge (a car, a wall).
		private static bool Advance(Transform body, Vector3 direction, float step)
		{
			Vector3 from = body.position;
			if (!NavMesh.SamplePosition(from, out var start, 1.5f, NavMesh.AllAreas))
				return true;
			bool blocked = Blocked(start.position, start.position + direction * step, out var at);
			Vector3 to = blocked ? at : start.position + direction * step;
			body.position = new Vector3(to.x, from.y, to.z);
			return blocked;
		}

		private static bool HitsPlayer(Vector3 position, Vector3 direction, Vector3 playerPos, float width)
		{
			Vector3 rel = playerPos - position;
			rel.y = 0f;
			float along = Vector3.Dot(rel, direction);
			float lateral = (rel - direction * along).magnitude;
			return along > -0.5f && along < 1.4f && lateral < width * 0.5f + PlayerRadius;
		}

		private static void Animate(EcsPool<AnimationStateComponent> pool, int entity, AnimationType type)
		{
			ref var animation = ref pool.Has(entity) ? ref pool.Get(entity) : ref pool.Add(entity);
			animation.Requested = type;
		}

		private void Play(string key, AudioClip[] clips, Vector3 position)
		{
			if (clips == null || clips.Length == 0 || _sfx.Value == null)
				return;
			if (_template == null)
			{
				_template = new GameObject("BossSfxTemplate").AddComponent<AudioSource>();
				_template.playOnAwake = false;
				_template.enabled = false;
				_template.spatialBlend = 0.6f;
				_template.rolloffMode = AudioRolloffMode.Linear;
				_template.minDistance = 12f; // the listener is the camera, ~15 m up
				_template.maxDistance = 60f;
			}
			_sfx.Value.Play(key, clips[Random.Range(0, clips.Length)], position, _template);
		}

		private static void Effect(EcsWorld world, string id, Vector3 position)
		{
			if (string.IsNullOrEmpty(id))
				return;
			ref var effect = ref world.CreateSimpleEntity<RequestEffectComponent>();
			effect.EffectId = id;
			effect.Position = position + Vector3.up * 0.8f;
		}
	}
}
