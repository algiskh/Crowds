using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using LightSide;
using MPUIKIT;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Main menu with several pages ("Diner neon" style, Docs/NeonUiFeature.md; layout built by
// Tools ▸ Crowds ▸ Neon UI ▸ Build Main Menu over the endless 3D backdrop, MenuBackdrop).
// Start page: Play (next unfinished campaign level) / Campaign / Survival / Settings / Exit + best survival run ticket.
// Campaign and Survival open the same page with a scroll list of level previews
// (LevelSelectButton in the ScrollRect's Content), but fill it from their own LevelLibrary.
// On click, the level and mode are remembered in GameSession, after which the gameplay
// scene loads — EntryPoint there reads GameSession.SelectedLevel.
public class MainMenuController : MonoBehaviour
{
	#region FIELDS
	[Title("Libraries")]
	[SerializeField, Required, BoxGroup("Libraries"),
		Tooltip("Campaign levels.")]
	private LevelLibrary _campaignLibrary;
	[SerializeField, Required, BoxGroup("Libraries"),
		Tooltip("Survival mode levels.")]
	private LevelLibrary _survivalLibrary;

	[Title("Pages")]
	[SerializeField, Required, BoxGroup("Pages")] private GameObject _mainPage;
	[SerializeField, Required, BoxGroup("Pages")] private GameObject _levelListPage;
	[SerializeField, BoxGroup("Pages")] private GameObject _settingsPage;

	[Title("Main page")]
	[SerializeField, BoxGroup("Main page"),
		Tooltip("Starts the first campaign level not completed yet (the last one when all are done).")]
	private Button _playButton;
	[SerializeField, BoxGroup("Main page")] private Button _campaignButton;
	[SerializeField, BoxGroup("Main page")] private Button _survivalButton;
	[SerializeField, BoxGroup("Main page")] private Button _settingsButton;
	[SerializeField, BoxGroup("Main page")] private Button _exitButton;
	[SerializeField, BoxGroup("Main page"), Tooltip("Best survival run ticket (hidden while there's no record).")]
	private GameObject _bestRunTicket;
	[SerializeField, BoxGroup("Main page")] private UniText _bestRunCaption;
	[SerializeField, BoxGroup("Main page")] private UniText _bestRunValue;
	[SerializeField, BoxGroup("Main page")] private UniText _versionText;

	[Title("Look")]
	[SerializeField, BoxGroup("Look"),
		Tooltip("Panels shown as live frosted glass over the moving 3D backdrop (FrostGlassFeed on the camera).")]
	private MPImage[] _liveGlassPanels = Array.Empty<MPImage>();

	[Title("Level list page")]
	[SerializeField, BoxGroup("Level list page")] private UniText _levelListTitle;
	[SerializeField, BoxGroup("Level list page"),
		Tooltip("Level list ScrollRect (to reset the scroll to the top on open).")]
	private ScrollRect _levelScroll;
	[SerializeField, BoxGroup("Level list page"),
		Tooltip("Where the level buttons are instantiated. Usually the ScrollRect's Content.")]
	private Transform _buttonsContainer;
	[SerializeField, Required, BoxGroup("Level list page")] private LevelSelectButton _buttonPrefab;
	[SerializeField, BoxGroup("Level list page")] private Button _levelListBackButton;
	[SerializeField, BoxGroup("Level list page")] private string _campaignTitle = "Campaign";
	[SerializeField, BoxGroup("Level list page")] private string _survivalTitle = "Survival";

	[Title("Settings page")]
	[SerializeField, BoxGroup("Settings page")] private Button _settingsBackButton;
	[SerializeField, BoxGroup("Settings page"),
		Tooltip("Tabbed settings (Gameplay / Graphics / Controls); its active tab gets the focus on open.")]
	private Game.Settings.SettingsMenu _settingsMenu;
	#endregion

	private const int CurtainFrames = 3;          // drawn under the curtain at least
	private const float CurtainSmoothFrame = 0.1f; // s: a frame this short = the backdrop is uploaded and compiled
	private const float CurtainMaxWait = 3f;       // s

	private GameMode _currentMode;
	private bool _launching; // a level is being loaded: the curtain is its business now
	private readonly List<LevelSelectButton> _buttons = new();
	private readonly List<string> _levelIds = new();

	private void Start()
	{
		foreach (var panel in _liveGlassPanels)
			FrostGlassPanel.Attach(panel, live: true);

		Wire(_playButton, PlayNextCampaignLevel);
		Wire(_campaignButton, () => OpenLevelList(GameMode.Campaign));
		Wire(_survivalButton, () => OpenLevelList(GameMode.Survival));
		Wire(_settingsButton, OpenSettings);
		Wire(_exitButton, Quit);
		Wire(_levelListBackButton, ShowMainPage);
		Wire(_settingsBackButton, ShowMainPage);

		if (_versionText != null)
			_versionText.Text = $"v{Application.version}";
		// The corners of the start page: out of the display cutout.
		SafeAreaInset.Attach(_versionText);
		if (_bestRunTicket != null)
			SafeAreaInset.Attach(_bestRunTicket.transform);
		SafeAreaInset.Attach(_mainPage.transform.Find("LanguageButton"));
		RefreshBestRun();
		ShowMainPage();
		LiftCurtainAsync(this.GetCancellationTokenOnDestroy()).Forget();

		// Benchmark requested through bench.txt (Docs/BenchmarkFeature.md): straight into the level, no clicks.
		if (Crowds.Bench.BenchConfig.TryConsume() && !Crowds.Bench.BenchConfig.Pending.Launched)
		{
			StartBenchmark(Crowds.Bench.BenchConfig.Pending);
			return;
		}

		// The very first launch: the story intro before the menu. It leads on into the campaign by itself (LevelLauncher).
		if (!IntroLevel.Seen && _campaignLibrary != null && _campaignLibrary.Intro != null)
			Play(_campaignLibrary.Intro);
	}

	// After the preloader the menu comes from under the loading curtain: it goes once the 3D backdrop has been drawn and the
	// first heavy frames (texture uploads, shaders) are over. Without a curtain (back from a level) nothing happens.
	private async UniTaskVoid LiftCurtainAsync(System.Threading.CancellationToken token)
	{
		if (LoadingScreen.Instance == null)
			return;
		float start = Time.realtimeSinceStartup;
		for (int frame = 0; frame < CurtainFrames ||
		     Time.unscaledDeltaTime > CurtainSmoothFrame && Time.realtimeSinceStartup - start < CurtainMaxWait; frame++)
			await UniTask.WaitForEndOfFrame(this, token);
		if (_launching)
			return;
		BootLog.Ready("menu");
		LoadingScreen.HideAndDestroy();
	}

	private void StartBenchmark(Crowds.Bench.BenchConfig bench)
	{
		bench.Launched = true;
		if (bench.Quality.HasValue)
			GraphicsQuality.Override(bench.Quality);
		if (string.Equals(bench.Level, Crowds.Bench.BenchConfig.MenuLevel, StringComparison.OrdinalIgnoreCase))
		{
			Crowds.Bench.BenchRunner.StartIfPending(null, null);
			return;
		}
		foreach (var (library, mode) in new[] { (_campaignLibrary, GameMode.Campaign), (_survivalLibrary, GameMode.Survival) })
		{
			if (library == null)
				continue;
			foreach (var level in library.Levels)
				if (level != null && string.Equals(level.Id, bench.Level, StringComparison.OrdinalIgnoreCase))
				{
					_currentMode = mode;
					Play(level);
					return;
				}
		}
		// The story intro is in no list.
		var intro = _campaignLibrary != null ? _campaignLibrary.Intro : null;
		if (intro != null && string.Equals(intro.Id, bench.Level, StringComparison.OrdinalIgnoreCase))
		{
			Play(intro);
			return;
		}
		Crowds.Bench.BenchConfig.Fail($"level '{bench.Level}' is in neither library");
	}

	private static void Wire(Button button, Action handler)
	{
		if (button == null)
			return;

		button.onClick.RemoveAllListeners();
		button.onClick.AddListener(() => handler());
	}

	#region NAVIGATION
	private void ShowMainPage()
	{
		ShowPage(_mainPage);
		Focus(_playButton != null ? _playButton : _campaignButton);
	}

	// Gamepad: something must be selected for navigation to start.
	private static void Focus(Selectable selectable)
	{
		if (selectable != null && EventSystem.current != null && selectable.gameObject.activeInHierarchy)
			EventSystem.current.SetSelectedGameObject(selectable.gameObject);
	}

	private void OpenSettings()
	{
		if (_settingsPage == null)
		{
			Debug.LogWarning("[MainMenu] Settings Page not assigned — the Settings button opens nothing.");
			return;
		}

		ShowPage(_settingsPage);
		var first = _settingsMenu != null ? _settingsMenu.DefaultSelectable : null;
		Focus(first != null ? first : _settingsBackButton);
	}

	private void OpenLevelList(GameMode mode)
	{
		_currentMode = mode;

		var library = mode == GameMode.Survival ? _survivalLibrary : _campaignLibrary;

		if (_levelListTitle != null)
			_levelListTitle.Text = mode == GameMode.Survival ? _survivalTitle : _campaignTitle;

		BuildLevelList(library);
		ShowPage(_levelListPage);

		// Scroll the list to the top on every open.
		if (_levelScroll != null)
			_levelScroll.verticalNormalizedPosition = 1f;
		if (_buttons.Count > 0)
			Focus(_buttons[0].GetComponent<Selectable>());
	}

	private void ShowPage(GameObject page)
	{
		if (_mainPage != null) _mainPage.SetActive(page == _mainPage);
		if (_levelListPage != null) _levelListPage.SetActive(page == _levelListPage);
		if (_settingsPage != null) _settingsPage.SetActive(page == _settingsPage);
	}
	#endregion

	#region LEVEL LIST
	private void BuildLevelList(LevelLibrary library)
	{
		var container = _buttonsContainer != null
			? _buttonsContainer
			: (_levelScroll != null ? _levelScroll.content : null);

		if (library == null || container == null || _buttonPrefab == null)
		{
			Debug.LogWarning("[MainMenu] LevelLibrary / Buttons Container / Button Prefab not assigned — " +
				"level list not built.");
			return;
		}

		EnsureListLayout(container);

		// Clear previously created buttons (the list is rebuilt for the selected mode).
		// Deactivated first: Destroy is deferred to the end of the frame, and live stale buttons would still be
		// picked by automatic gamepad navigation (and occupy the layout) until then.
		for (int i = container.childCount - 1; i >= 0; i--)
		{
			var child = container.GetChild(i).gameObject;
			child.SetActive(false);
			Destroy(child);
		}
		_buttons.Clear();
		_levelIds.Clear();

		// Campaign: completed levels in colour + their stats (LevelProgress); survival: colour icons + the best run.
		bool progress = _currentMode == GameMode.Campaign;
		bool survival = _currentMode == GameMode.Survival;
		foreach (var level in library.Levels)
		{
			if (level == null)
				continue;

			if (progress)
				foreach (var cutscene in level.Cutscenes)
					if (CutsceneRow.Available(cutscene))
						CutsceneRow.Create(container, cutscene, ReplayCutscene);

			var button = Instantiate(_buttonPrefab, container);
			button.Setup(level, Play, progress, survival);
			_buttons.Add(button);
			_levelIds.Add(level.Id);
		}
		// Probes (LevelLibrary.DevLevels): Editor / development builds only, after the campaign; started like a campaign level
		// outside the list (index -1: no "next level", not counted by Play).
		if (progress)
			foreach (var level in library.DevLevels)
			{
				if (level == null)
					continue;
				var button = Instantiate(_buttonPrefab, container);
				button.Setup(level, Play, false, false);
				_buttons.Add(button);
			}

		if (progress)
			SyncProgressAsync().Forget();
	}

	// Pulls the level stats from the remote (LevelProgress.SetRemote; none yet → returns at once) and refreshes.
	private async UniTaskVoid SyncProgressAsync()
	{
		var ids = new List<string>(_levelIds);
		bool changed = await LevelProgress.SyncAsync(ids);
		if (!changed || this == null || _currentMode != GameMode.Campaign)
			return;
		foreach (var button in _buttons)
			if (button != null)
				button.Refresh();
	}

	/// <summary>
	/// The list container needs a layout, otherwise every button is instantiated at the same spot and they overlap —
	/// only one level is visible. If the scene's Content has no LayoutGroup, a vertical one (+ ContentSizeFitter so
	/// the ScrollRect can scroll) is added at runtime; a layout set up in the scene is left as is.
	/// </summary>
	private static void EnsureListLayout(Transform container)
	{
		if (container.GetComponent<LayoutGroup>() != null)
			return;

		var layout = container.gameObject.AddComponent<VerticalLayoutGroup>();
		layout.childAlignment = TextAnchor.UpperCenter;
		layout.spacing = 24f;
		layout.padding = new RectOffset(0, 0, 16, 16);
		// Buttons keep their prefab size (500×200); the group only stacks them.
		layout.childControlWidth = false;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;

		if (container.GetComponent<ContentSizeFitter>() == null)
		{
			var fitter = container.gameObject.AddComponent<ContentSizeFitter>();
			fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		}
	}

	// "Play": the first campaign level without a win; all done → the last one. The story intro joined the list later: whoever is
	// past it already isn't sent back there.
	private void PlayNextCampaignLevel()
	{
		LevelDefinition next = null;
		if (_campaignLibrary != null)
		{
			bool started = false;
			foreach (var level in _campaignLibrary.Levels)
				started |= level != null && LevelProgress.IsCompleted(level.Id);
			foreach (var level in _campaignLibrary.Levels)
			{
				if (level == null || started && level == _campaignLibrary.Intro)
					continue;
				next = level;
				if (!LevelProgress.IsCompleted(level.Id))
					break;
			}
		}
		_currentMode = GameMode.Campaign;
		Play(next);
	}

	// Best survival run over all survival levels (longest time, kills break ties) for the ticket.
	private void RefreshBestRun()
	{
		if (_bestRunTicket == null)
			return;
		LevelDefinition bestLevel = null;
		LevelStats best = null;
		if (_survivalLibrary != null)
		{
			foreach (var level in _survivalLibrary.Levels)
			{
				if (level == null)
					continue;
				var stats = LevelProgress.GetSurvivalBest(level.Id);
				if (stats == null || !stats.Completed)
					continue;
				if (best == null || stats.TimeSeconds > best.TimeSeconds ||
				    (Mathf.Approximately(stats.TimeSeconds, best.TimeSeconds) && stats.Kills > best.Kills))
				{
					best = stats;
					bestLevel = level;
				}
			}
		}
		_bestRunTicket.SetActive(best != null);
		if (best == null)
			return;
		if (_bestRunCaption != null)
			_bestRunCaption.Text = $"ЛУЧШИЙ ЗАБЕГ · {bestLevel.DisplayName.ToUpperInvariant()}";
		if (_bestRunValue != null)
			_bestRunValue.Text = $"{LevelProgress.FormatTime(best.TimeSeconds)} · {best.Kills} убийств";
	}

	private void ReplayCutscene(string scene)
	{
		if (LevelLauncher.ReplayCutscene(scene))
			_launching = true;
	}

	private void Play(LevelDefinition level)
	{
		if (level == null)
		{
			Debug.LogError("[MainMenu] Level not selected / not assigned in LevelLibrary.");
			return;
		}

		_launching = true;
		var library = _currentMode == GameMode.Survival ? _survivalLibrary : _campaignLibrary;
		int index = -1;
		if (library != null)
			for (int i = 0; i < library.Count; i++)
				if (library.Get(i) == level)
				{
					index = i;
					break;
				}
		GameSession.Select(_currentMode, level, index, library);
		LevelLauncher.Load();
	}
	#endregion

	private void Quit()
	{
		Application.Quit();
#if UNITY_EDITOR
		UnityEditor.EditorApplication.isPlaying = false;
#endif
	}
}
