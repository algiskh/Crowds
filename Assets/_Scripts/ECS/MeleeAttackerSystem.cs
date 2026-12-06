using Leopotam.EcsLite;
using Scene.Animation;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Melee mob behavior. In every other respect it's a regular mob (MobComponent), but instead of
	/// contact damage it strikes with a telegraphed melee attack — just like the player (see MeleeSpawnSystem):
	///
	///  • Chase    — player beyond AttackRange: approaches via regular pathfinding (this system doesn't touch it).
	///  • Windup   — player within AttackRange: stops, plays "attack" and
	///               after MeleeConfig.Delay (windup) deals damage (RequestMeleeComponent).
	///  • Cooldown — after the strike stands for MeleeConfig.Cooldown seconds (the same animation plays
	///               through the recovery phase); then Chase again.
	///
	/// All three phases (windup → strike → recovery) play in a single "attack" animation,
	/// started once on entering Windup. Between individual attacks the mob returns to Chase
	/// (animation "run") for one frame, so the "attack" clip is guaranteed to replay.
	///
	/// Runs after MobPathfindingSystem and before MoveSystem: in Windup/Cooldown it clears the path
	/// built by pathfinding toward the player, thereby stopping the mob. Contact damage is
	/// disabled for such mobs in CollisionSystem — otherwise the damage would double.
	/// </summary>
	public sealed class MeleeAttackerSystem : IEcsRunSystem
	{
		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			ref var pauseState = ref world.GetAsSingleton<PauseStateComponent>();
			if (pauseState.IsPaused)
				return;

			if (!world.TryGetAsSingleton<PlayerComponent>(out var playerSingleton))
				return;
			Vector3 playerPos = playerSingleton.Value.transform.position;

			var attackerPool = world.GetPool<MeleeAttackerComponent>();
			var mobPool = world.GetPool<MobComponent>();
			var movePool = world.GetPool<MoveComponent>();
			var pathPool = world.GetPool<MovePath>();
			var recalcRequestPool = world.GetPool<PathRecalculationRequest>();
			var animPool = world.GetPool<AnimationStateComponent>();
			var meleeRequestPool = world.GetPool<RequestMeleeComponent>();

			float dt = world.GameDeltaTime(); // same clock as the VAT clip time (CrowdRenderSystem)

			var filter = world.Filter<MeleeAttackerComponent>().Inc<MobComponent>().Inc<MoveComponent>().End();
			foreach (var entity in filter)
			{
				ref var attacker = ref attackerPool.Get(entity);
				ref var mob = ref mobPool.Get(entity);

				if (mob.Value == null || !mob.Value.gameObject.activeSelf ||
					attacker.Config == null || attacker.Config.MeleeConfig == null)
					continue;

				var meleeConfig = attacker.Config.MeleeConfig;
				Vector3 mobPos = mob.Value.transform.position;

				Vector3 flat = playerPos - mobPos;
				flat.y = 0f;
				float distance = flat.magnitude;

				switch (attacker.State)
				{
					case MeleeAttackerState.Chase:
						if (distance <= attacker.Config.AttackRange)
							EnterWindup(entity, ref attacker, mob, mobPos, playerPos, animPool);
						// otherwise we stay in Chase — movement toward the player is handled by MobPathfindingSystem/MoveSystem.
						break;

					case MeleeAttackerState.Windup:
						StopMovement(entity, movePool, pathPool);
						// Tracks the player through the windup, then commits to the swing (a side step dodges it).
						if (attacker.Timer > attacker.Config.CommitTime)
							FacePlayer(mob, mobPos, playerPos);
						attacker.Timer -= dt;
						if (attacker.Timer <= 0f)
						{
							Strike(world, meleeRequestPool, entity, attacker.Config, mob, mobPos);
							EnterCooldown(ref attacker);
						}
						break;

					case MeleeAttackerState.Cooldown:
						StopMovement(entity, movePool, pathPool);
						attacker.Timer -= dt;
						if (attacker.Timer <= 0f)
							EnterChase(entity, ref attacker, recalcRequestPool, animPool);
						break;
				}
			}
		}

		#region State transitions

		private void EnterWindup(int entity, ref MeleeAttackerComponent attacker, in MobComponent mob,
			Vector3 mobPos, Vector3 playerPos, EcsPool<AnimationStateComponent> animPool)
		{
			attacker.State = MeleeAttackerState.Windup;
			// The clip starts now (ClipTime 0), so the blow lands ImpactTime from here — on the clip's hit frame.
			attacker.Timer = attacker.Config.ImpactTime;
			FacePlayer(mob, mobPos, playerPos);
			// One "attack" animation for all three phases (windup → strike → recovery).
			RequestAnimation(animPool, entity, AnimationType.Attack);
		}

		private void EnterCooldown(ref MeleeAttackerComponent attacker)
		{
			attacker.State = MeleeAttackerState.Cooldown;
			attacker.Timer = attacker.Config.MeleeConfig.Cooldown;
			// Don't touch the animation — the "attack" clip plays through the recovery phase.
		}

		private void EnterChase(int entity, ref MeleeAttackerComponent attacker,
			EcsPool<PathRecalculationRequest> recalcRequestPool, EcsPool<AnimationStateComponent> animPool)
		{
			attacker.State = MeleeAttackerState.Chase;
			RequestAnimation(animPool, entity, AnimationType.Run);

			// Make pathfinding build a path to the player right away, not wait for the interval.
			if (!recalcRequestPool.Has(entity))
				recalcRequestPool.Add(entity);
		}

		#endregion

		#region Attack

		/// <summary>
		/// The strike moment (the clip's impact frame): creates a RequestMeleeComponent MeleeConfig.Range ahead along
		/// the mob's facing — where the swing actually goes, not where the player is now (the mob committed to it).
		/// Damage/radius/targets/debuffs come from MeleeConfig — the same model as the player's attack (see
		/// MeleeSpawnSystem). The hit effect plays at the fist (MeleeMobConfig.EffectOffset). Delay=0: hit right away.
		/// </summary>
		private void Strike(EcsWorld world, EcsPool<RequestMeleeComponent> meleeRequestPool, int entity,
			MeleeMobConfig config, in MobComponent mob, Vector3 mobPos)
		{
			var meleeConfig = config.MeleeConfig;
			var t = mob.Value.transform;
			Vector3 dir = t.forward;
			dir.y = 0f;
			dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;

			var requestEntity = world.NewEntity();
			ref var request = ref meleeRequestPool.Add(requestEntity);
			request.SourceEntity = entity;
			request.Config = meleeConfig;
			request.Position = mobPos + dir * meleeConfig.Range;
			request.Rotation = t.eulerAngles.y;
			request.Delay = 0f;
			request.FollowSource = null; // the mob committed to its facing; Position is final
			request.HasEffectPosition = config.EffectOffset != Vector3.zero;
			request.EffectPosition = mobPos + Quaternion.LookRotation(dir) * (config.EffectOffset * config.Scale);
		}

		#endregion

		#region Movement / view helpers

		/// <summary>
		/// Full stop: kills the direction and clears the path to the player built by pathfinding
		/// (waypoints are cleared, but the path component isn't deleted — the list is reused by pathfinding).
		/// </summary>
		private void StopMovement(int entity, EcsPool<MoveComponent> movePool, EcsPool<MovePath> pathPool)
		{
			ref var move = ref movePool.Get(entity);
			move.Direction = Vector3.zero;

			if (pathPool.Has(entity))
			{
				ref var path = ref pathPool.Get(entity);
				path.Waypoints?.Clear();
			}
		}

		private void FacePlayer(in MobComponent mob, Vector3 mobPos, Vector3 playerPos)
		{
			Vector3 dir = playerPos - mobPos;
			dir.y = 0f;
			if (dir.sqrMagnitude > 0.0001f)
				mob.Value.transform.rotation = Quaternion.LookRotation(dir.normalized);
		}

		// Sets the desired animation on the mob's state component; AnimationSystem applies it to the view.
		private void RequestAnimation(EcsPool<AnimationStateComponent> animPool, int entity, AnimationType type)
		{
			ref var anim = ref animPool.Has(entity) ? ref animPool.Get(entity) : ref animPool.Add(entity);
			anim.Requested = type;
		}

		#endregion
	}
}
