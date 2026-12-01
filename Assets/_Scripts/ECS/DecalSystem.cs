using Leopotam.EcsLite;
using System.Collections.Generic;
using UnityEngine;

namespace ECS
{
	public class DecalSystem : IEcsRunSystem
	{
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
			foreach (var entity in filter)
			{
				ref var lt = ref lifetimePool.Get(entity);
				lt.Value -= world.GameDeltaTime();
				// Fade out over the last seconds (stains being sucked into a blood pool: BloodPoolSystem fades them).
				if (fadeOutTime > 0f && lt.Value < fadeOutTime && !absorbPool.Has(entity))
					decalPool.Get(entity).Value.SetFade(Mathf.Clamp01(lt.Value / fadeOutTime));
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
					decal.Show();
					var newEntity = world.NewEntity();
					ref var effectComponent = ref decalPool.Add(newEntity);
					ref var lifetimeComponent = ref lifetimePool.Add(newEntity);
					ref var disposableComponent = ref disposablePool.Add(newEntity);

					effectComponent.Value = decal;
					lifetimeComponent.Value = config.LifeTime;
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
