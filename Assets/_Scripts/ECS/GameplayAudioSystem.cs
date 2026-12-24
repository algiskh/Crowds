using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	/// Player-relative cues. One breathing voice follows the nearest living nest.
	public sealed class GameplayAudioSystem : IEcsInitSystem, IEcsRunSystem, IEcsDestroySystem
	{
		private readonly EcsCustomInject<SoundHolder> _sounds = default;
		private GameObject _root;
		private AudioSource _waves, _heart, _nest;
		private EcsFilter _breakables;
		private DifficultyStage _stage;
		private bool _started, _low, _paused;
		private float _nextStart, _scan, _nestVolume;

		public void Init(IEcsSystems systems)
		{
			_root = new GameObject("Gameplay audio");
			_waves = _root.AddComponent<AudioSource>();
			_heart = Loop("heart");
			_nest = Loop("nest");
			_breakables = systems.GetWorld().Filter<BreakableComponent>().Inc<HealthComponent>().End();
		}

		private AudioSource Loop(string id)
		{
			var source = _root.AddComponent<AudioSource>();
			source.playOnAwake = false;
			source.loop = true;
			source.volume = 0f;
			source.clip = _sounds.Value.GetClip(id);
			return source;
		}

		private static void Fade(AudioSource source, float target)
		{
			source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * 1.8f);
			if (source.volume > 0f && !source.isPlaying && source.clip) source.Play();
			else if (source.volume == 0f && source.isPlaying) source.Stop();
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			var hp = world.GetPool<HealthComponent>();
			if (world.IsWorldFrozen() || !world.TryGetAsSingleton<PlayerComponent>(out var player) ||
			    !player.Value || !hp.Has(player.Value.Entity) || hp.Get(player.Value.Entity).CurrentHealth <= 0f)
			{
				Fade(_heart, 0f);
				Fade(_nest, 0f);
				if (!_paused) _waves.Pause();
				_paused = true;
				_scan = 0;
				return;
			}
			if (_paused) _waves.UnPause();
			_paused = false;
			ref var health = ref hp.Get(player.Value.Entity);
			_low = health.CurrentHealth <= health.MaxHealth * (_low ? 0.32f : 0.25f);
			Fade(_heart, _low ? 0.52f : 0f);
			if ((_scan -= Time.deltaTime) <= 0f)
			{
				_scan = 0.2f;
				var pool = world.GetPool<BreakableComponent>();
				float nearest = 144f;
				foreach (int entity in _breakables)
				{
					ref var b = ref pool.Get(entity);
					if (b.Config == null || b.Config.Id != "tick_nest" || !b.Value || hp.Get(entity).CurrentHealth <= 0f)
						continue;
					nearest = Mathf.Min(nearest, (player.Value.transform.position - b.Value.transform.position).sqrMagnitude);
				}
				_nestVolume = 0.45f * Mathf.InverseLerp(12f, 2f, Mathf.Sqrt(nearest));
			}
			Fade(_nest, _nestVolume);
			ref var difficulty = ref world.GetAsSingleton<DifficultyComponent>();
			var stage = difficulty.Stage;
			if (_stage != stage || (difficulty.Won && _started))
			{
				if (_started)
				{
					var end = _sounds.Value.GetClip("wave_end");
					if (end)
					{
						_waves.PlayOneShot(end, 0.32f);
						_nextStart = Time.time + end.length;
					}
				}
				_started = false;
				_stage = stage;
			}
			if (_started || difficulty.Won || stage == null || stage.DifficultyLevel == DifficultyLevel.finish ||
			    Time.time < _nextStart || !stage.IsSpawning(difficulty.DifficultyTimer)) return;
			if (!stage.HasMobQuota && !stage.SpawnOnlyWhileTimer && (stage.HasEndConditions || stage.DifficultyTimer <= 0f)) return;
			_started = true;
			var start = _sounds.Value.GetClip("wave_start");
			if (start) _waves.PlayOneShot(start, 0.32f);
		}

		public void Destroy(IEcsSystems systems)
		{
			if (_root) Object.Destroy(_root);
		}
	}
}
