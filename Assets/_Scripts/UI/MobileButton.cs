using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Round on-screen action button (Docs/MobileSticksFeature.md): reload / melee / grenade. Built by
/// <see cref="MobileControls"/> out of MPUIKit shapes. Tracks the pointer that pressed it (multi-touch safe: the thumb
/// on a stick doesn't affect it). <see cref="Pressed"/> fires on touch down (instant actions), <see cref="Held"/> lasts
/// until that touch lifts (hold-to-charge grenade). <see cref="SetAvailable"/> dims it (no grenades, melee cooldown);
/// <see cref="SetHighlighted"/> makes it pulse (a hint to press it: reload).
/// </summary>
public sealed class MobileButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
	[SerializeField] private RectTransform _visual;
	[SerializeField] private Graphic[] _tinted = Array.Empty<Graphic>();
	[SerializeField, Range(0f, 1f)] private float _idleAlpha = 0.6f;
	[SerializeField, Range(0f, 1f)] private float _unavailableAlpha = 0.25f;
	[SerializeField, Range(0.5f, 1f)] private float _pressedScale = 0.9f;

	private int _pointerId = int.MinValue;
	private float[] _alphas = Array.Empty<float>();
	private bool _available = true;
	private int _lastState = -1;

	// Highlight: the dark disc flashes in the button's colour, everything goes to full opacity, the button swells.
	private const float PulsePerSecond = 1.6f;
	private const float PulseScale = 0.12f;
	private const float PulseFill = 0.65f;
	private bool _highlighted;
	private Graphic _fill;
	private Color _fillColor, _highlightColor;

	public bool Held => _pointerId != int.MinValue;

	public event Action Pressed;
	/// <summary>Held state after every change.</summary>
	public event Action<bool> HeldChanged;

	public void Setup(RectTransform visual, Graphic[] tinted, float idleAlpha)
	{
		_visual = visual;
		_tinted = tinted ?? Array.Empty<Graphic>();
		_idleAlpha = idleAlpha;
		_alphas = new float[_tinted.Length];
		for (int i = 0; i < _tinted.Length; i++)
			_alphas[i] = _tinted[i] != null ? _tinted[i].color.a : 1f;
		_lastState = -1;
		Apply();
	}

	/// <summary>The graphic that flashes while highlighted and the colour it flashes with.</summary>
	public void SetupHighlight(Graphic fill, Color color)
	{
		_fill = fill;
		_fillColor = fill != null ? fill.color : default;
		for (int i = 0; i < _tinted.Length; i++)
			if (_tinted[i] == fill && fill != null)
				_fillColor.a = _alphas[i]; // Setup already applied the idle alpha to the graphic itself
		_highlightColor = color;
	}

	public void SetHighlighted(bool highlighted)
	{
		if (_highlighted == highlighted)
			return;
		_highlighted = highlighted;
		if (!highlighted && _fill != null)
			_fill.color = _fillColor; // Apply puts the state's alpha back
		_lastState = -1;
		Apply();
	}

	private void Update()
	{
		if (!_highlighted || Held)
			return;
		float pulse = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * PulsePerSecond * 2f * Mathf.PI);
		if (_fill != null)
		{
			var color = Color.Lerp(_fillColor, _highlightColor, pulse * PulseFill);
			color.a = Mathf.Lerp(_fillColor.a, 1f, pulse * PulseFill);
			_fill.color = color;
		}
		if (_visual != null)
			_visual.localScale = Vector3.one * (1f + PulseScale * pulse);
	}

	public void SetAvailable(bool available)
	{
		if (_available == available)
			return;
		_available = available;
		Apply();
	}

	private void OnDisable() => Release();

	public void OnPointerDown(PointerEventData eventData)
	{
		if (Held)
			return;
		_pointerId = eventData.pointerId;
		Apply();
		Pressed?.Invoke();
		HeldChanged?.Invoke(true);
	}

	public void OnPointerUp(PointerEventData eventData)
	{
		if (eventData.pointerId == _pointerId)
			Release();
	}

	public void Release()
	{
		if (!Held)
			return;
		_pointerId = int.MinValue;
		Apply();
		HeldChanged?.Invoke(false);
	}

	private void Apply()
	{
		int state = Held ? 2 : _available ? 1 : 0;
		if (state == _lastState)
			return;
		_lastState = state;
		float alpha = state == 2 ? 1f : state == 0 ? _unavailableAlpha : _highlighted ? 1f : _idleAlpha;
		for (int i = 0; i < _tinted.Length; i++)
		{
			var image = _tinted[i];
			if (image == null)
				continue;
			var color = image.color;
			color.a = _alphas[i] * alpha;
			image.color = color;
		}
		if (_visual != null)
			_visual.localScale = Vector3.one * (state == 2 ? _pressedScale : 1f);
	}
}
