using Leopotam.EcsLite;
using Scene.Animation;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// The zombies of a <see cref="WaitingCrowd"/>: created when its stage comes, they stand or beat at the door until the stage's
	/// dialogue has been said (or one is hit, or the player walks up to them), then all of them attack. They are ordinary mobs on
	/// top of the stage's MobQuota and count for clearing it. Runs before MoveSystem (takes their paths away).
	/// </summary>
	public sealed class WaitingCrowdSystem : IEcsRunSystem
	{
		private const float WakeSpread = 0.45f, BlowShare = 0.45f; // of the attack clip: when the arms land
		private const float NoDialogueWait = 1.2f;

		private float _quiet; // seconds with the curtain up and nothing to be said

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<MissionComponent>(out var mission) || mission.Crowd == null)
				return;
			if (world.GetAsSingleton<PauseStateComponent>().IsPaused)
				return;
			var crowd = mission.Crowd;
			if (crowd.Wanted)
			{
				crowd.Wanted = false;
				_quiet = 0f;
				Create(world, crowd);
			}

			var filter = world.Filter<WaitingMobComponent>().Inc<MobComponent>().End();
			if (filter.GetEntitiesCount() == 0)
				return;

			float dt = Time.deltaTime;
			bool talking = mission.DialoguePending || world.IsDialogueActive();
			if (talking)
				_quiet = NoDialogueWait; // attack right after the last line
			else if (LoadingScreen.Instance == null)
				_quiet += dt;

			Vector3 player = world.GetAsSingleton<PlayerComponent>().Value.transform.position;
			var waiting = world.GetPool<WaitingMobComponent>();
			var mobs = world.GetPool<MobComponent>();
			var healths = world.GetPool<HealthComponent>();

			bool noticed = !talking && _quiet >= NoDialogueWait;
			if (!noticed)
				foreach (int entity in filter)
				{
					Vector3 to = player - mobs.Get(entity).Value.transform.position;
					to.y = 0f;
					if (!talking && to.magnitude <= crowd.NoticeDistance ||
					    healths.Has(entity) && healths.Get(entity).CurrentHealth < healths.Get(entity).MaxHealth)
					{
						noticed = true;
						break;
					}
				}

			foreach (int entity in filter)
			{
				ref var wait = ref waiting.Get(entity);
				if (noticed && (wait.WakeDelay -= dt) <= 0f || !healths.Has(entity))
				{
					Release(world, entity);
					continue;
				}
				Stay(world, entity);
				if (wait.Beats)
					Beat(world, entity, ref wait, mobs.Get(entity).Value, crowd, dt);
			}
		}

		private static void Create(EcsWorld world, WaitingCrowd crowd)
		{
			var holder = world.GetAsSingleton<MainHolderComponent>().Value.MobConfigHolder;
			int index = 0;
			foreach (Transform place in crowd.transform)
			{
				int i = index++;
				var config = holder.GetConfigById(place.name);
				if (config == null)
				{
					Debug.LogError($"[WaitingCrowd] No mob '{place.name}'.");
					continue;
				}
				var position = place.position;
				if (NavMesh.SamplePosition(position, out var hit, 1.5f, NavMesh.AllAreas))
					position = hit.position;
				int entity = MobSpawnSystem.CreateMob(world, config, position);
				world.GetPool<MobComponent>().Get(entity).Value.transform.rotation = place.rotation;

				ref var wait = ref world.GetPool<WaitingMobComponent>().Add(entity);
				wait.Beats = i < crowd.Beating;
				wait.Timer = Random.Range(0f, 0.8f);
				wait.WakeDelay = Random.Range(0f, WakeSpread);
				wait.Struck = true;
				Show(world, entity, AnimationType.Idle, Random.Range(0f, 4f)); // not in step with each other
			}
		}

		private static void Beat(EcsWorld world, int entity, ref WaitingMobComponent wait, Mob mob, WaitingCrowd crowd, float dt)
		{
			var crowds = world.GetPool<CrowdInstanceComponent>();
			if (!crowds.Has(entity) || !MobClips.TryGet(crowds.Get(entity).Library, AnimationType.Attack, out var clip))
				return;
			float length = Mathf.Max(0.1f, clip.FrameCount / Mathf.Max(1f, crowds.Get(entity).Library.BakeFps));
			wait.Timer -= dt;
			bool hitting = Animation(world, entity).Requested == AnimationType.Attack;
			if (hitting && !wait.Struck && wait.Timer <= length * (1f - BlowShare))
			{
				wait.Struck = true;
				if (LoadingScreen.Instance == null && !string.IsNullOrEmpty(crowd.BlowEffectId))
				{
					ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
					fx.EffectId = crowd.BlowEffectId;
					fx.Position = mob.transform.position + mob.transform.forward * 0.7f + Vector3.up * 1.4f;
				}
			}
			if (wait.Timer > 0f)
				return;
			wait.Struck = hitting;
			wait.Timer = hitting ? Random.Range(0.15f, 0.9f) : length;
			Show(world, entity, hitting ? AnimationType.Idle : AnimationType.Attack, 0f);
		}

		private static void Release(EcsWorld world, int entity)
		{
			world.GetPool<WaitingMobComponent>().Del(entity);
			if (!world.GetPool<HealthComponent>().Has(entity))
				return; // dying: its animation is set already
			Animation(world, entity).Requested = AnimationType.Run;
			var recalc = world.GetPool<PathRecalculation>();
			if (recalc.Has(entity))
				recalc.Get(entity).LastTime = 0f; // a path at once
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

		private static void Show(EcsWorld world, int entity, AnimationType type, float time)
		{
			Animation(world, entity).Requested = type;
			var crowds = world.GetPool<CrowdInstanceComponent>();
			if (!crowds.Has(entity))
				return;
			ref var crowd = ref crowds.Get(entity);
			crowd.CurrentClip = type;
			crowd.ClipTime = time;
			crowd.Initialized = true;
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
