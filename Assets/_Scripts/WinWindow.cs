using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class WinWindow : MonoBehaviour
{
	[SerializeField] private Button _restartButton;
	[SerializeField] private Button _quitButton;
	[SerializeField] private Canvas _canvas;
	[SerializeField] private UniText _scoreText;
	[SerializeField, Tooltip("Rounded panel that becomes frosted glass like the pause menu. Empty: the child named \"Panel\".")]
	private MPImage _glassPanel;
	private FrostGlassPanel _frost;
	private NeonButton _nextButton;

	// "Next level" (campaign wins with a level after this one): added at runtime above Restart, the panel grows by it.
	private const float NextButtonHeight = 74f;
	private const float NextButtonGrow = NextButtonHeight + 16f; // + the panel layout spacing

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
		LoadingScreen.Show();
		SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().name);
	}

	// Campaign: straight into the next level (same gameplay scene, new GameSession level), under the loading curtain.
	private void OnPressNext()
	{
		if (!GameSession.AdvanceCampaign())
			return;
		Time.timeScale = 1f;
		LoadingScreen.Show();
		SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().name);
	}

	private void SetupNextButton()
	{
		var next = GameSession.NextCampaignLevel;
		if (next == null || _glassPanel == null || _restartButton == null)
			return;
		if (_nextButton == null)
		{
			var panel = _glassPanel.rectTransform;
			float width = Mathf.Max(200f, panel.rect.width - 76f);
			_nextButton = NeonUi.Button(panel, "NextButton", "СЛЕДУЮЩИЙ УРОВЕНЬ", NeonButton.Variant.Primary,
				new Vector2(width, NextButtonHeight), OnPressNext, NeonFont.Display, 21f);
			if (!_nextButton.TryGetComponent<LayoutElement>(out var element))
				element = _nextButton.gameObject.AddComponent<LayoutElement>();
			element.minHeight = element.preferredHeight = NextButtonHeight;
			_nextButton.transform.SetSiblingIndex(_restartButton.transform.GetSiblingIndex());
			// One primary action per window: Restart steps down.
			if (_restartButton.TryGetComponent<NeonButton>(out var restart))
				restart.SetVariant(NeonButton.Variant.Secondary);
			Grow(panel);
			var glow = panel.parent != null ? panel.parent.Find(panel.name + "_Glow") as RectTransform : null;
			if (glow != null)
				Grow(glow);
		}
		_nextButton.gameObject.SetActive(true);
	}

	private static void Grow(RectTransform rect) => rect.sizeDelta += new Vector2(0f, NextButtonGrow);
		gameObject.SetActive(true); // the first time this runs Awake, which finds the panel

	public void Show(int score = 0)
	{
		SetupNextButton();
		_canvas.enabled = true;
		// Frosted glass: the canvas stays hidden until the end of the frame, then shows over a blurred snapshot.
		if (_frost != null)
			_frost.Open(_canvas);
		// Gamepad: pre-select Next (or Restart) so the stick/D-pad can move between the buttons right away.
		var focus = _nextButton != null ? _nextButton.gameObject : _restartButton != null ? _restartButton.gameObject : null;
		if (UnityEngine.EventSystems.EventSystem.current != null && focus != null)
			UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(focus);
		_scoreText.gameObject.SetActive(score > 0);
		_scoreText.Text = $"Убийств: {score}";
	}

	private static MPImage FindPanel(Transform root)
	{
		foreach (var image in root.GetComponentsInChildren<MPImage>(true))
			if (image.name == "Panel")
				return image;
		return null;
	}
}
