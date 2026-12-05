using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Thins the looping particle clouds that mobs carry (the toxic fog on ToxicMob / FastToxicMob) inside a crowd.
	/// Each cloud is ~50 big alpha-blended sprites; 40 toxic mobs in a pack stack ~2000 of them into one already opaque
	/// blob and cost ~57 ms a frame on the Moto G31 (Docs/MobilePerf.md). Every <see cref="Interval"/> s each cloud's
	/// emission rate is scaled by <c>min(1, Budget / n)</c>, n = cloud mobs within <see cref="Radius"/> (itself
	/// included): a lone mob and a pair are untouched, the middle of a pack keeps about <see cref="Budget"/> clouds'
	/// worth of fog per spot. Rate changes fade in over the particle lifetime (3–5 s), so nothing pops. Visual only:
	/// the poison is code, not particles. Clouds = looping particle systems with a rate over time found on the mob when
	/// first seen (pooled instances keep their cache).
	/// </summary>
	public sealed class MobCloudThinningSystem : IEcsRunSystem
	{
		private const float Interval = 0.25f;
		private const float Radius = 2.5f;
		private const float Budget = 3f;

		/// <summary>Bench A/B (DevPerfOverrides <c>cloudthin=0</c>): every cloud at its full rate.</summary>
		public static bool Disabled;

		private struct Cloud
		{
			public ParticleSystem System;
			public float BaseRate;
		}

		private readonly Dictionary<Mob, Cloud[]> _clouds = new();
		private readonly List<Cloud[]> _active = new(128);
		private readonly List<Vector3> _positions = new(128);
		private readonly List<ParticleSystem> _found = new(8);
		private float _next;

		public void Run(IEcsSystems systems)
		{
			if (Time.time < _next)
				return;
			_next = Time.time + Interval;

			var world = systems.GetWorld();
			var mobPool = world.GetPool<MobComponent>();
			_active.Clear();
			_positions.Clear();
			foreach (var entity in world.Filter<MobComponent>().End())
			{
				var mob = mobPool.Get(entity).Value;
				if (mob == null || !mob.gameObject.activeInHierarchy)
					continue;
				var clouds = CloudsOf(mob);
				if (clouds.Length == 0)
					continue;
				_active.Add(clouds);
				_positions.Add(mob.transform.position);
			}

			float radiusSq = Radius * Radius;
			for (int i = 0; i < _active.Count; i++)
			{
				int n = 0;
				var p = _positions[i];
				for (int j = 0; j < _positions.Count; j++)
				{
					float dx = _positions[j].x - p.x, dz = _positions[j].z - p.z;
					if (dx * dx + dz * dz <= radiusSq)
						n++;
				}
				float factor = Disabled ? 1f : Mathf.Min(1f, Budget / n);
				foreach (var cloud in _active[i])
				{
					if (cloud.System == null)
						continue;
					var emission = cloud.System.emission;
					float rate = cloud.BaseRate * factor;
					if (!Mathf.Approximately(emission.rateOverTimeMultiplier, rate))
						emission.rateOverTimeMultiplier = rate;
				}
			}
		}

		private Cloud[] CloudsOf(Mob mob)
		{
			if (_clouds.TryGetValue(mob, out var clouds))
				return clouds;
			mob.GetComponentsInChildren(true, _found);
			var list = new List<Cloud>();
			foreach (var system in _found)
			{
				var emission = system.emission;
				if (system.main.loop && emission.enabled && emission.rateOverTimeMultiplier > 0f)
					list.Add(new Cloud { System = system, BaseRate = emission.rateOverTimeMultiplier });
			}
			clouds = list.ToArray();
			_clouds.Add(mob, clouds);
			return clouds;
		}
	}
}
