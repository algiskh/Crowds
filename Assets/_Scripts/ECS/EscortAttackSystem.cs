using Leopotam.EcsLite;
using Scene.Animation;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Zombies that have reached the companion at her lock (<see cref="EscortNpc"/>) stop there instead of running on the spot
	/// against her, and face her: those with arm swings (Slow, Fast) hit her standing (MobSwingSystem does it once they stand),
	/// the toxic ones bite (<see cref="AnimationType.Eat"/>, or Idle, which is their biting clip). They go on when the player
	/// comes closer than she is, or she is no longer a target. Visual + movement only: the damage is EscortSystem.Contacts.
	/// Runs before MoveSystem (takes the mob's path away every frame). See Docs/KeyLevelFeature.md.
	/// </summary>
	public sealed class EscortAttackSystem : IEcsRunSystem
	{
		private const float TurnSpeed = 360f;
		private const float PlayerCloser = 0.3f; // m the player has to be nearer by before one at her lets go

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<EscortComponent>(out var escort) || world.IsWorldFrozen() || world.IsDialogueActive())
				return;
			bool target = escort.State == EscortState.Working && escort.View != null &&
			              !(world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive);
			var attackers = world.GetPool<EscortAttackerComponent>();
			if (!target && world.Filter<EscortAttackerComponent>().End().GetEntitiesCount() == 0)
				return;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;

			var mobs = world.GetPool<MobComponent>();
			var moves = world.GetPool<MoveComponent>();
			var paths = world.GetPool<MovePath>();
			var recalcs = world.GetPool<PathRecalculation>();
			var crowds = world.GetPool<CrowdInstanceComponent>();
			var animations = world.GetPool<AnimationStateComponent>();
			Vector3 her = escort.View != null ? escort.View.transform.position : default, him = player.Value.transform.position;
			float turn = TurnSpeed * world.GameDeltaTime();

			foreach (int entity in world.Filter<MobComponent>().Inc<MoveComponent>().Exc<MeleeAttackerComponent>().Exc<RangedAttackerComponent>()
				         .Exc<TickComponent>().Exc<MoldBlobComponent>().Exc<LiquidatorComponent>().End())
			{
				ref var mob = ref mobs.Get(entity);
				if (mob.Value == null || mob.Config == null || !mob.Value.gameObject.activeSelf)
					continue;
				bool known = attackers.Has(entity);
				var body = mob.Value.transform;
				Vector3 to = Flat(her - body.position);
				float reach = mob.Config.HitRadius + (known ? EscortSystem.ContactSlack : 0f);
				bool here = target && to.magnitude <= reach && Flat(him - body.position).magnitude + (known ? PlayerCloser : 0f) >= to.magnitude;
				if (!here)
				{
					if (!known)
						continue;
					var was = attackers.Get(entity).Clip;
					attackers.Del(entity);
					if (animations.Has(entity) && animations.Get(entity).Requested == was)
						animations.Get(entity).Requested = AnimationType.Run;
					if (recalcs.Has(entity))
						recalcs.Get(entity).LastTime = 0f; // a new path at once
					continue;
				}

				if (!known)
				{
					// Run = the swings take it from here.
					var clip = MobClips.Has(mob.Value, crowds, entity, AnimationType.RunAttack) && MobClips.Has(mob.Value, crowds, entity, AnimationType.Attack)
						? AnimationType.Run
						: MobClips.Has(mob.Value, crowds, entity, AnimationType.Eat) ? AnimationType.Eat : AnimationType.Idle;
					attackers.Add(entity).Clip = clip;
				}
				var wanted = attackers.Get(entity).Clip;
				if (wanted != AnimationType.Run)
				{
					if (!animations.Has(entity))
						animations.Add(entity);
					animations.Get(entity).Requested = wanted;
				}
				moves.Get(entity).Direction = Vector3.zero;
				if (paths.Has(entity))
					paths.Del(entity);
				if (recalcs.Has(entity))
					recalcs.Get(entity).NoProgressTime = 0f; // busy, not stranded (MobPathfindingSystem)
				if (to.sqrMagnitude > 0.0001f)
					body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(to), turn);
			}
		}

		private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
	}
}
