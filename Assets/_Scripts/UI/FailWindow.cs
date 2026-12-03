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

	/// <param name="details">Extra lines under the kill count (survival: time + best result). Empty = none.</param>
	public void Show(int score = 0, string details = null)
	{
		gameObject.SetActive(true);
		_canvas.enabled = true;
		// Draw the window above the fail sequence's red veil (its Canvas has sortingOrder 1000).
		_canvas.overrideSorting = true;
		_canvas.sortingOrder = 1001;
		// Frosted glass: the canvas stays hidden until the end of the frame, then shows over a blurred snapshot.
		if (_frost != null)
			_frost.Open(_canvas);
		// Gamepad: pre-select Restart so the stick/D-pad can move between the buttons right away.
		if (UnityEngine.EventSystems.EventSystem.current != null && _restartButton != null)
			UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(_restartButton.gameObject);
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
