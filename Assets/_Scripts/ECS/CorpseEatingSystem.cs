using System.Collections.Generic;
using Leopotam.EcsLite;
using Scene.Animation;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Zombies that get within <see cref="StartDistance"/> of a fallen human (the dead player, dead allied soldiers) stop
	/// there and play <see cref="AnimationType.Eat"/>, facing the body; only mobs whose view has that clip. The bodies
	/// don't get pushed: the player's NavMeshAgent is switched off at death here, an ally's in AllySystem.
	/// Around the player's body those who can't squeeze in (the ring is full) wait idle instead of running on the spot.
	/// Runs after the attacker systems and before MoveSystem (takes the mob's path away every frame).
	/// </summary>
	public sealed class CorpseEatingSystem : IEcsRunSystem
	{
		private const float StartDistance = 1f;
		private const float KeepDistance = 1.5f;   // an eater jostled by the crowd keeps eating up to here
		private const float WaitDistance = 3.5f;   // around the player's body: stuck in the crowd → wait
		private const float WaitCheck = 0.5f, WaitProgress = 0.25f;
		private const float TurnSpeed = 360f;
		private const float BloodInterval = 0.45f;

		private struct Corpse
		{
			public Vector3 Feet, Hips; // the body lies between and beyond them
		}

		private readonly List<Corpse> _corpses = new();
		private bool _playerAgentOff;
		private float _bloodTimer;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			bool playerDead = CollectCorpses(world);
			if (_corpses.Count == 0)
				return;

			var mobPool = world.GetPool<MobComponent>();
			var movePool = world.GetPool<MoveComponent>();
			var pathPool = world.GetPool<MovePath>();
			var recalcPool = world.GetPool<PathRecalculation>();
			var animPool = world.GetPool<AnimationStateComponent>();
			var crowdPool = world.GetPool<CrowdInstanceComponent>();
			var eatPool = world.GetPool<CorpseEaterComponent>();
			float dt = Time.deltaTime;
			_bloodTimer -= dt;

			// Attackers own their animation and movement (EatClip keeps out the mobs without the clip).
			foreach (var entity in world.Filter<MobComponent>().Inc<MoveComponent>().Exc<MeleeAttackerComponent>()
				         .Exc<RangedAttackerComponent>().Exc<TickComponent>().End())
			{
				var mob = mobPool.Get(entity).Value;
				if (mob == null || !mob.gameObject.activeSelf || !HasEatClip(mob, crowdPool, entity))
					continue;
				bool known = eatPool.Has(entity);
				Vector3 pos = mob.transform.position;
				float distance = Nearest(pos, out var corpse, out var point);
				var state = known ? eatPool.Get(entity).State : CorpseEaterState.None;

				if (distance <= (state == CorpseEaterState.Eating ? KeepDistance : StartDistance))
					state = CorpseEaterState.Eating;
				else if (playerDead && distance <= WaitDistance)
					state = Stuck(ref GetOrAdd(eatPool, entity), pos, dt) ? CorpseEaterState.Waiting : CorpseEaterState.None;
				else
					state = CorpseEaterState.None;

				if (state == CorpseEaterState.None)
				{
					if (known && eatPool.Get(entity).State != CorpseEaterState.None)
						Request(animPool, entity, AnimationType.Run);
					if (eatPool.Has(entity))
						eatPool.Get(entity).State = state;
					continue;
				}

				GetOrAdd(eatPool, entity).State = state;
				Request(animPool, entity, state == CorpseEaterState.Eating ? AnimationType.Eat : AnimationType.Idle);
				movePool.Get(entity).Direction = Vector3.zero;
				if (pathPool.Has(entity))
					pathPool.Del(entity);
				if (recalcPool.Has(entity))
					recalcPool.Get(entity).NoProgressTime = 0f; // busy, not stranded (MobPathfindingSystem)

				Vector3 look = point - pos;
				look.y = 0f;
				if (look.sqrMagnitude < 0.04f) // standing on the body: along it
					look = corpse.Hips - corpse.Feet;
				look.y = 0f;
				if (look.sqrMagnitude > 0.0001f)
					mob.transform.rotation = Quaternion.RotateTowards(mob.transform.rotation, Quaternion.LookRotation(look), TurnSpeed * dt);

				if (state == CorpseEaterState.Eating && _bloodTimer <= 0f)
				{
					_bloodTimer = BloodInterval;
					ref var blood = ref world.CreateSimpleEntity<RequestEffectComponent>();
					blood.EffectId = "blood";
					blood.Position = point + Vector3.up * 0.3f;
				}
			}
		}

		// True if the player is dead.
		private bool CollectCorpses(EcsWorld world)
		{
			_corpses.Clear();
			var allies = world.GetPool<AllyComponent>();
			foreach (var entity in world.Filter<AllyComponent>().End())
			{
				ref var ally = ref allies.Get(entity);
				if (ally.State == AllyState.Dead && ally.View != null)
					Add(ally.View.transform, ally.View.Body);
			}

			if (!world.TryGetAsSingleton<FailSequenceComponent>(out var fail) || fail.Phase == FailSequencePhase.Inactive)
				return false;
			var player = world.GetAsSingleton<PlayerComponent>().Value;
			if (!_playerAgentOff)
			{
				_playerAgentOff = true;
				if (player.TryGetComponent<UnityEngine.AI.NavMeshAgent>(out var agent))
					agent.enabled = false; // the body stays where it fell
			}
			Add(player.transform, player.BodyAnimator);
			return true;
		}

		private void Add(Transform root, PlayerAnimator body)
		{
			var animator = body != null ? body.Animator : null;
			var hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
			Vector3 feet = root.position, centre = hips != null ? hips.position : feet;
			centre.y = feet.y;
			_corpses.Add(new Corpse { Feet = feet, Hips = centre });
		}

		// Flat distance to the nearest body and its point closest to the mob.
		private float Nearest(Vector3 pos, out Corpse nearest, out Vector3 point)
		{
			float best = float.MaxValue;
			nearest = default;
			point = pos;
			foreach (var corpse in _corpses)
			{
				Vector3 from = new(pos.x, corpse.Feet.y, pos.z), axis = corpse.Hips - corpse.Feet;
				float length = axis.sqrMagnitude;
				float t = length > 0.0001f ? Mathf.Clamp01(Vector3.Dot(from - corpse.Feet, axis) / length) : 0f;
				Vector3 p = corpse.Feet + axis * t;
				float d = (p - from).sqrMagnitude;
				if (d >= best)
					continue;
				best = d;
				nearest = corpse;
				point = p;
			}
			return Mathf.Sqrt(best);
		}

		// Hardly moved since the last check. A waiting mob tries again only if it is pushed around.
		private static bool Stuck(ref CorpseEaterComponent eater, Vector3 pos, float dt)
		{
			bool waiting = eater.State == CorpseEaterState.Waiting;
			eater.Timer -= dt;
			if (eater.Timer > 0f)
				return waiting;
			eater.Timer = WaitCheck;
			float moved = (pos - eater.Anchor).sqrMagnitude;
			eater.Anchor = pos;
			return waiting ? moved < 4f * WaitProgress * WaitProgress : moved < WaitProgress * WaitProgress;
		}

		private static ref CorpseEaterComponent GetOrAdd(EcsPool<CorpseEaterComponent> pool, int entity)
		{
			if (pool.Has(entity))
				return ref pool.Get(entity);
			ref var added = ref pool.Add(entity);
			added.State = CorpseEaterState.None;
			added.Timer = 0f;
			added.Anchor = new Vector3(float.MaxValue, 0f, 0f);
			return ref added;
		}

		private static bool HasEatClip(Mob mob, EcsPool<CrowdInstanceComponent> crowdPool, int entity)
		{
			if (!crowdPool.Has(entity))
				return mob.Animator != null && mob.Animator.HasState(AnimationType.Eat);
			var library = crowdPool.Get(entity).Library;
			// TryGetClip falls back to the first clip.
			return library != null && library.TryGetClip(AnimationType.Eat, out var clip) && clip.Type == AnimationType.Eat;
		}

		private static void Request(EcsPool<AnimationStateComponent> pool, int entity, AnimationType type)
		{
			if (!pool.Has(entity))
				pool.Add(entity);
			pool.Get(entity).Requested = type;
		}
	}
}
