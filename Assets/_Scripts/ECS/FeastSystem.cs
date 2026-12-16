using Leopotam.EcsLite;
using Scene.Animation;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// The zombie of a <see cref="FeastPoint"/>: created when its stage comes, kneels and eats, gets up on a line of the dialogue
	/// (or a hit, or the player next to it), looks at the player and attacks when he has finished talking. Until then it is drawn
	/// with its skinned body, because the instanced one can't cross-fade clips. Runs before MoveSystem (takes its path away).
	/// </summary>
	public sealed class FeastSystem : IEcsRunSystem
	{
		private const float RiseBlend = 0.28f;   // cross-fade eat → idle, share of the eat clip (2.3 s)
		private const float AttackBlend = 0.3f;  // seconds with the skinned body after the attack starts
		private const float HurtRise = 0.35f;    // a wounded one doesn't look around
		private const float TurnSpeed = 200f;
		private const float BloodInterval = 0.8f, BloodDistance = 16f;

		private float _bloodTimer, _wakeTimer;
		private bool _talked;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<MissionComponent>(out var mission) || mission.Feast == null)
				return;
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			var point = mission.Feast;
			if (point.Wanted)
			{
				point.Wanted = false;
				Create(world, point);
			}

			var pool = world.GetPool<FeastComponent>();
			float dt = Time.deltaTime;
			bool alive = false;
			foreach (var entity in world.Filter<FeastComponent>().Inc<MobComponent>().End())
			{
				alive = true;
				ref var feast = ref pool.Get(entity);
				var mob = world.GetPool<MobComponent>().Get(entity).Value;
				var health = world.GetPool<HealthComponent>().Get(entity);
				bool hurt = health.CurrentHealth < health.MaxHealth;
				Vector3 toPlayer = world.GetAsSingleton<PlayerComponent>().Value.transform.position - mob.transform.position;
				toPlayer.y = 0f;
				feast.Timer += dt;

				switch (feast.State)
				{
					case FeastState.Eating:
						Splash(world, point, toPlayer.magnitude, dt);
						if (hurt || Noticed(world, point, toPlayer.magnitude, dt))
							Rise(world, entity, ref feast, mob);
						break;
					case FeastState.Rising:
						if (toPlayer.sqrMagnitude > 0.01f && feast.Timer > 0.25f)
							mob.transform.rotation = Quaternion.RotateTowards(mob.transform.rotation, Quaternion.LookRotation(toPlayer), TurnSpeed * dt);
						if (feast.Timer >= (hurt ? HurtRise : point.RiseTime) && !world.IsDialogueActive())
						{
							feast.State = FeastState.Leaving;
							feast.Timer = 0f;
							Animation(world, entity).Requested = AnimationType.Run;
						}
						break;
					default:
						if (feast.Timer >= AttackBlend)
						{
							BackToCrowd(world, entity, feast, mob);
							pool.Del(entity);
						}
						continue;
				}
				if (feast.State != FeastState.Leaving)
					Stay(world, entity);
			}
			if (!alive)
				point.Eating = false; // killed at its meal
		}

		private static void Create(EcsWorld world, FeastPoint point)
		{
			var place = point.Eater.position;
			if (NavMesh.SamplePosition(place, out var hit, 1f, NavMesh.AllAreas))
				place = hit.position;
			int entity = MobSpawnSystem.CreateMob(world, point.Mob, place);
			var mob = world.GetPool<MobComponent>().Get(entity).Value;
			mob.transform.rotation = point.Eater.rotation;

			ref var feast = ref world.GetPool<FeastComponent>().Add(entity);
			feast.State = FeastState.Eating;
			feast.Timer = 0f;
			var crowds = world.GetPool<CrowdInstanceComponent>();
			if (crowds.Has(entity))
			{
				feast.Crowd = crowds.Get(entity);
				crowds.Del(entity);
				MobSpawnSystem.SetSkinnedView(mob, true);
			}
			Animation(world, entity).Requested = AnimationType.Eat;
		}

		private bool Noticed(EcsWorld world, FeastPoint point, float distance, float dt)
		{
			if (world.IsDialogueActive())
			{
				if (!point.WakeStageOn) // the lines of the stage before: he is far away
					return false;
				_talked = true;
				return world.GetAsSingleton<DialogueComponent>().Line >= point.WakeLine;
			}
			if (distance <= point.NoticeDistance)
				return true;
			if (!point.WakeStageOn)
				return false;
			_wakeTimer += dt;
			return _talked || _wakeTimer >= point.WakeDelay;
		}

		private static void Rise(EcsWorld world, int entity, ref FeastComponent feast, Mob mob)
		{
			feast.State = FeastState.Rising;
			feast.Timer = 0f;
			world.GetAsSingleton<MissionComponent>().Feast.Eating = false;
			ref var anim = ref Animation(world, entity);
			anim.Requested = anim.Current = AnimationType.Idle;
			anim.HasCurrent = true; // applied here, with a slower blend than AnimationSystem's
			mob.Animator.SetAnimation(AnimationType.Idle, RiseBlend);
		}

		private static void BackToCrowd(EcsWorld world, int entity, in FeastComponent feast, Mob mob)
		{
			if (feast.Crowd.Library == null)
				return;
			MobSpawnSystem.SetSkinnedView(mob, false);
			ref var crowd = ref world.GetPool<CrowdInstanceComponent>().Add(entity);
			crowd = feast.Crowd;
			crowd.CurrentClip = AnimationType.Run;
			crowd.ClipTime = feast.Timer;
			crowd.Initialized = true;
		}

		private static void Stay(EcsWorld world, int entity)
		{
			world.GetPool<MoveComponent>().Get(entity).Direction = Vector3.zero;
			var paths = world.GetPool<MovePath>();
			if (paths.Has(entity))
				paths.Del(entity);
			var recalc = world.GetPool<PathRecalculation>();
			if (recalc.Has(entity))
				recalc.Get(entity).NoProgressTime = 0f; // busy, not stranded (MobPathfindingSystem)
		}

		private void Splash(EcsWorld world, FeastPoint point, float distance, float dt)
		{
			_bloodTimer -= dt;
			if (_bloodTimer > 0f || distance > BloodDistance)
				return;
			_bloodTimer = BloodInterval;
			ref var blood = ref world.CreateSimpleEntity<RequestEffectComponent>();
			blood.EffectId = "blood";
			blood.Position = point.Wound.position;
		}

		private static ref AnimationStateComponent Animation(EcsWorld world, int entity)
		{
			var pool = world.GetPool<AnimationStateComponent>();
			if (pool.Has(entity))
				return ref pool.Get(entity);
			return ref pool.Add(entity);
		}
	}
}
