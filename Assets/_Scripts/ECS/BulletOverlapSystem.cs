using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	public class BulletOverlapSystem : IEcsRunSystem
	{
		private const int BUFFER_SIZE = 32;

		// Effective "body radius" of the player for Enemy-bullet hits. The player has no
		// registered ColliderComponent, so the target is checked by distance
		// (bullet.Radius + this) — like mob contact damage in CollisionSystem.PlayerVsMob.
		private const float PLAYER_HIT_RADIUS = 0.4f;
		// Pitched shot (low target) reaching the floor: the same spark as a wall hit.
		private const string FloorImpactEffect = "wall_spark";

		private readonly Collider[] _overlapBuffer = new Collider[BUFFER_SIZE];
		private readonly RaycastHit[] _raycastBuffer = new RaycastHit[BUFFER_SIZE];

		// Reused every frame: collider → mob entity id.
		private readonly Dictionary<Collider, int> _mobColliderMap = new Dictionary<Collider, int>(64);
		// collider → breakable entity id (destructible environment).
		private readonly Dictionary<Collider, int> _breakableColliderMap = new Dictionary<Collider, int>(32);
		// Box-collider breakables are tested by footprint (XZ only, any height), not by physics: bullets fly at the
		// raised gun-muzzle height and would pass over low props (pallets) that read as cover from the top-down camera.
		private readonly List<BoxTarget> _breakableBoxes = new List<BoxTarget>(32);

		private struct BoxTarget
		{
			public int Entity;
			public BoxCollider Box;
			public Vector2 CenterXZ;   // world bounds centre, for a cheap distance reject
			public float RadiusXZ;
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var bulletPool = world.GetPool<BulletComponent>();
			var overlapPool = world.GetPool<BulletOverlapComponent>();
			var movePool = world.GetPool<MoveComponent>();
			var colliderPool = world.GetPool<ColliderComponent>();
			var mobPool = world.GetPool<MobComponent>();

			var bulletFilter = world.Filter<BulletComponent>().Inc<MoveComponent>().End();
			// No bullets in flight — don't rebuild the mob/breakable collider maps (saves O(mobs)/frame).
			if (bulletFilter.GetEntitiesCount() == 0)
				return;

			int layerMask = ~0;
			if (world.TryGetAsSingleton<MainHolderComponent>(out var mainHolder) && mainHolder.Value != null)
				layerMask = mainHolder.Value.DamageableLayerMask;

			// The only target of Enemy bullets — the player. Checked by distance (the player has no collider map).
			bool hasPlayer = world.TryGetAsSingleton<PlayerComponent>(out var playerSingleton) && playerSingleton.Value != null;
			Vector3 playerPos = hasPlayer ? playerSingleton.Value.transform.position : default;
			float dt = world.GameDeltaTime();
			var disposePool = world.GetPool<DisposableComponent>();
			var blockers = BulletBlocker.Active;

			// --- Build the collider → entity map for all mobs once per frame.
			_mobColliderMap.Clear();
			var mobFilter = world.Filter<MobComponent>().Inc<ColliderComponent>().End();
			foreach (var mobEntity in mobFilter)
			{
				ref var col = ref colliderPool.Get(mobEntity);
				if (col.CollisionType == CollisionType.Mob && col.Value != null)
					_mobColliderMap[col.Value] = mobEntity;
			}

			// --- And the map of breakable environment objects (same pattern).
			_breakableColliderMap.Clear();
			_breakableBoxes.Clear();
			var breakableFilter = world.Filter<BreakableComponent>().Inc<ColliderComponent>().End();
			foreach (var breakableEntity in breakableFilter)
			{
				ref var col = ref colliderPool.Get(breakableEntity);
				if (col.CollisionType != CollisionType.Breakable || col.Value == null)
					continue;
				if (col.Value is BoxCollider box)
				{
					if (!box.enabled || !box.gameObject.activeInHierarchy)
						continue;
					var b = box.bounds;
					_breakableBoxes.Add(new BoxTarget
					{
						Entity = breakableEntity,
						Box = box,
						CenterXZ = new Vector2(b.center.x, b.center.z),
						RadiusXZ = new Vector2(b.extents.x, b.extents.z).magnitude,
					});
				}
				else
				{
					_breakableColliderMap[col.Value] = breakableEntity;
				}
			}

			foreach (var bulletEntity in bulletFilter)
			{
				ref var bullet = ref bulletPool.Get(bulletEntity);
				ref var move = ref movePool.Get(bulletEntity);
				if (move.Transform == null) continue;

				var position = move.Transform.position;
				bool isEnemyBullet = bullet.Team == BulletTeam.Enemy;
				// Enemy bullets pass mobs unless their gun has friendly fire (elite grenadier shrapnel).
				bool hitsMobs = !isEnemyBullet || (bullet.Gun != null && bullet.Gun.FriendlyFireScale > 0f);

				// Level walls / closed gates (BulletBlocker) stop bullets of both teams: test this frame's path.
				if (blockers.Count > 0 && TryHitBlocker(blockers, position - move.Direction * (move.Speed * dt), position,
					    out var wallHit, out var impactEffect) &&
				    // …unless a breakable comes first (cargo in a truck bed: its box sticks out of the truck's blocker).
				    !BreakableBefore(position - move.Direction * (move.Speed * dt), wallHit, bullet))
				{
					disposePool.Get(bulletEntity).IsDisposed = true;
					move.Transform.position = wallHit;
					if (overlapPool.Has(bulletEntity))
						overlapPool.Del(bulletEntity);
					if (!string.IsNullOrEmpty(impactEffect))
					{
						ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
						fx.EffectId = impactEffect;
						fx.Position = wallHit;
					}
					continue;
				}
				// Pitched shot at a low target (WeaponFireSystem.AimAtLowTarget): stop at the floor, test hits there.
				var sweepFrom = position - move.Direction * (move.Speed * dt);
				bool floorHit = false;
				if (bullet.HitsFloor && position.y <= bullet.FloorY)
				{
					float span = sweepFrom.y - position.y;
					float ft = span > 1e-5f ? Mathf.Clamp01((sweepFrom.y - bullet.FloorY) / span) : 0f;
					position = Vector3.Lerp(sweepFrom, position, ft);
					position.y = bullet.FloorY;
					floorHit = true;
				}

				int hitCount = 0;

				switch (bullet.CheckType)
				{
					case BulletCheckType.OverlapSphere:
						hitCount = Physics.OverlapSphereNonAlloc(position, bullet.Radius, _overlapBuffer, layerMask, QueryTriggerInteraction.Collide);
						break;

					case BulletCheckType.OverlapBox:
						var halfExtents = new Vector3(bullet.Radius, bullet.Radius, bullet.Radius);
						hitCount = Physics.OverlapBoxNonAlloc(position, halfExtents, _overlapBuffer, move.Transform.rotation, layerMask, QueryTriggerInteraction.Collide);
						break;

					case BulletCheckType.Raycast:
						var direction = move.Transform.forward;
						// For fast bullets: the frame's path + radius.
						float distance = Mathf.Max(bullet.Radius, move.Speed * dt + bullet.Radius);
						int rayHits = Physics.RaycastNonAlloc(position, direction, _raycastBuffer, distance, layerMask, QueryTriggerInteraction.Collide);
						hitCount = Mathf.Min(rayHits, _overlapBuffer.Length);
						for (int i = 0; i < hitCount; i++)
							_overlapBuffer[i] = _raycastBuffer[i].collider;
						break;
				}

				// Pitched shots cross a low target in a frame or two: sweep the whole path, not just its end.
				if (bullet.HitsFloor && hitCount < _overlapBuffer.Length)
				{
					var path = position - sweepFrom;
					float pathLength = path.magnitude;
					if (pathLength > 1e-4f)
					{
						int swept = Physics.SphereCastNonAlloc(sweepFrom, Mathf.Max(0.01f, bullet.Radius), path / pathLength,
							_raycastBuffer, pathLength, layerMask, QueryTriggerInteraction.Collide);
						for (int i = 0; i < swept && hitCount < _overlapBuffer.Length; i++)
						{
							var col = _raycastBuffer[i].collider;
							if (System.Array.IndexOf(_overlapBuffer, col, 0, hitCount) < 0)
								_overlapBuffer[hitCount++] = col;
						}
					}
				}

				bool hasAnyMobHit = false;
				bool hasAnyBreakableHit = false;
				bool playerHit = false;
				Unity.Collections.FixedList128Bytes<int> mobHits = default;
				Unity.Collections.FixedList128Bytes<int> breakableHits = default;
				Vector3 breakableHitPoint = position;

				// Box breakables by footprint along this frame's path, nearest first (the hit VFX goes to the entry point).
				if (_breakableBoxes.Count > 0)
				{
					var from = position - move.Direction * (move.Speed * dt);
					float bestT = float.MaxValue;
					for (int b = 0; b < _breakableBoxes.Count; b++)
					{
						var target = _breakableBoxes[b];
						if (!SegmentNearXZ(from, position, target.CenterXZ, target.RadiusXZ + bullet.Radius))
							continue;
						if (!SegmentHitsFootprint(target.Box, from, position, bullet.Radius, out float t))
							continue;
						if (breakableHits.Length < breakableHits.Capacity)
							breakableHits.Add(target.Entity);
						hasAnyBreakableHit = true;
						if (t < bestT)
						{
							bestT = t;
							breakableHitPoint = Vector3.Lerp(from, position, t);
						}
					}
				}

				for (int i = 0; i < hitCount; i++)
				{
					var col = _overlapBuffer[i];
					if (col == null) continue;
					// Player bullets hit mobs; Enemy bullets only with GunConfig.FriendlyFireScale > 0.
					if (hitsMobs && _mobColliderMap.TryGetValue(col, out var mobEntityId))
					{
						// FixedList128Bytes<int>: ~31 elements max — headroom for a single bullet.
						if (mobHits.Length < mobHits.Capacity)
							mobHits.Add(mobEntityId);
						hasAnyMobHit = true;
					}
					else if (_breakableColliderMap.TryGetValue(col, out var breakableEntityId))
					{
						// Breakable environment — cover for bullets of both sides.
						if (breakableHits.Length < breakableHits.Capacity)
							breakableHits.Add(breakableEntityId);
						hasAnyBreakableHit = true;
					}
				}

				// Enemy bullet vs player: the only target. Top-down (counted horizontally: the bullet flies at
				// muzzle height, the player stands at the origin) + swept segment for the frame against tunneling of
				// fast bullets — take the point of the [prev→cur] segment closest to the player.
				if (isEnemyBullet && hasPlayer)
				{
					Vector3 cur = position; cur.y = 0f;
					Vector3 pl = playerPos; pl.y = 0f;
					Vector3 seg = move.Direction * (move.Speed * dt); seg.y = 0f;
					Vector3 prev = cur - seg;
					float segLenSqr = seg.sqrMagnitude;
					Vector3 closest = cur;
					if (segLenSqr > 1e-6f)
					{
						float t = Mathf.Clamp01(Vector3.Dot(pl - prev, seg) / segLenSqr);
						closest = prev + seg * t;
					}
					float reach = bullet.Radius + PLAYER_HIT_RADIUS;
					if ((pl - closest).sqrMagnitude <= reach * reach && !world.IsPlayerCovered(playerPos, move.Direction))
						playerHit = true; // not behind a low cover (PlayerCrouchSystem)
				}

				if (floorHit && !hasAnyMobHit && !hasAnyBreakableHit && !playerHit)
				{
					disposePool.Get(bulletEntity).IsDisposed = true;
					move.Transform.position = position;
					if (overlapPool.Has(bulletEntity))
						overlapPool.Del(bulletEntity);
					ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
					fx.EffectId = FloorImpactEffect;
					fx.Position = position;
					continue;
				}

				if (hasAnyMobHit || hasAnyBreakableHit || playerHit)
				{
					ref var overlap = ref overlapPool.Has(bulletEntity)
						? ref overlapPool.Get(bulletEntity)
						: ref overlapPool.Add(bulletEntity);
					overlap.MobHits = mobHits;
					overlap.BreakableHits = breakableHits;
					overlap.BreakableHitPoint = breakableHitPoint;
					overlap.PlayerHit = playerHit;
				}
				else if (overlapPool.Has(bulletEntity))
				{
					overlapPool.Del(bulletEntity);
				}
			}
		}

		// A box breakable the bullet hasn't pierced yet on its way to the wall. The wall itself is handled next frame, if the
		// bullet is still alive then (piercing rounds).
		private bool BreakableBefore(Vector3 from, Vector3 wallHit, in BulletComponent bullet)
		{
			foreach (var target in _breakableBoxes)
				if (SegmentNearXZ(from, wallHit, target.CenterXZ, target.RadiusXZ + bullet.Radius) &&
				    !bullet.PiercedTargets.ContainsFixed(target.Entity) &&
				    SegmentHitsFootprint(target.Box, from, wallHit, bullet.Radius, out _))
					return true;
			return false;
		}

		// Cheap reject: does the XZ segment a→b pass within r of c?
		private static bool SegmentNearXZ(Vector3 a, Vector3 b, Vector2 c, float r)
		{
			var a2 = new Vector2(a.x, a.z);
			var ab = new Vector2(b.x, b.z) - a2;
			float lenSqr = ab.sqrMagnitude;
			float t = lenSqr > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c - a2, ab) / lenSqr) : 0f;
			return (a2 + ab * t - c).sqrMagnitude <= r * r;
		}

		// Slab test of the segment a→b against the box's local X/Z extents (inflated by the bullet radius); local Y —
		// height — is ignored. t = entry along the segment (0 if a starts inside). Props stand upright (yaw only).
		private static bool SegmentHitsFootprint(BoxCollider box, Vector3 a, Vector3 b, float radius, out float t)
		{
			t = 0f;
			var tr = box.transform;
			var la = tr.InverseTransformPoint(a) - box.center;
			var lb = tr.InverseTransformPoint(b) - box.center;
			var scale = tr.lossyScale;
			float hx = box.size.x * 0.5f + radius / Mathf.Max(1e-4f, Mathf.Abs(scale.x));
			float hz = box.size.z * 0.5f + radius / Mathf.Max(1e-4f, Mathf.Abs(scale.z));
			float t0 = 0f, t1 = 1f;
			return Slab(la.x, lb.x - la.x, hx, ref t0, ref t1) && Slab(la.z, lb.z - la.z, hz, ref t0, ref t1) && (t = t0) >= 0f;
		}

		private static bool Slab(float p, float d, float h, ref float t0, ref float t1)
		{
			if (Mathf.Abs(d) < 1e-8f)
				return p >= -h && p <= h;
			float ta = (-h - p) / d, tb = (h - p) / d;
			if (ta > tb)
				(ta, tb) = (tb, ta);
			t0 = Mathf.Max(t0, ta);
			t1 = Mathf.Min(t1, tb);
			return t0 <= t1;
		}

		// Nearest blocker hit along from→to (by distance from 'from').
		private static bool TryHitBlocker(System.Collections.Generic.List<BulletBlocker> blockers, Vector3 from, Vector3 to,
			out Vector3 hit, out string effectId)
		{
			hit = default;
			effectId = null;
			float best = float.MaxValue;
			for (int i = 0; i < blockers.Count; i++)
			{
				var blocker = blockers[i];
				if (blocker == null || !blocker.Intersects(from, to, out var point))
					continue;
				float distSqr = (point - from).sqrMagnitude;
				if (distSqr >= best)
					continue;
				best = distSqr;
				hit = point;
				effectId = blocker.ImpactEffectId;
			}
			return best < float.MaxValue;
		}
	}
}
