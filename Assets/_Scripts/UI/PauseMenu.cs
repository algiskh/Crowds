using System.Collections;
using Game.Settings;
using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Pause menu (Esc / gamepad Start): dimmed screen and a "Diner neon" card (Docs/Mockups/MainMenu/PauseB.html) —
/// glowing ПАУЗА title, level · mode line, primary Continue pill and a pink-outline Main menu pill.
/// Built entirely at runtime (no prefab, like <see cref="LoadingScreen"/> / <see cref="FailScreenOverlay"/>);
/// opened/closed by ECS.PauseMenuSystem, which also owns the game pause. The buttons only raise flags
/// that the system reads next frame, so all pause state changes stay in ECS.
/// The card is frosted glass: on open the screen is captured once at the end of the frame, blurred at 1/4
/// resolution (<c>Hidden/Crowds/UIFrostBlur</c>, a few dual-Kawase passes) and shown through the rounded mask.
/// The world is frozen while paused, so the single snapshot stays valid and the blur costs nothing per frame.
/// <para>Card buttons: Продолжить · Заново с платформы (only with a campaign checkpoint, Docs/CheckpointFeature.md:
/// free once a day, otherwise for a rewarded ad — the label says which) · Начать заново · Настройки · Главное меню.
/// The card resizes when the checkpoint button comes and goes.</para>
/// <para><b>Настройки</b> opens the settings page (Docs/PauseMenuFeature.md): the card and the dim hide, a compact
/// panel with the Автоприцел toggle and the camera distance / tilt − / + rows (Docs/CameraSettingsFeature.md) sits on
/// the left, and the live (frozen) level shows the player with the new framing at once (ECS.CameraViewSystem snaps the
/// camera while paused). Back on the card the glass snapshot is taken again, since the view behind it changed.
/// Key rebinding stays in the main menu.</para>
/// </summary>
public sealed class PauseMenu : MonoBehaviour
{
	// Above gameplay UI, below the fail sequence veil (1000) and the loading curtain.
	private const int SortingOrder = 900;
	private static readonly Color DimColor = NeonPalette.WithAlpha(NeonPalette.Shade, 0.55f);
	private const float PanelWidth = 528f;
	private static readonly Vector2 SettingsPageSize = new(600f, 660f);
	private static readonly Vector2 PanelPosition = new(0f, 20f);
	private const float CornerRadius = 43f;
	private const float GlowSpread = 12f;
	private const float Padding = 38f;
	private const float Spacing = 14f;
	private const float PrimaryHeight = 74f;
	private const float ButtonHeight = 62f;
	private const float HeaderHeight = 54f + 26f + 4f; // title + subtitle + gap

	private Canvas _canvas;
	private Image _dim;
	private RectTransform _main;
	private GameObject _settingsPage;
	private CameraSettingsPanel _cameraPanel;
	private SettingsToggleRow _autoAimRow;
	private SettingsToggleRow _autoFireRow; // touch only
	private SettingsToggleRow _vibrationRow; // touch only
	private const float TouchRowsGrow = (76f + 12f) * 2f;
	private Button _settingsButton;
	private Button _continueButton;
	private NeonButton _checkpointButton;
	private Button _restartButton;
	private Button _mainMenuButton;
	private RectTransform _panel;
	private RectTransform _panelGlow;
	private RectTransform _frame;
	private RectTransform _content;
	private RawImage _glass;
	private UniText _subtitle;
	private PausePerksPanel _perks;
	private RenderTexture _blurred;
	private Coroutine _openRoutine;
	private bool _open;

	public bool ContinueRequested { get; private set; }
	public bool MainMenuRequested { get; private set; }
	public bool RestartRequested { get; private set; }
	/// <summary>"Заново с платформы" pressed; the system runs CheckpointSession.Respawn and reports back.</summary>
	public bool CheckpointRequested { get; private set; }
	public bool IsOpen => _open;
	public bool IsSettingsPageOpen => _settingsPage != null && _settingsPage.activeSelf;

	public static PauseMenu Create()
	{
		var go = new GameObject("PauseMenu");
		var menu = go.AddComponent<PauseMenu>();
		menu.Build();
		menu.SetOpen(false);
		return menu;
	}

	/// <summary>Perks taken in this run, shown beside the card on the next open (empty / null = no panel).</summary>
	public void SetPerks(System.Collections.Generic.IReadOnlyList<PausePerksPanel.Entry> perks) => _perks?.Show(perks);

	public void SetOpen(bool open)
	{
		ContinueRequested = false;
		MainMenuRequested = false;
		RestartRequested = false;
		CheckpointRequested = false;
		_open = open;
		ShowSettingsPage(false);
		if (_openRoutine != null)
		{
			StopCoroutine(_openRoutine);
			_openRoutine = null;
		}

		// On open the canvas stays hidden until the end of this frame, so the snapshot doesn't contain the menu.
		_canvas.enabled = false;
		if (open)
		{
			_subtitle.Text = Subtitle();
			RefreshCheckpointButton();
			_openRoutine = StartCoroutine(OpenRoutine());
		}
		else
			ReleaseBlur();
	}

	private IEnumerator OpenRoutine(Selectable focus = null)
	{
		_canvas.enabled = false; // the snapshot must not contain the menu
		yield return new WaitForEndOfFrame();
		CaptureBlur();
		_canvas.enabled = true;
		_openRoutine = null;
		var target = focus != null ? focus : _continueButton;
		if (EventSystem.current != null)
			EventSystem.current.SetSelectedGameObject(target.gameObject); // gamepad navigation
	}

	// ---------------------------------------------------------------- checkpoint button

	private const string CheckpointText = "Заново с платформы";

	/// <summary>The respawn is under way (ad on screen): the button waits.</summary>
	public void SetCheckpointBusy()
	{
		CheckpointRequested = false;
		_checkpointButton.Button.interactable = false;
	}

	/// <summary>No reward: say so, the button stays for another try.</summary>
	public void ShowCheckpointUnavailable()
	{
		_checkpointButton.Label.Text = "Сейчас недоступно";
		_checkpointButton.Button.interactable = true;
	}

	// Shown only with a checkpoint (campaign, a stage after the first); the card grows / shrinks with it.
	private void RefreshCheckpointButton()
	{
		bool show = CheckpointSession.CanRespawn;
		_checkpointButton.gameObject.SetActive(show);
		_checkpointButton.Label.Text = CheckpointText;
		AdsBadge.Set(_checkpointButton, !CheckpointSession.FreeRespawnToday);
		_checkpointButton.Button.interactable = true;

		int secondary = show ? 4 : 3;
		float height = Padding * 2f + HeaderHeight + PrimaryHeight + ButtonHeight * secondary + Spacing * (3 + secondary);
		var size = new Vector2(PanelWidth, height);
		_panel.sizeDelta = size;
		_frame.sizeDelta = size;
		_content.sizeDelta = size;
		if (_panelGlow != null)
			_panelGlow.sizeDelta = size + Vector2.one * (GlowSpread * 2f);

		// Explicit vertical navigation for the gamepad (wraps around) over the visible buttons.
		var buttons = show
			? new Selectable[] { _continueButton, _checkpointButton.Button, _restartButton, _settingsButton, _mainMenuButton }
			: new Selectable[] { _continueButton, _restartButton, _settingsButton, _mainMenuButton };
		for (int i = 0; i < buttons.Length; i++)
			Link(buttons[i], buttons[(i - 1 + buttons.Length) % buttons.Length], buttons[(i + 1) % buttons.Length]);
	}

	private void OnDestroy()
	{
		ReleaseBlur();
	}

	private static string Subtitle()
	{
		var level = GameSession.SelectedLevel;
		string mode = GameSession.SelectedMode == GameMode.Survival ? "выживание" : "кампания";
		return level != null ? $"{level.DisplayName} · {mode}" : mode;
	}

	// One-off snapshot (FrostGlass), shown in the panel with uvRect = the panel's screen rect.
	private void CaptureBlur()
	{
		ReleaseBlur();
		_blurred = FrostGlass.CaptureBlurred("PauseMenuBlur");
		_glass.enabled = _blurred != null; // no blur: the tinted glass alone still reads as a panel
		if (_blurred == null)
			return;
		_glass.texture = _blurred;
		_glass.uvRect = FrostGlass.ScreenUv(_panel);
	}

	private void ReleaseBlur()
	{
		if (_glass != null)
			_glass.texture = null;
		FrostGlass.Release(ref _blurred);
	}

	private void Build()
	{
		_canvas = gameObject.AddComponent<Canvas>();
		_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		_canvas.sortingOrder = SortingOrder;
		NeonUi.Scaler(gameObject);
		gameObject.AddComponent<GraphicRaycaster>();
		EnsureEventSystem();

		// Full-screen dim: also swallows clicks so nothing under the menu reacts.
		_dim = CreateImage("Dim", transform, DimColor);
		NeonUi.Stretch(_dim.rectTransform, 0f);

		var mainGo = new GameObject("Main", typeof(RectTransform));
		mainGo.transform.SetParent(transform, false);
		_main = (RectTransform)mainGo.transform;
		NeonUi.Stretch(_main, 0f);

		BuildPanel();
		BuildContent();
		_perks = new PausePerksPanel(_main, PanelPosition.y);
		BuildSettingsPage();
	}

	// ---------------------------------------------------------------- settings page

	/// <summary>Settings page → back to the card (Esc / Start / Готово).</summary>
	public void CloseSettingsPage()
	{
		if (!IsSettingsPageOpen)
			return;
		ShowSettingsPage(false);
		if (_open)
		{
			if (_openRoutine != null)
				StopCoroutine(_openRoutine);
			_openRoutine = StartCoroutine(OpenRoutine(_settingsButton)); // the view changed: new glass snapshot
		}
	}

	private void OpenSettingsPage()
	{
		ShowSettingsPage(true);
		_autoAimRow.Refresh();
		if (_autoFireRow != null)
			_autoFireRow.Refresh();
		if (_vibrationRow != null)
			_vibrationRow.Refresh();
		if (EventSystem.current != null)
			EventSystem.current.SetSelectedGameObject(_autoAimRow.Button.gameObject);
	}

	private void ShowSettingsPage(bool show)
	{
		if (_settingsPage == null)
			return;
		_settingsPage.SetActive(show);
		_main.gameObject.SetActive(!show);
		// The dim stays as a click blocker, but clear: the player must see the level behind.
		_dim.color = show ? new Color(0f, 0f, 0f, 0f) : DimColor;
	}

	private void BuildSettingsPage()
	{
		var page = NeonUi.Shape("SettingsPage", transform, Color.white, CornerRadius);
		NeonUi.StylePanel(page, CornerRadius, 0.9f);
		NeonUi.Place(page.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(64f, 0f),
			SettingsPageSize + (MobileInput.Wanted ? new Vector2(0f, TouchRowsGrow) : Vector2.zero));
		SafeAreaInset.Attach(page);
		_settingsPage = page.gameObject;

		var layout = _settingsPage.AddComponent<VerticalLayoutGroup>();
		int pad = Mathf.RoundToInt(Padding);
		layout.padding = new RectOffset(pad, pad, pad - 6, pad);
		layout.spacing = 12f;
		layout.childAlignment = TextAnchor.UpperCenter;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		float width = SettingsPageSize.x - Padding * 2f;
		var title = NeonUi.Label("Title", page.transform, "НАСТРОЙКИ", NeonFont.Display, 32f, NeonPalette.CyanLight);
		Fixed(title.gameObject, 46f);
		_autoAimRow = SettingsToggleRow.Create(page.transform, "AutoAimRow", "Автоприцел", width);
		_autoAimRow.Bind(() => GameSettings.AutoAim, value => GameSettings.AutoAim = value);
		if (MobileInput.Wanted)
		{
			_autoFireRow = SettingsToggleRow.Create(page.transform, "AutoFireRow", "Автоогонь", width);
			_autoFireRow.Bind(() => GameSettings.AutoFire, value => GameSettings.AutoFire = value);
			_vibrationRow = SettingsToggleRow.Create(page.transform, "VibrationRow", "Вибрация", width);
			_vibrationRow.Bind(() => GameSettings.Vibration, value => GameSettings.Vibration = value);
		}
		_cameraPanel = CameraSettingsPanel.Build(page.transform);
		var hint = NeonUi.Label("Hint", page.transform,
			"Камера меняется сразу — так игрок будет виден на уровне. Клавиши настраиваются в главном меню.",
			NeonFont.TextRegular, 17f, NeonPalette.Muted, HorizontalAlignment.Left);
		hint.VerticalAlignment = VerticalAlignment.Top;
		Fixed(hint.gameObject, 50f);
		var done = NeonUi.Button(page.transform, "Done", "ГОТОВО", NeonButton.Variant.Primary,
			new Vector2(width, 67f), CloseSettingsPage, NeonFont.Display, 20f).Button;

		// Gamepad: Автоприцел → camera rows → Сбросить → Готово, wrapping around.
		var lastRow = _vibrationRow != null ? _vibrationRow : _autoAimRow;
		_cameraPanel.LinkOutside(lastRow.Button, done);
		Link(_autoAimRow.Button, done, _autoFireRow != null ? _autoFireRow.Button : _cameraPanel.FirstSelectable);
		if (_autoFireRow != null)
		{
			Link(_autoFireRow.Button, _autoAimRow.Button, _vibrationRow.Button);
			Link(_vibrationRow.Button, _autoFireRow.Button, _cameraPanel.FirstSelectable);
		}
		Link(done, _cameraPanel.ResetButton, _autoAimRow.Button);
		_settingsPage.SetActive(false);
	}

	// Rounded glass card: faint cyan ring behind, MPImage mask (shape only) → blurred snapshot → violet tint, then a
	// stroke-only MPImage on top as the 2 px frame (it also hides the mask's hard stencil edge).
	private void BuildPanel()
	{
		var size = new Vector2(PanelWidth, 500f); // the height follows the buttons (RefreshCheckpointButton)
		var maskShape = NeonUi.Shape("Panel", _main, Color.white, CornerRadius);
		_panel = NeonUi.Place(maskShape.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PanelPosition, size);
		maskShape.gameObject.AddComponent<Mask>().showMaskGraphic = false;
		_panelGlow = NeonUi.GlowBehind(_panel, NeonPalette.Cyan, 0.16f, CornerRadius, GlowSpread).rectTransform;

		var glassGo = new GameObject("Glass", typeof(RectTransform));
		glassGo.transform.SetParent(_panel, false);
		_glass = glassGo.AddComponent<RawImage>();
		_glass.raycastTarget = false;
		_glass.enabled = false; // until a snapshot exists (an empty RawImage would draw white)
		NeonUi.Stretch(_glass.rectTransform, 0f);

		var tint = CreateImage("Tint", _panel, FrostGlass.DefaultTint);
		tint.raycastTarget = false;
		NeonUi.Stretch(tint.rectTransform, 0f);

		var frame = NeonUi.Shape("Frame", _main, NeonPalette.Stroke, CornerRadius);
		frame.StrokeWidth = NeonUi.StrokeWidth;
		frame.raycastTarget = false;
		_frame = NeonUi.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PanelPosition, size);
	}

	private void BuildContent()
	{
		var contentGo = new GameObject("Content", typeof(RectTransform));
		contentGo.transform.SetParent(_main, false);
		_content = NeonUi.Place((RectTransform)contentGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
			PanelPosition, _panel.sizeDelta);
		var content = _content;
		var layout = contentGo.AddComponent<VerticalLayoutGroup>();
		int pad = Mathf.RoundToInt(Padding);
		layout.padding = new RectOffset(pad, pad, pad, pad);
		layout.spacing = Spacing;
		layout.childAlignment = TextAnchor.UpperCenter;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		var title = NeonUi.Label("Title", content, "ПАУЗА", NeonFont.Display, 41f, NeonPalette.CyanLight);
		Fixed(title.gameObject, 54f);
		_subtitle = NeonUi.Label("Subtitle", content, "", NeonFont.TextRegular, 18f, NeonPalette.Muted);
		Fixed(_subtitle.gameObject, 26f);
		var gap = new GameObject("Gap", typeof(RectTransform));
		gap.transform.SetParent(content, false);
		Fixed(gap, 4f);

		float width = PanelWidth - Padding * 2f;
		_continueButton = NeonUi.Button(content, "Continue", "ПРОДОЛЖИТЬ", NeonButton.Variant.Primary,
			new Vector2(width, PrimaryHeight), () => ContinueRequested = true, NeonFont.Display, 21f).Button;
		_checkpointButton = NeonUi.Button(content, "Checkpoint", "Заново с платформы", NeonButton.Variant.Secondary,
			new Vector2(width, ButtonHeight), () => CheckpointRequested = true, NeonFont.Text, 20f);
		_restartButton = NeonUi.Button(content, "Restart", "Начать заново", NeonButton.Variant.Secondary,
			new Vector2(width, ButtonHeight), () => RestartRequested = true, NeonFont.Text, 20f).Button;
		_settingsButton = NeonUi.Button(content, "Settings", "Настройки", NeonButton.Variant.Secondary,
			new Vector2(width, ButtonHeight), OpenSettingsPage, NeonFont.Text, 20f).Button;
		_mainMenuButton = NeonUi.Button(content, "MainMenu", "Главное меню", NeonButton.Variant.Danger,
			new Vector2(width, ButtonHeight), () => MainMenuRequested = true, NeonFont.Text, 20f).Button;
		RefreshCheckpointButton(); // sizes + navigation
	}

	private static void Link(Selectable selectable, Selectable up, Selectable down)
	{
		selectable.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down };
	}

	private static void Fixed(GameObject go, float height)
	{
		if (!go.TryGetComponent<LayoutElement>(out var element))
			element = go.AddComponent<LayoutElement>();
		element.minHeight = element.preferredHeight = height;
	}

	private static void EnsureEventSystem()
	{
		if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
			return;
		new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
	}

	private static Image CreateImage(string name, Transform parent, Color color)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var image = go.AddComponent<Image>();
		image.color = color;
		return image;
	}
}
