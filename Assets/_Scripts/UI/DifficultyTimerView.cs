using LightSide;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Difficulty stage timer: a compact HUD pill right of the health strip (ring = remaining fraction, time, level),
/// laid out by Tools ▸ Crowds ▸ Neon UI ▸ 5. HUD Layout. Hidden as a whole on stages without a timer, so the bonus
/// row under it (HudBonusRow) moves up.
/// </summary>
public class DifficultyTimerView : MonoBehaviour
{
	[SerializeField] private Image _image;
	[SerializeField] private UniText _timerText;
	[SerializeField] private UniText _levelText;

	public bool IsActive => gameObject.activeSelf && _image.enabled;

	public void UpdateView(float fill, float seconds)
	{
		_image.fillAmount = fill;
		ShowSeconds(seconds);
	}

	public void Show(DifficultyLevel level, float seconds)
	{
		Debug.Log($"{nameof(DifficultyTimerView)}: Show level {level}, seconds {seconds}");
		_image.fillAmount = 1;
		_image.enabled = true;
		if (!gameObject.activeSelf)
			gameObject.SetActive(true);
		_timerText.enabled = true;
		_levelText.Text = level.ToString().ToUpperInvariant();
		ShowSeconds(seconds);
	}

	public void Hide()
	{
		Debug.Log($"{nameof(DifficultyTimerView)}: Hide");
		_image.enabled = false;
		_timerText.enabled = false;
		if (gameObject.activeSelf)
			gameObject.SetActive(false);
	}

	private void ShowSeconds(float seconds)
	{
		if (seconds < 0)
		{
			_timerText.Text = "00:00:00";
			_shownSeconds = -1;
			return;
		}
		// Re-format only when the shown second changes (it used to allocate a string every frame).
		int whole = (int)seconds;
		if (whole == _shownSeconds)
			return;
		_shownSeconds = whole;
		var timeSpan = System.TimeSpan.FromSeconds(whole);
		_timerText.Text = timeSpan.ToString(@"hh\:mm\:ss");
	}

	private int _shownSeconds = -1;
}
