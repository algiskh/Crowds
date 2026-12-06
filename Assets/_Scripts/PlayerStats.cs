using LightSide;
using Scene.UI;
using TMPro;
using UnityEngine;

public class PlayerStats : MonoBehaviour
{
	[SerializeField] private ValueBar _healthbar;
	[SerializeField] private ValueBar _shieldbar;
	[SerializeField] private ValueBar _speedbar;
	[Tooltip("Rage (melee strength) bonus bar. Optional: if empty, a copy of the shield bar is created at runtime " +
	         "one step below it (same spacing as speed → shield).")]
	[SerializeField] private ValueBar _strengthbar;
	[SerializeField] private UniText _killsText;
	[Tooltip("Heart icon at the start of the health strip: pink, red while health is at or below LowHealth.")]
	[SerializeField] private UnityEngine.UI.Image _heart;
	[SerializeField, Range(0f, 1f)] private float _lowHealth = 0.3f;
	[SerializeField] private Color _heartColor = new(1f, 0.31f, 0.6f, 1f);      // NeonPalette.Pink
	[SerializeField] private Color _heartLowColor = new(1f, 0.16f, 0.16f, 1f);
	private float _healthMax = 100f;
	private bool? _heartLow;

	private void Awake()
	{
		_healthbar.SetMaxValue(100f).SetVisible(true);
		UpdateHeart(_healthMax);
		// Bonus bars are normalized to 0..1 (remaining-time fraction) and start empty/hidden.
		_shieldbar.SetMaxValue(1f).ApplyValue(0f).SetText(string.Empty);
		_speedbar.SetMaxValue(1f).ApplyValue(0f).SetText(string.Empty);
		if (_strengthbar == null)
			_strengthbar = CreateStrengthBarFallback();
		_strengthbar?.SetMaxValue(1f).ApplyValue(0f).SetText(string.Empty);
	}

	/// <summary>
	/// Placeholder until a dedicated bar is laid out in the scene: clones the shield bar, places it one row
	/// further (the speed → shield offset, unless a LayoutGroup arranges the children) and tints it red-orange.
	/// </summary>
	private ValueBar CreateStrengthBarFallback()
	{
		if (_shieldbar == null)
			return null;

		var bar = Instantiate(_shieldbar, _shieldbar.transform.parent);
		bar.name = "StrengthBar (auto)";
		bar.transform.SetSiblingIndex(_shieldbar.transform.GetSiblingIndex() + 1);

		var parent = _shieldbar.transform.parent;
		bool hasLayout = parent != null && parent.GetComponent<UnityEngine.UI.LayoutGroup>() != null;
		if (!hasLayout && _speedbar != null &&
		    bar.transform is RectTransform rt &&
		    _shieldbar.transform is RectTransform shieldRt &&
		    _speedbar.transform is RectTransform speedRt)
		{
			Vector2 step = shieldRt.anchoredPosition - speedRt.anchoredPosition;
			if (step.sqrMagnitude < 1f)
				step = new Vector2(0f, -shieldRt.rect.height * 1.2f);
			rt.anchoredPosition = shieldRt.anchoredPosition + step;
		}

		var gradient = new Gradient();
		gradient.SetKeys(
			new[] { new GradientColorKey(Color.Lerp(NeonPalette.Ammo, NeonPalette.AmmoDeep, 0.35f), 0f), new GradientColorKey(NeonPalette.Ammo, 1f) },
			new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
		bar.SetGradient(gradient);
		return bar;
	}

	public void SetHealthValue(float value)
	{
		_healthbar.ApplyValue(value);
		UpdateHeart(value);
	}

	/// <summary>Health with its current max (the max grows with the Thick skin perk, Docs/PerkFeature.md).</summary>
	public void SetHealthValue(float value, float max)
	{
		if (max > 0f)
		{
			_healthMax = max;
			_healthbar.SetMaxValue(max);
		}
		_healthbar.ApplyValue(value);
		UpdateHeart(value);
	}

	private void UpdateHeart(float value)
	{
		if (_heart == null)
			return;
		bool low = value <= _healthMax * _lowHealth;
		if (_heartLow == low)
			return;
		_heartLow = low;
		_heart.color = low ? _heartLowColor : _heartColor;
	}

	public void SetKillsText(int count)
	{
		if (_killsText != null)
		{
			_killsText.Text = $"Kills: {count}";
		}
	}

	public void SetBonusValue(BonusType type, float value)
	{
		if (type == BonusType.Speed)
		{
			_speedbar.ApplyValue(value);
		}
		else if (type == BonusType.Shield)
		{
			_shieldbar.ApplyValue(value);
		}
	}

	/// <summary>
	/// Updates the bonus bar: fraction (0..1) — remaining-time fraction (bar fill),
	/// secondsLeft — remaining seconds in the bar's caption (if the bar has a UniText assigned).
	/// </summary>
	public void SetBonus(BonusType type, float fraction, float secondsLeft)
	{
		var bar = GetBonusBar(type);
		if (bar == null)
			return;

		bar.ApplyValue(fraction)
		   .SetText(secondsLeft > 0f ? SecondsText(Mathf.CeilToInt(secondsLeft)) : string.Empty);
	}

	/// <summary>The bonus ended — hide the bar and the caption.</summary>
	public void ClearBonus(BonusType type)
	{
		var bar = GetBonusBar(type);
		bar?.ApplyValue(0f).SetText(string.Empty);
	}

	private ValueBar GetBonusBar(BonusType type)
	{
		if (type == BonusType.Speed) return _speedbar;
		if (type == BonusType.Shield) return _shieldbar;
		if (type == BonusType.Strength) return _strengthbar;
		return null;
	}

	public void SetFragCount(int count)
	{
		_killsText.Text = $"Kills: {count}";
	}

	// Bonus countdown captions: cached per whole second (it used to allocate a string every frame).
	private static readonly string[] SecondsCache = new string[121];

	private static string SecondsText(int seconds)
	{
		if (seconds < 0 || seconds >= SecondsCache.Length)
			return seconds.ToString();
		return SecondsCache[seconds] ??= seconds.ToString();
	}
}
