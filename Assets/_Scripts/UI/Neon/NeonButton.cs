using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Pill button of the "Diner neon" style. Layout: the button root (Button, no graphic of its own) → <c>Glow</c>
/// (soft MPImage halo, ignores layout) → <c>Body</c> (MPImage pill, 2 px outline, the Button's target graphic) →
/// label. The state colours come from <see cref="Variant"/>; hover and selection (mouse / gamepad focus) light the
/// outline and the halo — focus is never shown by a colour change alone. The pill radius follows the height.
/// Built by <see cref="NeonUi.Button"/> at runtime or converted from an existing button by the editor restyler.
/// </summary>
[RequireComponent(typeof(Button))]
public sealed class NeonButton : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler,
	IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
	public enum Variant
	{
		/// <summary>Solid cyan, white text (Play, Continue).</summary>
		Primary,
		/// <summary>Dark surface + violet outline (regular menu items).</summary>
		Secondary,
		/// <summary>Pink outline + pink glow (the highlighted mode, Survival).</summary>
		Accent,
		/// <summary>Transparent + pink outline, pink text (leave: main menu, exit).</summary>
		Danger,
		/// <summary>Transparent + violet outline, muted text (Quit, Back).</summary>
		Ghost,
	}

	private struct Style
	{
		public Color Fill, FillFocus, Stroke, StrokeFocus, Text, TextFocus, Glow;
		public float GlowIdle, GlowFocus;
	}

	public const float StrokeWidth = 2f;
	public const float GlowSpread = 18f;

	[SerializeField] private Variant _variant = Variant.Secondary;
	[SerializeField] private MPImage _body;
	[SerializeField] private MPImage _glow;
	[SerializeField] private UniText _label;
	[SerializeField, Tooltip("Corner radius = half the height (pill). Off: keep the body's radius.")]
	private bool _pill = true;

	private Button _button;
	private bool _hover, _selected, _pressed;
	private float _lastHeight = -1f;
	private bool _lastInteractable = true;
	private bool _lastNavigating;

	public Variant Kind => _variant;
	public Button Button => _button != null ? _button : _button = GetComponent<Button>();
	public UniText Label => _label;

	public void Setup(Variant variant, MPImage body, MPImage glow, UniText label, bool pill = true)
	{
		_variant = variant;
		_body = body;
		_glow = glow;
		_label = label;
		_pill = pill;
		var button = Button;
		button.transition = Selectable.Transition.None;
		if (body != null)
			button.targetGraphic = body;
		_lastHeight = -1f;
		Apply();
	}

	public void SetVariant(Variant variant)
	{
		_variant = variant;
		Apply();
	}

	private void OnEnable()
	{
		ButtonAudio.Attach(Button);
		_hover = _pressed = false;
		_selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
		_lastNavigating = InputMode.Navigating;
		_lastHeight = -1f;
		Apply();
	}

	private void Update()
	{
		// Interactable has no change event; poll it (cheap) so a disabled button dims.
		bool interactable = Button.IsInteractable();
		bool navigating = InputMode.Navigating;
		if (interactable != _lastInteractable || navigating != _lastNavigating)
		{
			_lastInteractable = interactable;
			_lastNavigating = navigating;
			Apply();
		}
	}

	private void OnRectTransformDimensionsChange()
	{
		if (isActiveAndEnabled)
			UpdateShape();
	}

	public void OnSelect(BaseEventData eventData) { _selected = true; Apply(); }
	public void OnDeselect(BaseEventData eventData) { _selected = false; _pressed = false; Apply(); }
	public void OnPointerEnter(PointerEventData eventData) { _hover = true; Apply(); }
	public void OnPointerExit(PointerEventData eventData) { _hover = false; _pressed = false; Apply(); }
	public void OnPointerDown(PointerEventData eventData) { _pressed = true; Apply(); }
	public void OnPointerUp(PointerEventData eventData) { _pressed = false; Apply(); }

	private void Apply()
	{
		UpdateShape();
		var style = GetStyle(_variant);
		bool interactable = Button.IsInteractable();
		// Selection is lit only while navigating by keyboard/gamepad: menus pre-select a button for the gamepad
		// (and a mouse click selects too), which must not look "focused" to a mouse user.
		bool focus = interactable && (_hover || (_selected && InputMode.Navigating));
		float dim = interactable ? 1f : 0.45f;

		if (_body != null)
		{
			Color fill = focus ? style.FillFocus : style.Fill;
			if (_pressed && interactable)
				fill = Color.Lerp(fill, NeonPalette.Background, 0.25f);
			fill.a *= dim;
			Color stroke = focus ? style.StrokeFocus : style.Stroke;
			stroke.a *= dim;
			if (fill.a < 0.05f)
			{
				// MPImage multiplies the outline by the fill alpha: a transparent pill is drawn as a stroke-only shape.
				_body.OutlineWidth = 0f;
				_body.StrokeWidth = StrokeWidth;
				_body.color = stroke;
			}
			else
			{
				_body.StrokeWidth = 0f;
				_body.OutlineWidth = StrokeWidth;
				_body.OutlineColor = stroke;
				_body.color = fill;
			}
		}
		if (_glow != null)
		{
			float alpha = interactable ? (focus ? style.GlowFocus : style.GlowIdle) : 0f;
			_glow.color = NeonPalette.WithAlpha(style.Glow, alpha);
			_glow.enabled = alpha > 0.001f;
		}
		if (_label != null)
		{
			Color text = focus ? style.TextFocus : style.Text;
			text.a *= interactable ? 1f : 0.6f;
			_label.color = text;
		}
	}

	private void UpdateShape()
	{
		if (!_pill || _body == null)
			return;
		float height = ((RectTransform)transform).rect.height;
		if (Mathf.Approximately(height, _lastHeight) || height <= 0f)
			return;
		_lastHeight = height;
		NeonUi.SetRadius(_body, height * 0.5f);
		if (_glow != null)
			NeonUi.SetRadius(_glow, height * 0.5f + GlowSpread);
	}

	private static Style GetStyle(Variant variant)
	{
		switch (variant)
		{
			case Variant.Primary:
				return new Style
				{
					Fill = NeonPalette.Cyan, FillFocus = NeonPalette.CyanLight,
					Stroke = NeonPalette.Cyan, StrokeFocus = Color.white,
					Text = Color.white, TextFocus = Color.white,
					Glow = NeonPalette.Cyan, GlowIdle = 0.45f, GlowFocus = 0.85f,
				};
			case Variant.Accent:
				return new Style
				{
					Fill = NeonPalette.PinkDeep, FillFocus = NeonPalette.PinkDeepHover,
					Stroke = NeonPalette.Pink, StrokeFocus = NeonPalette.PinkLight,
					Text = NeonPalette.Text, TextFocus = Color.white,
					Glow = NeonPalette.Pink, GlowIdle = 0f, GlowFocus = 0.7f,
				};
			case Variant.Danger:
				return new Style
				{
					Fill = NeonPalette.WithAlpha(NeonPalette.PinkDeep, 0f), FillFocus = NeonPalette.PinkDeep,
					Stroke = NeonPalette.Pink, StrokeFocus = NeonPalette.PinkLight,
					Text = NeonPalette.PinkLight, TextFocus = NeonPalette.PinkPale,
					Glow = NeonPalette.Pink, GlowIdle = 0f, GlowFocus = 0.55f,
				};
			case Variant.Ghost:
				return new Style
				{
					Fill = NeonPalette.WithAlpha(NeonPalette.Surface, 0f), FillFocus = NeonPalette.Surface,
					Stroke = NeonPalette.Stroke, StrokeFocus = NeonPalette.Cyan,
					Text = NeonPalette.Muted, TextFocus = NeonPalette.Text,
					Glow = NeonPalette.Cyan, GlowIdle = 0f, GlowFocus = 0.4f,
				};
			default:
				return new Style
				{
					Fill = NeonPalette.Surface, FillFocus = NeonPalette.SurfaceHover,
					Stroke = NeonPalette.Stroke, StrokeFocus = NeonPalette.Cyan,
					Text = NeonPalette.Text, TextFocus = Color.white,
					Glow = NeonPalette.Cyan, GlowIdle = 0f, GlowFocus = 0.45f,
				};
		}
	}

	/// <summary>
	/// Last input kind, evaluated once per frame: keyboard/gamepad navigation vs pointer. Starts in navigation
	/// only when a gamepad is connected; mouse movement/clicks switch to pointer, arrows/Tab/WASD/gamepad back.
	/// </summary>
	private static class InputMode
	{
		private static int _frame = -1;
		private static bool _navigating = Gamepad.current != null;

		public static bool Navigating
		{
			get
			{
				if (_frame != Time.frameCount)
				{
					_frame = Time.frameCount;
					Evaluate();
				}
				return _navigating;
			}
		}

		private static void Evaluate()
		{
			var mouse = Mouse.current;
			if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 4f || mouse.leftButton.wasPressedThisFrame))
			{
				_navigating = false;
				return;
			}

			var pad = Gamepad.current;
			if (pad != null && (pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.dpad.ReadValue().sqrMagnitude > 0.25f
				|| pad.buttonSouth.wasPressedThisFrame))
			{
				_navigating = true;
				return;
			}

			var kb = Keyboard.current;
			if (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame
				|| kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame
				|| kb.tabKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame
				|| kb.aKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame))
				_navigating = true;
		}
	}
}
