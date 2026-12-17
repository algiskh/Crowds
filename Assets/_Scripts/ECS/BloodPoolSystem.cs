using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

namespace ECS
{
	/// <summary>
	/// Blood pools (BloodPoolSettings on DecalsConfigHolder): when a crowd of blood decals piles up in one spot they
	/// merge into one big pool that grows from 0 to full size while the stains fade out, then turns slippery
	/// (BloodPoolZone → TractionModifier) and stays until the end of the match.
	/// Each frame: grow/pulse the pools → drop blood decal requests landing deep inside a pool (the pool is "fed"
	/// instead) → register fresh blood decals (spawned by DecalSystem last frame) in the BloodGrid and try to start a
	/// pool around each. Registered right before DecalSystem. Off with BloodPoolSettings.Enabled = false or
	/// LevelConfig.AllowBloodPools = false (decals then behave as before). See Docs/BloodPoolFeature.md.
	/// </summary>
	public sealed class BloodPoolSystem : IEcsInitSystem, IEcsRunSystem, IEcsDestroySystem
	{
		private readonly List<BloodGrid.Item> _items = new();
		private readonly List<BloodGrid.Item> _absorb = new();
		private readonly List<Vector2> _offsets = new();
		private readonly List<Vector3> _fresh = new();
		private readonly HashSet<int> _absorbedSet = new();

		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			ref var state = ref world.CreateSimpleEntity<BloodPoolStateComponent>();
			float cell = 1f;
			if (world.TryGetAsSingleton<DecalsHolderComponent>(out var holder) && holder.Value != null)
				cell = Mathf.Max(0.5f, holder.Value.BloodPool.ClusterRadius);
			state.Grid = new BloodGrid(cell);
			state.Pools = new List<BloodPool>();
			state.Parent = new GameObject("BloodPools").transform;
		}

		public void Destroy(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<BloodPoolStateComponent>(out var state) || state.Pools == null)
				return;
			foreach (var pool in state.Pools)
				pool.Dispose();
			state.Pools.Clear();
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<DecalsHolderComponent>(out var holder) || holder.Value == null)
				return;
			var settings = holder.Value.BloodPool;
			if (settings == null || !settings.Enabled)
				return;
			if (world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) && level.Value != null &&
			    !level.Value.AllowBloodPools)
				return;
			var state = world.GetAsSingleton<BloodPoolStateComponent>();

			float dt = world.GameDeltaTime();
			SuckStains(world, state.Pools, settings, dt);
			UpdatePools(state.Pools, settings, dt);
			FeedPools(world, state.Pools, settings);
			RegisterFresh(world, state, settings, holder.Value);
		}

		// ------------------------------------------------------------------ pools

		// Stains being sucked in: after a staggered delay each slides (accelerating, swirling) towards the pool's
		// centre, shrinks and fades, then dies and counts as absorbed. Positions are kept relative to the pool, so
		// the infinite-scroll sector carry-over moves them along with it.
		private static void SuckStains(EcsWorld world, List<BloodPool> pools, BloodPoolSettings s, float dt)
		{
			for (int i = 0; i < pools.Count; i++)
				pools[i].AbsorbProgress = 0f;
			var absorbPool = world.GetPool<BloodAbsorbComponent>();
			var decalPool = world.GetPool<DecalComponent>();
			var lifetimePool = world.GetPool<LifeTimeComponent>();
			var filter = world.Filter<BloodAbsorbComponent>().Inc<DecalComponent>().Inc<LifeTimeComponent>().End();
			foreach (var entity in filter)
			{
				ref var absorb = ref absorbPool.Get(entity);
				var decal = decalPool.Get(entity).Value;
				if (absorb.Pool < 0 || absorb.Pool >= pools.Count || pools[absorb.Pool].Root == null || decal == null)
					continue;
				var pool = pools[absorb.Pool];
				absorb.Time += dt;
				float t = Mathf.Clamp01((absorb.Time - absorb.Delay) / absorb.Duration);
				if (t >= 1f)
				{
					pool.Absorbed++;
					absorbPool.Del(entity);
					lifetimePool.Get(entity).Value = 0f; // DecalSystem returns it to the pool this frame
					decal.SetFade(0f);
					continue;
				}
				pool.AbsorbProgress += t;
				if (t <= 0f)
					continue;
				float e = t * t; // accelerating: sucked in
				var offset = Quaternion.Euler(0f, absorb.Swirl * e, 0f) * new Vector3(absorb.Offset.x, 0f, absorb.Offset.z);
				var centre = pool.Center;
				decal.transform.position = new Vector3(centre.x, centre.y + absorb.Offset.y, centre.z) +
				                           offset * Mathf.Lerp(1f, s.AbsorbEnd, e);
				decal.SetShrink(Mathf.Lerp(1f, s.AbsorbShrink, e));
				decal.SetFade(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1f, t)));
			}
		}

		private static void UpdatePools(List<BloodPool> pools, BloodPoolSettings s, float dt)
		{
			for (int i = 0; i < pools.Count; i++)
			{
				var pool = pools[i];
				if (pool.Root == null)
					continue;
				bool spreading = pool.Radius < pool.TargetRadius;
				bool shrinking = pool.Radius > pool.TargetRadius; // gave birth to a blood blob
				if (pool.Grow >= 1f && !spreading && !shrinking)
					continue;
				if (spreading || shrinking)
					pool.Radius = Mathf.MoveTowards(pool.Radius, pool.TargetRadius,
						(shrinking ? s.BlobShrinkSpeed : s.FeedSpreadSpeed) * dt);
				pool.Age += dt;
				// Grows with the sucked-in stains (a stain disposed some other way: the age fallback finishes it).
				float target = pool.AbsorbTotal > 0 ? (pool.Absorbed + pool.AbsorbProgress) / pool.AbsorbTotal : 1f;
				target = Mathf.Max(target, Mathf.Clamp01((pool.Age - s.GrowTime) / (0.5f * s.GrowTime)));
				pool.Grow = Mathf.MoveTowards(pool.Grow, Mathf.Clamp01(target), dt / (0.25f * s.GrowTime));
				if (pool.Grow > 0.999f)
					pool.Grow = 1f;
				float shown = Mathf.SmoothStep(0f, 1f, pool.Grow);
				float diameter = 2f * pool.Radius * Mathf.Lerp(0.15f, 1f, shown);
				pool.Projector.size = new Vector3(diameter, diameter, pool.Depth);
				pool.Projector.fadeFactor = Mathf.Clamp01(pool.Grow * 1.6f); // appears gradually
				if (pool.Flat != null)
				{
					pool.Flat.transform.localScale = new Vector3(diameter, 1f, diameter);
					pool.Flat.sharedMaterial.SetFloat(FlatDecals.OpacityId, pool.Projector.fadeFactor);
				}
				pool.Zone.Radius = pool.Radius * shown;
				if (!pool.Zone.enabled && pool.Grow >= s.SlipFrom)
					pool.Zone.enabled = true;
			}
		}

		// Blood decal requests deep inside a pool are dropped: the pool takes the blood and slowly spreads
		// (Stains += FeedStain → TargetRadius; UpdatePools eases the radius there, so it never twitches).
		private static void FeedPools(EcsWorld world, List<BloodPool> pools, BloodPoolSettings s)
		{
			if (pools.Count == 0)
				return;
			bool blobs = s.Blob != null;
			if (blobs && world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) && level.Value != null)
			{
				var stage = world.GetAsSingleton<DifficultyComponent>().Stage;
				blobs = level.Value.BloodBlobsAt(stage != null ? stage.DifficultyLevel : DifficultyLevel.tutorial);
			}
			var requestPool = world.GetPool<RequestDecalComponent>();
			var filter = world.Filter<RequestDecalComponent>().End();
			foreach (var entity in filter)
			{
				ref var request = ref requestPool.Get(entity);
				if (!s.IsBlood(request.Id))
					continue;
				for (int i = 0; i < pools.Count; i++)
				{
					var pool = pools[i];
					// Blob feeding counts every drop landing on the pool (BlobFeedZone × radius); only the ones deep
					// inside (NoDecalZone) are swallowed — the rim keeps its regular stains.
					if (pool.Root == null || !Within(request.Position, pool.Center,
						    pool.Radius * Mathf.Max(s.NoDecalZone, s.BlobFeedZone)))
						continue;
					if (Within(request.Position, pool.Center, pool.Radius * s.NoDecalZone))
					{
						pool.Stains += s.FeedStain;
						pool.TargetRadius = s.RadiusFor(pool.Stains);
						world.DelEntity(entity);
					}
					if (blobs && pool.Grow >= 1f && pool.Blobs < s.BlobsPerPool)
					{
						pool.Fed++;
#if UNITY_EDITOR
						if (pool.Fed % 5 == 0)
							Debug.Log($"[BloodPool] Pool at {pool.Center} fed {pool.Fed}/{s.BlobFeedCount}.");
#endif
						if (pool.Fed >= s.BlobFeedCount)
							SpawnBlob(world, pool, s);
					}
					break;
				}
			}
		}

		// A blood blob rises from the pool's centre (Docs/MoldBlobFeature.md): the pool gives up part of its blood.
		private static void SpawnBlob(EcsWorld world, BloodPool pool, BloodPoolSettings s)
		{
			// The pool's root hangs at the stains' height (decals spawn at mob/bullet height and project down, up to
			// ~2 m above the floor): look for the navmesh under it, not around it. No navmesh: retry on the next drop.
			var centre = pool.Center;
			var below = centre + Vector3.down * Mathf.Max(0f, pool.Depth - 0.25f);
			if (!NavMesh.SamplePosition(below, out var hit, 1f, NavMesh.AllAreas) &&
			    !NavMesh.SamplePosition(centre, out hit, pool.Depth + 1f, NavMesh.AllAreas))
			{
				Debug.LogWarning($"[BloodPool] No navmesh under the pool at {centre}: the blood blob can't rise.");
				return;
			}
			pool.Fed = 0;
			pool.Blobs++;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			Debug.Log($"[BloodPool] A blood blob rises at {hit.position} ({pool.Blobs}/{s.BlobsPerPool}).");
#endif
			pool.Stains = Mathf.Max(1f, pool.Stains * s.BlobKeep);
			pool.TargetRadius = s.RadiusFor(pool.Stains);
			MobSpawnSystem.CreateMob(world, s.Blob, hit.position);
			if (!string.IsNullOrEmpty(s.BlobEffectId))
			{
				ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
				fx.EffectId = s.BlobEffectId;
				fx.Position = hit.position;
			}
		}

		// ------------------------------------------------------------------ merging

		private void RegisterFresh(EcsWorld world, BloodPoolStateComponent state, BloodPoolSettings s, DecalsConfigHolder holder)
		{
			var bloodPool = world.GetPool<BloodDecalComponent>();
			var decalPool = world.GetPool<DecalComponent>();
			var filter = world.Filter<BloodDecalComponent>().Inc<DecalComponent>().End();
			_fresh.Clear();
			foreach (var entity in filter)
			{
				ref var blood = ref bloodPool.Get(entity);
				if (blood.Registered)
					continue;
				var decal = decalPool.Get(entity).Value;
				if (decal == null)
					continue;
				var position = decal.transform.position;
				blood.Cell = state.Grid.Add(entity, position);
				blood.Registered = true;
				_fresh.Add(position);
			}

			for (int i = 0; i < _fresh.Count && state.Pools.Count < s.MaxPools; i++)
				TryStartPool(world, state, s, holder, _fresh[i]);
		}

		private void TryStartPool(EcsWorld world, BloodPoolStateComponent state, BloodPoolSettings s,
			DecalsConfigHolder holder, Vector3 seed)
		{
			_items.Clear();
			state.Grid.Query(seed, s.ClusterRadius, _items);
			if (_items.Count < s.Threshold)
				return;

			var centre = Vector3.zero;
			foreach (var item in _items)
				centre += item.Position;
			centre /= _items.Count;

			// Absorb the counted stains + any other stain the pool will cover.
			_absorb.Clear();
			_absorbedSet.Clear();
			foreach (var item in _items)
				if (_absorbedSet.Add(item.Entity))
					_absorb.Add(item);
			float radius = s.RadiusFor(_absorb.Count);
			_items.Clear();
			state.Grid.Query(centre, radius, _items);
			foreach (var item in _items)
				if (_absorbedSet.Add(item.Entity))
					_absorb.Add(item);
			radius = s.RadiusFor(_absorb.Count);

			if (!CanStartAt(state.Pools, s, centre, radius))
				return;

			var material = holder.GetConfig(s.DecalIds[0])?.GetMaterial();
			if (material == null)
				return;

			_offsets.Clear();
			foreach (var item in _absorb)
			{
				var offset = new Vector2(item.Position.x - centre.x, item.Position.z - centre.z);
				_offsets.Add(Vector2.ClampMagnitude(offset, radius * 0.75f));
			}
			var template = holder.Prefab != null ? holder.Prefab.GetComponent<DecalProjector>() : null;
			var pool = CreatePool(state.Parent, s, material, template, centre, radius);
			int poolIndex = state.Pools.Count;
			state.Pools.Add(pool);
#if UNITY_EDITOR
			Debug.Log($"[BloodPool] Pool {state.Pools.Count}/{s.MaxPools} starts at {centre} (R {radius:0.0} m).");
#endif

			// The stains get sucked into the pool one by one (SuckStains); the pool grows with them.
			var bloodPool = world.GetPool<BloodDecalComponent>();
			var lifetimePool = world.GetPool<LifeTimeComponent>();
			var absorbPool = world.GetPool<BloodAbsorbComponent>();
			float swirl = s.AbsorbSwirl * (Random.value < 0.5f ? -1f : 1f);
			var poolCentre = pool.Center;
			foreach (var item in _absorb)
			{
				int e = item.Entity;
				ref var blood = ref bloodPool.Get(e);
				state.Grid.Remove(e, blood.Cell);
				blood.Registered = false;
				if (!lifetimePool.Has(e) || absorbPool.Has(e))
					continue;
				ref var absorb = ref absorbPool.Add(e);
				absorb.Pool = poolIndex;
				absorb.Offset = item.Position - poolCentre;
				absorb.Delay = Random.Range(0f, s.AbsorbStagger) * s.GrowTime;
				absorb.Duration = Mathf.Max(0.05f, Random.Range(s.AbsorbDuration.x, s.AbsorbDuration.y) * s.GrowTime);
				absorb.Time = 0f;
				absorb.Swirl = swirl * Random.Range(0.6f, 1.2f);
				ref var lt = ref lifetimePool.Get(e);
				lt.Value = Mathf.Max(lt.Value, absorb.Delay + absorb.Duration + 1f); // SuckStains ends it
				pool.AbsorbTotal++;
			}
		}

		private static bool CanStartAt(List<BloodPool> pools, BloodPoolSettings s, Vector3 centre, float radius)
		{
			foreach (var pool in pools)
			{
				if (pool.Root == null)
					continue;
				float minDistance = Mathf.Max(s.Separation * 2f * pool.Radius, pool.Radius + radius);
				if (Within(centre, pool.Center, minDistance))
					return false;
			}
			// Never on ice, oil, water, hatches… — the centre and a ring inside the rim must be clear of every zone.
			var zones = ModifierZone.Active;
			for (int z = 0; z < zones.Count; z++)
			{
				var zone = zones[z];
				if (zone == null || zone is BloodPoolZone)
					continue;
				if (zone.Contains(centre))
					return false;
				for (int k = 0; k < 8; k++)
				{
					float a = k * Mathf.PI / 4f;
					if (zone.Contains(centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * 0.8f))
						return false;
				}
			}
			return true;
		}

		private BloodPool CreatePool(Transform parent, BloodPoolSettings s, Material source, DecalProjector template,
			Vector3 centre, float radius)
		{
			// Same box as the regular stains (they sit at the same height): top at the stain position, projecting
			// template depth down. Default when the prefab has no projector: 2 m.
			float stainDepth = template != null ? template.size.z : 2f;
			float stainTop = template != null ? template.pivot.z - stainDepth * 0.5f : 0f; // box start along +Z
			var pool = new BloodPool
			{
				Radius = radius,
				TargetRadius = radius,
				Stains = _absorb.Count,
				Depth = stainDepth + s.ProjectionHeight,
				Texture = BloodPool.BuildTexture(_offsets, radius, s),
			};
			pool.Material = new Material(source) { name = "BloodPool" };
			pool.Material.SetTexture("Base_Map", pool.Texture);
			pool.Material.SetFloat("_DrawOrder", s.DrawOrder);

			pool.Root = new GameObject("BloodPool");
			pool.Root.transform.SetParent(parent, false);
			// Local +Z points down after Euler(90,0,0): the box starts stainTop below the root.
			pool.Root.transform.SetPositionAndRotation(centre + Vector3.up * (s.ProjectionHeight - stainTop),
				Quaternion.Euler(90f, 0f, 0f));

			pool.Projector = pool.Root.AddComponent<DecalProjector>();
			pool.Projector.material = pool.Material;
			pool.Projector.pivot = new Vector3(0f, 0f, pool.Depth * 0.5f); // project down from the top of the box
			pool.Projector.size = new Vector3(0.01f, 0.01f, pool.Depth);
			pool.Projector.fadeFactor = 0f; // fades in while it sucks in its stains (UpdatePools)
			if (template != null)
			{
				// Decal layers: the stain prefab draws only on the floor layer — without this the pool also lands
				// on the player and mobs standing in it.
				pool.Projector.renderingLayerMask = template.renderingLayerMask;
				pool.Projector.drawDistance = template.drawDistance;
				pool.Projector.startAngleFade = template.startAngleFade;
				pool.Projector.endAngleFade = template.endAngleFade;
			}

			if (GraphicsQuality.FlatBlood)
			{
				pool.Flat = FlatDecals.CreateQuad(pool.Root.transform, pool.Texture);
				if (pool.Flat != null)
					pool.Flat.transform.localScale = Vector3.zero;
				pool.Projector.enabled = false;
			}

			pool.Zone = pool.Root.AddComponent<BloodPoolZone>();
			pool.Zone.Configure(s);
			pool.Zone.Radius = 0f;
			pool.Zone.enabled = false; // slippery only once grown (UpdatePools)
			return pool;
		}

		// ------------------------------------------------------------------ sector carry-over

		/// <summary>
		/// Infinite scroll: CheckSectorSystem carried the rear sector's decals forward by <paramref name="delta"/>.
		/// Pools on that sector go along (like the decals) and the grid is rebuilt from the moved decals.
		/// </summary>
		public static void OnSectorMoved(EcsWorld world, FloorSector sector, Vector3 delta)
		{
			if (!world.TryGetAsSingleton<BloodPoolStateComponent>(out var state) || state.Grid == null)
				return;
			foreach (var pool in state.Pools)
			{
				if (pool.Root == null)
					continue;
				// The pool's centre sits a little above the floor: test the floor point under it.
				var floor = pool.Center;
				if (floor.IsWithinXZBoundsFromMeshes(sector))
					pool.Root.transform.position += delta;
			}

			state.Grid.Clear();
			var bloodPool = world.GetPool<BloodDecalComponent>();
			var decalPool = world.GetPool<DecalComponent>();
			var filter = world.Filter<BloodDecalComponent>().Inc<DecalComponent>().End();
			foreach (var entity in filter)
			{
				ref var blood = ref bloodPool.Get(entity);
				var decal = decalPool.Get(entity).Value;
				if (!blood.Registered || decal == null)
					continue;
				blood.Cell = state.Grid.Add(entity, decal.transform.position);
			}
		}

		private static bool Within(Vector3 a, Vector3 b, float radius)
		{
			float dx = a.x - b.x, dz = a.z - b.z;
			return dx * dx + dz * dz <= radius * radius;
		}
	}
}
