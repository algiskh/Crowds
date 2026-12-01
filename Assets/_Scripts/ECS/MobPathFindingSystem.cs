using Leopotam.EcsLite;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	public class MobPathfindingSystem : IEcsRunSystem
	{
		// A mob pushed off the navmesh (into a wall, a fridge, slid off the ice) or a target standing just off it:
		// path from/to the nearest navmesh point within this radius. Without it CalculatePath fails and the mob
		// never gets a path again.
		private const float SnapRadius = 3f;
		// A mob that can't reach the reachable target (sealed behind a closed gate, stuck in geometry) for this long
		// is moved, off screen, to a spawn point that can reach the player. Otherwise a wave's MobsCleared waits forever.
		private const float StrandedRelocateTime = 6f;
		private const float ScreenMargin = 0.1f;
		// At most this many path searches per frame. Interval recalcs are spread out anyway; this caps the spikes when
		// many mobs are forced to repath at once (EnterChase, a breakable destroyed, a gate opening). Due mobs over the
		// budget wait a frame; the scan starts where the previous frame stopped, so nobody starves.
		private const int PathBudgetPerFrame = 24;
		private int _cursor;

		// Reusable path buffer — one object for the whole system.
		private readonly NavMeshPath _navPath = new NavMeshPath();
		private readonly NavMeshPath _probePath = new NavMeshPath();
		private Vector3[] _cornersBuffer = new Vector3[32];

		// A pool of List<Vector3> for waypoints, to avoid allocating on every recalculation.
		private readonly Stack<List<Vector3>> _waypointListPool = new Stack<List<Vector3>>();

		private Camera _camera;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var mobPool = world.GetPool<MobComponent>();
			var pathPool = world.GetPool<MovePath>();
			var recalcPool = world.GetPool<PathRecalculation>();
			var requestPool = world.GetPool<PathRecalculationRequest>();
			var movePool = world.GetPool<MoveComponent>();
			var inertiaPool = world.GetPool<InertiaComponent>();

			if (!world.TryGetAsSingleton<PlayerComponent>(out var playerSingleton))
				return;

			var targetPos = playerSingleton.Value.transform.position;
			float now = Time.time;

			// The player's navmesh point, once per frame (alt targets are snapped per mob).
			bool playerOnMesh = Snap(targetPos, out var playerNavPos);

			// Player down + other targets alive (escaping cheerleaders): every mob goes for the nearest one instead.
			var altTargetPool = world.GetPool<ZombieTargetComponent>();
			var altTargetFilter = world.Filter<ZombieTargetComponent>().End();
			bool useAltTargets = altTargetFilter.GetEntitiesCount() > 0
			                     && world.TryGetAsSingleton<FailSequenceComponent>(out var fail)
			                     && fail.Phase != FailSequencePhase.Inactive;

			// At most one relocation search per frame (it probes a path from every spawn point).
			bool relocatedThisFrame = false;

			var filter = world.Filter<MobComponent>().Inc<PathRecalculation>().End();
			int count = filter.GetEntitiesCount();
			var raw = filter.GetRawEntities();
			if (_cursor >= count)
				_cursor = 0;
			int budget = PathBudgetPerFrame;
			int nextCursor = _cursor;
			// Round-robin over a snapshot of the order: the loop never adds/removes MobComponent or PathRecalculation.
			for (int k = 0; k < count; k++)
			{
				int index = (_cursor + k) % count;
				int entity = raw[index];
				ref var recalc = ref recalcPool.Get(entity);
				bool forced = requestPool.Has(entity);

				if (!forced && now - recalc.LastTime < recalc.Interval)
					continue;
				if (budget <= 0)
				{
					nextCursor = index; // resume here next frame
					break;
				}
				budget--;
				nextCursor = (index + 1) % count;

				ref var mob = ref mobPool.Get(entity);
				var mobGO = mob.Value != null ? mob.Value.gameObject : null;
				if (mobGO == null)
				{
					if (forced) requestPool.Del(entity);
					continue;
				}

				float elapsed = Mathf.Max(0f, now - recalc.LastTime);
				recalc.LastTime = now;
				if (forced) requestPool.Del(entity);

				var mobPos = mobGO.transform.position;
				Vector3 to;
				bool targetOnMesh;
				if (useAltTargets)
				{
					var altTarget = NearestTarget(altTargetPool, altTargetFilter, mobPos, targetPos);
					targetOnMesh = Snap(altTarget, out to);
				}
				else
				{
					targetOnMesh = playerOnMesh;
					to = playerNavPos;
				}

				bool found = TryCalculate(mobPos, to, _navPath, out bool complete);

				// Stranded: the target is on the navmesh but this mob can't get to it.
				if (complete || !targetOnMesh)
				{
					recalc.StrandedTime = 0f;
				}
				else
				{
					recalc.StrandedTime += elapsed;
					if (recalc.StrandedTime >= StrandedRelocateTime && !relocatedThisFrame && !IsOnScreen(mobPos))
					{
						relocatedThisFrame = true;
						if (TryFindRelocation(world, to, out var spot))
						{
							mobGO.transform.position = spot;
							if (inertiaPool.Has(entity))
								inertiaPool.Del(entity);
							recalc.StrandedTime = 0f;
							found = TryCalculate(spot, to, _navPath, out complete);
						}
					}
				}

				if (found)
				{
					// Partial paths too: the mob walks to the closest reachable point (e.g. a closed gate) and waits
					// there instead of walking blindly through walls.
					SetPath(pathPool, entity, _navPath);
				}
				else if (!pathPool.Has(entity) && movePool.Has(entity))
				{
					// No path at all and none to follow: stand still. MoveSystem would otherwise move the mob along
					// its last Direction forever (MoveDirect), through walls and off the level.
					movePool.Get(entity).Direction = Vector3.zero;
				}
				// Otherwise keep following the previous path: it is still on the navmesh.
			}
			_cursor = nextCursor;
		}

		private static bool Snap(Vector3 position, out Vector3 navPosition)
		{
			if (NavMesh.SamplePosition(position, out var hit, SnapRadius, NavMesh.AllAreas))
			{
				navPosition = hit.position;
				return true;
			}
			navPosition = position;
			return false;
		}

		/// <summary>Path from <paramref name="from"/> (snapped to the navmesh) to <paramref name="to"/>; true for a complete or partial path.</summary>
		private static bool TryCalculate(Vector3 from, Vector3 to, NavMeshPath path, out bool complete)
		{
			complete = false;
			Snap(from, out var start);
			if (!NavMesh.CalculatePath(start, to, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid)
				return false;
			complete = path.status == NavMeshPathStatus.PathComplete;
			return true;
		}

		private void SetPath(EcsPool<MovePath> pathPool, int entity, NavMeshPath path)
		{
			int cornerCount = path.GetCornersNonAlloc(_cornersBuffer);
			if (cornerCount == _cornersBuffer.Length)
			{
				// The buffer was full — grow it and read again.
				_cornersBuffer = new Vector3[_cornersBuffer.Length * 2];
				cornerCount = path.GetCornersNonAlloc(_cornersBuffer);
			}

			ref var movePath = ref pathPool.Has(entity)
				? ref pathPool.Get(entity)
				: ref pathPool.Add(entity);

			List<Vector3> waypoints = movePath.Waypoints;
			if (waypoints == null)
				waypoints = _waypointListPool.Count > 0 ? _waypointListPool.Pop() : new List<Vector3>(16);
			waypoints.Clear();
			for (int i = 0; i < cornerCount; i++)
				waypoints.Add(_cornersBuffer[i]);

			movePath.Waypoints = waypoints;
			movePath.CurrentIndex = 0;
		}

		/// <summary>
		/// A spawn point inside the level's spawn ring around the player, off screen, with a complete path to
		/// <paramref name="target"/> — the closest such one to the player. Same distance gating as SpawnPointSystem.
		/// </summary>
		private bool TryFindRelocation(EcsWorld world, Vector3 target, out Vector3 spot)
		{
			spot = default;
			if (!world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) || level.Value == null
			    || !world.TryGetAsSingleton<NavMeshManagerComponent>(out var manager) || manager.Value == null)
				return false;
			level.Value.GetSpawnDistance(manager.Value.DistanceBetweenSectors, out float minDistance, out float maxDistance);

			var spawnPool = world.GetPool<SpawnPointComponent>();
			float best = float.MaxValue;
			bool any = false;
			foreach (var e in world.Filter<SpawnPointComponent>().End())
			{
				var point = spawnPool.Get(e).Value;
				if (point == null || !point.isActiveAndEnabled)
					continue;
				var pos = point.transform.position;
				float d = Vector3.Distance(pos, target);
				if (d < minDistance || d > maxDistance || d >= best || IsOnScreen(pos))
					continue;
				if (!Snap(pos, out var navPos)
				    || !TryCalculate(navPos, target, _probePath, out bool complete) || !complete)
					continue;
				best = d;
				spot = navPos;
				any = true;
			}
			return any;
		}

		private bool IsOnScreen(Vector3 position)
		{
			if (_camera == null)
				_camera = Camera.main;
			if (_camera == null)
				return false;
			var v = _camera.WorldToViewportPoint(position);
			return v.z > 0f
			       && v.x > -ScreenMargin && v.x < 1f + ScreenMargin
			       && v.y > -ScreenMargin && v.y < 1f + ScreenMargin;
		}

		private static Vector3 NearestTarget(EcsPool<ZombieTargetComponent> pool, EcsFilter filter, Vector3 from, Vector3 fallback)
		{
			float best = float.MaxValue;
			Vector3 result = fallback;
			foreach (var entity in filter)
			{
				var t = pool.Get(entity).Value;
				if (t == null)
					continue;
				float d = (t.position - from).sqrMagnitude;
				if (d < best)
				{
					best = d;
					result = t.position;
				}
			}
			return result;
		}
	}
}
