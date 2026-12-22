using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Mobs thrown out of a boss as it loses health (<see cref="BossSpill"/>), and their short flight: out along the navmesh
	/// with a hop. In the finale also mobs out of the pipes (<see cref="BossPipe"/>) and loot around the boss. After DamageSystem (the health of this frame). They count for clearing the wave like any other mob.
	/// </summary>
	public sealed class BossSpillSystem : IEcsRunSystem
	{
		private const float FlightTime = 0.45f, Hop = 0.9f;

		private struct Flight
		{
			public EcsPackedEntity Mob;
			public NavMeshAgent Agent;
			public float BaseOffset, Time;
			public Vector3 Velocity;
		}

		private struct Pour
		{
			public BossSpill View;
			public BossPipe Pipe;
			public float Delay;
		}

		private readonly List<Flight> _flights = new();
		private readonly List<Pour> _pours = new();

		/// <summary>Called by MobSpawnSystem for a mob whose prefab has a BossSpill.</summary>
		public static void Register(EcsWorld world, int entity, BossSpill view)
		{
			ref var spill = ref world.GetPool<BossSpillComponent>().Add(entity);
			spill.View = view;
			spill.NextAt = 1f - view.HealthStep;
			spill.Finished = false;
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			Fly(world, world.GameDeltaTime());
			PourOut(world, world.GameDeltaTime());

			var pool = world.GetPool<BossSpillComponent>();
			foreach (int entity in world.Filter<BossSpillComponent>().Inc<HealthComponent>().Inc<MobComponent>().End())
			{
				ref var spill = ref pool.Get(entity);
				var view = spill.View;
				var health = world.GetPool<HealthComponent>().Get(entity);
				if (spill.Finished || view == null || health.CurrentHealth <= 0f || health.MaxHealth <= 0f)
					continue;
				float share = health.CurrentHealth / health.MaxHealth;
				Vector3 centre = view.transform.position;

				if (view.Finale != null && share < view.FinaleHealth)
				{
					spill.Finished = true;
					ThrowOut(world, view, view.Finale, centre, view.FinaleCount, Random.Range(0f, 360f), 360f * (view.FinaleCount - 1) / view.FinaleCount);
					OpenPipes(view);
					DropLoot(world, view, centre);
					continue;
				}
				int count = 0;
				for (; share <= spill.NextAt && spill.NextAt > 0f; spill.NextAt -= view.HealthStep)
					count += view.Count;
				if (count == 0 || view.Mob == null)
					continue;
				count = Mathf.Min(count, view.MaxAlive - Alive(world, view.Mob));
				if (count <= 0)
					continue;
				Vector3 toPlayer = world.GetAsSingleton<PlayerComponent>().Value.transform.position - centre;
				float fan = count > 1 ? 130f : 0f;
				ThrowOut(world, view, view.Mob, centre, count, Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg - fan * 0.5f, fan);
			}
		}

		private static int Alive(EcsWorld world, MobConfig config)
		{
			int count = 0;
			var mobs = world.GetPool<MobComponent>();
			foreach (int entity in world.Filter<MobComponent>().Inc<HealthComponent>().End())
				if (mobs.Get(entity).Config == config)
					count++;
			return count;
		}

		// A fan of <paramref name="count"/> mobs from the angle <paramref name="from"/> over <paramref name="fan"/> degrees.
		private void ThrowOut(EcsWorld world, BossSpill view, MobConfig config, Vector3 centre, int count, float from, float fan)
		{
			for (int i = 0; i < count; i++)
			{
				float angle = from + (count > 1 ? fan * i / (count - 1) : 0f) + Random.Range(-8f, 8f);
				Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
				// At a wall: closer to the boss, whose own spot is always on the navmesh.
				if (!NavMesh.SamplePosition(centre + direction * view.Radius, out var hit, 1f, NavMesh.AllAreas) &&
				    !NavMesh.SamplePosition(centre, out hit, 2f, NavMesh.AllAreas))
					continue;
				Launch(world, view, config, hit.position, direction, splash: i % 2 == 0);
			}
		}

		private void Launch(EcsWorld world, BossSpill view, MobConfig config, Vector3 position, Vector3 direction, bool splash)
		{
			int entity = MobSpawnSystem.CreateMob(world, config, position);
			if (splash && !string.IsNullOrEmpty(view.EffectId))
			{
				ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
				fx.EffectId = view.EffectId;
				fx.Position = position + Vector3.up;
			}
			if (!world.GetPool<MobComponent>().Get(entity).Value.TryGetComponent<NavMeshAgent>(out var agent))
				return;
			_flights.Add(new Flight
			{
				Mob = world.PackEntity(entity), Agent = agent, BaseOffset = agent.baseOffset,
				Velocity = direction * (view.Distance * Random.Range(0.8f, 1.3f) / FlightTime),
			});
		}

		private void OpenPipes(BossSpill view)
		{
			if (view.PipeMob == null)
				return;
			foreach (var pipe in BossPipe.Active)
				for (int i = 0; i < view.PipeCount; i++)
					_pours.Add(new Pour { View = view, Pipe = pipe, Delay = view.PipeInterval * (i + Random.Range(0f, 0.7f)) });
		}

		private void PourOut(EcsWorld world, float dt)
		{
			if (dt <= 0f)
				return;
			for (int i = _pours.Count - 1; i >= 0; i--)
			{
				var pour = _pours[i];
				pour.Delay -= dt;
				_pours[i] = pour;
				if (pour.Delay > 0f)
					continue;
				_pours.RemoveAt(i);
				if (pour.Pipe == null || pour.View == null || !NavMesh.SamplePosition(pour.Pipe.transform.position, out var hit, 1f, NavMesh.AllAreas))
					continue;
				Launch(world, pour.View, pour.View.PipeMob, hit.position, Quaternion.Euler(0f, Random.Range(-20f, 20f), 0f) * pour.Pipe.transform.forward, splash: true);
			}
		}

		// Around the boss, closer where a wall is in the way.
		private static void DropLoot(EcsWorld world, BossSpill view, Vector3 centre)
		{
			var loot = view.FinaleLoot;
			if (loot == null || loot.Length == 0 || !NavMesh.SamplePosition(centre, out var from, 2f, NavMesh.AllAreas))
				return;
			float start = Random.Range(0f, 360f);
			for (int i = 0; i < loot.Length; i++)
			{
				Vector3 direction = Quaternion.Euler(0f, start + 360f * i / loot.Length, 0f) * Vector3.forward;
				float distance = view.LootDistance;
				if (NavMesh.Raycast(from.position, from.position + direction * distance, out var wall, NavMesh.AllAreas))
					distance = Mathf.Max(0f, wall.distance - 0.5f);
				ref var request = ref world.GetPool<RequestLootSpawn>().Add(world.NewEntity());
				request.Position = from.position + direction * distance;
				request.SourceEntity = -1;
				request.Source = RequestSpawnSource.MapLoot; // no despawn timer
				request.PossibleLoots = new[]
				{
					new PossibleLoot { LootType = loot[i].LootType, Id = loot[i].Id, Count = loot[i].Count, AmmoCaliber = loot[i].AmmoCaliber, Chance = 1f },
				};
			}
		}

		private void Fly(EcsWorld world, float dt)
		{
			if (dt <= 0f)
				return;
			for (int i = _flights.Count - 1; i >= 0; i--)
			{
				var flight = _flights[i];
				flight.Time += dt;
				bool alive = flight.Mob.Unpack(world, out int _) && flight.Agent != null;
				if (!alive || flight.Time >= FlightTime)
				{
					if (flight.Agent != null) // also of one killed in the air: its view goes back to the pool
						flight.Agent.baseOffset = flight.BaseOffset;
					_flights.RemoveAt(i);
					continue;
				}
				var body = flight.Agent.transform;
				Vector3 floor = body.position;
				floor.y -= flight.Agent.baseOffset * body.lossyScale.y;
				if (NavMesh.SamplePosition(floor + flight.Velocity * dt, out var hit, 0.4f, NavMesh.AllAreas))
					body.position = new Vector3(hit.position.x, body.position.y, hit.position.z);
				flight.Agent.baseOffset = flight.BaseOffset + Mathf.Sin(flight.Time / FlightTime * Mathf.PI) * Hop / Mathf.Max(0.1f, body.lossyScale.y);
				_flights[i] = flight;
			}
		}
	}
}
