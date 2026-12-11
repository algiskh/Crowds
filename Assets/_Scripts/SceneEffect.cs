using UnityEngine;

public class SceneEffect : MonoBehaviour
{
	[SerializeField] private ParticleSystem _particles;
	[SerializeField] private AudioSource _audioSource;
	// Optional pool of interchangeable sounds; one is picked at random on each Show().
	// Direct clip references (no runtime id lookups) keep this allocation-free and cheap.
	[SerializeField] private AudioClip[] _sounds;
	public string Id { get; private set; }

	public void Initialize(string id)
	{
		Id = id;
	}

	/// <param name="playSound">false when the caller routes the sound through ECS.SfxPlayer (see <see cref="TryGetSound"/>).</param>
	public void Show(bool playSound = true)
	{
		gameObject.SetActive(true);
		if (playSound)
			PlaySound();
		if (_particles != null)
		{
			_particles.Play();
		}
	}

	/// <summary>
	/// The one-shot sound this effect would play on Show (a random variant) and the AudioSource whose settings
	/// (volume, 3D rolloff, mixer group) it would use. False when there's none or the source loops — looping
	/// sounds stay on the effect. Works on the prefab asset too (no instance needed).
	/// </summary>
	public bool TryGetSound(out AudioClip clip, out AudioSource template)
	{
		clip = null;
		template = _audioSource;
		if (_audioSource == null || _audioSource.loop)
			return false;

		if (_sounds != null && _sounds.Length > 0)
			clip = _sounds[Random.Range(0, _sounds.Length)];
		else
			clip = _audioSource.clip;
		return clip != null;
	}

	/// <summary>Plays <paramref name="clip"/> on this effect's own AudioSource (a lone sound from ECS.SfxPlayer).</summary>
	public void PlaySound(AudioClip clip)
	{
		if (_audioSource == null || clip == null)
			return;
		if (clip == _audioSource.clip && (_sounds == null || _sounds.Length == 0))
			_audioSource.Play(); // same as Show(): the clip embedded on the AudioSource
		else
			_audioSource.PlayOneShot(clip);
	}

	private void PlaySound()
	{
		if (_audioSource == null)
			return;

		if (_sounds != null && _sounds.Length > 0)
		{
			var clip = _sounds[Random.Range(0, _sounds.Length)];
			if (clip != null)
				_audioSource.PlayOneShot(clip);
		}
		else if (_audioSource.clip != null)
		{
			// Backward compatible: play the clip embedded on the AudioSource.
			_audioSource.Play();
		}
	}

	public void SetParent(Transform parent)
	{
		transform.SetParent(parent);
	}

	public void Hide()
	{
		// World-space particles (e.g. the burning flames that trail a running mob) must not flash at the old spot
		// when the pooled effect is shown again somewhere else.
		if (_particles != null)
			_particles.Clear(true);
		gameObject.SetActive(false);
	}

	/// <summary>
	/// Loading-time warm-up (PoolPrewarmer): shows the effect silently for a couple of rendered frames so its
	/// shaders/pipeline states get compiled under the loading curtain instead of on the first real explosion.
	/// </summary>
	public void BeginWarmUp()
	{
		SetSoundEnabled(false);
		gameObject.SetActive(true);
		if (_particles != null)
			_particles.Play(true);
	}

	/// <summary>Ends <see cref="BeginWarmUp"/>: clears particles, re-enables the audio source (inactive object).</summary>
	public void EndWarmUp()
	{
		if (_particles != null)
			_particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
		gameObject.SetActive(false);
		SetSoundEnabled(true);
	}

	// All the sources, not just _audioSource: nested particle prefabs bring their own, playing on awake.
	private void SetSoundEnabled(bool on)
	{
		foreach (var source in GetComponentsInChildren<AudioSource>(true))
			source.enabled = on;
	}
}
