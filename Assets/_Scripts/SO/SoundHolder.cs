using System;
using UnityEngine;

[Serializable]
public class AudioWrapper
{
	public string Id;
	public AudioClip Clip;
}

/// <summary>
/// Same-frame sound clustering (<c>ECS.SfxPlayer</c>): same-id requests close to each other in one frame
/// (a grenade into a crowd) play as ONE voice at their centre, louder (log of the count) and wider
/// instead of N stacked copies. See Docs/SfxClusteringFeature.md.
/// </summary>
[Serializable]
public class SfxClusterSettings
{
	[Tooltip("Same-id requests within this distance (m) of a cluster's first request merge into it.")]
	[Min(0f)] public float ClusterRadius = 5f;

	[Tooltip("A cluster arriving this soon (s) after a played one of the same id nearby joins that voice (raises its count) instead of starting a new one. Catches deaths spread over 2-3 frames.")]
	[Min(0f)] public float RetriggerWindow = 0.06f;

	[Tooltip("Volume gain per doubling of the count: scale = 1 + gain * log2(N). 0.35 → 10 hits ≈ x2.2.")]
	[Min(0f)] public float VolumeGainPerDoubling = 0.35f;

	[Tooltip("Upper cap of the volume scale (also the PlayOneShot headroom).")]
	[Min(1f)] public float MaxVolumeScale = 2.2f;

	[Tooltip("Count at which the 'mass' character (pitch drop, spread) is fully applied.")]
	[Min(2)] public int MassCount = 8;

	[Tooltip("Pitch multiplier at MassCount: a lower pitch reads as heavier / bigger.")]
	[Range(0.5f, 1f)] public float MassPitch = 0.92f;

	[Tooltip("3D spread (degrees) at MassCount: the source sounds like an area, not a point.")]
	[Range(0f, 360f)] public float MassSpread = 120f;

	[Tooltip("Random pitch jitter ±, so repeated single hits don't sound identical.")]
	[Range(0f, 0.2f)] public float PitchJitter = 0.03f;

	[Tooltip("Pooled voices (AudioSources). When all are busy the oldest is stolen.")]
	[Min(1)] public int MaxVoices = 16;
}

/// <summary>One surface's footstep clips (Docs/FootstepsFeature.md). Filled by FootstepSoundSetup.</summary>
[Serializable]
public class FootstepSurfaceSet
{
	public FootstepSurface Surface;
	public AudioClip[] Clips;
	[Range(0f, 2f)] public float Volume = 1f;
	[Range(0.5f, 1.5f)] public float Pitch = 1f;
}

/// <summary>Player footsteps: distance-driven steps, surface from zones / baked FootstepSurfaceMap (FootstepSystem).</summary>
[Serializable]
public class FootstepSettings
{
	public bool Enabled = true;
	public FootstepSurfaceSet[] Surfaces = Array.Empty<FootstepSurfaceSet>();
	[Tooltip("Surface where no zone / map says otherwise.")]
	public FootstepSurface DefaultSurface = FootstepSurface.Concrete;

	[Header("Cadence")]
	[Tooltip("Metres per step at full run speed (PlayerConfig speed). Slower movement = shorter steps.")]
	[Min(0.2f)] public float StrideAtRun = 1.45f;
	[Min(0.2f)] public float StrideAtWalk = 0.8f;
	[Tooltip("Below this speed (m/s) no steps (sliding on ice, shuffling in place).")]
	[Min(0f)] public float MinSpeed = 0.6f;
	[Range(0f, 0.3f), Tooltip("Random ± stride change per step: no metronome.")]
	public float StrideJitter = 0.07f;

	[Header("Variation")]
	[Range(0f, 1f)] public float Volume = 0.3f;
	[Range(0f, 0.3f)] public float VolumeJitter = 0.12f;
	[Range(0f, 0.3f)] public float PitchJitter = 0.07f;
	[Range(0f, 0.5f), Tooltip("Left / right foot stereo offset.")]
	public float FootPan = 0.12f;
	[Range(0f, 1f), Tooltip("Volume at the walk speed relative to the run.")]
	public float WalkVolume = 0.65f;
}

/// <summary>
/// Running zombies around the player (CrowdRunAudioSystem): no per-mob sounds, two loops crossfaded by a
/// proximity-weighted count of humanoid mobs — a lone runner for a few, a stampede for a crowd.
/// </summary>
[Serializable]
public class CrowdRunSettings
{
	public bool Enabled = true;
	public AudioClip RunnerLoop;
	public AudioClip CrowdLoop;
	[Tooltip("Mobs within this distance (m) count fully.")]
	[Min(0f)] public float NearRadius = 5f;
	[Tooltip("Mobs further than this (m) don't count. Between Near and Far the weight fades out.")]
	[Min(1f)] public float FarRadius = 17f;
	[Tooltip("Mob speed (m/s) counted as weight 1 (faster mobs = louder, shamblers quieter).")]
	[Min(0.1f)] public float ReferenceSpeed = 3.5f;
	[Tooltip("Weighted count at which the lone runner is at full volume.")]
	[Min(0.1f)] public float RunnerFull = 1.5f;
	[Tooltip("Weighted count where the stampede starts to fade in / reaches full volume (the runner fades out).")]
	[Min(0f)] public float CrowdFrom = 4f;
	[Min(0.1f)] public float CrowdFull = 14f;
	[Range(0f, 1f)] public float RunnerVolume = 0.35f;
	[Range(0f, 1f)] public float CrowdVolume = 0.5f;
	[Tooltip("Seconds between mob scans (the loops glide toward the scanned target in between).")]
	[Min(0.02f)] public float ScanInterval = 0.15f;
	[Tooltip("Volume glide speed, per second.")]
	[Min(0.1f)] public float Fade = 2.5f;
	[Range(0f, 1f), Tooltip("How far the loops pan toward the side the mobs come from.")]
	public float Pan = 0.55f;

	[Header("Heavy steps (mobs with MobConfig.HeavyStride > 0, e.g. fatmen)")]
	[Tooltip("Heavy mobs within this distance (m) stomp audibly; louder the closer.")]
	[Min(1f)] public float HeavyRadius = 15f;
	[Tooltip("At most this many nearest heavy mobs are heard step by step (the rest are covered by the crowd).")]
	[Range(0, 4)] public int HeavyVoices = 2;
	[Range(0f, 1f)] public float HeavyVolume = 0.75f;
	[Range(0.3f, 1f), Tooltip("Footstep clips (concrete) played this much lower: a heavy thud.")]
	public float HeavyPitch = 0.55f;
	[Range(0f, 1f), Tooltip("How much the stampede loop masks the stomps (volume × (1 − this × crowd)).")]
	public float HeavyCrowdDuck = 0.6f;

	[Header("Snow (the player stands on FootstepSurface.Snow)")]
	[Tooltip("Stampede over snow, instead of CrowdLoop.")]
	public AudioClip SnowCrowdLoop;
	[Tooltip("Single steps of the nearest zombies, instead of RunnerLoop.")]
	public AudioClip[] SnowSteps = Array.Empty<AudioClip>();
	[Tooltip("At most this many nearest zombies are heard step by step (the rest are the stampede loop).")]
	[Range(0, 4)] public int SnowVoices = 3;
	[Tooltip("Metres per step.")]
	[Min(0.3f)] public float SnowStride = 1.3f;
	[Range(0f, 1f)] public float SnowStepVolume = 0.4f;
}

[CreateAssetMenu(fileName = "SoundHolder", menuName = "Scriptable Objects/SoundHolder")]
public class SoundHolder : ScriptableObject
{
	[SerializeField] private AudioWrapper[] _audioWrappers;
	[SerializeField] private SfxClusterSettings _clustering = new();
	[SerializeField] private FootstepSettings _footsteps = new();
	[SerializeField] private CrowdRunSettings _crowdRun = new();

	public SfxClusterSettings Clustering => _clustering;
	public FootstepSettings Footsteps => _footsteps;
	public CrowdRunSettings CrowdRun => _crowdRun;

	/// <summary>For sounds that may not be recorded yet: no warning.</summary>
	public bool TryGetClip(string id, out AudioClip clip)
	{
		clip = null;
		foreach (var wrapper in _audioWrappers)
			if (wrapper.Id == id)
				clip = wrapper.Clip;
		return clip != null;
	}

	public AudioClip GetClip(string id)
	{
		foreach (var wrapper in _audioWrappers)
		{
			if (wrapper.Id == id)
			{
				return wrapper.Clip;
			}
		}
		Debug.LogWarning($"Audio clip with ID '{id}' not found.");
		return null;
	}
}
