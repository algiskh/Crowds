using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A cassette recorder left on the way (Docs/HighwayLevelFeature.md ▸ Tape): hisses quietly with a blinking red light; once the
/// player comes close in a quiet stage it says its dialogue, with the murmur of a voice under the text. Driven by MissionSystem.
/// It remembers nobody: a checkpoint respawn reloads the level and the tape is at its beginning again.
/// </summary>
public sealed class TapeRecorder : MonoBehaviour
{
	[SerializeField, Required] private DialogueConfig _dialogue;
	[SerializeField, Tooltip("Silent until this stage: not in the middle of a wave.")] private DifficultyLevel _from = DifficultyLevel.level2;
	[SerializeField, Tooltip("The last stage it can be heard in.")] private DifficultyLevel _to = DifficultyLevel.level3;
	[SerializeField, MinValue(0.5f)] private float _radius = 3f;
	[SerializeField, Required] private AudioSource _source;
	[SerializeField, Required] private AudioClip _hiss, _voice;
	[SerializeField] private AudioClip _click;
	[SerializeField, Range(0f, 1f)] private float _hissVolume = 0.35f, _voiceVolume = 0.7f;
	[SerializeField, Required] private GameObject _lamp;

	private enum Phase { Waiting, Talking, Done }

	private Phase _phase;

	public DialogueConfig Dialogue => _dialogue;

	private void Start() => Play(_hiss, _hissVolume);

	/// <returns>True = the player is here: start the dialogue.</returns>
	public bool TryPlay(Vector3 player, DifficultyLevel stage)
	{
		Vector3 to = player - transform.position;
		to.y = 0f;
		if (_phase != Phase.Waiting || stage < _from || stage > _to || to.sqrMagnitude > _radius * _radius)
			return false;
		_phase = Phase.Talking;
		Click();
		Play(_voice, _voiceVolume);
		return true;
	}

	/// <param name="speaking">The tape has the floor: false while somebody else says a line.</param>
	public void Tick(bool dialogueActive, bool speaking)
	{
		if (_phase == Phase.Waiting)
		{
			SetLamp(Mathf.Repeat(Time.time, 1.4f) < 0.7f);
			return;
		}
		if (_phase != Phase.Talking)
			return;
		SetLamp(true);
		_source.volume = speaking ? _voiceVolume : 0f;
		if (dialogueActive)
			return;
		_phase = Phase.Done;
		_source.Stop();
		_source.volume = _voiceVolume;
		Click();
		SetLamp(false);
	}

	private void Click()
	{
		if (_click != null)
			AudioSource.PlayClipAtPoint(_click, transform.position, 0.8f);
	}

	private void Play(AudioClip clip, float volume)
	{
		_source.clip = clip;
		_source.volume = volume;
		_source.loop = true;
		_source.Play();
	}

	private void SetLamp(bool on)
	{
		if (_lamp.activeSelf != on)
			_lamp.SetActive(on);
	}
}
