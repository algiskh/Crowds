using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Draws a blob shadow (<see cref="BlobShadows"/>) under every active mob — skinned and VAT alike — in one
	/// instanced call. Mobs don't cast real shadows (MobSpawnSystem.SetupNewInstance, CrowdRenderSystem), so this is
	/// their only shadow. Culled against the camera frustum; skipped while wading (the water hides the ground).
	/// Runs after WadeSystem/CrowdRenderSystem, when the mob transforms are final. See Docs/BlobShadowFeature.md.
	/// </summary>
	public class BlobShadowSystem : IEcsRunSystem
	{
		private const float CullMargin = 1.5f;
		private const float WadeHideDepth = 0.05f;

		private readonly List<Matrix4x4> _matrices = new(256);
		private readonly Plane[] _frustum = new Plane[6];

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var mobPool = world.GetPool<MobComponent>();
			var wadePool = world.GetPool<WadeComponent>();
			var tickPool = world.GetPool<TickComponent>();

			bool cull = world.TryGetAsSingleton<CameraComponent>(out var cameraSingleton) && cameraSingleton.Value != null;
			if (cull)
				GeometryUtility.CalculateFrustumPlanes(cameraSingleton.Value, _frustum);

			_matrices.Clear();
			foreach (var entity in world.Filter<MobComponent>().End())
			{
				ref var mob = ref mobPool.Get(entity);
				if (mob.Value == null || !mob.Value.gameObject.activeInHierarchy)
					continue;
				if (wadePool.Has(entity) && wadePool.Get(entity).Depth > WadeHideDepth)
					continue;
				// A tick on a wall, in flight or riding the player is off the floor: no disc under it.
				if (tickPool.Has(entity) && !TickSystem.OnFloor(tickPool.Get(entity).State))
					continue;
				var feet = mob.Value.transform.position;
				if (cull && !InView(feet))
					continue;
				float radius = BlobShadows.RadiusFor(mob.Config != null ? mob.Config.Prefab : mob.Value);
				if (mob.Config is MoldBlobConfig blob) // one prefab, sizes by config
					radius *= blob.Scale;
				BlobShadows.Add(_matrices, feet, radius);
			}
			BlobShadows.Draw(_matrices);
		}

		private bool InView(Vector3 point)
		{
			for (int i = 0; i < _frustum.Length; i++)
				if (_frustum[i].GetDistanceToPoint(point) < -CullMargin)
					return false;
			return true;
		}
	}
}
