using System.Collections;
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
/// </summary>
public sealed class PauseMenu : MonoBehaviour
{
	// Above gameplay UI, below the fail sequence veil (1000) and the loading curtain.
	private const int SortingOrder = 900;
	private static readonly Color DimColor = NeonPalette.WithAlpha(NeonPalette.Shade, 0.55f);
	private static readonly Vector2 PanelSize = new(528f, 372f);
	private static readonly Vector2 PanelPosition = new(0f, 20f);
	private const float CornerRadius = 43f;
	private const float Padding = 38f;

	private Canvas _canvas;
	private Button _continueButton;
	private RectTransform _panel;
	private RawImage _glass;
	private UniText _subtitle;
	private RenderTexture _blurred;
	private Coroutine _openRoutine;
	private bool _open;

	public bool ContinueRequested { get; private set; }
	public bool MainMenuRequested { get; private set; }
	public bool IsOpen => _open;

	public static PauseMenu Create()
	{
		var go = new GameObject("PauseMenu");
		var menu = go.AddComponent<PauseMenu>();
		menu.Build();
		menu.SetOpen(false);
		return menu;
	}

	public void SetOpen(bool open)
	{
		ContinueRequested = false;
		MainMenuRequested = false;
		_open = open;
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

	private IEnumerator OpenRoutine()
	{
		yield return new WaitForEndOfFrame();
		CaptureBlur();
		_canvas.enabled = true;
		_openRoutine = null;
		if (EventSystem.current != null)
			EventSystem.current.SetSelectedGameObject(_continueButton.gameObject); // gamepad navigation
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
		var dim = CreateImage("Dim", transform, DimColor);
		NeonUi.Stretch(dim.rectTransform, 0f);

		BuildPanel();
		BuildContent();
	}

	// Rounded glass card: faint cyan ring behind, MPImage mask (shape only) → blurred snapshot → violet tint, then a
	// stroke-only MPImage on top as the 2 px frame (it also hides the mask's hard stencil edge).
	private void BuildPanel()
	{
		var maskShape = NeonUi.Shape("Panel", transform, Color.white, CornerRadius);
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

		var frame = NeonUi.Shape("Frame", transform, NeonPalette.Stroke, CornerRadius);
		frame.StrokeWidth = NeonUi.StrokeWidth;
		frame.raycastTarget = false;
		NeonUi.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PanelPosition, PanelSize);
	}

	private void BuildContent()
	{
		var contentGo = new GameObject("Content", typeof(RectTransform));
		contentGo.transform.SetParent(transform, false);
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
		var mainMenu = NeonUi.Button(content, "MainMenu", "Главное меню", NeonButton.Variant.Danger,
			new Vector2(width, 67f), () => MainMenuRequested = true, NeonFont.Text, 20f).Button;

		// Explicit vertical navigation for the gamepad.
		var nav = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = mainMenu, selectOnUp = mainMenu };
		_continueButton.navigation = nav;
		nav.selectOnDown = nav.selectOnUp = _continueButton;
		mainMenu.navigation = nav;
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
