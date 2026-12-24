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
	/// Heavy mobs (<see cref="MobConfig.HeavyStride"/> &gt; 0, fatmen) also stomp one by one: the scan keeps the
	/// <see cref="CrowdRunSettings.HeavyVoices"/> nearest within HeavyRadius; each frame their travelled distance
	/// fires a low-pitched concrete footstep every stride (louder the closer, panned, ducked under the stampede) — slow
	/// fatmen weigh little in the loops, so a couple of them used to be silent. A mob with its own recordings
	/// (<see cref="MobConfig.HeavySteps"/>, a boss) plays those instead, at their own pitch, at full volume and from farther
	/// away; with a <see cref="StepTrack"/> exactly when a foot of its animation lands, whatever distance it covers.
	/// On snow (the surface under the player) the same step-by-step voices go to the nearest zombies of any kind, with
	/// the snow clips, in place of the runner loop; the stampede loop is the snow one.
	/// </summary>
	public sealed class CrowdRunAudioSystem : IEcsInitSystem, IEcsRunSystem
	{
		// Below this volume a loop is stopped (a silent AudioSource still decodes).
		private const float SilentVolume = 0.005f;

		private readonly EcsCustomInject<SoundHolder> _sounds = default;

		private CrowdRunSettings _settings;
		private Loop _runner, _crowd, _snowCrowd;
		private bool _snow; // the player is on snow (checked by the scan)
		private Transform _camera;
		private float _scanTimer;
		private float _runnerTarget, _crowdTarget, _panTarget, _crowdPitchTarget = 1f;

		// Heavy steps.
		private sealed class Stomper
		{
			public Transform Transform;
			public float Stride, Travelled;
			public bool Heavy;
			public AudioClip[] Clips; // own recordings; null = the shared ones
			public StepTrack Track;   // own recordings only: steps by the animation; null = by distance
			public float LastTime;
			public Vector3 Last;
		}
		private const int MaxStompers = 4;
		private const float OwnStepGap = 0.27f; // s; a charging boss covers its stride 10 times a second (no StepTrack)
		private const float OwnStepRadius = 1.6f; // × HeavyRadius: a boss is heard across his platform
		private readonly Stomper[] _stompers = new Stomper[MaxStompers];
		private readonly Stomper[] _scanned = new Stomper[MaxStompers];
		private readonly float[] _scannedDistance = new float[MaxStompers];
		private int _stomperCount;
		private AudioSource[] _stompSources;
		private AudioClip[] _stompClips;
		private int _nextStomp, _lastStompClip = -1;
		private float _crowdLevel;
		private Loop _moans;
		private AudioSource _reaction;
		private AudioClip _growl;
		private bool _nearZombie;
		private float _nextReaction;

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
			_moans = MakeLoop(root, _sounds.Value.GetClip("crowd"));
			_growl = _sounds.Value.GetClip("growl");
			_reaction = root.AddComponent<AudioSource>();
			_reaction.playOnAwake = false;
			_runner = MakeLoop(root, _settings.RunnerLoop);
			_crowd = MakeLoop(root, _settings.CrowdLoop);
			_snowCrowd = MakeLoop(root, _settings.SnowCrowdLoop);
			_stompClips = ConcreteSteps(_sounds.Value.Footsteps);
			bool snowSteps = HasSnowSteps;
			if ((_stompClips != null && _settings.HeavyVoices > 0) || snowSteps)
			{
				_stompSources = new AudioSource[snowSteps ? 5 : 3];
				for (int i = 0; i < _stompSources.Length; i++)
				{
					var source = root.AddComponent<AudioSource>();
					source.playOnAwake = false;
					source.spatialBlend = 0f;
					source.priority = 100;
					_stompSources[i] = source;
				}
				for (int i = 0; i < MaxStompers; i++)
				{
					_stompers[i] = new Stomper();
					_scanned[i] = new Stomper();
				}
			}
			if (Camera.main != null)
				_camera = Camera.main.transform;
		}

		private bool HasSnowSteps =>
			_settings.SnowVoices > 0 && _settings.SnowSteps != null && _settings.SnowSteps.Length > 0;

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

			if (silent)
				_stomperCount = 0;
			else
				Stomp(playerPosition);

			float rate = silent ? _settings.Fade * 2f : _settings.Fade;
			_runner?.Glide(_runnerTarget, _settings.RunnerVolume, _panTarget, 1f, rate, dt);
			_moans?.Glide(silent ? 0f : _zombieWeight, 0.32f, _panTarget * 0.5f, 1f, rate, dt);
			bool snowCrowd = _snow && _snowCrowd != null;
			_crowd?.Glide(snowCrowd ? 0f : _crowdTarget, _settings.CrowdVolume, _panTarget * 0.6f, _crowdPitchTarget, rate, dt);
			_snowCrowd?.Glide(snowCrowd ? _crowdTarget : 0f, _settings.CrowdVolume, _panTarget * 0.6f, _crowdPitchTarget, rate, dt);
		}

		private float _zombieWeight;

		private void Scan(EcsWorld world, Vector3 playerPosition)
		{
			var mobPool = world.GetPool<MobComponent>();
			var movePool = world.GetPool<MoveComponent>();
			float near = _settings.NearRadius, far = Mathf.Max(near + 0.1f, _settings.FarRadius);
			float farSqr = far * far;
			float weight = 0f, zombies = 0f;
			bool nearZombie = false;
			float sideSum = 0f;
			int heavy = 0;
			_snow = FootstepSystem.SurfaceAt(playerPosition, FootstepSurface.None, out _) == FootstepSurface.Snow;
			bool snowSteps = _snow && HasSnowSteps;
			int heavyMax = _stompSources == null ? 0
				: Mathf.Min(snowSteps ? _settings.SnowVoices : _stompClips != null ? _settings.HeavyVoices : 0, MaxStompers);
			float heavySqr = _settings.HeavyRadius * _settings.HeavyRadius;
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
				if (!(mob.Config is TickMobConfig) && mob.Config.Id?.StartsWith("Liquidator", System.StringComparison.Ordinal) != true)
				{
					nearZombie |= sqr < 64f;
					zombies += Mathf.Clamp01(1f - sqr / 256f);
				}
				float stride = mob.Config.HeavyStride;
				var own = mob.Config.HeavySteps is { Length: > 0 } clips ? clips : null;
				if (heavyMax > 0 && (stride > 0f || snowSteps) && sqr <= (own != null ? heavySqr * OwnStepRadius * OwnStepRadius : heavySqr))
					KeepNearest(ref heavy, heavyMax, transform, stride > 0f ? stride : _settings.SnowStride, stride > 0f, own, sqr);
				if (sqr > farSqr)
					continue;
				float distance = Mathf.Sqrt(sqr);
				float proximity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(near, far, distance));
				float w = proximity * Mathf.Clamp(mob.Config.Speed / _settings.ReferenceSpeed, 0.35f, 1.5f);
				weight += w;
				if (distance > 0.01f)
					sideSum += w * Vector3.Dot(offset / distance, right);
			}

			_zombieWeight = Mathf.InverseLerp(2f, 12f, zombies);
			if (nearZombie && !_nearZombie && Time.time >= _nextReaction && _growl != null)
			{
				_reaction.PlayOneShot(_growl, 0.36f);
				_nextReaction = Time.time + 4f;
			}
			_nearZombie = nearZombie;
			float crowd = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_settings.CrowdFrom, _settings.CrowdFull, weight));
			_crowdTarget = crowd;
			_crowdLevel = crowd;
			AdoptStompers(heavy);
			_runnerTarget = snowSteps ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(weight / _settings.RunnerFull)) * (1f - 0.75f * crowd);
			_panTarget = weight > 0.01f ? Mathf.Clamp(sideSum / weight, -1f, 1f) * _settings.Pan : 0f;
			// A bigger herd sounds heavier.
			_crowdPitchTarget = Mathf.Lerp(1.04f, 0.94f, Mathf.InverseLerp(_settings.CrowdFrom, _settings.CrowdFull * 2f, weight));
		}

		// Insertion into the scanned top-N nearest heavy mobs.
		private void KeepNearest(ref int count, int max, Transform transform, float stride, bool isHeavy, AudioClip[] own, float sqr)
		{
			int i;
			if (count < max)
				i = count++;
			else if (sqr >= _scannedDistance[max - 1])
				return;
			else
				i = max - 1;
			while (i > 0 && _scannedDistance[i - 1] > sqr)
			{
				_scannedDistance[i] = _scannedDistance[i - 1];
				(_scanned[i], _scanned[i - 1]) = (_scanned[i - 1], _scanned[i]);
				i--;
			}
			_scannedDistance[i] = sqr;
			_scanned[i].Transform = transform;
			_scanned[i].Stride = stride;
			_scanned[i].Heavy = isHeavy;
			_scanned[i].Clips = own;
			_scanned[i].Track = own != null && transform.TryGetComponent<StepTrack>(out var track) ? track : null;
		}

		// The new nearest list keeps the step progress of mobs it already had (no extra stomp on every scan).
		private void AdoptStompers(int count)
		{
			for (int i = 0; i < count; i++)
			{
				var s = _scanned[i];
				s.Travelled = Random.Range(0f, s.Stride * 0.6f);
				s.Last = s.Transform.position;
				s.LastTime = 0f;
				for (int j = 0; j < _stomperCount; j++)
					if (_stompers[j].Transform == s.Transform)
					{
						s.Travelled = _stompers[j].Travelled;
						s.LastTime = _stompers[j].LastTime;
						s.Last = _stompers[j].Last;
						break;
					}
			}
			for (int i = 0; i < count; i++)
			{
				var t = _stompers[i];
				t.Transform = _scanned[i].Transform;
				t.Stride = _scanned[i].Stride;
				t.Heavy = _scanned[i].Heavy;
				t.Clips = _scanned[i].Clips;
				t.Track = _scanned[i].Track;
				t.LastTime = _scanned[i].LastTime;
				t.Travelled = _scanned[i].Travelled;
				t.Last = _scanned[i].Last;
				_scanned[i].Transform = null;
			}
			_stomperCount = count;
		}

		private void Stomp(Vector3 playerPosition)
		{
			if (_stompSources == null)
				return;
			var shared = _snow && HasSnowSteps ? _settings.SnowSteps : _stompClips;
			if (shared == null)
				return;
			var right = _camera != null ? _camera.right : Vector3.right;
			right.y = 0f;
			right.Normalize();
			for (int i = 0; i < _stomperCount; i++)
			{
				var s = _stompers[i];
				if (s.Transform == null || !s.Transform.gameObject.activeInHierarchy)
					continue;
				var position = s.Transform.position;
				var moved = position - s.Last;
				moved.y = 0f;
				s.Last = position;
				float step = moved.magnitude;
				if (step > 2f) // pooled and respawned elsewhere
					continue;
				s.Travelled += step;
				if (s.Track != null ? !s.Track.Stepped() : s.Travelled < s.Stride)
					continue;
				var clips = s.Clips ?? shared;
				if (s.Track != null)
				{
					s.Travelled = 0f;
				}
				else if (s.Clips != null)
				{
					if (Time.time - s.LastTime < OwnStepGap)
						continue;
					s.LastTime = Time.time;
					s.Travelled = 0f;
				}
				else
				{
					s.Travelled -= s.Stride * Random.Range(0.92f, 1.08f);
				}

				var offset = position - playerPosition;
				offset.y = 0f;
				float distance = offset.magnitude;
				float r = s.Clips != null ? _settings.HeavyRadius * OwnStepRadius : _settings.HeavyRadius;
				float volume = (s.Clips != null ? 1f : s.Heavy ? _settings.HeavyVolume : _settings.SnowStepVolume) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(r * 0.25f, r, distance)))
				               * (1f - _settings.HeavyCrowdDuck * _crowdLevel);
				if (volume < SilentVolume)
					continue;
				int clip = Random.Range(0, clips.Length);
				if (clip == _lastStompClip && clips.Length > 1)
					clip = (clip + 1) % clips.Length;
				_lastStompClip = clip;
				var source = _stompSources[_nextStomp];
				_nextStomp = (_nextStomp + 1) % _stompSources.Length;
				source.clip = clips[clip];
				source.volume = volume * Random.Range(0.88f, 1f);
				source.pitch = (s.Heavy && s.Clips == null ? _settings.HeavyPitch : 1f) * Random.Range(0.94f, 1.06f);
				source.panStereo = distance > 0.01f ? Vector3.Dot(offset / distance, right) * _settings.Pan : 0f;
				source.Play();
				if (s.Clips != null && Crowds.Bench.BenchRunner.Active)
					Debug.Log($"[Sfx] own step: {source.clip.name}, t {Time.time:0.00}, volume {volume:0.00}, {distance:0.0} m");
			}
		}

		private static AudioClip[] ConcreteSteps(FootstepSettings footsteps)
		{
			if (footsteps?.Surfaces == null)
				return null;
			foreach (var set in footsteps.Surfaces)
				if (set != null && set.Surface == FootstepSurface.Concrete && set.Clips != null && set.Clips.Length > 0)
					return set.Clips;
			return null;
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
