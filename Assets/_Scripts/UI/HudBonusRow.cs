using UnityEngine;

/// <summary>
/// Row of bonus popups to the right of the health strip (Tools ▸ Crowds ▸ Neon UI ▸ 5. HUD Layout): each child is a
/// bonus popup (a ValueBar that switches its own GameObject off when the bonus ends), a HorizontalLayoutGroup lines up
/// the active ones. The row sits under the difficulty timer pill and rises to the health strip's line while the
/// timer is hidden (stages without a timer). A popup that appears pops in with a short scale.
/// Writes RectTransforms only while something changes. See Docs/BonusFeature.md.
/// </summary>
public sealed class HudBonusRow : MonoBehaviour
{
	[SerializeField] private DifficultyTimerView _timer;
	[SerializeField, Tooltip("Row Y (anchored) when the timer pill is shown above it.")]
	private float _belowTimerY = -66f;
	[SerializeField, Tooltip("Row Y (anchored) without the timer: level with the health strip.")]
	private float _topY;
	[SerializeField, Min(0.01f)] private float _moveTime = 0.15f;
	[SerializeField, Min(0.01f)] private float _popTime = 0.25f;

	private RectTransform _rect;
	private bool[] _wasActive;
	private float[] _pop;

	private void Awake()
	{
		_rect = (RectTransform)transform;
		_wasActive = new bool[transform.childCount];
		_pop = new float[transform.childCount];
		for (int i = 0; i < _pop.Length; i++)
			_pop[i] = 1f;
	}

	private void LateUpdate()
	{
		float dt = Time.unscaledDeltaTime;

		float targetY = _timer != null && _timer.gameObject.activeInHierarchy ? _belowTimerY : _topY;
		var pos = _rect.anchoredPosition;
		if (!Mathf.Approximately(pos.y, targetY))
		{
			float step = Mathf.Abs(_belowTimerY - _topY) * dt / _moveTime;
			pos.y = Mathf.MoveTowards(pos.y, targetY, Mathf.Max(step, 0.01f));
			_rect.anchoredPosition = pos;
		}

		int count = Mathf.Min(transform.childCount, _pop.Length);
		for (int i = 0; i < count; i++)
		{
			var child = transform.GetChild(i);
			bool active = child.gameObject.activeSelf;
			if (active && !_wasActive[i])
				_pop[i] = 0f;
			_wasActive[i] = active;
			if (!active || _pop[i] >= 1f)
				continue;
			_pop[i] = Mathf.Min(1f, _pop[i] + dt / _popTime);
			float t = _pop[i];
			// Overshoot ease-out: 0.6 → 1.1 → 1.
			float scale = t < 0.7f ? Mathf.Lerp(0.6f, 1.1f, t / 0.7f) : Mathf.Lerp(1.1f, 1f, (t - 0.7f) / 0.3f);
			child.localScale = Vector3.one * scale;
		}
	}
}
