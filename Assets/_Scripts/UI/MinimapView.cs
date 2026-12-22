using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime pixel minimap (ECS.MinimapSystem): a square glass panel in the top-left corner, above the health strip, with the baked
/// <see cref="LevelMinimap"/> texture (point-filtered, <see cref="PixelsPerTexel"/> UI px per texel) scrolled so the
/// player stays in the centre, turned in 90° steps so "up" is the camera's forward. On top, as plain one-colour
/// squares on the texel grid: the player (pink 3×3 + a facing pixel), keys (blinking yellow 3×3, pinned to the panel
/// edge when out of view) and closed gates (wall cyan; key gates yellow). Mobs (red) and loot (yellow) are one-texel
/// dots in a small point-filtered texture around the player, redrawn by the system a few times a second. Own
/// pixel-perfect Canvas (sortingOrder 440: under the objective banner), never blocks raycasts; RectTransforms are only
/// written when a value changes. Pushes the scene's top-left HUD column (HudTopLeft) down below the map.
/// See Docs/MinimapFeature.md.
/// </summary>
public sealed class MinimapView
{
	private const int SortingOrder = 440;
	public const float PixelsPerTexel = 3f;
	private const float ViewSize = 192f;     // inner (map) square, UI px
	private const float Frame = 6f;          // glass rim around it
	private static readonly Vector2 Position = new(50f, -50f); // top-left corner, the HUD column goes below it
	private const float HudGap = 12f;
	// Dots texture: the view plus a margin, so dots stay put between redraws while the map scrolls.
	private const int DotsMargin = 8;
	private const float BlinkPeriod = 0.5f;

	private static readonly Color PlayerColor = NeonPalette.Pink;
	private static readonly Color NoseColor = NeonPalette.PinkPale;
	private static readonly Color KeyColor = NeonPalette.Ammo;
	private static readonly Color GateColor = NeonPalette.Cyan;

	public static int HalfViewTexels => Mathf.FloorToInt(ViewSize / PixelsPerTexel * 0.5f);

	private GameObject _root;
	private CanvasGroup _group;
	private RectTransform _rotator, _content;
	private Image _player, _nose;
	private readonly List<Image> _keys = new();
	private readonly List<Image> _gates = new();
	private Texture2D _dots;
	private RawImage _dotsImage;
	private Color32[] _dotPixels;
	private int _dotsSize;
	private Vector2Int _dotsOrigin = new(int.MinValue, 0);
	private bool _visible = true;
	private bool _blinkOn = true;
	private float _blinkTime;

	// Last written values (UI writes only on change).
	private Vector2Int _playerTexel = new(int.MinValue, 0);
	private Vector2Int _noseDir;
	private int _rotation = -1;

	public bool IsCreated => _root != null;

	public void Create(Texture2D map)
	{
		if (_root != null)
			return;

		_root = new GameObject("Minimap");
		var canvas = _root.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = SortingOrder;
		canvas.pixelPerfect = true;
		var scaler = _root.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0f; // same as the HUD canvas (stays aligned with the health panel)
		_group = _root.AddComponent<CanvasGroup>();
		_group.interactable = false;
		_group.blocksRaycasts = false;

		// Glass panel (NeonUi pill style, small radius so the square map fills it).
		var panelGo = new GameObject("Panel");
		panelGo.transform.SetParent(_root.transform, false);
		var panel = panelGo.AddComponent<MPUIKIT.MPImage>();
		NeonUi.StylePanel(panel, 14f, 0.8f);
		panel.raycastTarget = false;
		var panelRect = panel.rectTransform;
		panelRect.anchorMin = panelRect.anchorMax = new Vector2(0f, 1f);
		panelRect.pivot = new Vector2(0f, 1f);
		panelRect.sizeDelta = Vector2.one * (ViewSize + Frame * 2f);
		panelRect.anchoredPosition = Position;
		SafeAreaInset.Attach(panelRect);

		// Viewport: clips the scrolling map to the inner square.
		var viewport = NewRect("Viewport", panelRect);
		viewport.anchorMin = viewport.anchorMax = viewport.pivot = new Vector2(0.5f, 0.5f);
		viewport.sizeDelta = Vector2.one * ViewSize;
		viewport.gameObject.AddComponent<RectMask2D>();

		_rotator = NewRect("Rotator", viewport);
		_rotator.anchorMin = _rotator.anchorMax = _rotator.pivot = new Vector2(0.5f, 0.5f);
		_rotator.sizeDelta = Vector2.zero;

		// Content: texel (i, j) sits at (i, j) * PixelsPerTexel from its bottom-left corner.
		_content = NewRect("Content", _rotator);
		_content.anchorMin = _content.anchorMax = new Vector2(0.5f, 0.5f);
		_content.pivot = Vector2.zero;
		_content.sizeDelta = new Vector2(map.width, map.height) * PixelsPerTexel;

		var image = _content.gameObject.AddComponent<RawImage>();
		image.texture = map;
		image.raycastTarget = false;

		_dotsSize = HalfViewTexels * 2 + DotsMargin * 2;
		_dotPixels = new Color32[_dotsSize * _dotsSize];
		_dots = new Texture2D(_dotsSize, _dotsSize, TextureFormat.RGBA32, false)
		{
			name = "MinimapDots", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
		};
		_dots.SetPixels32(_dotPixels);
		_dots.Apply(false);
		var dotsRect = NewRect("Dots", _content);
		dotsRect.anchorMin = dotsRect.anchorMax = dotsRect.pivot = Vector2.zero;
		dotsRect.sizeDelta = Vector2.one * (_dotsSize * PixelsPerTexel);
		_dotsImage = dotsRect.gameObject.AddComponent<RawImage>();
		_dotsImage.texture = _dots;
		_dotsImage.raycastTarget = false;

		_player = Square("Player", PlayerColor, 3);
		_nose = Square("Facing", NoseColor, 1);
		_player.transform.SetAsLastSibling();

		var hud = Object.FindFirstObjectByType<HudTopLeft>(FindObjectsInactive.Include);
		if (hud != null)
			hud.PushDown(panelRect.sizeDelta.y + HudGap);
	}

	public void Destroy()
	{
		if (_dots != null)
			Object.Destroy(_dots);
	}

	public void SetVisible(bool visible)
	{
		if (_root == null || _visible == visible)
			return;
		_visible = visible;
		_group.alpha = visible ? 1f : 0f;
	}

	/// <summary>Blink clock for the key markers (unscaled: keeps blinking on pause).</summary>
	public void Tick(float unscaledDt)
	{
		_blinkTime += unscaledDt;
		bool on = Mathf.Repeat(_blinkTime, BlinkPeriod * 2f) < BlinkPeriod;
		if (on == _blinkOn)
			return;
		_blinkOn = on;
		foreach (var key in _keys)
			if (key.gameObject.activeSelf)
				key.color = WithAlpha(KeyColor, on ? 1f : 0.35f);
	}

	/// <param name="rotation">Map turn in 90° steps (0..3, counter-clockwise) that brings the camera forward up.</param>
	/// <param name="noseDir">Facing as one of the 8 grid directions.</param>
	public void SetPlayer(Vector2Int texel, Vector2Int noseDir, int rotation)
	{
		if (rotation != _rotation)
		{
			_rotation = rotation;
			_rotator.localRotation = Quaternion.Euler(0f, 0f, rotation * 90f);
		}
		if (texel != _playerTexel)
		{
			_playerTexel = texel;
			_content.anchoredPosition = -(new Vector2(texel.x, texel.y) + Vector2.one * 0.5f) * PixelsPerTexel;
			Place(_player, texel, 3);
			_noseDir = new Vector2Int(int.MinValue, 0); // re-place the nose with the body
		}
		if (noseDir != _noseDir)
		{
			_noseDir = noseDir;
			Place(_nose, texel + noseDir * 2, 1);
		}
	}

	/// <summary>Key marker <paramref name="index"/>; hidden when <paramref name="visible"/> is false.</summary>
	public void SetKey(int index, bool visible, Vector2Int texel)
	{
		while (_keys.Count <= index)
		{
			var key = Square("Key", KeyColor, 3);
			key.gameObject.SetActive(false);
			_keys.Add(key);
			_player.transform.SetAsLastSibling();
		}
		var marker = _keys[index];
		if (marker.gameObject.activeSelf != visible)
			marker.gameObject.SetActive(visible);
		if (!visible)
			return;
		// Out of view → pinned to the panel edge in its direction (the view is a square in any 90° turn).
		int half = HalfViewTexels - 2;
		var d = texel - _playerTexel;
		var pinned = _playerTexel + new Vector2Int(Mathf.Clamp(d.x, -half, half), Mathf.Clamp(d.y, -half, half));
		Place(marker, pinned, 3);
	}

	/// <summary>Gate marker <paramref name="index"/>: a bar over texels [min, max]; hidden while the gate is open.</summary>
	public void SetGate(int index, bool closed, bool needsKey, Vector2Int min, Vector2Int max)
	{
		while (_gates.Count <= index)
		{
			var gate = Square("Gate", GateColor, 1);
			gate.gameObject.SetActive(false);
			gate.transform.SetAsFirstSibling(); // above the map, under the player/keys
			_gates.Add(gate);
		}
		var marker = _gates[index];
		if (marker.gameObject.activeSelf != closed)
			marker.gameObject.SetActive(closed);
		if (!closed)
			return;
		var color = needsKey ? KeyColor : GateColor;
		if (marker.color != color)
			marker.color = color;
		var rect = marker.rectTransform;
		var pos = new Vector2(min.x, min.y) * PixelsPerTexel;
		var size = new Vector2(max.x - min.x + 1, max.y - min.y + 1) * PixelsPerTexel;
		if (rect.anchoredPosition != pos)
			rect.anchoredPosition = pos;
		if (rect.sizeDelta != size)
			rect.sizeDelta = size;
	}

	/// <summary>Starts a dots redraw around <paramref name="center"/> (the player texel): clears the buffer.</summary>
	public void BeginDots(Vector2Int center)
	{
		System.Array.Clear(_dotPixels, 0, _dotPixels.Length);
		var origin = center - Vector2Int.one * (_dotsSize / 2);
		if (origin != _dotsOrigin)
		{
			_dotsOrigin = origin;
			_dotsImage.rectTransform.anchoredPosition = new Vector2(origin.x, origin.y) * PixelsPerTexel;
		}
	}

	/// <summary>One-texel dot (outside the window = ignored). Later dots win.</summary>
	public void Dot(Vector2Int texel, Color32 color)
	{
		int x = texel.x - _dotsOrigin.x, y = texel.y - _dotsOrigin.y;
		if (x < 0 || y < 0 || x >= _dotsSize || y >= _dotsSize)
			return;
		_dotPixels[y * _dotsSize + x] = color;
	}

	/// <summary>Uploads the redrawn dots (one small texture upload).</summary>
	public void EndDots()
	{
		_dots.SetPixels32(_dotPixels);
		_dots.Apply(false);
	}

	// ------------------------------------------------------------------

	private Image Square(string name, Color color, int texels)
	{
		var rect = NewRect(name, _content);
		rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
		rect.sizeDelta = Vector2.one * (texels * PixelsPerTexel);
		var image = rect.gameObject.AddComponent<Image>();
		image.color = color;
		image.raycastTarget = false;
		return image;
	}

	/// <summary>Centres an odd-sized square marker on <paramref name="texel"/>.</summary>
	private static void Place(Image marker, Vector2Int texel, int texels)
	{
		var pos = new Vector2(texel.x - texels / 2, texel.y - texels / 2) * PixelsPerTexel;
		var rect = marker.rectTransform;
		if (rect.anchoredPosition != pos)
			rect.anchoredPosition = pos;
	}

	private static RectTransform NewRect(string name, Transform parent)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		return (RectTransform)go.transform;
	}

	private static Color WithAlpha(Color c, float a)
	{
		c.a = a;
		return c;
	}
}
