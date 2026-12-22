using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime overlay with the touch controls (Docs/MobileSticksFeature.md), drawn with MPUIKit shapes in the
/// "Diner neon" palette: left stick = move (cyan), right stick = aim + fire (pink), and round action buttons around
/// the aim stick — melee (pink), grenade (amber, hold to charge, with the count), reload (cyan). Each stick is a
/// <see cref="MobileStick"/> on an invisible touch zone covering its half of the lower screen; the base jumps under the
/// thumb. Buttons (<see cref="MobileButton"/>) are later siblings of the zones, so a touch on a button never grabs
/// the stick.
/// Own Canvas (sortingOrder 420: above the damage vignette, below the objective banner, crosshair, pause menu and
/// fail veil). Lives in the gameplay scene, so a restart recreates it. Created and shown/hidden by
/// ECS.MobileControlsSystem; values go to <see cref="MobileInput"/>.
/// </summary>
public sealed class MobileControls
{
	private const int SortingOrder = 420;

	private GameObject _root;
	private MobileStick _move;
	private MobileStick _aim;
	private MobileButton _melee;
	private MobileButton _grenade;
	private MobileButton _reload;
	private MobileButton _pause;

	// Pause button (top-right corner): opens the pause menu — the only way to it on a phone besides the system Back.
	private const float PauseButtonSize = 84f;
	private static readonly Vector2 PauseButtonOffset = new(-72f, -72f);
	private UniText _grenadeCount;
	private Image _grenadeIcon;
	private Sprite _defaultGrenadeIcon;
	private int _shownGrenades = -1;
	private bool _shownFull;

	public static MobileControls Create(MobileControlsSettings settings)
	{
		var controls = new MobileControls();
		controls.Build(settings);
		return controls;
	}

	public bool Visible => _root != null && _root.activeSelf;

	public void SetVisible(bool visible)
	{
		if (_root == null || _root.activeSelf == visible)
			return;
		_root.SetActive(visible); // hiding releases both sticks (MobileStick.OnDisable)
		if (!visible)
			MobileInput.Reset();
	}

	/// <summary>Another icon on the grenade button (shrapnel perk); null = the normal one.</summary>
	/// <summary>Empty hands (world.IsUnarmed): the moving stick alone.</summary>
	public void SetArmed(bool armed)
	{
		if (_aim.gameObject.activeSelf == armed)
			return;
		_aim.gameObject.SetActive(armed);
		foreach (var button in new[] { _melee, _grenade, _reload })
			if (button != null)
				button.transform.parent.gameObject.SetActive(armed);
	}

	public void SetGrenadeIcon(Sprite sprite)
	{
		if (_grenadeIcon == null)
			return;
		var target = sprite != null ? sprite : _defaultGrenadeIcon;
		if (_grenadeIcon.sprite != target)
			_grenadeIcon.sprite = target;
	}

	/// <summary>Grenade count under the grenade button; zero dims it, at the limit (<paramref name="full"/>) it is amber with МАКС.</summary>
	public void SetGrenades(int count, bool full)
	{
		full &= count > 0;
		if (count == _shownGrenades && full == _shownFull)
			return;
		_shownGrenades = count;
		_shownFull = full;
		if (_grenadeCount != null)
		{
			_grenadeCount.Text = full ? $"×{count} МАКС" : $"×{count}";
			// The alpha belongs to MobileButton.
			_grenadeCount.color = NeonPalette.WithAlpha(full ? NeonPalette.Ammo : NeonPalette.Text, _grenadeCount.color.a);
		}
		_grenade?.SetAvailable(count > 0);
	}

	/// <summary>Locked auto-aim: the right stick is a plain fire button.</summary>
	public void SetAimLocked(bool locked) => _aim.ButtonOnly = locked;

	/// <summary>Melee on cooldown → dimmed.</summary>
	public void SetMeleeReady(bool ready) => _melee?.SetAvailable(ready);

	/// <summary>The magazine is running low and there are spare rounds → the reload button pulses.</summary>
	public void SetReloadHint(bool hint) => _reload?.SetHighlighted(hint);

	private void Build(MobileControlsSettings settings)
	{
		_root = new GameObject("MobileControls");
		var canvas = _root.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = SortingOrder;
		var scaler = _root.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;
		_root.AddComponent<GraphicRaycaster>(); // the touch zones need it

		_move = BuildStick("MoveStick", settings, left: true, NeonPalette.Cyan, NeonPalette.CyanLight);
		_aim = BuildStick("AimStick", settings, left: false, NeonPalette.Pink, NeonPalette.PinkLight);

		_melee = BuildButton("MeleeButton", settings, settings.MeleeButtonOffset, settings.MeleeButtonSize,
			NeonPalette.Pink, NeonPalette.PinkLight, settings.MeleeIcon, "УДАР", withCount: false, out _);
		_grenade = BuildButton("GrenadeButton", settings, settings.GrenadeButtonOffset, settings.ButtonSize,
			NeonPalette.Ammo, NeonPalette.Ammo, settings.GrenadeIcon, "ГРАНАТА", withCount: true, out _grenadeCount);
		var grenadeIcon = _grenade.transform.parent.Find("Visual/Icon"); // absent without an icon in the settings
		if (grenadeIcon != null)
		{
			_grenadeIcon = grenadeIcon.GetComponent<Image>();
			_defaultGrenadeIcon = _grenadeIcon.sprite;
		}
		_reload = BuildButton("ReloadButton", settings, settings.ReloadButtonOffset, settings.ButtonSize,
			NeonPalette.Cyan, NeonPalette.CyanLight, settings.ReloadIcon, "ПЕРЕЗАР.", withCount: false, out _);
		_reload.SetupHighlight(_reload.transform.parent.Find("Visual/Disc").GetComponent<Graphic>(), NeonPalette.Cyan);

		_pause = BuildButton("PauseButton", settings, Vector2.zero, PauseButtonSize,
			NeonPalette.StrokeLight, NeonPalette.Text, null, "II", withCount: false, out _);
		var pauseRoot = (RectTransform)_pause.transform.parent;
		pauseRoot.anchorMin = pauseRoot.anchorMax = new Vector2(1f, 1f);
		pauseRoot.anchoredPosition = PauseButtonOffset;
		var pauseCaption = pauseRoot.GetComponentInChildren<UniText>(true);
		if (pauseCaption != null)
			pauseCaption.FontSize = 30f;
		_pause.Pressed += MobileInput.PressPause;

		_melee.Pressed += MobileInput.PressMelee;
		_reload.Pressed += MobileInput.PressReload;
		_grenade.HeldChanged += held => MobileInput.ThrowHeld = held;

		_move.Changed += (value, _) => MobileInput.Move = value;
		_aim.Changed += (value, held) =>
		{
			MobileInput.Aim = value;
			MobileInput.AimHeld = held;
		};
	}

	private MobileStick BuildStick(string name, MobileControlsSettings settings, bool left, Color color, Color light)
	{
		// Touch zone: a transparent raycast target over the lower part of one screen side.
		var zone = NeonUi.Shape(name, _root.transform, new Color(0f, 0f, 0f, 0f), 0f);
		zone.raycastTarget = true;
		var zoneRect = zone.rectTransform;
		zoneRect.anchorMin = left ? Vector2.zero : new Vector2(1f - settings.ZoneWidth, 0f);
		zoneRect.anchorMax = left ? new Vector2(settings.ZoneWidth, settings.ZoneHeight) : new Vector2(1f, settings.ZoneHeight);
		zoneRect.pivot = new Vector2(0.5f, 0.5f);
		zoneRect.offsetMin = zoneRect.offsetMax = Vector2.zero;

		float baseSize = settings.BaseSize;
		float knobSize = settings.KnobSize;

		// Base: soft halo, dark glass disc, neon ring, a faint inner ring marking the dead zone.
		var stickBase = new GameObject("Base", typeof(RectTransform)).GetComponent<RectTransform>();
		stickBase.SetParent(zoneRect, false);
		Center(stickBase, baseSize);

		var halo = Circle("Halo", stickBase, NeonPalette.WithAlpha(color, 0.22f), baseSize + 56f);
		halo.FalloffDistance = 44f;
		var disc = Circle("Disc", stickBase, NeonPalette.WithAlpha(NeonPalette.Background, 0.45f), baseSize);
		var ring = Circle("Ring", stickBase, NeonPalette.WithAlpha(color, 0.9f), baseSize);
		ring.StrokeWidth = 4f;
		var inner = Circle("DeadZone", stickBase, NeonPalette.WithAlpha(light, 0.35f), Mathf.Max(knobSize + 24f, baseSize * 0.55f));
		inner.StrokeWidth = 2f;

		// Knob: glow + filled disc with a light rim.
		var knob = new GameObject("Knob", typeof(RectTransform)).GetComponent<RectTransform>();
		knob.SetParent(stickBase, false);
		Center(knob, knobSize);
		var knobGlow = Circle("Glow", knob, NeonPalette.WithAlpha(color, 0.55f), knobSize + 40f);
		knobGlow.FalloffDistance = 30f;
		var knobFill = Circle("Fill", knob, NeonPalette.WithAlpha(color, 0.85f), knobSize);
		knobFill.OutlineWidth = 3f;
		knobFill.OutlineColor = NeonPalette.WithAlpha(light, 1f);
		// Aim stick: a small crosshair dot in the knob so the two sticks read differently at a glance.
		MPImage mark = null;
		if (!left)
		{
			mark = Circle("Mark", knob, NeonPalette.WithAlpha(NeonPalette.PinkPale, 0.95f), knobSize * 0.42f);
			mark.StrokeWidth = 3f;
		}

		var stick = zone.gameObject.AddComponent<MobileStick>();
		var tinted = mark != null
			? new[] { halo, disc, ring, inner, knobGlow, knobFill, mark }
			: new[] { halo, disc, ring, inner, knobGlow, knobFill };
		var rest = left ? settings.RestPoint : new Vector2(1f - settings.RestPoint.x, settings.RestPoint.y);
		stick.Setup(stickBase, knob, tinted, settings.Radius, settings.DeadZone, settings.IdleAlpha, rest);
		return stick;
	}

	// Round button anchored to the bottom-right corner: halo, dark disc, neon ring and a tinted icon (a text caption
	// when no icon is set); the grenade button also shows the count under its icon.
	private MobileButton BuildButton(string name, MobileControlsSettings settings, Vector2 offset, float size,
		Color color, Color light, Sprite icon, string caption, bool withCount, out UniText count)
	{
		var root = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
		root.SetParent(_root.transform, false);
		root.anchorMin = root.anchorMax = new Vector2(1f, 0f);
		root.pivot = new Vector2(0.5f, 0.5f);
		root.anchoredPosition = offset;
		root.sizeDelta = new Vector2(size, size);
		SafeAreaInset.Attach(root); // the touch zones of the sticks stay as wide as the screen

		// The hit area: an invisible disc a bit larger than the visual (thumbs are imprecise).
		var hit = Circle("Hit", root, new Color(0f, 0f, 0f, 0f), size + 16f);
		hit.raycastTarget = true;

		var visual = new GameObject("Visual", typeof(RectTransform)).GetComponent<RectTransform>();
		visual.SetParent(root, false);
		Center(visual, size);
		var halo = Circle("Halo", visual, NeonPalette.WithAlpha(color, 0.25f), size + 40f);
		halo.FalloffDistance = 30f;
		var disc = Circle("Disc", visual, NeonPalette.WithAlpha(NeonPalette.Background, 0.6f), size);
		var ring = Circle("Ring", visual, NeonPalette.WithAlpha(color, 0.95f), size);
		ring.StrokeWidth = 4f;

		// With a count, the icon/caption moves up and the count takes the lower part of the disc.
		float contentShift = withCount ? size * 0.1f : 0f;
		Graphic content;
		if (icon != null)
		{
			var iconGo = new GameObject("Icon", typeof(RectTransform));
			iconGo.transform.SetParent(visual, false);
			var image = iconGo.AddComponent<Image>();
			image.sprite = icon;
			image.preserveAspect = true;
			image.raycastTarget = false;
			image.color = light;
			float iconSize = size * settings.IconScale * (withCount ? 0.85f : 1f);
			Center(image.rectTransform, iconSize);
			image.rectTransform.anchoredPosition = new Vector2(0f, contentShift);
			content = image;
		}
		else
		{
			var label = NeonUi.Label("Caption", visual, caption, NeonFont.TextStrong, Mathf.Round(size * 0.13f), light);
			label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
			label.rectTransform.sizeDelta = new Vector2(size - 12f, size * 0.3f);
			label.rectTransform.anchoredPosition = new Vector2(0f, contentShift);
			content = label;
		}

		count = null;
		if (withCount)
		{
			count = NeonUi.Label("Count", visual, "×0", NeonFont.Numbers, Mathf.Round(size * 0.15f), NeonPalette.Text);
			count.rectTransform.anchorMin = count.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
			count.rectTransform.sizeDelta = new Vector2(size - 12f, size * 0.26f);
			count.rectTransform.anchoredPosition = new Vector2(0f, -size * 0.27f);
		}

		var button = hit.gameObject.AddComponent<MobileButton>();
		var tinted = count != null
			? new Graphic[] { halo, disc, ring, content, count }
			: new Graphic[] { halo, disc, ring, content };
		button.Setup(visual, tinted, settings.ButtonIdleAlpha);
		return button;
	}

	private static MPImage Circle(string name, RectTransform parent, Color color, float size)
	{
		var image = NeonUi.Shape(name, parent, color, size * 0.5f);
		image.raycastTarget = false;
		Center(image.rectTransform, size);
		return image;
	}

	private static void Center(RectTransform rect, float size)
	{
		rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.anchoredPosition = Vector2.zero;
		rect.sizeDelta = new Vector2(size, size);
	}
}
