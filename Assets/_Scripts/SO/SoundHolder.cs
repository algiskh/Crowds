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

[CreateAssetMenu(fileName = "SoundHolder", menuName = "Scriptable Objects/SoundHolder")]
public class SoundHolder : ScriptableObject
{
	[SerializeField] private AudioWrapper[] _audioWrappers;
	[SerializeField] private SfxClusterSettings _clustering = new();

	public SfxClusterSettings Clustering => _clustering;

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
