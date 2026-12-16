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
		// Last resort: stranded this long, the mob is moved even while on screen (to any reachable spawn point), and
		// if there is none it is removed quietly (no loot, no frag). A wave must never wait on an unreachable mob.
		private const float StrandedForceTime = 20f;
		// No-progress watchdog: a mob farther than NoProgressMinDistance from the target that stays within
		// NoProgressRadius of one spot for NoProgressTime counts as stranded too, even with a "complete" path
		// (pinned against a closed gate or wedged in geometry). Ranged mobs stand still on purpose — skipped.
		private const float NoProgressMinDistance = 8f;
		private const float NoProgressRadius = 1.5f;
		private const float NoProgressTime = 10f;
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
		private readonly List<int> _toRemove = new List<int>();
		// Pause (world frozen by the UI): Time.time keeps running, so the per-mob timers (PathRecalculation.LastTime)
		// are shifted by the paused span on resume — otherwise a long pause reads as "no progress" for every mob and the
		// stranded watchdog teleports them away, on screen included (StrandedForceTime).
		private bool _frozen;
		private float _frozenSince;

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var mobPool = world.GetPool<MobComponent>();
			var pathPool = world.GetPool<MovePath>();
			var recalcPool = world.GetPool<PathRecalculation>();

			if (world.IsWorldFrozen())
			{
				if (!_frozen)
				{
					_frozen = true;
					_frozenSince = Time.time;
				}
				return; // nothing moves: no paths, no watchdog
			}
			if (_frozen)
			{
				_frozen = false;
				float paused = Time.time - _frozenSince;
				foreach (int entity in world.Filter<PathRecalculation>().End())
				{
					ref var r = ref recalcPool.Get(entity);
					if (r.LastTime > 0f) // 0 = "recalculate now" (FormationSystem)
						r.LastTime += paused;
				}
			}
			if (world.IsDialogueActive())
			{
				HoldForDialogue(world);
				return;
			}
			if (_held.Count > 0)
				ReleaseHeld(world);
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
			// Allied soldiers: mobs go for the nearest of the player and them.
			bool hasLiveTargets = false;
			foreach (var e in altTargetFilter)
				hasLiveTargets |= altTargetPool.Get(e).Always;

			var rangedPool = world.GetPool<RangedAttackerComponent>();
			// The player is down: the crowd stands around on purpose, nobody is stranded.
			bool matchOver = world.TryGetAsSingleton<FailSequenceComponent>(out var failing)
			                 && failing.Phase != FailSequencePhase.Inactive;

			// At most one relocation search per frame (it probes a path from every spawn point).
			bool relocatedThisFrame = false;
			_toRemove.Clear();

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

				// LastTime 0 = "recalculate now" (FormationSystem): not a real timestamp, so no elapsed time either —
				// otherwise the whole game time counted as "no progress" and the mob was relocated at once.
				float elapsed = recalc.LastTime > 0f ? Mathf.Max(0f, now - recalc.LastTime) : 0f;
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
					if (hasLiveTargets && TryNearestLiveTarget(altTargetPool, altTargetFilter, mobPos, targetPos, out var livePos))
						targetOnMesh = Snap(livePos, out to);
				}

				bool found = TryCalculate(mobPos, to, _navPath, out bool complete);

				// No progress: far from the target and hardly moved for a while (see NoProgressTime).
				bool noProgress = false;
				if (targetOnMesh && !rangedPool.Has(entity)
				    && (mobPos - to).sqrMagnitude > NoProgressMinDistance * NoProgressMinDistance)
				{
					if ((mobPos - recalc.ProgressAnchor).sqrMagnitude > NoProgressRadius * NoProgressRadius)
					{
						recalc.ProgressAnchor = mobPos;
						recalc.NoProgressTime = 0f;
					}
					else
					{
						recalc.NoProgressTime += elapsed;
						noProgress = recalc.NoProgressTime >= NoProgressTime;
					}
				}
				else
				{
					recalc.ProgressAnchor = mobPos;
					recalc.NoProgressTime = 0f;
				}

				// Stranded: the target is on the navmesh but this mob can't get to it.
				if ((complete && !noProgress) || !targetOnMesh || matchOver)
				{
					recalc.StrandedTime = 0f;
				}
				else
				{
					recalc.StrandedTime += elapsed;
					if (noProgress)
						recalc.StrandedTime = Mathf.Max(recalc.StrandedTime, StrandedRelocateTime);
					bool force = recalc.StrandedTime >= StrandedForceTime;
					if (recalc.StrandedTime >= StrandedRelocateTime && !relocatedThisFrame && (force || !IsOnScreen(mobPos)))
					{
						relocatedThisFrame = true;
						string mobId = mob.Config != null ? mob.Config.Id : mobGO.name;
						if (TryFindRelocation(world, to, allowOnScreen: force, out var spot))
						{
							Debug.Log($"[Stranded] {mobId} at {mobPos} ({(noProgress ? "no progress" : "no path")}, " +
							          $"{recalc.StrandedTime:0.#} s) relocated to {spot}");
							mob.Value.Teleport(spot); // warps the agent (a transform write slid it back to the closed gate)
							if (inertiaPool.Has(entity))
								inertiaPool.Del(entity);
							recalc.StrandedTime = 0f;
							recalc.ProgressAnchor = spot;
							recalc.NoProgressTime = 0f;
							found = TryCalculate(spot, to, _navPath, out complete);
						}
						else if (force)
						{
							Debug.LogWarning($"[Stranded] {mobId} at {mobPos} ({(noProgress ? "no progress" : "no path")}, " +
							                 $"{recalc.StrandedTime:0.#} s): no reachable spawn point — removed");
							_toRemove.Add(entity);
							continue;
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

			// Quietly removed stranded mobs (after the loop: deleting entities reorders the raw filter array).
			foreach (int entity in _toRemove)
			{
				var view = mobPool.Get(entity).Value;
				if (view != null)
					DyingMobSystem.ReturnToPool(world, view);
				world.DelEntity(entity);
			}
			_toRemove.Clear();
		}

		// The player can't move or shoot during a dialogue (DialogueSystem), so the running mobs stop where they are and listen.
		private readonly List<EcsPackedEntity> _held = new();

		private void HoldForDialogue(EcsWorld world)
		{
			var pathPool = world.GetPool<MovePath>();
			var animPool = world.GetPool<AnimationStateComponent>();
			var movePool = world.GetPool<MoveComponent>();
			foreach (int entity in world.Filter<MobComponent>().Inc<PathRecalculation>().Inc<MoveComponent>().End())
			{
				if (pathPool.Has(entity))
					pathPool.Del(entity);
				movePool.Get(entity).Direction = Vector3.zero;
				if (!animPool.Has(entity))
					continue;
				ref var anim = ref animPool.Get(entity);
				if (anim.Requested != Scene.Animation.AnimationType.Run)
					continue;
				anim.Requested = Scene.Animation.AnimationType.Idle;
				_held.Add(world.PackEntity(entity));
			}
		}

		private void ReleaseHeld(EcsWorld world)
		{
			var recalcPool = world.GetPool<PathRecalculation>();
			var animPool = world.GetPool<AnimationStateComponent>();
			foreach (var packed in _held)
			{
				if (!packed.Unpack(world, out int entity))
					continue;
				if (recalcPool.Has(entity))
					recalcPool.Get(entity).LastTime = 0f; // a new path at once
				if (animPool.Has(entity) && animPool.Get(entity).Requested == Scene.Animation.AnimationType.Idle)
					animPool.Get(entity).Requested = Scene.Animation.AnimationType.Run;
			}
			_held.Clear();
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
		/// A spawn point inside the level's spawn ring around the player, off screen (unless
		/// <paramref name="allowOnScreen"/>), with a complete path to <paramref name="target"/> — the closest such one
		/// to the player; an off-screen one is preferred. Same distance gating as SpawnPointSystem.
		/// </summary>
		private bool TryFindRelocation(EcsWorld world, Vector3 target, bool allowOnScreen, out Vector3 spot)
		{
			spot = default;
			if (!world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) || level.Value == null
			    || !world.TryGetAsSingleton<NavMeshManagerComponent>(out var manager) || manager.Value == null)
				return false;
			level.Value.GetSpawnDistance(manager.Value.DistanceBetweenSectors, out float minDistance, out float maxDistance);

			// Only points of the current wave (a preset for this difficulty level): an old platform's point may still be
			// reachable through a gate that closes a moment later — the mob would be locked in behind it. Levels whose
			// current stage has no point at all (a walk-to step) fall back to any point.
			bool hasLevel = world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) && difficulty.Stage != null;
			var currentLevel = hasLevel ? difficulty.Stage.DifficultyLevel : default;
			var spawnPool = world.GetPool<SpawnPointComponent>();
			bool anyForLevel = false;
			if (hasLevel)
				foreach (var e in world.Filter<SpawnPointComponent>().End())
				{
					var point = spawnPool.Get(e).Value;
					if (point != null && point.isActiveAndEnabled && point.HasLevel(currentLevel))
					{
						anyForLevel = true;
						break;
					}
				}
			float best = float.MaxValue;
			bool any = false, bestOnScreen = true;
			foreach (var e in world.Filter<SpawnPointComponent>().End())
			{
				var point = spawnPool.Get(e).Value;
				if (point == null || !point.isActiveAndEnabled)
					continue;
				if (anyForLevel && !point.HasLevel(currentLevel))
					continue;
				var pos = point.transform.position;
				float d = Vector3.Distance(pos, target);
				if (d < minDistance || d > maxDistance)
					continue;
				bool onScreen = IsOnScreen(pos);
				if (onScreen && !allowOnScreen)
					continue;
				// Off screen beats on screen; then the closer one.
				if (any && (onScreen && !bestOnScreen || onScreen == bestOnScreen && d >= best))
					continue;
				if (!Snap(pos, out var navPos)
				    || !TryCalculate(navPos, target, _probePath, out bool complete) || !complete)
					continue;
				best = d;
				bestOnScreen = onScreen;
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

		/// <summary>The closest target marked Always, if it is closer to the mob than the player.</summary>
		private static bool TryNearestLiveTarget(EcsPool<ZombieTargetComponent> pool, EcsFilter filter, Vector3 from,
			Vector3 player, out Vector3 result)
		{
			float best = (player - from).sqrMagnitude;
			bool found = false;
			result = player;
			foreach (var entity in filter)
			{
				ref var target = ref pool.Get(entity);
				if (!target.Always || target.Value == null)
					continue;
				float d = (target.Value.position - from).sqrMagnitude;
				if (d >= best)
					continue;
				best = d;
				result = target.Value.position;
				found = true;
			}
			return found;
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
