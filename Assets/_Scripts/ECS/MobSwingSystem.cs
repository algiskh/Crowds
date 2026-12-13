using System.Collections.Generic;
using Leopotam.EcsLite;
using Scene.Animation;
using UnityEngine;

namespace ECS
{
	/// <summary>True if a mob's view (baked VAT library or Animator) has an optional clip.</summary>
	public static class MobClips
	{
		public static bool Has(Mob mob, EcsPool<CrowdInstanceComponent> crowdPool, int entity, AnimationType type)
		{
			if (!crowdPool.Has(entity))
				return mob != null && mob.Animator != null && mob.Animator.HasState(type);
			return TryGet(crowdPool.Get(entity).Library, type, out _);
		}

		// CrowdAnimationLibrary.TryGetClip falls back to the first clip: check the type.
		public static bool TryGet(CrowdAnimationLibrary library, AnimationType type, out CrowdClip clip)
		{
			clip = default;
			return library != null && library.TryGetClip(type, out clip) && clip.Type == type;
		}
	}

	/// <summary>
	/// Arm swings of the contact mobs (Slow, Fast). Visual only: the damage stays with CollisionSystem (by distance).
	/// Every VAT mob whose library has both <see cref="AnimationType.Attack"/> and <see cref="AnimationType.RunAttack"/>
	/// (the same swing over running legs, composed by MobModelPipeline) swings: on the run when a target is about to be in
	/// reach, standing while it is in contact. The two clips share the swing's normalised time, so a mob that catches up
	/// or falls behind changes its legs only. RunAttack lasts whole run cycles and starts / ends on a cycle's
	/// border, so the legs don't snap. Takes over only from Run: skid, eating, jumps and attackers are left alone.
	/// Runs after MobSkidSystem and before CrowdRenderSystem (writes its clip and time).
	/// </summary>
	public sealed class MobSwingSystem : IEcsRunSystem
	{
		private const float ContactSlack = 0.25f;    // on top of MobConfig.HitRadius
		private const float StrikeTime = 0.6f;       // seconds from the swing's start to its blow: how early a runner starts
		private const float StandingStart = 0.2f;    // a standing mob is already hurting: skip part of the windup
		private const float PauseMin = 0.4f, PauseMax = 1.4f; // between two swings on the run
		private const float StopSpeed = 0.25f, GoSpeed = 0.45f; // standing ↔ running, share of the mob's speed
		private const float SpeedSmoothing = 10f;

		private readonly List<Vector3> _targets = new();

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (world.IsWorldFrozen())
				return;
			float dt = world.GameDeltaTime();
			if (dt <= 0f)
				return;
			CollectTargets(world);

			var mobPool = world.GetPool<MobComponent>();
			var crowdPool = world.GetPool<CrowdInstanceComponent>();
			var animPool = world.GetPool<AnimationStateComponent>();
			var swingPool = world.GetPool<MobSwingComponent>();

			foreach (var entity in world.Filter<MobComponent>().Inc<CrowdInstanceComponent>().Exc<MeleeAttackerComponent>()
				         .Exc<RangedAttackerComponent>().Exc<TickComponent>().End())
			{
				ref var mob = ref mobPool.Get(entity);
				if (mob.Value == null || !mob.Value.gameObject.activeSelf)
					continue;
				ref var crowd = ref crowdPool.Get(entity);
				if (!MobClips.TryGet(crowd.Library, AnimationType.RunAttack, out var runClip) ||
				    !MobClips.TryGet(crowd.Library, AnimationType.Attack, out var standClip))
					continue;

				Vector3 position = mob.Value.transform.position;
				if (!swingPool.Has(entity))
				{
					ref var added = ref swingPool.Add(entity);
					added.Active = false;
					added.Standing = false;
					added.Pause = Random.Range(0f, PauseMax);
					added.Speed = mob.Config.Speed;
					added.LastPosition = position;
				}
				ref var swing = ref swingPool.Get(entity);
				Vector3 step = position - swing.LastPosition;
				step.y = 0f;
				swing.LastPosition = position;
				swing.Speed = Mathf.Lerp(swing.Speed, step.magnitude / dt, 1f - Mathf.Exp(-SpeedSmoothing * dt));
				if (swing.Pause > 0f)
					swing.Pause -= dt;

				ref var anim = ref animPool.Has(entity) ? ref animPool.Get(entity) : ref AddDefault(animPool, entity);
				bool mine = swing.Active && (anim.Requested == AnimationType.Attack || anim.Requested == AnimationType.RunAttack);
				if (anim.OverrideActive || !mine && anim.Requested != AnimationType.Run)
				{
					// Slipping or busy with something else.
					if (mine)
						anim.Requested = AnimationType.Run;
					swing.Active = false;
					continue;
				}

				float reach = mob.Config.HitRadius + ContactSlack;
				float range = reach + mob.Config.Speed * StrikeTime;
				float distance = NearestTarget(position, range);
				if (!swing.Active && distance > range)
					continue;
				float share = swing.Speed / Mathf.Max(0.1f, mob.Config.Speed);
				swing.Standing = share < (swing.Standing ? GoSpeed : StopSpeed);
				bool contact = distance <= reach;

				float runLength = Duration(crowd.Library, runClip), standLength = Duration(crowd.Library, standClip);
				if (swing.Active)
				{
					bool wasStanding = anim.Requested == AnimationType.Attack;
					float time = crowd.ClipTime / (wasStanding ? standLength : runLength);
					if (time + dt / (wasStanding ? standLength : runLength) < 1f)
					{
						if (wasStanding != swing.Standing)
							Show(ref anim, ref crowd, swing.Standing, time * (swing.Standing ? standLength : runLength));
						continue;
					}
					// Over: hit again while in contact, otherwise back to the run.
					if (contact)
					{
						Show(ref anim, ref crowd, swing.Standing, 0f);
						continue;
					}
					swing.Active = false;
					swing.Pause = Random.Range(PauseMin, PauseMax);
					anim.Requested = AnimationType.Run;
					crowd.CurrentClip = AnimationType.Run; // the run goes on from where the swing's legs ended
					crowd.ClipTime = wasStanding ? 0f : crowd.ClipTime - runLength;
					continue;
				}

				if (swing.Standing)
				{
					if (!contact) // stuck in the crowd behind the others
						continue;
					swing.Active = true;
					Show(ref anim, ref crowd, true, StandingStart * standLength);
				}
				else if ((contact || swing.Pause <= 0f) && crowd.Initialized && crowd.CurrentClip == AnimationType.Run &&
				         MobClips.TryGet(crowd.Library, AnimationType.Run, out var cycleClip))
				{
					float cycle = Duration(crowd.Library, cycleClip);
					float phase = Mathf.Repeat(crowd.ClipTime, cycle);
					if (phase + dt < cycle)
						continue; // wait for the next stride
					swing.Active = true;
					Show(ref anim, ref crowd, false, phase - cycle); // CrowdRenderSystem adds dt
				}
			}
		}

		private static void Show(ref AnimationStateComponent anim, ref CrowdInstanceComponent crowd, bool standing, float time)
		{
			anim.Requested = standing ? AnimationType.Attack : AnimationType.RunAttack;
			crowd.CurrentClip = anim.Requested;
			crowd.ClipTime = time;
			crowd.Initialized = true;
		}

		private static float Duration(CrowdAnimationLibrary library, in CrowdClip clip) =>
			Mathf.Max(0.05f, clip.FrameCount / Mathf.Max(1f, library.BakeFps));

		private void CollectTargets(EcsWorld world)
		{
			_targets.Clear();
			bool playerDead = world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive;
			if (!playerDead && world.TryGetAsSingleton<PlayerComponent>(out var player) && player.Value != null)
				_targets.Add(player.Value.transform.position);
			var others = world.GetPool<ZombieTargetComponent>(); // allied soldiers, fleeing cheerleaders
			foreach (var entity in world.Filter<ZombieTargetComponent>().End())
			{
				var target = others.Get(entity).Value;
				if (target != null)
					_targets.Add(target.position);
			}
		}

		// Flat distance; float.MaxValue when nobody is within range.
		private float NearestTarget(Vector3 from, float range)
		{
			float best = range * range;
			bool found = false;
			foreach (var target in _targets)
			{
				float x = target.x - from.x, z = target.z - from.z, sqr = x * x + z * z;
				if (sqr > best)
					continue;
				best = sqr;
				found = true;
			}
			return found ? Mathf.Sqrt(best) : float.MaxValue;
		}

		private static ref AnimationStateComponent AddDefault(EcsPool<AnimationStateComponent> pool, int entity)
		{
			ref var anim = ref pool.Add(entity);
			anim.Requested = AnimationType.Run;
			anim.HasCurrent = false;
			anim.Restart = false;
			anim.OverrideActive = false;
			return ref anim;
		}
	}
}
