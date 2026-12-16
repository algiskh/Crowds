using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Sound of a snowstorm on a winter level: a constant wind loop, louder with the storm (<see cref="SetStorm"/>), and
/// one-shot gusts called by ECS.IntroSystem. <see cref="MuteScene"/> leaves only the storm to be heard. Clips: ArtSource/make_winter_sounds.py. See Docs/WinterLevelFeature.md.
/// </summary>
public sealed class StormAudio : MonoBehaviour
{
	[SerializeField, BoxGroup("Wind"), Required] private AudioClip _loop;
	[SerializeField, BoxGroup("Wind"), Range(0f, 1f)] private float _calmVolume = 0.45f;
	[SerializeField, BoxGroup("Wind"), Range(0f, 1f)] private float _stormVolume = 0.85f;
	[SerializeField, BoxGroup("Wind"), MinValue(0.1f), Tooltip("Seconds from silence when the level starts.")]
	private float _fadeIn = 3f;

	[SerializeField, BoxGroup("Gusts"), Tooltip("The soldier turns round.")] private AudioClip _turn;
	[SerializeField, BoxGroup("Gusts"), Range(0f, 1f)] private float _turnVolume = 0.9f;
	[SerializeField, BoxGroup("Gusts"), Tooltip("In the fight and when the camera leaves.")] private AudioClip _gust;
	[SerializeField, BoxGroup("Gusts"), Range(0f, 1f)] private float _gustVolume = 0.7f;

	[SerializeField, BoxGroup("Roar"), Tooltip("Something roars far away in the storm; then the soldier looks round.")] private AudioClip _roar;
	[SerializeField, BoxGroup("Roar"), Range(0f, 1f)] private float _roarVolume = 0.9f;

	[SerializeField, BoxGroup("Ending"), Tooltip("The soldiers die: a cry that fades into the storm by itself (baked into the clip) as the camera goes up.")]
	private AudioClip _cry;
	[SerializeField, BoxGroup("Ending"), Range(0f, 1f)] private float _cryVolume = 0.9f;
	[SerializeField, BoxGroup("Ending"), MinValue(0f), Tooltip("Seconds from the player's death to the cry.")] private float _cryDelay = 0.9f;
	[SerializeField, BoxGroup("Ending"), MinValue(0.1f), Tooltip("Seconds until everything but the storm is silent (MuteScene).")]
	private float _muteTime = 2f;

	private AudioSource _wind, _gusts;
	private float _storm, _fade;
	private bool _sceneMuted;

	private void Awake()
	{
		_wind = MakeSource();
		_wind.clip = _loop;
		_wind.loop = true;
		_wind.volume = 0f;
		_gusts = MakeSource();
		if (_loop != null)
			_wind.Play();
	}

	// 2D, above every one-shot: a busy fight must not steal the wind's voice.
	private AudioSource MakeSource()
	{
		var source = gameObject.AddComponent<AudioSource>();
		source.playOnAwake = false;
		source.spatialBlend = 0f;
		source.priority = 8;
		source.ignoreListenerVolume = true; // MuteScene turns the listener down
		return source;
	}

	private void Update()
	{
		_fade = Mathf.MoveTowards(_fade, 1f, Time.unscaledDeltaTime / _fadeIn);
		_wind.volume = _fade * Mathf.Lerp(_calmVolume, _stormVolume, _storm);
		if (_sceneMuted)
			AudioListener.volume = Mathf.MoveTowards(AudioListener.volume, 0f, Time.unscaledDeltaTime / _muteTime);
	}

	// The listener's volume is global: the next scene must be heard.
	private void OnDisable()
	{
		if (_sceneMuted)
			AudioListener.volume = 1f;
		_sceneMuted = false;
	}

	/// <summary>Fades out every sound of the game but the wind and the gusts, until the level is unloaded.</summary>
	public void MuteScene() => _sceneMuted = true;

	/// <summary>Storm strength 0..1.</summary>
	public void SetStorm(float storm) => _storm = Mathf.Clamp01(storm);

	public void PlayTurn() => Play(_turn, _turnVolume);
	public void PlayRoar() => Play(_roar, _roarVolume);
	public void PlayGust() => Play(_gust, _gustVolume);

	public void PlayCry()
	{
		if (_cry == null)
			return;
		var source = MakeSource();
		source.clip = _cry;
		source.volume = _cryVolume;
		source.PlayDelayed(_cryDelay);
	}

	private void Play(AudioClip clip, float volume)
	{
		if (clip != null)
			_gusts.PlayOneShot(clip, volume);
	}
}
