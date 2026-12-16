using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A car left with its hazard lights blinking and, if it has a clip, the engine running (an AudioSource heard only near it). Built by
/// Crowds.EditorTools.CarDressing; the pause menu silences it through ECS.WorldFreezeSystem. Docs/VehiclesFeature.md.
/// </summary>
public sealed class IdlingCar : MonoBehaviour
{
	[SerializeField, Required, Tooltip("The lit lamps and their glow on the road.")] private Renderer _lamps;
	[SerializeField, Tooltip("Optional: the engine.")] private AudioSource _engine;
	[SerializeField, MinValue(0.2f), Tooltip("Seconds from flash to flash.")] private float _period = 0.75f;
	[SerializeField, Range(0f, 1f)] private float _phase;

	private bool _frozen;

	private void Start()
	{
		if (_engine != null)
			_engine.time = _phase * _engine.clip.length * 0.99f; // two cars with one clip don't hum in step
	}

	private void Update()
	{
		if (_frozen)
			return;
		bool lit = Mathf.Repeat(Time.time / _period + _phase, 1f) < 0.5f;
		if (_lamps.enabled != lit)
			_lamps.enabled = lit;
	}

	public void SetFrozen(bool frozen)
	{
		_frozen = frozen;
		if (_engine == null)
			return;
		if (frozen)
			_engine.Pause();
		else
			_engine.UnPause();
	}
}
