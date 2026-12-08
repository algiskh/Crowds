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
	private const string CheckpointText = "ПРОДОЛЖИТЬ ЗА РЕКЛАМУ";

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
		// Pause is implemented via a flag, not timeScale, but we reset it just in case,
		// so the reloaded scene definitely starts "alive".
		Time.timeScale = 1f;
		// Loading curtain for the level restart (EntryPoint lifts it once the scene is ready).
		LoadingScreen.Show();
		SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
	}

	private void OnPressCheckpoint()
	{
		if (_checkpointBusy || !CheckpointSession.Available)
			return;
		_checkpointBusy = true;
		_checkpointButton.Button.interactable = false;
		RewardedAds.Show(CheckpointSession.AdPlacement, rewarded =>
		{
			if (this == null)
				return;
			_checkpointBusy = false;
			if (!rewarded)
			{
				_checkpointButton.Label.Text = "РЕКЛАМА НЕДОСТУПНА";
				_checkpointButton.Button.interactable = true;
				return;
			}
			var checkpoint = CheckpointSession.Current;
			Analytics.Track("checkpoint_respawn", new()
			{
				["level"] = checkpoint.Level != null ? checkpoint.Level.name : string.Empty,
				["stage"] = checkpoint.Stage.ToString(),
				["respawns"] = CheckpointSession.Respawns + 1,
			});
			CheckpointSession.RequestRestore();
			Time.timeScale = 1f;
			LoadingScreen.Show();
			SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
		});
	}

	private void SetupCheckpointButton()
	{
		if (_glassPanel == null)
			_glassPanel = FindPanel(transform);
		bool show = CheckpointSession.Available && _glassPanel != null && _restartButton != null;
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
		_checkpointButton.Button.interactable = true;
		_checkpointBusy = false;
	}

	private static void Grow(RectTransform rect) => rect.sizeDelta += new Vector2(0f, CheckpointButtonGrow);

	/// <param name="details">Extra lines under the kill count (survival: time + best result). Empty = none.</param>
	public void Show(int score = 0, string details = null)
	{
		// Activate first: the window is inactive in the scene until the first defeat, so Awake (panel lookup, frost
		// glass, button listeners) only runs here — the checkpoint button needs the panel.
		gameObject.SetActive(true);
		SetupCheckpointButton();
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
