using System;
using System.Collections.Generic;
using LightSide;
using UnityEngine;
using UnityEngine.UI;

// Level-select button in the main menu. Filled from a LevelDefinition,
// on click passes the selected level to the menu's callback.
// Completed levels (LevelProgress) show their icon in colour and a stats column on the right (kills, time,
// last weapon); the rest show a greyscale icon and only the title. Survival levels always show a colour icon and,
// once played, the best run (time, kills, weapon). See Docs/LevelProgressFeature.md.
public class LevelSelectButton : MonoBehaviour
{
	[SerializeField] private Button _button;
	[SerializeField] private Image _icon;
	[SerializeField] private UniText _label;
	[SerializeField, Tooltip("Stats column on the right. Empty = cloned from the label at runtime.")]
	private UniText _stats;
	[SerializeField] private Color _completedTint = Color.white;
	[SerializeField] private Color _lockedTint = new(0.8f, 0.8f, 0.8f, 1f);
	[SerializeField, Tooltip("Width of the stats column, px (the title shrinks by it when stats are shown).")]
	private float _statsWidth = 150f;
	[SerializeField] private float _statsFontSize = 20f;

	// Greyscale copies of the icons, shared by all buttons for the app's lifetime.
	private static readonly Dictionary<Sprite, Sprite> GreyCache = new();

	private LevelDefinition _level;
	private Action<LevelDefinition> _onClick;
	private bool _showProgress = true;
	private bool _survival;
	private Vector2 _labelMin, _labelMax, _labelSize, _labelPos;
	private bool _labelSaved;

	/// <param name="showProgress">Campaign: colour icon + stats only for completed levels.</param>
	/// <param name="survival">Survival: colour icon always, the best run (LevelProgress.GetSurvivalBest) when there is one.</param>
	public void Setup(LevelDefinition level, Action<LevelDefinition> onClick, bool showProgress = true, bool survival = false)
	{
		_level = level;
		_onClick = onClick;
		_showProgress = showProgress;
		_survival = survival;

		if (_label != null)
			_label.Text = level.DisplayName;

		Refresh();

		_button.onClick.RemoveListener(HandleClick);
		_button.onClick.AddListener(HandleClick);
	}

	/// <summary>Re-reads LevelProgress (e.g. after a remote sync) and updates the icon and stats.</summary>
	public void Refresh()
	{
		if (_level == null)
			return;
		bool showProgress = _showProgress || _survival;
		var stats = _survival ? LevelProgress.GetSurvivalBest(_level.Id)
			: _showProgress ? LevelProgress.Get(_level.Id) : null;
		bool completed = _survival || !_showProgress || stats?.Completed == true;

		if (_icon != null)
		{
			_icon.enabled = _level.Icon != null;
			_icon.sprite = completed ? _level.Icon : Grey(_level.Icon);
			_icon.color = completed ? _completedTint : _lockedTint;
		}

		bool showStats = showProgress && stats != null && stats.Completed;
		var statsText = showStats ? EnsureStats() : _stats;
		if (statsText != null)
		{
			statsText.gameObject.SetActive(showStats);
			if (showStats)
				statsText.Text = _survival ? FormatSurvival(stats) : Format(stats);
		}
		LayoutLabel(showStats);
	}

	private static string Format(LevelStats s)
	{
		string weapon = string.IsNullOrEmpty(s.WeaponId) ? "—" : s.WeaponId;
		return $"Убийств: {s.Kills}\nВремя: {LevelProgress.FormatTime(s.TimeSeconds)}\nОружие: {weapon}";
	}

	private static string FormatSurvival(LevelStats s)
	{
		string weapon = string.IsNullOrEmpty(s.WeaponId) ? "—" : s.WeaponId;
		return $"Рекорд: {LevelProgress.FormatTime(s.TimeSeconds)}\nУбийств: {s.Kills}\nОружие: {weapon}";
	}

	// The title keeps its prefab rect without stats; with stats it gives the right _statsWidth px to them.
	private void LayoutLabel(bool withStats)
	{
		if (_label == null)
			return;
		var rt = _label.rectTransform;
		if (!_labelSaved)
		{
			_labelMin = rt.anchorMin;
			_labelMax = rt.anchorMax;
			_labelSize = rt.sizeDelta;
			_labelPos = rt.anchoredPosition;
			_labelSaved = true;
		}
		rt.anchorMin = _labelMin;
		rt.anchorMax = _labelMax;
		rt.sizeDelta = withStats ? new Vector2(Mathf.Max(60f, _labelSize.x - _statsWidth), _labelSize.y) : _labelSize;
		rt.anchoredPosition = withStats ? _labelPos - new Vector2(_statsWidth * 0.5f, 0f) : _labelPos;
	}

	private UniText EnsureStats()
	{
		if (_stats != null || _label == null)
			return _stats;
		var go = Instantiate(_label.gameObject, _label.transform.parent);
		go.name = "Stats";
		_stats = go.GetComponent<UniText>();
		_stats.AutoSize = false;
		_stats.FontSize = _statsFontSize;
		_stats.WordWrap = false;
		_stats.HorizontalAlignment = HorizontalAlignment.Left;
		_stats.VerticalAlignment = VerticalAlignment.Middle;
		// Neon style: muted body text (the title keeps the button's label colour).
		NeonTheme.Apply(_stats, NeonFont.TextRegular);
		_stats.color = NeonPalette.Muted;

		// Right edge of the button, _statsWidth wide, full label height.
		var rt = _stats.rectTransform;
		var button = (RectTransform)transform;
		rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
		rt.pivot = new Vector2(1f, 0.5f);
		rt.sizeDelta = new Vector2(_statsWidth, Mathf.Min(button.rect.height, _label.rectTransform.rect.height));
		rt.anchoredPosition = new Vector2(-16f, 0f);
		return _stats;
	}

	/// <summary>
	/// Greyscale copy of a sprite. Icons are not CPU-readable, so the texture is blitted to a RenderTexture and read
	/// back once; the copy is cached per sprite.
	/// </summary>
	private static Sprite Grey(Sprite source)
	{
		if (source == null)
			return null;
		if (GreyCache.TryGetValue(source, out var cached) && cached != null)
			return cached;

		var texture = source.texture;
		// textureRect can be fractional (e.g. 254.92 px tall): snap it to whole pixels inside the texture, otherwise
		// the copy (int-sized) is smaller than the rect handed to Sprite.Create and it throws.
		var raw = source.textureRect;
		int x = Mathf.Clamp(Mathf.FloorToInt(raw.x), 0, texture.width - 1);
		int y = Mathf.Clamp(Mathf.FloorToInt(raw.y), 0, texture.height - 1);
		int w = Mathf.Clamp(Mathf.RoundToInt(raw.width), 1, texture.width - x);
		int h = Mathf.Clamp(Mathf.RoundToInt(raw.height), 1, texture.height - y);
		var rect = new Rect(x, y, w, h);
		var rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32,
			RenderTextureReadWrite.sRGB);
		var previous = RenderTexture.active;
		Graphics.Blit(texture, rt);
		RenderTexture.active = rt;
		var copy = new Texture2D(w, h, TextureFormat.RGBA32, false)
		{
			name = source.name + "_Grey",
			wrapMode = TextureWrapMode.Clamp,
			filterMode = texture.filterMode,
		};
		copy.ReadPixels(rect, 0, 0, false);
		RenderTexture.active = previous;
		RenderTexture.ReleaseTemporary(rt);

		var pixels = copy.GetPixels32();
		for (int i = 0; i < pixels.Length; i++)
		{
			var p = pixels[i];
			byte l = (byte)Mathf.Clamp(Mathf.RoundToInt(p.r * 0.299f + p.g * 0.587f + p.b * 0.114f), 0, 255);
			pixels[i] = new Color32(l, l, l, p.a);
		}
		copy.SetPixels32(pixels);
		copy.Apply(false, true);

		var pivot = new Vector2(source.pivot.x / raw.width, source.pivot.y / raw.height);
		var grey = Sprite.Create(copy, new Rect(0, 0, w, h), pivot, source.pixelsPerUnit, 0,
			SpriteMeshType.FullRect, source.border);
		grey.name = copy.name;
		GreyCache[source] = grey;
		return grey;
	}

	private void HandleClick() => _onClick?.Invoke(_level);
}
