using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime top boss bar (driven by ECS.BossSystem): the boss's name over a wide health bar, top centre, under the
/// objective banner. Own Canvas (sortingOrder 445: under the objective banner and the pause menu), never blocks
/// raycasts. Neon style (NeonPalette): violet glass pill, pink fill with a pale damage trail that catches up after a
/// short delay, a white flash on each hit; fades in when the player reaches the boss, shows 0 and fades out when the
/// boss dies. Lives in the scene → recreated on restart. See Docs/BossFeature.md.
/// </summary>
public sealed class BossBar
{
	private const int SortingOrder = 445;
	private const float FadeTime = 0.35f;
	private const float TrailDelay = 0.45f;
	private const float TrailSpeed = 0.6f;   // bar fractions per second
	private const float FlashTime = 0.12f;
	private const float DefeatedHold = 1.2f;
	private const float Width = 760f;
	private const float BarHeight = 18f;

	private GameObject _root;
	private CanvasGroup _group;
	private RectTransform _panel;
	private UniText _name;
	private RectTransform _fill;
	private RectTransform _trail;
	private MPImage _fillImage;

	private string _shownName;
	private float _target = 1f;
	private float _trailValue = 1f;
	private float _trailWait;
	private float _flash;
	private float _alpha;
	private bool _visible;
	private float _defeated = -1f;
	private float _top = float.NaN;

	/// <summary>On screen or fading (keep ticking it).</summary>
	public bool IsShowing => _visible || _alpha > 0f;

	public void EnsureCreated()
	{
		if (_root != null)
			return;

		_root = new GameObject("BossBar");
		var canvas = _root.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = SortingOrder;
		NeonUi.Scaler(_root);
		_group = _root.AddComponent<CanvasGroup>();
		_group.interactable = false;
		_group.blocksRaycasts = false;
		_group.alpha = 0f;

		var panel = NeonUi.Shape("Panel", _root.transform, NeonPalette.Panel, 22f);
		NeonUi.StylePanel(panel, 22f, 0.85f);
		panel.raycastTarget = false;
		_panel = NeonUi.Place(panel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -132f),
			new Vector2(Width, 78f));

		_name = NeonUi.Label("Name", _panel, string.Empty, NeonFont.Display, 22f, NeonPalette.PinkPale);
		NeonUi.Place(_name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f),
			new Vector2(Width - 48f, 30f));

		var back = NeonUi.Shape("Bar", _panel, NeonPalette.Shade, BarHeight * 0.5f, NeonUi.StrokeWidth, NeonPalette.Stroke);
		back.raycastTarget = false;
		var barRect = NeonUi.Place(back.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f),
			new Vector2(Width - 48f, BarHeight));
		NeonUi.GlowBehind(barRect, NeonPalette.Pink, 0.28f, BarHeight * 0.5f, 10f);

		var trail = NeonUi.Shape("Trail", barRect, NeonPalette.PinkLight, BarHeight * 0.5f - 2f);
		trail.raycastTarget = false;
		_trail = trail.rectTransform;
		var fill = NeonUi.Shape("Fill", barRect, NeonPalette.Pink, BarHeight * 0.5f - 2f);
		fill.raycastTarget = false;
		_fillImage = fill;
		_fill = fill.rectTransform;
		Span(_trail, 1f);
		Span(_fill, 1f);
	}

	/// <summary>Top offset of the panel (px at 1080p): under the objective banner when there is one.</summary>
	public void SetTop(float pixels)
	{
		if (_panel == null || Mathf.Approximately(pixels, _top))
			return;
		_top = pixels;
		_panel.anchoredPosition = new Vector2(0f, -pixels);
	}

	/// <summary>Shows the bar for a boss (a new name snaps the bar to its health).</summary>
	public void Show(string displayName, float fraction)
	{
		if (_root == null)
			return;
		fraction = Mathf.Clamp01(fraction);
		_defeated = -1f;
		_visible = true;
		if (displayName != _shownName)
		{
			_shownName = displayName;
			_name.Text = string.IsNullOrEmpty(displayName) ? string.Empty : displayName.ToUpperInvariant();
			_target = _trailValue = fraction;
			_trailWait = 0f;
			Span(_fill, fraction);
			Span(_trail, fraction);
			return;
		}
		SetValue(fraction);
	}

	/// <summary>The shown boss died: the bar drops to zero, holds a moment, then fades out.</summary>
	public void Defeated()
	{
		if (_root == null || !_visible || _defeated >= 0f)
			return;
		SetValue(0f);
		_defeated = 0f;
	}

	public void Hide()
	{
		_visible = false;
		_defeated = -1f;
	}

	/// <summary>Instant hide (fail sequence).</summary>
	public void HideNow()
	{
		Hide();
		_alpha = 0f;
		_shownName = null;
		if (_group != null)
			_group.alpha = 0f;
	}

	/// <summary>Fade / trail / flash animation (unscaled time: the bar also settles while paused).</summary>
	public void Tick(float unscaledDt)
	{
		if (_root == null)
			return;

		if (_defeated >= 0f)
		{
			_defeated += unscaledDt;
			if (_defeated >= DefeatedHold)
			{
				_visible = false;
				_defeated = -1f;
				_shownName = null;
			}
		}

		float targetAlpha = _visible ? 1f : 0f;
		if (!Mathf.Approximately(_alpha, targetAlpha))
		{
			_alpha = Mathf.MoveTowards(_alpha, targetAlpha, unscaledDt / FadeTime);
			_group.alpha = Mathf.SmoothStep(0f, 1f, _alpha);
		}
		if (_alpha <= 0f)
			return;

		if (_trailValue > _target)
		{
			if (_trailWait > 0f)
				_trailWait -= unscaledDt;
			else
			{
				_trailValue = Mathf.MoveTowards(_trailValue, _target, TrailSpeed * unscaledDt);
				Span(_trail, _trailValue);
			}
		}

		if (_flash > 0f)
		{
			_flash = Mathf.Max(0f, _flash - unscaledDt);
			_fillImage.color = Color.Lerp(NeonPalette.Pink, Color.white, _flash / FlashTime);
		}
	}

	private void SetValue(float fraction)
	{
		if (Mathf.Approximately(fraction, _target))
			return;
		if (fraction < _target)
		{
			_trailWait = TrailDelay;
			_flash = FlashTime;
		}
		else
		{
			_trailValue = fraction; // healing: the trail just follows
			Span(_trail, fraction);
		}
		_target = fraction;
		Span(_fill, fraction);
	}

	// The bar's children span [0, fraction] of its width (2 px inset inside the outline).
	private static void Span(RectTransform rect, float fraction)
	{
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
		rect.pivot = new Vector2(0f, 0.5f);
		rect.offsetMin = new Vector2(2f, 2f);
		rect.offsetMax = new Vector2(fraction > 0.001f ? -2f : 2f, -2f);
		if (rect.gameObject.activeSelf != fraction > 0.001f)
			rect.gameObject.SetActive(fraction > 0.001f);
	}
}
