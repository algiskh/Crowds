using System;
using MPUIKIT;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Game language setting. Only the choice exists so far: it is stored (PlayerPrefs) and announced through
/// <see cref="Changed"/>, but no text is translated yet — the localisation layer subscribes here when it lands.
/// </summary>
public static class GameLanguage
{
	public readonly struct Option
	{
		public readonly string Code;   // ISO 639-1, shown on the menu button
		public readonly string Native; // the language's own name, shown in the list

		public Option(string code, string native)
		{
			Code = code;
			Native = native;
		}
	}

	private const string PrefsKey = "settings.language";

	/// <summary>Languages offered in the menu; the first one is the default.</summary>
	public static readonly Option[] Options =
	{
		new("ru", "Русский"),
		new("en", "English"),
	};

	public static event Action<string> Changed;

	public static string Current
	{
		get
		{
			string code = PlayerPrefs.GetString(PrefsKey, Options[0].Code);
			return IndexOf(code) >= 0 ? code : Options[0].Code;
		}
	}

	public static void Set(string code)
	{
		if (IndexOf(code) < 0 || code == Current)
			return;
		PlayerPrefs.SetString(PrefsKey, code);
		PlayerPrefs.Save();
		Changed?.Invoke(code);
	}

	public static int IndexOf(string code)
	{
		for (int i = 0; i < Options.Length; i++)
			if (Options[i].Code == code)
				return i;
		return -1;
	}
}

/// <summary>
/// Main menu language picker: a small pill button with the current language code (top-right corner); clicking it drops
/// a "Diner neon" card with every <see cref="GameLanguage.Options"/> entry under it (the current one in the accent
/// style). Picking one stores it and closes the list; a click anywhere else, or the button again, closes it too.
/// The list is built at runtime from the options, so adding a language is one line in <see cref="GameLanguage"/>.
/// The button is placed by Tools ▸ Crowds ▸ Neon UI ▸ Build Main Menu.
/// </summary>
public sealed class LanguageMenu : MonoBehaviour
{
	private const float ItemWidth = 220f, ItemHeight = 56f, Padding = 12f, Spacing = 8f;

	[SerializeField] private NeonButton _toggle;

	private GameObject _blocker;
	private RectTransform _list;
	private NeonButton[] _items = Array.Empty<NeonButton>();

	private void Awake()
	{
		if (_toggle == null)
			_toggle = GetComponentInChildren<NeonButton>(true);
		if (_toggle == null)
			return;
		_toggle.Button.onClick.AddListener(Toggle);
		Build();
		SetOpen(false);
	}

	private void OnEnable()
	{
		GameLanguage.Changed += OnChanged;
		Refresh();
	}

	private void OnDisable()
	{
		GameLanguage.Changed -= OnChanged;
		SetOpen(false);
	}

	private void OnChanged(string code) => Refresh();

	private void Toggle() => SetOpen(_list != null && !_list.gameObject.activeSelf);

	private void SetOpen(bool open)
	{
		if (_list == null)
			return;
		bool wasOpen = _list.gameObject.activeSelf;
		_blocker.SetActive(open);
		_list.gameObject.SetActive(open);
		if (open)
		{
			// Above the rest of the page; the blocker is just under the list and catches the click-away.
			_blocker.transform.SetAsLastSibling();
			_list.SetAsLastSibling();
			Refresh();
			int current = Mathf.Max(0, GameLanguage.IndexOf(GameLanguage.Current));
			Select(_items[current].gameObject);
		}
		else if (wasOpen && EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null &&
			EventSystem.current.currentSelectedGameObject.transform.IsChildOf(_list))
			Select(_toggle.gameObject); // gamepad focus back on the button
	}

	private void Pick(int index)
	{
		GameLanguage.Set(GameLanguage.Options[index].Code);
		SetOpen(false);
	}

	private void Refresh()
	{
		if (_toggle == null)
			return;
		string code = GameLanguage.Current;
		if (_toggle.Label != null)
			_toggle.Label.Text = code.ToUpperInvariant();
		for (int i = 0; i < _items.Length; i++)
			_items[i].SetVariant(GameLanguage.Options[i].Code == code ? NeonButton.Variant.Accent : NeonButton.Variant.Secondary);
	}

	private void Build()
	{
		var parent = transform.parent != null ? transform.parent : transform;

		// Invisible full-page catcher: a click outside the list closes it.
		_blocker = new GameObject("LanguageBlocker", typeof(RectTransform));
		_blocker.transform.SetParent(parent, false);
		NeonUi.Stretch((RectTransform)_blocker.transform, 0f);
		var catcher = _blocker.AddComponent<Image>();
		catcher.color = Color.clear;
		var close = _blocker.AddComponent<Button>();
		close.transition = Selectable.Transition.None;
		close.navigation = new Navigation { mode = Navigation.Mode.None }; // never a gamepad target
		close.onClick.AddListener(() => SetOpen(false));

		// The card, hanging under the toggle, right edges aligned.
		var options = GameLanguage.Options;
		float height = Padding * 2f + options.Length * ItemHeight + (options.Length - 1) * Spacing;
		var card = NeonUi.Shape("LanguageList", parent, Color.white, 28f);
		NeonUi.StylePanel(card, 28f, 0.95f);
		_list = card.rectTransform;
		var toggleRect = (RectTransform)_toggle.transform;
		_list.anchorMin = _list.anchorMax = toggleRect.anchorMin;
		_list.pivot = new Vector2(1f, 1f);
		_list.sizeDelta = new Vector2(ItemWidth + Padding * 2f, height);
		Vector2 toggleTopRight = toggleRect.anchoredPosition + new Vector2(
			(1f - toggleRect.pivot.x) * toggleRect.rect.width, (1f - toggleRect.pivot.y) * toggleRect.rect.height);
		_list.anchoredPosition = toggleTopRight - new Vector2(0f, toggleRect.rect.height + 10f);

		var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
		int pad = Mathf.RoundToInt(Padding);
		layout.padding = new RectOffset(pad, pad, pad, pad);
		layout.spacing = Spacing;
		layout.childControlWidth = layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		_items = new NeonButton[options.Length];
		for (int i = 0; i < options.Length; i++)
		{
			int index = i;
			var item = NeonUi.Button(_list, $"Lang_{options[i].Code}", options[i].Native, NeonButton.Variant.Secondary,
				new Vector2(ItemWidth, ItemHeight), () => Pick(index), NeonFont.Text, 19f);
			if (!item.TryGetComponent<LayoutElement>(out var element))
				element = item.gameObject.AddComponent<LayoutElement>();
			element.minHeight = element.preferredHeight = ItemHeight;
			_items[i] = item;
		}
		// Gamepad: the list is a closed loop while open.
		for (int i = 0; i < _items.Length; i++)
			_items[i].Button.navigation = new Navigation
			{
				mode = Navigation.Mode.Explicit,
				selectOnUp = _items[(i + _items.Length - 1) % _items.Length].Button,
				selectOnDown = _items[(i + 1) % _items.Length].Button,
			};
	}

	private static void Select(GameObject go)
	{
		if (EventSystem.current != null)
			EventSystem.current.SetSelectedGameObject(go);
	}
}
