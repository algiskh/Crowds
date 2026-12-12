using System;
using MPUIKIT;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// One floating on-screen stick (Docs/MobileSticksFeature.md). The component sits on a transparent touch zone (a
/// raycast-target MPImage covering part of the screen). A press anywhere in the zone moves the stick base under the
/// finger, a drag pulls the knob up to <see cref="_radius"/>, a release snaps it back to the rest spot and dims it.
/// Multi-touch safe: each stick follows only the pointer that pressed it. Output: <see cref="Value"/> (screen-space,
/// 0..1 after the dead zone) and <see cref="Held"/>, also pushed through <see cref="Changed"/>.
/// Visuals are MPUIKit shapes made by <see cref="MobileControls"/>.
/// </summary>
public sealed class MobileStick : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler,
	IPointerUpHandler
{
	[SerializeField] private RectTransform _base;
	[SerializeField] private RectTransform _knob;
	[SerializeField] private MPImage[] _tinted = Array.Empty<MPImage>();
	[SerializeField, Tooltip("Knob travel, reference pixels (canvas units).")] private float _radius = 110f;
	[SerializeField, Range(0f, 0.9f)] private float _deadZone = 0.15f;
	[SerializeField, Range(0f, 1f)] private float _idleAlpha = 0.45f;
	[SerializeField, Tooltip("Rest spot of the base inside the zone, normalized (0,0 = bottom-left corner).")]
	private Vector2 _restPoint = new(0.3f, 0.35f);
	[SerializeField, Tooltip("Base follows the finger when it is dragged past the radius (keeps the stick under the thumb).")]
	private bool _followFinger = true;

	private RectTransform _zone;
	private int _pointerId = int.MinValue;
	private float[] _baseAlphas;

	public Vector2 Value { get; private set; }
	/// <summary>Only a button: the knob stays in the middle and the value is zero (the aim stick under locked auto-aim).</summary>
	public bool ButtonOnly
	{
		get => _buttonOnly;
		set
		{
			if (_buttonOnly == value)
				return;
			_buttonOnly = value;
			if (_knob != null)
				_knob.anchoredPosition = Vector2.zero;
			if (Value != Vector2.zero)
				Publish(Vector2.zero);
		}
	}
	private bool _buttonOnly;

	public bool Held => _pointerId != int.MinValue;

	/// <summary>(value, held) after every change.</summary>
	public event Action<Vector2, bool> Changed;

	public void Setup(RectTransform stickBase, RectTransform knob, MPImage[] tinted, float radius, float deadZone,
		float idleAlpha, Vector2 restPoint)
	{
		_base = stickBase;
		_knob = knob;
		_tinted = tinted ?? Array.Empty<MPImage>();
		_radius = radius;
		_deadZone = deadZone;
		_idleAlpha = idleAlpha;
		_restPoint = restPoint;
		Init();
	}

	private void Awake() => Init();

	private void Init()
	{
		_zone = (RectTransform)transform;
		_baseAlphas = new float[_tinted.Length];
		for (int i = 0; i < _tinted.Length; i++)
			_baseAlphas[i] = _tinted[i] != null ? _tinted[i].color.a : 1f;
		ApplyIdle(true);
	}

	private void OnDisable() => Release();

	// The zone's size is known only after layout and changes with the resolution: park the idle base every frame.
	private void LateUpdate()
	{
		if (!Held && _base != null)
			_base.anchoredPosition = RestPosition;
	}

	private Vector2 RestPosition => ClampInsideZone(Rect.NormalizedToPoint(_zone.rect, _restPoint));

	// No drag threshold: the knob must react to the first pixel of thumb movement.
	public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

	public void OnPointerDown(PointerEventData eventData)
	{
		if (Held || _base == null)
			return;
		_pointerId = eventData.pointerId;
		if (ToZone(eventData, out var local))
			_base.anchoredPosition = ClampInsideZone(local);
		_knob.anchoredPosition = Vector2.zero;
		ApplyIdle(false);
		Publish(Vector2.zero);
	}

	public void OnDrag(PointerEventData eventData)
	{
		if (_buttonOnly || eventData.pointerId != _pointerId || !ToZone(eventData, out var local))
			return;
		Vector2 offset = local - _base.anchoredPosition;
		float distance = offset.magnitude;
		if (distance > _radius)
		{
			if (_followFinger)
				_base.anchoredPosition = ClampInsideZone(local - offset / distance * _radius);
			offset = Vector2.ClampMagnitude(local - _base.anchoredPosition, _radius);
			distance = offset.magnitude;
		}
		_knob.anchoredPosition = offset;

		float amount = _radius > 0f ? distance / _radius : 0f;
		Vector2 value = amount <= _deadZone || distance < 0.001f
			? Vector2.zero
			: offset / distance * Mathf.InverseLerp(_deadZone, 1f, amount);
		Publish(value);
	}

	public void OnPointerUp(PointerEventData eventData)
	{
		if (eventData.pointerId == _pointerId)
			Release();
	}

	/// <summary>Drop the touch (also on hide), back to rest.</summary>
	public void Release()
	{
		bool wasHeld = Held;
		_pointerId = int.MinValue;
		if (_base != null && _zone != null)
			_base.anchoredPosition = RestPosition;
		if (_knob != null)
			_knob.anchoredPosition = Vector2.zero;
		ApplyIdle(true);
		if (wasHeld || Value != Vector2.zero)
			Publish(Vector2.zero);
	}

	private void Publish(Vector2 value)
	{
		Value = value;
		Changed?.Invoke(value, Held);
	}

	private bool ToZone(PointerEventData eventData, out Vector2 local) =>
		RectTransformUtility.ScreenPointToLocalPointInRectangle(_zone, eventData.position, eventData.pressEventCamera,
			out local);

	// Base positions are anchored at the zone's centre (anchor 0.5,0.5); keep the whole base inside the zone.
	private Vector2 ClampInsideZone(Vector2 local)
	{
		var rect = _zone.rect;
		float half = _base.rect.width * 0.5f;
		local.x = Mathf.Clamp(local.x, rect.xMin + half, rect.xMax - half);
		local.y = Mathf.Clamp(local.y, rect.yMin + half, rect.yMax - half);
		return local;
	}

	private void ApplyIdle(bool idle)
	{
		for (int i = 0; i < _tinted.Length; i++)
		{
			var image = _tinted[i];
			if (image == null)
				continue;
			var color = image.color;
			color.a = _baseAlphas[i] * (idle ? _idleAlpha : 1f);
			image.color = color;
		}
	}
}
