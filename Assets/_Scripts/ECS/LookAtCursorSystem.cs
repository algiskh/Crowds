using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	public sealed class LookAtCursorSystem : IEcsRunSystem
	{
		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();

			// A dead player doesn't turn after the cursor (the world may keep running behind the fail window).
			if (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
				return;

			// No gun yet: the player looks where they walk (UnarmedSystem, IntroSystem).
			if (world.IsUnarmed() || world.IsDialogueActive() || world.IsStoryScene())
				return;

			ref var camera = ref world.GetAsSingleton<CameraComponent>().Value;
			ref var cursor = ref world.GetAsSingleton<VirtualAimCursorComponent>();

			var lookPool = world.GetPool<LookAtCursor>();

			Vector2 screenPos = cursor.ScreenPosition;

			// The ray from the cursor is the same for all entities — compute it once.
			Ray cursorRay = camera.ScreenPointToRay(screenPos);

			foreach (var entity in world.Filter<LookAtCursor>().End())
			{
				ref var comp = ref lookPool.Get(entity);
				if (comp.Transform == null) continue;

				Vector3 lookTargetWorld;

				if (comp.Mode3D)
				{
					// The plane depends on the target's height, so build it individually.
					var plane = new Plane(Vector3.up, comp.Transform.position);
					if (!plane.Raycast(cursorRay, out float distance))
						continue;
					lookTargetWorld = cursorRay.GetPoint(distance);
				}
				else
				{
					Vector3 objectScreenPos = camera.WorldToScreenPoint(comp.Transform.position);
					lookTargetWorld = camera.ScreenToWorldPoint(
						new Vector3(screenPos.x, screenPos.y, objectScreenPos.z));
				}

				Vector3 lookDir = lookTargetWorld - comp.Transform.position;
				if (lookDir.sqrMagnitude < 0.000001f) continue;
				lookDir.Normalize();

				if (comp.Mode3D)
				{
					comp.Transform.rotation = Quaternion.LookRotation(lookDir, Vector3.up);
				}
				else
				{
					float angle = Mathf.Atan2(lookDir.x, lookDir.y) * Mathf.Rad2Deg;
					comp.Transform.rotation = Quaternion.Euler(0f, 0f, -angle);
				}
			}
		}
	}
}
