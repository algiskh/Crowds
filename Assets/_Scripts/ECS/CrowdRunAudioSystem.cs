using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Running zombies around the player (Docs/FootstepsFeature.md). No sound per mob: every
	/// <see cref="CrowdRunSettings.ScanInterval"/> the humanoid mobs within FarRadius are summed into one weight
	/// (proximity × speed) and a weighted centre. Two 2D loops follow it — a lone runner that is loudest for a
	/// handful of zombies and a stampede that takes over as the weight grows (the runner fades out under it) —
	/// panned toward the side the mobs come from. Volumes glide between scans; both loops stop when silent, fade out
	/// while the world is frozen (pause, perk cards) and when the player is dead.
	/// Cost: one pass over the mobs a few times a second (sqr distances only), two AudioSources.
	/// </summary>
	public sealed class CrowdRunAudioSystem : IEcsInitSystem, IEcsRunSystem
	{
		// Below this volume a loop is stopped (a silent AudioSource still decodes).
		private const float SilentVolume = 0.005f;

		private readonly EcsCustomInject<SoundHolder> _sounds = default;

		private CrowdRunSettings _settings;
		private Loop _runner, _crowd;
		private Transform _camera;
		private float _scanTimer;
		private float _runnerTarget, _crowdTarget, _panTarget, _crowdPitchTarget = 1f;

		private sealed class Loop
		{
			public AudioSource Source;
			public float Volume;

			public void Glide(float target, float maxVolume, float pan, float pitch, float rate, float dt)
			{
				Volume = Mathf.MoveTowards(Volume, target, rate * dt);
				float v = Volume * maxVolume;
				if (v <= SilentVolume)
				{
					if (Source.isPlaying)
						Source.Stop();
					return;
				}
				if (!Source.isPlaying)
				{
					// A fresh random point each time: the same bar never starts twice in a row.
					Source.time = Random.Range(0f, Source.clip.length * 0.9f);
					Source.Play();
				}
				Source.volume = v;
				Source.panStereo = Mathf.MoveTowards(Source.panStereo, pan, dt * 1.5f);
				Source.pitch = Mathf.MoveTowards(Source.pitch, pitch, dt * 0.2f);
			}
		}

		public void Init(IEcsSystems systems)
		{
			_settings = _sounds.Value != null ? _sounds.Value.CrowdRun : null;
			if (_settings == null || !_settings.Enabled || (_settings.RunnerLoop == null && _settings.CrowdLoop == null))
				return;
			var root = new GameObject("CrowdRunAudio");
			_runner = MakeLoop(root, _settings.RunnerLoop);
			_crowd = MakeLoop(root, _settings.CrowdLoop);
			if (Camera.main != null)
				_camera = Camera.main.transform;
		}

		private static Loop MakeLoop(GameObject root, AudioClip clip)
		{
			if (clip == null)
				return null;
			var source = root.AddComponent<AudioSource>();
			source.clip = clip;
			source.loop = true;
			source.playOnAwake = false;
			source.spatialBlend = 0f;
			source.priority = 96;
			source.volume = 0f;
			return new Loop { Source = source };
		}

		public void Run(IEcsSystems systems)
		{
			if (_settings == null || (_runner == null && _crowd == null))
				return;
			var world = systems.GetWorld();
			float dt = Time.unscaledDeltaTime;
			bool alive = PlayerAlive(world, out var playerPosition);
			bool silent = !alive || world.IsWorldFrozen();

			if (silent)
			{
				_runnerTarget = _crowdTarget = 0f;
			}
			else if ((_scanTimer -= dt) <= 0f)
			{
				_scanTimer = _settings.ScanInterval;
				Scan(world, playerPosition);
			}

			float rate = silent ? _settings.Fade * 2f : _settings.Fade;
			_runner?.Glide(_runnerTarget, _settings.RunnerVolume, _panTarget, 1f, rate, dt);
			_crowd?.Glide(_crowdTarget, _settings.CrowdVolume, _panTarget * 0.6f, _crowdPitchTarget, rate, dt);
		}

		private void Scan(EcsWorld world, Vector3 playerPosition)
		{
			var mobPool = world.GetPool<MobComponent>();
			var movePool = world.GetPool<MoveComponent>();
			float near = _settings.NearRadius, far = Mathf.Max(near + 0.1f, _settings.FarRadius);
			float farSqr = far * far;
			float weight = 0f;
			float sideSum = 0f;
			var right = _camera != null ? _camera.right : Vector3.right;
			right.y = 0f;
			right.Normalize();

			foreach (var entity in world.Filter<MobComponent>().Inc<MoveComponent>().End())
			{
				ref var mob = ref mobPool.Get(entity);
				if (mob.Config == null || mob.Config is MoldBlobConfig) // blobs roll, no feet
					continue;
				var transform = movePool.Get(entity).Transform;
				if (transform == null)
					continue;
				var offset = transform.position - playerPosition;
				offset.y = 0f;
				float sqr = offset.sqrMagnitude;
				if (sqr > farSqr)
					continue;
				float distance = Mathf.Sqrt(sqr);
				float proximity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(near, far, distance));
				float w = proximity * Mathf.Clamp(mob.Config.Speed / _settings.ReferenceSpeed, 0.35f, 1.5f);
				weight += w;
				if (distance > 0.01f)
					sideSum += w * Vector3.Dot(offset / distance, right);
			}

			float crowd = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_settings.CrowdFrom, _settings.CrowdFull, weight));
			_crowdTarget = crowd;
			_runnerTarget = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(weight / _settings.RunnerFull)) * (1f - 0.75f * crowd);
			_panTarget = weight > 0.01f ? Mathf.Clamp(sideSum / weight, -1f, 1f) * _settings.Pan : 0f;
			// A bigger herd sounds heavier.
			_crowdPitchTarget = Mathf.Lerp(1.04f, 0.94f, Mathf.InverseLerp(_settings.CrowdFrom, _settings.CrowdFull * 2f, weight));
		}

		private static bool PlayerAlive(EcsWorld world, out Vector3 position)
		{
			position = default;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return false;
			position = player.Value.transform.position;
			var healthPool = world.GetPool<HealthComponent>();
			return !healthPool.Has(player.Value.Entity) || healthPool.Get(player.Value.Entity).CurrentHealth > 0f;
		}
	}
}
