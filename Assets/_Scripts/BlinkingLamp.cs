using UnityEngine;

/// <summary>
/// A lamp that blinks by swapping its renderer's material between "on" and "off" (e.g. a traffic light in flashing
/// amber mode on Main Street). All lamps with the same period blink in sync (driven by the global time, no state).
/// Set up by the level builders; the object carries a component, so the static merge leaves it alone.
/// </summary>
[RequireComponent(typeof(Renderer))]
public class BlinkingLamp : MonoBehaviour
{
	[SerializeField] private Material _on;
	[SerializeField] private Material _off;
	[SerializeField, Min(0.1f)] private float _period = 1.2f;
	[SerializeField, Range(0.05f, 0.95f)] private float _onShare = 0.5f;

	private Renderer _renderer;
	private bool _lit;

	public void Setup(Material on, Material off, float period, float onShare)
	{
		_on = on;
		_off = off;
		_period = period;
		_onShare = onShare;
	}

	private void Awake()
	{
		_renderer = GetComponent<Renderer>();
		_lit = _renderer.sharedMaterial == _on;
	}

	private void Update()
	{
		bool lit = Mathf.Repeat(Time.time, _period) < _period * _onShare;
		if (lit == _lit)
			return;
		_lit = lit;
		_renderer.sharedMaterial = lit ? _on : _off;
	}
}
