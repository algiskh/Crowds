using Leopotam.EcsLite;
using System.Collections.Generic;
using UnityEngine;

namespace ECS
{
	public class DecalSystem : IEcsRunSystem
	{
		/// <summary>Bench A/B (DevPerfOverrides <c>decalcap=N</c>): overrides DecalsConfigHolder.MaxActive; -1 = config, 0 = none.</summary>
		public static int CapOverride = -1;
		/// <summary>Bench A/B (DevPerfOverrides <c>decallife=k</c>): overrides the platform lifetime multiplier; ≤ 0 = config.</summary>
		public static float LifetimeScaleOverride = -1f;

		// Live decals that count against the cap (not fading yet, not being absorbed): (remaining lifetime, entity).
		private readonly List<(float life, int entity)> _active = new(256);
		private static readonly System.Comparison<(float life, int entity)> ByLife = (a, b) => a.life.CompareTo(b.life);

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var decalHolder = world.GetAsSingleton<DecalsHolderComponent>();
			var navmeshManager = world.GetAsSingleton<NavMeshManagerComponent>();
			ref var decalMainPool = ref world.GetAsSingleton<DecalPoolComponent>();
			var decalPool = world.GetPool<DecalComponent>();
			var currentSectorPool = world.GetPool<CurrentSectorComponent>();

			var lifetimePool = world.GetPool<LifeTimeComponent>();
			var disposablePool = world.GetPool<DisposableComponent>();
			var absorbPool = world.GetPool<BloodAbsorbComponent>();
			var bloodPool = world.GetPool<BloodDecalComponent>();
			float fadeOutTime = decalHolder.Value.FadeOutTime;
			var bloodSettings = decalHolder.Value.BloodPool;

			var requetDecalPool = world.GetPool<RequestDecalComponent>();
			var filter = world.Filter<DecalComponent>().Inc<LifeTimeComponent>().Inc<DisposableComponent>().End();

			#region IteratingDecals
			int cap = CapOverride >= 0 ? CapOverride : decalHolder.Value.MaxActive;
			_active.Clear();
			foreach (var entity in filter)
			{
				ref var lt = ref lifetimePool.Get(entity);
				lt.Value -= world.GameDeltaTime();
				if (absorbPool.Has(entity))
					continue; // being sucked into a blood pool: BloodPoolSystem fades it
				// Fade out over the last seconds.
				if (fadeOutTime > 0f && lt.Value < fadeOutTime)
					decalPool.Get(entity).Value.SetFade(Mathf.Clamp01(lt.Value / fadeOutTime));
				else if (cap > 0)
					_active.Add((lt.Value, entity));
			}

			// Budget: over the cap the oldest (least lifetime left) start their fade-out now, so they leave without a pop.
			if (cap > 0 && _active.Count > cap)
			{
				_active.Sort(ByLife);
				int excess = _active.Count - cap;
				for (int i = 0; i < excess; i++)
				{
					ref var lt = ref lifetimePool.Get(_active[i].entity);
					lt.Value = Mathf.Min(lt.Value, fadeOutTime > 0f ? fadeOutTime : 0f);
				}
			}
			#endregion

			#region HandlingDisposedDecal
			foreach (var entity in filter)
			{
				ref var lt = ref lifetimePool.Get(entity);
				ref var decal = ref decalPool.Get(entity);

				if (lt.Value <= 0)
				{
					DisposeDecal(world, entity, decalMainPool, decal);
					continue;
				}

				ref var disposable = ref disposablePool.Get(entity);
				if (disposable.IsDisposed)
				{
					DisposeDecal(world, entity, decalMainPool, decal);
				}
			}
			#endregion

			#region CreatingEffects
			var requestFilter = world.Filter<RequestDecalComponent>().End();
			float lifetimeScale = LifetimeScaleOverride > 0f ? LifetimeScaleOverride : decalHolder.Value.LifetimeScale;
			foreach (var entity in requestFilter)
			{
				ref var request = ref requetDecalPool.Get(entity);

				var config = decalHolder.Value.GetConfig(request.Id);

				if (config == null)
				{
					Debug.LogWarning($"Couldn't find decal {request.Id} in DecalsConfigHolder.");
					world.DelEntity(entity); // otherwise the request warns again every frame
					continue;
				}

				var decal = SpawnDecal(decalMainPool, config, decalHolder.Value.Prefab);
				if (decal != null)
				{
					decal.transform.position = request.Position;
					decal.transform.rotation = Quaternion.LookRotation(request.Direction, Vector3.up).TiltDown90();
					decal.ApplyVariation(config, request.AlignToDirection, request.Scale);
					decal.Show(GraphicsQuality.FlatBlood);
					var newEntity = world.NewEntity();
					ref var effectComponent = ref decalPool.Add(newEntity);
					ref var lifetimeComponent = ref lifetimePool.Add(newEntity);
					ref var disposableComponent = ref disposablePool.Add(newEntity);

					effectComponent.Value = decal;
					lifetimeComponent.Value = config.LifeTime * lifetimeScale;
					disposableComponent.IsDisposed = false; // EcsLite doesn't reset a reused component

					// Blood: BloodPoolSystem registers it in its grid next frame (may merge it into a pool).
					if (bloodSettings != null && bloodSettings.IsBlood(config.Id))
					{
						ref var blood = ref bloodPool.Add(newEntity);
						blood.Registered = false;
						blood.Cell = 0;
					}
				}
				world.DelEntity(entity);
			}
			#endregion
		}

		/// <summary>
		/// Takes a decal by id from the pool stack or instantiates a new one.
		/// </summary>
		private Decal SpawnDecal(DecalPoolComponent pool, DecalConfig config, Decal prefab)
		{
			Decal decal;
			if (pool.Pools != null && pool.Pools.TryGetValue(config.Id, out var stack) && stack.Count > 0)
			{
				decal = stack.Pop();
			}
			else
			{
				decal = Object.Instantiate(prefab, pool.Parent);
				HitchMonitor.NoteInstantiate("decal", prefab);
				decal.Initialize(config);
			}
			return decal;
		}

		private void DisposeDecal(EcsWorld world, int entity, DecalPoolComponent mainPool, DecalComponent decal)
		{
			var bloodPool = world.GetPool<BloodDecalComponent>();
			if (bloodPool.Has(entity) && bloodPool.Get(entity).Registered &&
			    world.TryGetAsSingleton<BloodPoolStateComponent>(out var bloodState) && bloodState.Grid != null)
				bloodState.Grid.Remove(entity, bloodPool.Get(entity).Cell);

			decal.Value.Hide();
			if (mainPool.Pools == null)
				mainPool.Pools = new Dictionary<string, Stack<Decal>>();
			if (!mainPool.Pools.TryGetValue(decal.Value.Id, out var stack))
			{
				stack = new Stack<Decal>();
				mainPool.Pools[decal.Value.Id] = stack;
			}
			stack.Push(decal.Value);
			world.DelEntity(entity);
		}
	}
}
