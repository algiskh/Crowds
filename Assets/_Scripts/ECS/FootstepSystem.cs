using System.Collections.Generic;
using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Player footsteps (Docs/FootstepsFeature.md). Steps come from the distance the player actually covers (stride
	/// shorter when slow, ± jitter), not from animation events, so sliding / knock-back / speed bonuses stay right.
	/// Each step picks a surface — a zone under the feet (ice, pool, oil, blood, hedge), else the baked
	/// <see cref="FootstepSurfaceMap"/>, else <see cref="FootstepSettings.DefaultSurface"/> — and a clip of that surface
	/// that isn't one of the last two, with pitch / volume jitter, on alternating left/right 2D sources.
	/// Cost: a few vector ops per frame; zone tests and one map read only on the frame a step lands.
	/// Registered after PlayerMovementSystem / PlayerAnimationSystem.
	/// </summary>
	public sealed class FootstepSystem : IEcsInitSystem, IEcsRunSystem
	{
		// Bigger jumps in one frame are teleports (spawn, sector shift), not walking.
		private const float TeleportDistance = 3f;
		// Overlapping maps: the highest surface between feet − MaxDrop and feet + MaxRise counts (higher = a prop top).
		private const float MaxDrop = 1.5f;
		private const float MaxRise = 0.5f;

		private readonly EcsCustomInject<SoundHolder> _sounds = default;
		private readonly EcsCustomInject<PlayerConfig> _playerConfig = default;

		private readonly Dictionary<FootstepSurface, Set> _sets = new();
		private readonly AudioSource[] _feet = new AudioSource[2];
		private FootstepSettings _settings;
		private Transform _player;
		private Vector3 _lastPosition;
		private float _distance;
		private float _nextStride;
		private bool _moving;
		private int _foot;

		private sealed class Set
		{
			public FootstepSurfaceSet Source;
			public float Volume, Pitch;
			public int Last = -1, BeforeLast = -1;
		}

		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			_settings = _sounds.Value != null ? _sounds.Value.Footsteps : null;
			if (_settings == null || !_settings.Enabled || _settings.Surfaces == null || _settings.Surfaces.Length == 0)
				return;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;

			foreach (var set in _settings.Surfaces)
				if (set != null && set.Clips != null && set.Clips.Length > 0)
					_sets[set.Surface] = new Set { Source = set, Volume = set.Volume, Pitch = set.Pitch };
			// Mud reuses the water clips, heavier; ice falls back to concrete.
			if (!_sets.ContainsKey(FootstepSurface.Mud) && _sets.TryGetValue(FootstepSurface.Water, out var water))
				_sets[FootstepSurface.Mud] = new Set { Source = water.Source, Volume = water.Volume * 0.8f, Pitch = water.Pitch * 0.85f };
			if (_sets.Count == 0)
				return;

			_player = player.Value.transform;
			var root = new GameObject("Footsteps").transform;
			root.SetParent(_player, false);
			for (int i = 0; i < _feet.Length; i++)
			{
				var source = root.gameObject.AddComponent<AudioSource>();
				source.playOnAwake = false;
				source.spatialBlend = 0f; // the player is the screen centre; the listener sits on the far camera
				source.priority = 64;
				_feet[i] = source;
			}
			_lastPosition = _player.position;
		}

		public void Run(IEcsSystems systems)
		{
			if (_player == null)
				return;
			var world = systems.GetWorld();
			float dt = world.GameDeltaTime();
			var position = _player.position;
			var delta = position - _lastPosition;
			_lastPosition = position;
			if (dt <= 0f)
				return;
			delta.y = 0f;
			float step = delta.magnitude;
			if (step > TeleportDistance || !IsAlive(world))
			{
				_moving = false;
				return;
			}

			float speed = step / dt;
			if (speed < _settings.MinSpeed)
			{
				_moving = false;
				return;
			}
			float runSpeed = _playerConfig.Value != null ? _playerConfig.Value.Speed : 5f;
			float speedT = Mathf.InverseLerp(_settings.MinSpeed, runSpeed, speed);
			if (!_moving)
			{
				// Starting off: the first footfall comes after a short distance, not a full stride.
				_moving = true;
				_nextStride = Stride(speedT);
				_distance = _nextStride * 0.6f;
			}

			_distance += step;
			if (_distance < _nextStride)
				return;
			_distance -= _nextStride;
			_nextStride = Stride(speedT);
			PlayStep(SurfaceAt(position, _settings.DefaultSurface, out _), speedT);
		}

		private float Stride(float speedT) =>
			Mathf.Lerp(_settings.StrideAtWalk, _settings.StrideAtRun, speedT) *
			(1f + Random.Range(-_settings.StrideJitter, _settings.StrideJitter));

		private static bool IsAlive(EcsWorld world)
		{
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return false;
			var healthPool = world.GetPool<HealthComponent>();
			return !healthPool.Has(player.Value.Entity) || healthPool.Get(player.Value.Entity).CurrentHealth > 0f;
		}

		/// <summary>What is under <paramref name="position"/> (feet) and, where a baked map knows it, at what height.</summary>
		public static FootstepSurface SurfaceAt(Vector3 position, FootstepSurface fallback, out float groundY)
		{
			groundY = position.y;
			var zones = ModifierZone.Active;
			for (int i = 0; i < zones.Count; i++)
			{
				var zone = zones[i];
				if (zone == null)
					continue;
				var surface = zone.FootstepSurface;
				if (surface != FootstepSurface.None && zone.MayContain(position) && zone.Contains(position))
					return surface;
			}

			var best = FootstepSurface.None;
			float bestY = position.y - MaxDrop;
			var maps = FootstepSurfaceMap.Active;
			for (int i = 0; i < maps.Count; i++)
				if (maps[i].TryGet(position, out var surface, out float y) && y >= bestY && y <= position.y + MaxRise)
				{
					best = surface;
					bestY = y;
				}
			if (best == FootstepSurface.None)
				return fallback;
			groundY = bestY;
			return best;
		}

		private void PlayStep(FootstepSurface surface, float speedT)
		{
			if (!_sets.TryGetValue(surface, out var set) &&
			    !_sets.TryGetValue(surface == FootstepSurface.Ice ? FootstepSurface.Concrete : _settings.DefaultSurface, out set) &&
			    !_sets.TryGetValue(FootstepSurface.Concrete, out set))
				return;

			var clips = set.Source.Clips;
			int index = Random.Range(0, clips.Length);
			// No repeat of the last two (with 3+ clips): the ear catches an immediate repeat at once.
			for (int guard = 0; guard < 4 && clips.Length > 2 && (index == set.Last || index == set.BeforeLast); guard++)
				index = Random.Range(0, clips.Length);
			if (clips.Length == 2 && index == set.Last)
				index = 1 - index;
			set.BeforeLast = set.Last;
			set.Last = index;
			var clip = clips[index];
			if (clip == null)
				return;

			_foot ^= 1;
			var source = _feet[_foot];
			source.pitch = set.Pitch * (1f + Random.Range(-_settings.PitchJitter, _settings.PitchJitter));
			source.panStereo = (_foot == 0 ? -1f : 1f) * _settings.FootPan * Random.Range(0.6f, 1f);
			float volume = _settings.Volume * set.Volume * Mathf.Lerp(_settings.WalkVolume, 1f, speedT) *
			               (1f + Random.Range(-_settings.VolumeJitter, _settings.VolumeJitter));
			source.PlayOneShot(clip, volume);
		}
	}
}
