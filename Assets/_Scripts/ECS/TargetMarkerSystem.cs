using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Shows what auto-aim is locked on (<see cref="TargetMarker"/>): red for an enemy, amber for a crate or another
	/// breakable. Nothing without a lock. Registered right after AutoAimSystem. See Docs/AutoAimFeature.md.
	/// </summary>
	public sealed class TargetMarkerSystem : IEcsRunSystem
	{
		private const float PopTime = 0.15f;
		private const float PopSize = 0.6f;
		private static readonly Color EnemyColor = new(1f, 0.2f, 0.28f, 0.95f);
		private static readonly Color BreakableColor = new(1f, 0.76f, 0.2f, 0.95f);

		private EcsPackedEntity _shown;
		private float _pop;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<AutoAimComponent>(out var aim) || !aim.HasTarget || !aim.Target.Unpack(world, out int target) ||
			    !world.TryGetAsSingleton<CameraComponent>(out var camera) || camera.Value == null ||
			    (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive))
			{
				_shown = default;
				return;
			}

			if (!_shown.EqualsTo(aim.Target))
			{
				_shown = aim.Target;
				_pop = 1f;
			}
			_pop = Mathf.MoveTowards(_pop, 0f, Time.deltaTime / PopTime);
			float pop = 1f + PopSize * _pop;

			var mobs = world.GetPool<MobComponent>();
			var breakables = world.GetPool<BreakableComponent>();
			if (mobs.Has(target) && mobs.Get(target).Value != null)
			{
				ref var mob = ref mobs.Get(target);
				var feet = mob.Value.transform.position;
				var collider = mob.Value.Collider;
				float top = collider != null && collider.enabled ? collider.bounds.max.y : feet.y + 1.9f;
				float radius = BlobShadows.RadiusFor(mob.Config != null ? mob.Config.Prefab : mob.Value) * 1.25f;
				TargetMarker.Draw(feet, radius, top, EnemyColor, pop, camera.Value);
			}
			else if (breakables.Has(target) && breakables.Get(target).Value != null && breakables.Get(target).Value.Collider != null)
			{
				var bounds = breakables.Get(target).Value.Collider.bounds;
				var feet = new Vector3(bounds.center.x, breakables.Get(target).Value.transform.position.y, bounds.center.z);
				float radius = Mathf.Clamp(new Vector2(bounds.extents.x, bounds.extents.z).magnitude * 1.1f, 0.6f, 2.5f);
				TargetMarker.Draw(feet, radius, bounds.max.y, BreakableColor, pop, camera.Value);
			}
		}
	}
}
