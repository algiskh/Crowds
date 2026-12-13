using System.Collections.Generic;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Positional one-shot sounds with same-frame clustering (Docs/SfxClusteringFeature.md).
	/// Callers queue requests with <see cref="Play"/> during the frame; <see cref="SfxSystem"/> calls
	/// <see cref="Flush"/> once per frame. Same-key requests within <see cref="SfxClusterSettings.ClusterRadius"/>
	/// collapse into ONE voice at their centre whose volume grows with log2 of the count, with a slightly lower
	/// pitch and a wider 3D spread — a grenade killing 12 zombies is one heavy, broad hit, not 12 stacked clips.
	/// A cluster arriving within <see cref="SfxClusterSettings.RetriggerWindow"/> of a played one (same key, nearby)
	/// joins that voice instead of starting another. Voices are a fixed pool of AudioSources (oldest stolen).
	/// A plain service: created in EntryPoint, injected via ecslite-di.
	/// </summary>
	public sealed class SfxPlayer
	{
		private struct Request
		{
			public string Key;
			public AudioClip Clip;
			public Vector3 Position;
			public AudioSource Template;
			public SceneEffect Owner; // the effect instance that would have played it (single-sound fallback)
			public bool Taken;
		}

		private sealed class Voice
		{
			public AudioSource Source;
			public string Key;
			public Vector3 Position;
			public float StartTime;
			public float EndTime;
			public int Count;
			public float BaseVolume;  // template volume (before the count scale)
			public float BaseSpread;
		}

		private readonly SfxClusterSettings _settings;
		private readonly List<Request> _requests = new(32);
		private readonly Voice[] _voices;
		private bool _paused;
		private float _pausedAt;

		public SfxPlayer(Transform parent, SfxClusterSettings settings)
		{
			_settings = settings ?? new SfxClusterSettings();
			var root = new GameObject("SfxVoices").transform;
			root.SetParent(parent, false);

			_voices = new Voice[Mathf.Max(1, _settings.MaxVoices)];
			for (int i = 0; i < _voices.Length; i++)
			{
				var go = new GameObject("Voice" + i);
				go.transform.SetParent(root, false);
				var source = go.AddComponent<AudioSource>();
				source.playOnAwake = false;
				_voices[i] = new Voice { Source = source, StartTime = float.NegativeInfinity, EndTime = float.NegativeInfinity };
			}
		}

		/// <summary>
		/// Queues a one-shot. <paramref name="key"/> groups interchangeable sounds (effect id / sound id);
		/// <paramref name="template"/> supplies volume, 3D rolloff and mixer group (null = PlayClipAtPoint defaults).
		/// </summary>
		/// <paramref name="owner"/>: the spawned effect instance, if any — a lone sound is played by it exactly as before
		/// clustering (its own AudioSource); without an owner a lone sound goes through AudioSource.PlayClipAtPoint.
		public void Play(string key, AudioClip clip, Vector3 position, AudioSource template = null, SceneEffect owner = null)
		{
			if (clip == null)
				return;
			if (Crowds.Bench.BenchRunner.Active) // the only way to "hear" a device run from the log
				Debug.Log($"[Sfx] {key}: {clip.name} {clip.length:0.0} s");
			_requests.Add(new Request { Key = key ?? clip.name, Clip = clip, Position = position, Template = template, Owner = owner });
		}

		/// <summary>
		/// Freezes / resumes every pooled voice (pause menu, perk cards: the world is frozen but timeScale stays 1, so
		/// a 3.7 s blob squelch would play on). Voice timings shift by the paused time so stealing/joining stay right.
		/// </summary>
		public void SetPaused(bool paused)
		{
			if (paused == _paused)
				return;
			_paused = paused;
			float now = Time.unscaledTime;
			if (paused)
				_pausedAt = now;
			float shift = now - _pausedAt;
			for (int i = 0; i < _voices.Length; i++)
			{
				var v = _voices[i];
				if (paused)
				{
					v.Source.Pause();
					continue;
				}
				v.StartTime += shift;
				v.EndTime += shift;
				v.Source.UnPause();
			}
		}

		public void Flush()
		{
			int count = _requests.Count;
			if (count == 0)
				return;

			float now = Time.unscaledTime;
			float radiusSqr = _settings.ClusterRadius * _settings.ClusterRadius;

			for (int i = 0; i < count; i++)
			{
				var seed = _requests[i];
				if (seed.Taken)
					continue;

				// Greedy cluster around the seed (O(n²) on a handful of requests per frame).
				int n = 1;
				Vector3 sum = seed.Position;
				for (int j = i + 1; j < count; j++)
				{
					var other = _requests[j];
					if (other.Taken || other.Key != seed.Key)
						continue;
					if ((other.Position - seed.Position).sqrMagnitude > radiusSqr)
						continue;
					other.Taken = true;
					_requests[j] = other;
					n++;
					sum += other.Position;
				}
				Vector3 centre = sum / n;

				var recent = FindRecent(seed.Key, centre, now, radiusSqr);
				if (recent != null)
				{
					// Late arrivals (the same explosion's deaths spread over frames): join the playing voice.
					recent.Count += n;
					ApplyCount(recent);
					continue;
				}

				if (n == 1)
				{
					// A lone sound is not a mass hit: play it untouched, the pre-clustering way
					// (no headroom/jitter/voice settings copy), so single kills sound as they always did.
					PlaySingle(seed);
					continue;
				}

				StartVoice(seed, centre, n, now);
			}

			_requests.Clear();
		}

		private void PlaySingle(in Request request)
		{
			if (request.Owner != null && request.Owner.isActiveAndEnabled)
				request.Owner.PlaySound(request.Clip);
			else if (request.Template == null)
				AudioSource.PlayClipAtPoint(request.Clip, request.Position);
			else
				PlayExact(request);
		}

		// Effect dropped by the burst cap (no instance): a pooled voice with the template's exact settings,
		// unit volume scale, no jitter. Not joinable (Key = null) — its volume has no headroom.
		private void PlayExact(in Request request)
		{
			float now = Time.unscaledTime;
			var voice = PickVoice(now);
			var source = voice.Source;
			source.Stop();
			CopySettings(request.Template, source);
			voice.Key = null;
			voice.Position = request.Position;
			voice.StartTime = now;
			voice.Count = 1;
			source.transform.position = request.Position;
			source.PlayOneShot(request.Clip);
			voice.EndTime = now + request.Clip.length / Mathf.Max(0.01f, Mathf.Abs(source.pitch));
		}

		private Voice FindRecent(string key, Vector3 position, float now, float radiusSqr)
		{
			if (_settings.RetriggerWindow <= 0f)
				return null;
			for (int i = 0; i < _voices.Length; i++)
			{
				var v = _voices[i];
				if (v.Key == key && now - v.StartTime <= _settings.RetriggerWindow && now < v.EndTime
					&& (v.Position - position).sqrMagnitude <= radiusSqr)
					return v;
			}
			return null;
		}

		private void StartVoice(in Request request, Vector3 position, int n, float now)
		{
			var voice = PickVoice(now);
			var source = voice.Source;
			source.Stop();
			CopySettings(request.Template, source);

			voice.Key = request.Key;
			voice.Position = position;
			voice.StartTime = now;
			voice.Count = n;
			voice.BaseVolume = source.volume;
			voice.BaseSpread = source.spread;

			float t = MassFactor(n);
			float pitch = source.pitch * Mathf.Lerp(1f, _settings.MassPitch, t);
			if (_settings.PitchJitter > 0f)
				pitch *= 1f + Random.Range(-_settings.PitchJitter, _settings.PitchJitter);
			source.pitch = pitch;
			ApplyCount(voice);

			source.transform.position = position;
			// PlayOneShot with the full headroom; the count scale is applied through source.volume so a voice
			// can be made louder later (late arrivals) without restarting the clip.
			source.PlayOneShot(request.Clip, _settings.MaxVolumeScale);
			voice.EndTime = now + request.Clip.length / Mathf.Max(0.01f, Mathf.Abs(pitch));
		}

		private void ApplyCount(Voice voice)
		{
			float scale = 1f + _settings.VolumeGainPerDoubling * Mathf.Log(voice.Count, 2f);
			scale = Mathf.Min(scale, _settings.MaxVolumeScale);
			voice.Source.volume = voice.BaseVolume * scale / _settings.MaxVolumeScale;
			voice.Source.spread = Mathf.Lerp(voice.BaseSpread, Mathf.Max(voice.BaseSpread, _settings.MassSpread), MassFactor(voice.Count));
		}

		// 0 for a single sound → 1 at MassCount, logarithmic in between.
		private float MassFactor(int n)
		{
			if (n <= 1)
				return 0f;
			return Mathf.Clamp01(Mathf.Log(n) / Mathf.Log(Mathf.Max(2, _settings.MassCount)));
		}

		private Voice PickVoice(float now)
		{
			Voice oldest = _voices[0];
			for (int i = 0; i < _voices.Length; i++)
			{
				var v = _voices[i];
				if (now >= v.EndTime)
					return v;
				if (v.StartTime < oldest.StartTime)
					oldest = v;
			}
			return oldest;
		}

		private static void CopySettings(AudioSource template, AudioSource target)
		{
			if (template == null)
			{
				// AudioSource.PlayClipAtPoint defaults: fully 3D, logarithmic 1..500 m.
				target.outputAudioMixerGroup = null;
				target.volume = 1f;
				target.pitch = 1f;
				target.panStereo = 0f;
				target.spatialBlend = 1f;
				target.spread = 0f;
				target.dopplerLevel = 1f;
				target.rolloffMode = AudioRolloffMode.Logarithmic;
				target.minDistance = 1f;
				target.maxDistance = 500f;
				target.priority = 128;
				target.reverbZoneMix = 1f;
				return;
			}

			target.outputAudioMixerGroup = template.outputAudioMixerGroup;
			target.volume = template.volume;
			target.pitch = template.pitch;
			target.panStereo = template.panStereo;
			target.spatialBlend = template.spatialBlend;
			target.spread = template.spread;
			target.dopplerLevel = template.dopplerLevel;
			target.rolloffMode = template.rolloffMode;
			target.minDistance = template.minDistance;
			target.maxDistance = template.maxDistance;
			target.priority = template.priority;
			target.reverbZoneMix = template.reverbZoneMix;
			target.bypassEffects = template.bypassEffects;
			target.bypassListenerEffects = template.bypassListenerEffects;
			target.bypassReverbZones = template.bypassReverbZones;
			if (template.rolloffMode == AudioRolloffMode.Custom)
				target.SetCustomCurve(AudioSourceCurveType.CustomRolloff, template.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
		}
	}
}
