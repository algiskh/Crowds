using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class FailWindow : MonoBehaviour
{
	[SerializeField] private Button _restartButton;
	[SerializeField] private Button _quitButton;
	[SerializeField] private Canvas _canvas;
	[SerializeField] private UniText _scoreText;
	[SerializeField, Tooltip("Rounded panel that becomes frosted glass like the pause menu. Empty: the child named \"Panel\".")]
	private MPImage _glassPanel;
	private FrostGlassPanel _frost;
	private NeonButton _checkpointButton;
	private bool _checkpointBusy;

	// "Continue from the checkpoint" for a rewarded ad (Docs/CheckpointFeature.md): added at runtime above Restart
	// when the run has a checkpoint (died on a platform / wave after the first one); the panel grows by it.
	private const float CheckpointButtonHeight = 74f;
	private const float CheckpointButtonGrow = CheckpointButtonHeight + 16f; // + the panel layout spacing
	// The first respawn of the day is free (CheckpointSession.FreeRespawnToday): no AdsBadge then.
	private const string CheckpointText = "ПРОДОЛЖИТЬ С ПЛАТФОРМЫ";

	public void Awake()
	{
		if (_glassPanel == null)
			_glassPanel = FindPanel(transform);
		_frost = FrostGlassPanel.Attach(_glassPanel);
		_quitButton.onClick.AddListener(OnPressQuit);
		_restartButton.onClick.AddListener(OnPressRestart);
	}

	// "Exit" returns to the main menu (it used to call Application.Quit: nothing in the editor, the whole game
	// closed in a build). Same as the pause menu: timeScale reset, plain load — the main menu has no EntryPoint to
	// lift a loading curtain.
	private void OnPressQuit()
	{
		Time.timeScale = 1f;
		SceneManager.LoadScene(ECS.PauseMenuSystem.MainMenuScene);
	}

	private void OnPressRestart()
	{
		// Loading curtain for the level restart (EntryPoint lifts it once the scene is ready).
		CheckpointSession.ReloadLevel();
	}

	private void OnPressCheckpoint()
	{
		if (_checkpointBusy || !CheckpointSession.Available)
			return;
		_checkpointBusy = true;
		_checkpointButton.Button.interactable = false;
		CheckpointSession.Respawn(CheckpointSession.DeathSource, granted =>
		{
			if (this == null)
				return;
			_checkpointBusy = false;
			if (!granted)
			{
				_checkpointButton.Label.Text = "СЕЙЧАС НЕДОСТУПНО";
				_checkpointButton.Button.interactable = true;
				return;
			}
			CheckpointSession.ReloadLevel();
		});
	}

	// The campaign bonus of the day (CampaignBonus): a card under the kills on the death that brought it.
	private const float BonusCardHeight = 104f;
	private MPImage _bonusCard;

	private void SetupBonusCard(float damageTaken)
	{
		if (!CampaignBonus.JustGranted || _bonusCard != null || _glassPanel == null)
			return;
		CampaignBonus.JustGranted = false;
		var panel = _glassPanel.rectTransform;
		_bonusCard = NeonUi.Shape("CampaignBonusCard", panel, NeonPalette.WithAlpha(NeonPalette.CyanLight, 0.12f), 20f);
		_bonusCard.raycastTarget = false;
		var element = _bonusCard.gameObject.AddComponent<LayoutElement>();
		element.minHeight = element.preferredHeight = BonusCardHeight;
		_bonusCard.transform.SetSiblingIndex(_scoreText.transform.GetSiblingIndex() + 1);
		var left = CampaignBonus.TimeLeft;
		Line("Title", $"БОНУС ДНЯ: {CampaignBonus.Title.ToUpperInvariant()}", NeonFont.Display, 20f, NeonPalette.CyanLight, 0.64f, 0.96f);
		Line("Effect", CampaignBonus.Describe(damageTaken), NeonFont.Text, 19f, NeonPalette.Text, 0.34f, 0.64f);
		Line("Time", $"Со следующей попытки, ещё {(int)left.TotalHours} ч {left.Minutes} мин", NeonFont.Text, 16f, NeonPalette.Text, 0.06f, 0.34f);
		Grow(panel, BonusCardHeight + 16f);
		var glow = panel.parent != null ? panel.parent.Find(panel.name + "_Glow") as RectTransform : null;
		if (glow != null)
			Grow(glow, BonusCardHeight + 16f);

		void Line(string name, string text, NeonFont font, float size, Color color, float bottom, float top)
		{
			var rect = NeonUi.Label(name, _bonusCard.transform, text, font, size, color).rectTransform;
			rect.anchorMin = new Vector2(0f, bottom);
			rect.anchorMax = new Vector2(1f, top);
			rect.offsetMin = rect.offsetMax = Vector2.zero;
		}
	}

	private void SetupCheckpointButton()
	{
		if (_glassPanel == null)
			_glassPanel = FindPanel(transform);
		bool show = CheckpointSession.CanRespawn && _glassPanel != null && _restartButton != null;
		if (!show)
		{
			if (_checkpointButton != null)
				_checkpointButton.gameObject.SetActive(false);
			return;
		}
		if (_checkpointButton == null)
		{
			var panel = _glassPanel.rectTransform;
			float width = Mathf.Max(200f, panel.rect.width - 76f);
			_checkpointButton = NeonUi.Button(panel, "CheckpointButton", CheckpointText, NeonButton.Variant.Primary,
				new Vector2(width, CheckpointButtonHeight), OnPressCheckpoint, NeonFont.Display, 21f);
			if (!_checkpointButton.TryGetComponent<LayoutElement>(out var element))
				element = _checkpointButton.gameObject.AddComponent<LayoutElement>();
			element.minHeight = element.preferredHeight = CheckpointButtonHeight;
			_checkpointButton.transform.SetSiblingIndex(_restartButton.transform.GetSiblingIndex());
			// One primary action per window: Restart (from the very beginning, free) steps down.
			if (_restartButton.TryGetComponent<NeonButton>(out var restart))
				restart.SetVariant(NeonButton.Variant.Secondary);
			Grow(panel);
			var glow = panel.parent != null ? panel.parent.Find(panel.name + "_Glow") as RectTransform : null;
			if (glow != null)
				Grow(glow);
		}
		_checkpointButton.gameObject.SetActive(true);
		_checkpointButton.Label.Text = CheckpointText;
		AdsBadge.Set(_checkpointButton, !CheckpointSession.FreeRespawnToday);
		_checkpointButton.Button.interactable = true;
		_checkpointBusy = false;
	}

	private static void Grow(RectTransform rect, float by = CheckpointButtonGrow) => rect.sizeDelta += new Vector2(0f, by);

	/// <param name="details">Extra lines under the kill count (survival result, rest of the wave, the killer). Empty = none.</param>
	/// <param name="bonusDamageTaken">Strength of the campaign bonus, for its card if this death brought it.</param>
	/// <param name="title">Instead of "ВЫ ПОГИБЛИ".</param>
	public void Show(int score = 0, string details = null, float bonusDamageTaken = 0.9f, string title = null)
	{
		if (title != null)
			foreach (var label in GetComponentsInChildren<UniText>(true))
				if (label.name == "FailedTitle")
				{
					label.Text = title;
					label.FontSize *= Mathf.Min(1f, 10f / title.Length); // one line, as wide as "ВЫ ПОГИБЛИ"
				}
		// Activate first: the window is inactive in the scene until the first defeat, so Awake (panel lookup, frost
		// glass, button listeners) only runs here — the checkpoint button needs the panel.
		gameObject.SetActive(true);
		SetupCheckpointButton();
		SetupBonusCard(bonusDamageTaken);
		_canvas.enabled = true;
		// Draw the window above the fail sequence's red veil (its Canvas has sortingOrder 1000).
		_canvas.overrideSorting = true;
		_canvas.sortingOrder = 1001;
		// Frosted glass: the canvas stays hidden until the end of the frame, then shows over a blurred snapshot.
		if (_frost != null)
			_frost.Open(_canvas);
		// Gamepad: pre-select the checkpoint (or Restart) so the stick/D-pad can move between the buttons right away.
		var focus = _checkpointButton != null && _checkpointButton.gameObject.activeSelf
			? _checkpointButton.gameObject
			: _restartButton != null ? _restartButton.gameObject : null;
		if (UnityEngine.EventSystems.EventSystem.current != null && focus != null)
			UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(focus);
		bool hasDetails = !string.IsNullOrEmpty(details);
		_scoreText.gameObject.SetActive(score > 0 || hasDetails);
		_scoreText.Text = hasDetails ? $"Убийств: {score}\n{details}" : $"Убийств: {score}";
	}

	private static MPImage FindPanel(Transform root)
	{
		foreach (var image in root.GetComponentsInChildren<MPImage>(true))
			if (image.name == "Panel")
				return image;
		return null;
	}
}
