using System;
using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	// Bar map of ArtSource/Sounds/mus_ice_arena_v4.json. The final speed-up was
	// rendered by playing 48 kHz at 53878 Hz, so use the exact ratio for loops.
	public sealed class IceArenaMusicSystem : IEcsRunSystem, IEcsDestroySystem
	{
		private const double Bar = 240.0 / 144;
		private const double FastBar = Bar * 48000 / 53878;
		private const double Lead = 0.18;
		private const double QueueWindow = 0.45;
		private const double Tail = 0.045;
		private const float Volume = 0.32f;
		private enum Cue { Opening, First, Rest, Return, Climax, Boss, Victory, SecondRest, ThirdRest, Yard }
		private readonly bool _pitStop;
		private readonly bool _dinery;
		private readonly bool _dinerCampaign;
		private readonly bool _trailerPark;

		// Start samples and rendered lengths from ArtSource/Sounds/mus_pit_stop.json.
		private static (double offset, int bars, double bar) PitStopMap(Cue cue)
		{
			var (start, bars, samples) = cue switch
			{
				Cue.Opening => (0, 4, 460800),
				Cue.First => (460800, 8, 768000),
				Cue.Rest => (1228800, 4, 426667),
				Cue.Return => (1655467, 8, 720000),
				Cue.SecondRest => (2375467, 4, 443077),
				Cue.Climax => (2818544, 8, 677647),
				Cue.ThirdRest => (3496191, 4, 411429),
				Cue.Yard => (3907620, 4, 349091),
				Cue.Boss => (4256711, 3, 240000),
				Cue.Victory => (4496711, 3, 288000),
				_ => throw new ArgumentOutOfRangeException(nameof(cue))
			};
			return (start / 48000d, bars, samples / (48000d * bars));
		}

		private (double offset, int bars, double bar) Map(Cue cue) => _pitStop ? PitStopMap(cue) : _dinery ? DineryMap(cue) : _trailerPark ? cue switch
		{
			Cue.Opening => (0, 8, Bar),
			Cue.First => (8 * Bar, 16, Bar),
			Cue.Rest => (24 * Bar, 8, Bar),
			Cue.Return => (32 * Bar, 16, Bar),
			Cue.Climax => (48 * Bar, 8, Bar),
			Cue.Boss => (56 * Bar, 16, Bar),
			_ => (72 * Bar, 0, Bar)
		} : IceMap(cue);

		private static (double offset, int bars, double bar) DineryMap(Cue cue) => cue switch
		{
			Cue.Opening => (0, 4, 2),
			Cue.First => (8, 8, 2),
			Cue.Rest => (24, 4, 2),
			Cue.Return => (32, 8, 2),
			Cue.SecondRest => (48, 4, 2),
			Cue.Climax => (56, 8, 2),
			Cue.ThirdRest => (72, 4, 2),
			Cue.Boss => (80, 8, 2),
			_ => (96, 0, 2)
		};

		private static (double offset, int bars, double bar) IceMap(Cue cue) => cue switch
		{
			Cue.Opening => (0, 3, Bar), // first five seconds before the initial spawns
			// Each wave opens with two rhythm bars, included on every repeat.
			Cue.First => (8 * Bar, 18, Bar),
			Cue.Rest => (26 * Bar, 8, Bar),
			Cue.Return => (34 * Bar, 12, Bar), // 2 rhythm + 8 melody + 2 sequence
			Cue.Climax => (46 * Bar, 14, FastBar),
			_ => (46 * Bar + 14 * FastBar, 0, FastBar)
		};

		private readonly AudioClip _clip;
		private AudioSource _current, _next;
		private Cue _cue, _queued;
		private double _start, _change, _fadeEnd, _fadeLength;
		private bool _pending, _failed;
		private float _gain;

		public IceArenaMusicSystem(AudioClip clip, AudioClip trailerPark = null, AudioClip dinery = null, AudioClip pitStop = null,
			bool dinerCampaign = false)
		{
			_pitStop = pitStop;
			_dinery = !_pitStop && dinery;
			_dinerCampaign = _dinery && dinerCampaign;
			_trailerPark = trailerPark;
			_clip = pitStop ? pitStop : dinery ? dinery : trailerPark ? trailerPark : clip;
		}

		private AudioSource CreateSource()
		{
			var source = new GameObject(_pitStop ? "Pit Stop Music" : _dinery ? "Dinery Music" : _trailerPark ? "Trailer Park Music" : "Ice Arena Music").AddComponent<AudioSource>();
			source.playOnAwake = false;
			source.clip = _clip;
			source.priority = 16;
			source.volume = 0;
			return source;
		}

		private void Schedule(AudioSource source, Cue cue, double start)
		{
			var part = Map(cue);
			source.timeSamples = (int)Math.Round(part.offset * _clip.frequency);
			source.PlayScheduled(start);
#if UNITY_EDITOR
			if (_pitStop && (!_pending && (source == _current || cue != _cue)))
				Debug.Log($"[Pit Stop Music] {cue} at {part.offset:F3}s, {240 / part.bar:F0} BPM");
#endif
			if (cue != Cue.Victory)
				source.SetScheduledEndTime(start + part.bars * part.bar + Tail);
		}

		private Cue Select(in DifficultyComponent difficulty)
		{
			if (difficulty.Won) return Cue.Victory;
			if (_pitStop)
				return difficulty.Stage.DifficultyLevel switch
				{
					DifficultyLevel.tutorial => Cue.Opening,
					DifficultyLevel.level1 => Cue.First,
					DifficultyLevel.level2 => Cue.Rest,
					DifficultyLevel.level3 => Cue.Return,
					DifficultyLevel.level4 => Cue.SecondRest,
					DifficultyLevel.level5 => Cue.Climax,
					DifficultyLevel.level6 => Cue.ThirdRest,
					DifficultyLevel.level7 => Cue.Yard,
					DifficultyLevel.level8 or DifficultyLevel.level9 => Cue.Boss,
					_ => Cue.Victory
				};
			if (_dinery)
			{
				if (!_current) return Cue.Opening;
				bool rest = difficulty.Stage.IsResting(difficulty.DifficultyTimer - (float)QueueWindow);
				// Campaign starts with a combat tutorial and ends with a walk to the door.
				if (_dinerCampaign)
					return difficulty.Stage.DifficultyLevel switch
					{
						DifficultyLevel.tutorial => Cue.First,
						DifficultyLevel.level1 => rest ? Cue.Rest : Cue.Return,
						DifficultyLevel.level2 => rest ? Cue.SecondRest : Cue.Return,
						DifficultyLevel.level3 => rest ? Cue.SecondRest : Cue.Climax,
						DifficultyLevel.level4 => rest ? Cue.ThirdRest : Cue.Boss,
						_ => Cue.Victory
					};
				return difficulty.Stage.DifficultyLevel switch
				{
					DifficultyLevel.level1 or DifficultyLevel.level2 => Cue.First,
					DifficultyLevel.level3 => rest ? Cue.Rest : Cue.Return,
					DifficultyLevel.level4 => rest ? Cue.SecondRest : Cue.Return,
					DifficultyLevel.level5 => rest ? Cue.SecondRest : Cue.Climax,
					DifficultyLevel.level6 => rest ? Cue.ThirdRest : Cue.Boss,
					_ => Cue.Boss
				};
			}
			return difficulty.Stage.DifficultyLevel switch
			{
				DifficultyLevel.level1 when difficulty.Stage.IsResting(difficulty.DifficultyTimer - (float)QueueWindow) => Cue.Opening,
				DifficultyLevel.level1 => Cue.First,
				DifficultyLevel.level2 or DifficultyLevel.level4 => Cue.Rest,
				DifficultyLevel.level3 => Cue.Return,
				DifficultyLevel.level5 => Cue.Climax,
				DifficultyLevel.level6 when _trailerPark => Cue.Opening,
				DifficultyLevel.level7 when _trailerPark => Cue.Boss,
				_ => Cue.Victory
			};
		}

		public void Run(IEcsSystems systems)
		{
			if (!_clip || _failed) return;
			var world = systems.GetWorld();
			var failed = world.GetAsSingleton<FailSequenceComponent>().Phase != FailSequencePhase.Inactive;
			double now = AudioSettings.dspTime;
			var wanted = Select(world.GetAsSingleton<DifficultyComponent>());
			if (!_current)
			{
				if (failed || world.IsWorldFrozen()) return;
				_current = CreateSource();
				_next = CreateSource();
				_start = now + Lead;
				_cue = wanted;
				Schedule(_current, _cue, _start);
			}

			// Duck on menu pause while keeping the musical clock running. The victory
			// window also pauses gameplay but must let its one-shot finish.
			if (_dinery && failed) wanted = Cue.Victory;
			else if (failed)
			{
				if (_fadeEnd == 0)
				{
					var part = Map(_cue);
					double bars = Math.Max(1, Math.Ceiling((now - _start) / part.bar));
					_fadeEnd = _pending ? _change + Tail : _start + bars * part.bar;
					_fadeLength = Math.Clamp(_fadeEnd - now, 0.001, 0.75);
				}
				float fade = Mathf.Clamp01((float)((_fadeEnd - now) / _fadeLength));
				_current.volume = Mathf.Min(_current.volume, _gain * fade);
				_next.volume = Mathf.Min(_next.volume, _gain * fade);
				if (now >= _fadeEnd)
				{
					_current.Stop();
					_next.Stop();
					_failed = true;
				}
				return;
			}
			float target = world.IsWorldFrozen() ? Volume * 0.2f : Volume;
			_gain = Mathf.MoveTowards(_gain, target, Volume * Time.unscaledDeltaTime / 0.25f);

			if (_pending && now >= _change + Tail)
			{
				(_current, _next) = (_next, _current);
				_cue = _queued;
				_start = _change;
				_pending = false;
			}

			if (!_pending && _cue != Cue.Victory)
			{
				var part = Map(_cue);
				double end = _start + part.bars * part.bar;
				// Commit close to the boundary so the latest game stage wins.
				// Complete the phrase if only one more bar would remain.
				double bars = Math.Max(1, Math.Ceiling((now + Lead - _start) / part.bar));
				bool finishIntro = _dinery && _cue == Cue.Opening && wanted != Cue.Victory;
				bool finishPhrase = _pitStop ? bars >= part.bars : bars >= part.bars - 1;
				double exit = finishIntro || wanted == _cue || finishPhrase ? end : _start + bars * part.bar;
				if (exit - now <= QueueWindow)
				{
					_change = Math.Max(exit, now + 0.04);
					_queued = wanted;
					_current.SetScheduledEndTime(_change + Tail);
					Schedule(_next, _queued, _change);
					_pending = true;
				}
			}

			// The incoming downbeat stays on the DSP grid. Let only a short,
			// attenuated tail of the outgoing bar overlap it.
			float mix = _pending ? Mathf.SmoothStep(0, 1, (float)((now - _change + 0.09) / (0.09 + Tail))) : 0;
			_current.volume = _gain * (1 - mix);
			_next.volume = _gain * mix;
		}

		public void Destroy(IEcsSystems systems)
		{
			if (_current) UnityEngine.Object.Destroy(_current.gameObject);
			if (_next) UnityEngine.Object.Destroy(_next.gameObject);
		}
	}
}
