using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Round on-screen action button (Docs/MobileSticksFeature.md): reload / melee / grenade. Built by
/// <see cref="MobileControls"/> out of MPUIKit shapes. Tracks the pointer that pressed it (multi-touch safe: the thumb
/// on a stick doesn't affect it). <see cref="Pressed"/> fires on touch down (instant actions), <see cref="Held"/> lasts
/// until that touch lifts (hold-to-charge grenade). <see cref="SetAvailable"/> dims it (no grenades, melee cooldown).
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
		float alpha = state == 2 ? 1f : state == 1 ? _idleAlpha : _unavailableAlpha;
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
