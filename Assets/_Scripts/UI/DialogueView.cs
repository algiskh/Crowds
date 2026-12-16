using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The dialogue panel at the bottom of the screen (runtime UI, neon style): the speaker's face, name and line. A click
/// or tap anywhere = next line; the button = skip it all. Driven by ECS.DialogueSystem, which also reads the keys.
/// See Docs/DialogueFeature.md.
/// </summary>
public sealed class DialogueView : MonoBehaviour
{
	private const int SortingOrder = 460; // above the HUD and the objective banner, below the pause menu
	private const float Width = 1500f, Height = 250f, Margin = 40f, Face = 210f, Pad = 20f;
	private const float BarkScale = 0.72f; // between the sticks of a phone
	private const float FadeSpeed = 6f, LineFadeSpeed = 7f;

	private CanvasGroup _group, _lineGroup;
	private MPImage _frame;
	private Image _portrait;
	private UniText _initial, _name, _text, _hint;
	private RectTransform _panel;
	private GameObject _skipButton;
	private bool _shown, _next, _skip;

	public static DialogueView Create()
	{
		if (EventSystem.current == null)
			new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
		var go = new GameObject("DialogueView");
		var canvas = go.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = SortingOrder;
		go.AddComponent<GraphicRaycaster>();
		NeonUi.Scaler(go);
		var view = go.AddComponent<DialogueView>();
		view.Build();
		return view;
	}

	/// <summary>A click since the last call: next line / skip the whole dialogue.</summary>
	public void ConsumeClicks(out bool next, out bool skip)
	{
		(next, skip) = (_next, _skip);
		_next = _skip = false;
	}

	/// <param name="bark">Over the running game: smaller, takes no clicks.</param>
	public void Show(in DialogueConfig.Line line, bool bark = false)
	{
		if (!_shown)
		{
			_shown = true;
			_next = _skip = false;
			gameObject.SetActive(true);
			_group.alpha = 0f;
		}
		_group.blocksRaycasts = _group.interactable = !bark;
		_panel.localScale = Vector3.one * (bark ? BarkScale : 1f);
		_skipButton.SetActive(!bark);
		_hint.gameObject.SetActive(!bark);

		var speaker = line.Speaker;
		Color color = speaker != null ? speaker.Color : NeonPalette.Cyan;
		string name = speaker != null ? speaker.Name : string.Empty;
		_name.Text = name;
		_name.color = color;
		_text.Text = line.Text;

		var portrait = speaker != null ? speaker.Portrait : null;
		_portrait.sprite = portrait;
		_portrait.enabled = portrait != null;
		_initial.gameObject.SetActive(portrait == null);
		_initial.Text = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);
		_frame.color = portrait != null ? NeonPalette.Surface : Color.Lerp(NeonPalette.Surface, color, 0.45f);
		_frame.OutlineColor = color;

		bool right = speaker != null && speaker.OnTheRight;
		var side = new Vector2(right ? 1f : 0f, 0.5f);
		NeonUi.Place(_frame.rectTransform, side, side, new Vector2(right ? -Pad : Pad, 0f), new Vector2(Face, Face));
		var body = (RectTransform)_lineGroup.transform;
		body.offsetMin = new Vector2(right ? Pad * 2f : Face + Pad * 2.5f, 0f);
		body.offsetMax = new Vector2(right ? -(Face + Pad * 2.5f) : -Pad * 2f, 0f);
		_lineGroup.alpha = 0f;
	}

	public void Hide()
	{
		_shown = false;
		_group.blocksRaycasts = _group.interactable = false;
	}

	private void Update()
	{
		float dt = Time.unscaledDeltaTime;
		_group.alpha = Mathf.MoveTowards(_group.alpha, _shown ? 1f : 0f, FadeSpeed * dt);
		_lineGroup.alpha = Mathf.MoveTowards(_lineGroup.alpha, 1f, LineFadeSpeed * dt);
		if (!_shown && _group.alpha <= 0f)
			gameObject.SetActive(false);
	}

	private void Build()
	{
		_group = gameObject.AddComponent<CanvasGroup>();

		// The whole screen: next line.
		var catcher = new GameObject("Next", typeof(RectTransform)).AddComponent<Image>();
		catcher.transform.SetParent(transform, false);
		NeonUi.Stretch(catcher.rectTransform, 0f);
		catcher.color = Color.clear;
		var next = catcher.gameObject.AddComponent<Button>();
		next.transition = Selectable.Transition.None;
		next.navigation = new Navigation { mode = Navigation.Mode.None };
		next.onClick.AddListener(() => _next = true);

		var panel = NeonUi.Shape("Panel", transform, NeonPalette.Panel, NeonUi.PanelRadius);
		NeonUi.StylePanel(panel, NeonUi.PanelRadius, 0.92f);
		panel.raycastTarget = false;
		_panel = panel.rectTransform;
		var bottom = new Vector2(0.5f, 0f);
		NeonUi.Place(panel.rectTransform, bottom, bottom, new Vector2(0f, Margin), new Vector2(Width, Height));

		_frame = NeonUi.Shape("Face", panel.transform, NeonPalette.Surface, 28f, 3f, NeonPalette.Cyan);
		_frame.raycastTarget = false;
		_portrait = new GameObject("Portrait", typeof(RectTransform)).AddComponent<Image>();
		_portrait.transform.SetParent(_frame.transform, false);
		_portrait.preserveAspect = true;
		_portrait.raycastTarget = false;
		NeonUi.Stretch(_portrait.rectTransform, 6f);
		_initial = NeonUi.Label("Initial", _frame.transform, "?", NeonFont.Display, 96f, NeonPalette.Text);
		NeonUi.Stretch(_initial.rectTransform, 0f);

		var body = new GameObject("Line", typeof(RectTransform));
		body.transform.SetParent(panel.transform, false);
		NeonUi.Stretch((RectTransform)body.transform, 0f);
		_lineGroup = body.AddComponent<CanvasGroup>();
		_name = NeonUi.Label("Name", body.transform, string.Empty, NeonFont.Display, 30f, NeonPalette.Cyan, HorizontalAlignment.Left);
		Row(_name.rectTransform, Pad, 44f);
		_text = NeonUi.Label("Text", body.transform, string.Empty, NeonFont.Text, 34f, NeonPalette.Text, HorizontalAlignment.Left);
		_text.VerticalAlignment = VerticalAlignment.Top;
		_text.WordWrap = true;
		_text.MinFontSize = 22f;
		_text.MaxFontSize = 34f;
		_text.AutoSize = true; // a long line shrinks instead of leaving the panel
		Row(_text.rectTransform, Pad + 50f, Height - Pad * 2f - 50f - 26f);
		_hint = NeonUi.Label("Hint", body.transform, "ДАЛЕЕ", NeonFont.Text, 20f, NeonPalette.Muted, HorizontalAlignment.Right);
		Row(_hint.rectTransform, Height - Pad - 28f, 28f);

		var skip = NeonUi.Button(transform, "Skip", "ПРОПУСТИТЬ", NeonButton.Variant.Secondary, new Vector2(240f, 56f), () => _skip = true);
		_skipButton = skip.gameObject;
		var corner = new Vector2(0.5f, 0f);
		NeonUi.Place((RectTransform)skip.transform, corner, new Vector2(1f, 0f), new Vector2(Width * 0.5f, Margin + Height + 16f), new Vector2(240f, 56f));
		skip.Button.navigation = new Navigation { mode = Navigation.Mode.None };
	}

	// Full width, from the top.
	private static void Row(RectTransform rect, float top, float height)
	{
		rect.anchorMin = new Vector2(0f, 1f);
		rect.anchorMax = Vector2.one;
		rect.pivot = new Vector2(0.5f, 1f);
		rect.anchoredPosition = new Vector2(0f, -top);
		rect.sizeDelta = new Vector2(0f, height);
	}
}
