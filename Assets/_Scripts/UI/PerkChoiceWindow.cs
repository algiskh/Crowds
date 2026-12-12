using System.Collections.Generic;
using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Perk pick between stages (Docs/PerkFeature.md): dimmed screen, title, a row of up to 3 "Diner neon" cards
/// (NeonButton bodies, not pills: rarity chip, round icon badge, name, description, stack pips) and the
/// "reroll for an ad" pill. Built at runtime like <see cref="PauseMenu"/>; ECS.PerkSystem owns the pause and reads
/// the clicks back through <see cref="ConsumeChoice"/> / <see cref="ConsumeReroll"/>. Common cards are violet
/// (Secondary), rare ones pink (Accent).
/// </summary>
public sealed class PerkChoiceWindow : MonoBehaviour
{
	// Above gameplay UI and under the pause menu (900) / fail veil (1000).
	private const int SortingOrder = 880;
	private const int MaxCards = 3;
	private static readonly Vector2 CardSize = new(360f, 470f);
	private const float CardSpacing = 44f;
	private static readonly Vector2 RerollSize = new(640f, 108f);
	private const float CardRadius = 32f;
	private const float IconBadge = 132f;
	private static readonly Color DimColor = NeonPalette.WithAlpha(NeonPalette.Shade, 0.72f);

	// Appear animation (unscaled time: the world is frozen while the window is open).
	private const float DimFadeTime = 0.18f;
	private const float HeaderDelay = 0.04f, HeaderTime = 0.3f;
	private const float CardDelay = 0.12f, CardStagger = 0.07f, CardTime = 0.38f;
	private const float FooterDelay = 0.35f, FooterTime = 0.25f;
	// Clicks are ignored until the cards have (almost) landed: no accidental pick by a held fire/tap.
	private const float InputDelay = 0.3f;

	private sealed class Card
	{
		public GameObject Root;
		public Button Button;
		public NeonButton Neon;
		public UniText Rarity;
		public MPImage Badge;
		public Image Icon;
		public UniText Title;
		public UniText Description;
		public UniText Value;
		public UniText Stacks;
	}

	private Canvas _canvas;
	private RectTransform _row;
	private readonly List<Card> _cards = new();
	private NeonButton _reroll;
	private UniText _rerollHint;
	private int _choice = -1;
	private bool _rerollRequested;
	private Image _dim;
	private RectTransform _header;
	private RectTransform _footer;
	private AudioSource _audio;
	private AudioClip _appearSound;
	private float _shownAt = float.NegativeInfinity;
	private bool _animating;

	public bool IsOpen => _canvas != null && _canvas.enabled;

	/// <param name="appearSound">Played (2D, unscaled) when the cards pop in — the bonus pickup "Collect".</param>
	public static PerkChoiceWindow Create(AudioClip appearSound = null)
	{
		var go = new GameObject("PerkChoiceWindow");
		var window = go.AddComponent<PerkChoiceWindow>();
		window._appearSound = appearSound;
		window.Build();
		window.Hide();
		return window;
	}

	/// <summary>Index of the clicked card once, else −1.</summary>
	public int ConsumeChoice()
	{
		if (Time.unscaledTime - _shownAt < InputDelay)
			_choice = -1;
		int choice = _choice;
		_choice = -1;
		return choice;
	}

	public bool ConsumeReroll()
	{
		bool requested = _rerollRequested;
		_rerollRequested = false;
		return requested;
	}

	/// <param name="heldGun">Name of the gun in hands (the Favourite Weapon card names it).</param>
	public void Show(IReadOnlyList<PerkConfig> offer, IReadOnlyDictionary<string, int> stacks, bool canReroll,
		bool rerollLeft, string heldGun = null)
	{
		_choice = -1;
		_rerollRequested = false;
		for (int i = 0; i < _cards.Count; i++)
		{
			bool used = i < offer.Count;
			_cards[i].Root.SetActive(used);
			if (used)
				Fill(_cards[i], offer[i], stacks != null && stacks.TryGetValue(offer[i].Id, out int taken) ? taken : 0, heldGun);
		}

		_reroll.gameObject.SetActive(rerollLeft);
		_reroll.Button.interactable = canReroll;
		_rerollHint.gameObject.SetActive(rerollLeft);
		_rerollHint.Text = canReroll ? "одна попытка за выбор" : "сейчас недоступно";
		LinkNavigation(offer.Count, rerollLeft);

		_canvas.enabled = true;
		StartAppear();
		if (EventSystem.current != null && offer.Count > 0)
			EventSystem.current.SetSelectedGameObject(_cards[Mathf.Min(1, offer.Count - 1)].Root); // middle card
	}

	public void SetRerollBusy(bool busy)
	{
		_reroll.Button.interactable = !busy;
		if (busy)
			_rerollHint.Text = "загрузка...";
	}

	public void Hide()
	{
		_choice = -1;
		_rerollRequested = false;
		_canvas.enabled = false;
		_animating = false;
		if (EventSystem.current != null)
			EventSystem.current.SetSelectedGameObject(null);
	}

	// ---------------------------------------------------------------- appear

	private void StartAppear()
	{
		_shownAt = Time.unscaledTime;
		_animating = true;
		Animate(0f);
		if (_silentAppears > 0)
			_silentAppears--;
		else
			PlayCue();
	}

	private int _silentAppears;

	/// <summary>
	/// The bonus pickup sound right now (2D, plays through the pause), e.g. when a campaign perk card is picked up;
	/// the window's next appear stays silent so the cue isn't heard twice.
	/// </summary>
	public void PlayPickupCue()
	{
		PlayCue();
		_silentAppears++;
	}

	private void PlayCue()
	{
		if (_audio != null && _appearSound != null)
			_audio.PlayOneShot(_appearSound);
	}

	private void Update()
	{
		if (_animating)
			Animate(Time.unscaledTime - _shownAt);
	}

	// Dim fades in, the header drops in, the cards pop 0 → 1 one after another with a small overshoot, the reroll
	// row follows. Only localScale / colour alpha change: the HorizontalLayoutGroup isn't rebuilt.
	private void Animate(float t)
	{
		var dim = DimColor;
		dim.a *= Mathf.Clamp01(t / DimFadeTime);
		_dim.color = dim;
		_header.localScale = Vector3.one * EaseOutBack(Progress(t, HeaderDelay, HeaderTime), 1.2f);
		_footer.localScale = Vector3.one * EaseOutBack(Progress(t, FooterDelay, FooterTime), 1.2f);
		for (int i = 0; i < _cards.Count; i++)
		{
			float k = Progress(t, CardDelay + CardStagger * i, CardTime);
			_cards[i].Root.transform.localScale = Vector3.one * EaseOutBack(k, 1.7f);
		}
		if (t >= FooterDelay + FooterTime && t >= CardDelay + CardStagger * (_cards.Count - 1) + CardTime)
			_animating = false;
	}

	private static float Progress(float t, float delay, float duration) => Mathf.Clamp01((t - delay) / duration);

	// 0 → 1 with an overshoot of about overshoot·10 % before settling.
	private static float EaseOutBack(float x, float overshoot)
	{
		float c3 = overshoot + 1f;
		float u = x - 1f;
		return 1f + c3 * u * u * u + overshoot * u * u;
	}

	// ---------------------------------------------------------------- content

	private static void Fill(Card card, PerkConfig perk, int taken, string heldGun)
	{
		bool rare = perk.Rarity == PerkRarity.Rare;
		Color accent = rare ? NeonPalette.Pink : NeonPalette.Cyan;
		Color accentLight = rare ? NeonPalette.PinkLight : NeonPalette.CyanLight;

		card.Neon.SetVariant(rare ? NeonButton.Variant.Accent : NeonButton.Variant.Secondary);
		card.Rarity.Text = rare ? "РЕДКОЕ" : "ОБЫЧНОЕ";
		card.Rarity.color = accentLight;
		card.Badge.OutlineColor = accent;
		card.Badge.color = rare ? NeonPalette.PinkDeep : NeonPalette.Panel;
		var icon = perk.IconAt(Mathf.Min(taken + 1, perk.MaxStacks)); // the level this pick gives
		card.Icon.sprite = icon;
		card.Icon.enabled = icon != null;
		card.Icon.color = accentLight;
		card.Title.Text = perk.Title;
		card.Description.Text = perk.Stat == PerkStat.FavoriteWeapon && !string.IsNullOrEmpty(heldGun)
			? $"{heldGun} — твоё любимое оружие: другое больше не выпадает до конца забега"
			: perk.Description;
		// Actual numbers for this pick (PerkConfig.LevelFormat): "0.5 → 1 HP в секунду" on the 2nd level.
		card.Value.Text = perk.DescribeLevel(taken) ?? "";
		card.Value.color = accentLight;
		card.Stacks.Text = perk.MaxStacks > 1 ? StackPips(taken, perk.MaxStacks) : "";
		card.Stacks.color = accentLight;
	}

	// "уровень 2 / 3": the stack this pick gives out of the max (glyph-safe for the Manrope stack).
	private static string StackPips(int taken, int max) => $"уровень {Mathf.Min(taken + 1, max)} / {max}";

	private void LinkNavigation(int cards, bool reroll)
	{
		for (int i = 0; i < cards; i++)
		{
			var nav = new Navigation
			{
				mode = Navigation.Mode.Explicit,
				selectOnLeft = _cards[(i + cards - 1) % cards].Button,
				selectOnRight = _cards[(i + 1) % cards].Button,
				selectOnDown = reroll ? _reroll.Button : null,
			};
			_cards[i].Button.navigation = nav;
		}
		_reroll.Button.navigation = new Navigation
		{
			mode = Navigation.Mode.Explicit,
			selectOnUp = cards > 0 ? _cards[Mathf.Min(1, cards - 1)].Button : null,
		};
	}

	// ---------------------------------------------------------------- build

	private void Build()
	{
		_canvas = gameObject.AddComponent<Canvas>();
		_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		_canvas.sortingOrder = SortingOrder;
		NeonUi.Scaler(gameObject);
		gameObject.AddComponent<GraphicRaycaster>();
		EnsureEventSystem();

		// Full-screen dim, also swallows clicks.
		var dimGo = new GameObject("Dim", typeof(RectTransform));
		dimGo.transform.SetParent(transform, false);
		var dim = dimGo.AddComponent<Image>();
		dim.color = DimColor;
		NeonUi.Stretch(dim.rectTransform, 0f);
		_dim = dim;

		_audio = gameObject.AddComponent<AudioSource>();
		_audio.playOnAwake = false;
		_audio.spatialBlend = 0f;
		_audio.ignoreListenerPause = true;

		var center = new Vector2(0.5f, 0.5f);
		// Title + subtitle and reroll + hint are grouped so each pair scales from its own centre.
		_header = Group("Header", new Vector2(0f, 335f));
		_footer = Group("Footer", new Vector2(0f, -326f));
		var title = NeonUi.Label("Title", _header, "ВЫБЕРИ УЛУЧШЕНИЕ", NeonFont.Display, 44f, NeonPalette.CyanLight);
		NeonUi.Place(title.rectTransform, center, center, new Vector2(0f, 25f), new Vector2(1400f, 64f));
		var subtitle = NeonUi.Label("Subtitle", _header, "Стадия пройдена · действует до конца забега",
			NeonFont.TextRegular, 20f, NeonPalette.Muted);
		NeonUi.Place(subtitle.rectTransform, center, center, new Vector2(0f, -25f), new Vector2(1400f, 30f));

		var rowGo = new GameObject("Cards", typeof(RectTransform));
		rowGo.transform.SetParent(transform, false);
		_row = NeonUi.Place((RectTransform)rowGo.transform, center, center, new Vector2(0f, 10f),
			new Vector2(CardSize.x * MaxCards + CardSpacing * (MaxCards - 1), CardSize.y));
		var layout = rowGo.AddComponent<HorizontalLayoutGroup>();
		layout.spacing = CardSpacing;
		layout.childAlignment = TextAnchor.MiddleCenter;
		layout.childControlWidth = layout.childControlHeight = true;
		layout.childForceExpandWidth = layout.childForceExpandHeight = false;

		for (int i = 0; i < MaxCards; i++)
			_cards.Add(BuildCard(i));

		_reroll = NeonUi.Button(_footer, "Reroll", "ПЕРЕБРОСИТЬ", NeonButton.Variant.Secondary,
			RerollSize, () => _rerollRequested = true, NeonFont.Display, 32f);
		NeonUi.Place((RectTransform)_reroll.transform, center, center, new Vector2(0f, 4f), RerollSize);
		AdsBadge.Set(_reroll, true);
		_rerollHint = NeonUi.Label("RerollHint", _footer, "", NeonFont.TextRegular, 16f, NeonPalette.Muted);
		NeonUi.Place(_rerollHint.rectTransform, center, center, new Vector2(0f, -76f), new Vector2(600f, 26f));
	}

	private RectTransform Group(string name, Vector2 position)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(transform, false);
		var center = new Vector2(0.5f, 0.5f);
		return NeonUi.Place((RectTransform)go.transform, center, center, position, new Vector2(1400f, 120f));
	}

	private Card BuildCard(int index)
	{
		var go = new GameObject($"Card{index}", typeof(RectTransform));
		go.transform.SetParent(_row, false);
		((RectTransform)go.transform).sizeDelta = CardSize;
		var element = go.AddComponent<LayoutElement>();
		element.preferredWidth = element.minWidth = CardSize.x;
		element.preferredHeight = element.minHeight = CardSize.y;
		var button = go.AddComponent<Button>();
		int captured = index;
		button.onClick.AddListener(() => _choice = captured);
		var neon = NeonUi.Convert(button, NeonButton.Variant.Secondary, NeonFont.Text, pill: false, radius: CardRadius);

		var card = new Card { Root = go, Button = button, Neon = neon };
		var top = new Vector2(0.5f, 1f);

		card.Rarity = NeonUi.Label("Rarity", go.transform, "", NeonFont.TextStrong, 15f, NeonPalette.CyanLight);
		NeonUi.Place(card.Rarity.rectTransform, top, top, new Vector2(0f, -30f), new Vector2(CardSize.x - 40f, 22f));

		card.Badge = NeonUi.Shape("Badge", go.transform, NeonPalette.Panel, IconBadge * 0.5f, NeonUi.StrokeWidth,
			NeonPalette.Cyan);
		card.Badge.raycastTarget = false;
		NeonUi.Place(card.Badge.rectTransform, top, top, new Vector2(0f, -66f), Vector2.one * IconBadge);

		var iconGo = new GameObject("Icon", typeof(RectTransform));
		iconGo.transform.SetParent(card.Badge.transform, false);
		card.Icon = iconGo.AddComponent<Image>();
		card.Icon.preserveAspect = true;
		card.Icon.raycastTarget = false;
		NeonUi.Stretch(card.Icon.rectTransform, 26f);

		// Fixed boxes top to bottom (title / description / value / level), each text shrinks to fit its own box
		// (UniText AutoSize) instead of running into the next one: long descriptions and "сейчас → будет" lines.
		card.Title = NeonUi.Label("Title", go.transform, "", NeonFont.Display, 25f, NeonPalette.Text);
		card.Title.WordWrap = true;
		AutoSize(card.Title, 18f, 25f);
		NeonUi.Place(card.Title.rectTransform, top, top, new Vector2(0f, -224f), new Vector2(CardSize.x - 40f, 62f));

		card.Description = NeonUi.Label("Description", go.transform, "", NeonFont.TextRegular, 19f, NeonPalette.Muted);
		card.Description.VerticalAlignment = VerticalAlignment.Middle;
		card.Description.WordWrap = true;
		AutoSize(card.Description, 13f, 19f);
		NeonUi.Place(card.Description.rectTransform, top, top, new Vector2(0f, -290f), new Vector2(CardSize.x - 48f, 86f));

		card.Value = NeonUi.Label("Value", go.transform, "", NeonFont.TextStrong, 19f, NeonPalette.CyanLight);
		card.Value.VerticalAlignment = VerticalAlignment.Middle;
		card.Value.WordWrap = true;
		AutoSize(card.Value, 13f, 19f);
		NeonUi.Place(card.Value.rectTransform, top, top, new Vector2(0f, -382f), new Vector2(CardSize.x - 40f, 44f));

		card.Stacks = NeonUi.Label("Stacks", go.transform, "", NeonFont.Text, 18f, NeonPalette.CyanLight);
		var bottom = new Vector2(0.5f, 0f);
		NeonUi.Place(card.Stacks.rectTransform, bottom, bottom, new Vector2(0f, 14f), new Vector2(CardSize.x - 40f, 28f));
		return card;
	}

	// Shrink-to-fit inside the label's rect (set after NeonUi.Label, which turns AutoSize off for an explicit size).
	private static void AutoSize(UniText label, float min, float max)
	{
		label.MinFontSize = min;
		label.MaxFontSize = max;
		label.AutoSize = true;
	}

	private static void EnsureEventSystem()
	{
		if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
			return;
		new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
	}
}
