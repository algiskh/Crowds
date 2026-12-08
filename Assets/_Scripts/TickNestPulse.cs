using UnityEngine;

/// <summary>
/// Slow breathing of the tick nest's flesh (TickNestBuilder, Docs/TickNestFeature.md): squash/stretch of the target
/// around its base, each nest at its own phase. Visual only; the nest itself is a <see cref="Breakable"/>.
/// </summary>
public sealed class TickNestPulse : MonoBehaviour
{
	[SerializeField, Tooltip("Transform that breathes (the flesh mound, pivot at its base).")]
	private Transform _target;

	[SerializeField, Range(0f, 0.2f)] private float _amplitude = 0.05f;
	[SerializeField, Min(0f)] private float _speed = 1.7f;

	private Vector3 _base;
	private float _phase;

	private void Awake()
	{
		if (_target == null)
			_target = transform;
		_base = _target.localScale;
		_phase = Random.value * Mathf.PI * 2f;
	}

	private void Update()
	{
		// A quick swell then a slower sag, like a heartbeat.
		float t = Time.time * _speed + _phase;
		float s = (Mathf.Sin(t) + 0.35f * Mathf.Sin(2f * t + 0.6f)) * _amplitude;
		_target.localScale = new Vector3(_base.x * (1f + s), _base.y * (1f - 0.8f * s), _base.z * (1f + s));
	}
}
