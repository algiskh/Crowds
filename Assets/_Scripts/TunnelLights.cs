using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Lamps of the tutorial road tunnel (Docs/TutorialLevelFeature.md ▸ Tunnel). The lamps blink now and then; at the
/// start of <see cref="_blackoutStage"/> (MissionSystem → <see cref="ApplyStage"/>) they flicker and die, and the
/// level light goes down with them (<see cref="NightLighting.SetBrightness"/>), so only the exit stays bright.
/// Works for a checkpoint respawn after the blackout as well: any later stage starts dark.
/// </summary>
public sealed class TunnelLights : MonoBehaviour
{
	[SerializeField] private DifficultyLevel _blackoutStage = DifficultyLevel.level6;
	[SerializeField, Required, Tooltip("All the lamp glasses in one mesh.")] private MeshRenderer _lamps;
	[SerializeField, Required] private Material _offMaterial;
	[SerializeField, Required] private NightLighting _lighting;
	[SerializeField, Range(0f, 1f), Tooltip("Sun and ambient after the blackout, share of the normal light.")]
	private float _darkBrightness = 0.3f;
	[SerializeField, MinValue(0.1f), Tooltip("Flicker before the lamps die, s.")] private float _flickerTime = 1.4f;
	[SerializeField, Tooltip("Seconds between the short blinks before the blackout (min, max).")]
	private Vector2 _blinkEvery = new(6f, 11f);

	[SerializeField, Tooltip("2D, as the lamps die: something screams before the horde comes.")] private AudioClip _blackoutSound;
	[SerializeField, Range(0f, 1f)] private float _blackoutVolume = 0.8f;

	[SerializeField, MinValue(0f), Tooltip("Seconds from the start of the flicker to the sound.")] private float _blackoutSoundDelay = 1.2f;

	private const float BlinkTime = 0.09f;
	private const float BlinkBrightness = 0.7f;

	private Material _onMaterial;
	private float _timer, _nextBlink;
	private bool _dying, _dead, _lit = true;

	private void Awake()
	{
		_onMaterial = _lamps.sharedMaterial;
		_nextBlink = _blinkEvery.x;
	}

	public void ApplyStage(DifficultyLevel stage)
	{
		if (_dying || _dead || stage < _blackoutStage)
			return;
		_dying = true;
		_timer = 0f;
		if (_blackoutSound == null || stage != _blackoutStage)
			return;
		var source = gameObject.AddComponent<AudioSource>();
		source.playOnAwake = false;
		source.spatialBlend = 0f;
		source.priority = 16; // the horde must not steal its voice
		source.clip = _blackoutSound;
		source.volume = _blackoutVolume;
		source.PlayDelayed(_blackoutSoundDelay);
	}

	private void Update()
	{
		if (_dead)
			return;
		_timer += Time.deltaTime;
		if (_dying)
		{
			if (_timer >= _flickerTime)
			{
				_dead = true;
				Show(false, _darkBrightness);
				return;
			}
			// On for a shorter and shorter part of each flicker (3 per second: no strobing).
			float phase = Mathf.Repeat(_timer * 3f, 1f);
			bool lit = phase < 1f - _timer / _flickerTime;
			Show(lit, lit ? 1f : _darkBrightness);
			return;
		}
		if (_timer < _nextBlink)
		{
			Show(true, 1f);
			return;
		}
		Show(false, BlinkBrightness);
		if (_timer >= _nextBlink + BlinkTime)
		{
			_timer = 0f;
			_nextBlink = Random.Range(_blinkEvery.x, _blinkEvery.y);
		}
	}

	private void Show(bool lit, float brightness)
	{
		if (_lit == lit && !_dead)
			return;
		_lit = lit;
		_lamps.sharedMaterial = lit ? _onMaterial : _offMaterial;
		_lighting.SetBrightness(brightness);
	}
}
