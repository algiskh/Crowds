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
/// <para><b>Камера</b> opens the camera page (Docs/CameraSettingsFeature.md): the card and the dim hide, a compact
/// panel with the distance / tilt − / + rows sits on the left, and the live (frozen) level shows the player with the
/// new framing at once (ECS.CameraViewSystem snaps the camera while paused). Back on the card the glass snapshot is
/// taken again, since the view behind it changed.</para>
/// </summary>
public sealed class PauseMenu : MonoBehaviour
{
	// Above gameplay UI, below the fail sequence veil (1000) and the loading curtain.
	private const int SortingOrder = 900;
	private static readonly Color DimColor = NeonPalette.WithAlpha(NeonPalette.Shade, 0.55f);
	private static readonly Vector2 PanelSize = new(528f, 455f);
	private static readonly Vector2 CameraPageSize = new(600f, 470f);
	private static readonly Vector2 PanelPosition = new(0f, 20f);
	private const float CornerRadius = 43f;
	private const float Padding = 38f;

	private Canvas _canvas;
	private Image _dim;
	private RectTransform _main;
	private GameObject _cameraPage;
	private CameraSettingsPanel _cameraPanel;
	private Button _cameraButton;
	private Button _continueButton;
	private RectTransform _panel;
	private RawImage _glass;
	private UniText _subtitle;
	private PausePerksPanel _perks;
	private RenderTexture _blurred;
	private Coroutine _openRoutine;
	private bool _open;

	public bool ContinueRequested { get; private set; }
	public bool MainMenuRequested { get; private set; }
	public bool IsOpen => _open;
	public bool IsCameraPageOpen => _cameraPage != null && _cameraPage.activeSelf;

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
		_open = open;
		ShowCameraPage(false);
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
		BuildCameraPage();
	}

	// ---------------------------------------------------------------- camera page

	/// <summary>Camera page → back to the card (Esc / Start / Готово).</summary>
	public void CloseCameraPage()
	{
		if (!IsCameraPageOpen)
			return;
		ShowCameraPage(false);
		if (_open)
		{
			if (_openRoutine != null)
				StopCoroutine(_openRoutine);
			_openRoutine = StartCoroutine(OpenRoutine(_cameraButton)); // the view changed: new glass snapshot
		}
	}

	private void OpenCameraPage()
	{
		ShowCameraPage(true);
		if (EventSystem.current != null && _cameraPanel.FirstSelectable != null)
			EventSystem.current.SetSelectedGameObject(_cameraPanel.FirstSelectable.gameObject);
	}

	private void ShowCameraPage(bool show)
	{
		if (_cameraPage == null)
			return;
		_cameraPage.SetActive(show);
		_main.gameObject.SetActive(!show);
		// The dim stays as a click blocker, but clear: the player must see the level behind.
		_dim.color = show ? new Color(0f, 0f, 0f, 0f) : DimColor;
	}

	private void BuildCameraPage()
	{
		var page = NeonUi.Shape("CameraPage", transform, Color.white, CornerRadius);
		NeonUi.StylePanel(page, CornerRadius, 0.9f);
		NeonUi.Place(page.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(64f, 0f),
			CameraPageSize);
		_cameraPage = page.gameObject;

		var layout = _cameraPage.AddComponent<VerticalLayoutGroup>();
		int pad = Mathf.RoundToInt(Padding);
		layout.padding = new RectOffset(pad, pad, pad - 6, pad);
		layout.spacing = 12f;
		layout.childAlignment = TextAnchor.UpperCenter;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		var title = NeonUi.Label("Title", page.transform, "КАМЕРА", NeonFont.Display, 32f, NeonPalette.CyanLight);
		Fixed(title.gameObject, 46f);
		_cameraPanel = CameraSettingsPanel.Build(page.transform, caption: false);
		var hint = NeonUi.Label("Hint", page.transform, "Так игрок будет виден на уровне.", NeonFont.TextRegular, 17f,
			NeonPalette.Muted, HorizontalAlignment.Left);
		Fixed(hint.gameObject, 28f);
		var done = NeonUi.Button(page.transform, "Done", "ГОТОВО", NeonButton.Variant.Primary,
			new Vector2(CameraPageSize.x - Padding * 2f, 67f), CloseCameraPage, NeonFont.Display, 20f).Button;

		_cameraPanel.LinkOutside(done, done);
		var nav = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _cameraPanel.ResetButton,
			selectOnDown = _cameraPanel.FirstSelectable };
		done.navigation = nav;
		_cameraPage.SetActive(false);
	}

	// Rounded glass card: faint cyan ring behind, MPImage mask (shape only) → blurred snapshot → violet tint, then a
	// stroke-only MPImage on top as the 2 px frame (it also hides the mask's hard stencil edge).
	private void BuildPanel()
	{
		var maskShape = NeonUi.Shape("Panel", _main, Color.white, CornerRadius);
		_panel = NeonUi.Place(maskShape.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PanelPosition, PanelSize);
		maskShape.gameObject.AddComponent<Mask>().showMaskGraphic = false;
		NeonUi.GlowBehind(_panel, NeonPalette.Cyan, 0.16f, CornerRadius, 12f);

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
		NeonUi.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PanelPosition, PanelSize);
	}

	private void BuildContent()
	{
		var contentGo = new GameObject("Content", typeof(RectTransform));
		contentGo.transform.SetParent(_main, false);
		var content = NeonUi.Place((RectTransform)contentGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
			PanelPosition, PanelSize);
		var layout = contentGo.AddComponent<VerticalLayoutGroup>();
		int pad = Mathf.RoundToInt(Padding);
		layout.padding = new RectOffset(pad, pad, pad, pad);
		layout.spacing = 16f;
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

		float width = PanelSize.x - Padding * 2f;
		_continueButton = NeonUi.Button(content, "Continue", "ПРОДОЛЖИТЬ", NeonButton.Variant.Primary,
			new Vector2(width, 74f), () => ContinueRequested = true, NeonFont.Display, 21f).Button;
		_cameraButton = NeonUi.Button(content, "Camera", "Камера", NeonButton.Variant.Secondary,
			new Vector2(width, 67f), OpenCameraPage, NeonFont.Text, 20f).Button;
		var mainMenu = NeonUi.Button(content, "MainMenu", "Главное меню", NeonButton.Variant.Danger,
			new Vector2(width, 67f), () => MainMenuRequested = true, NeonFont.Text, 20f).Button;

		// Explicit vertical navigation for the gamepad (wraps around).
		Link(_continueButton, mainMenu, _cameraButton);
		Link(_cameraButton, _continueButton, mainMenu);
		Link(mainMenu, _cameraButton, _continueButton);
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
