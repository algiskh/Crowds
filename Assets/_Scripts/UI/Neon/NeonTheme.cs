using LightSide;
using UnityEngine;

/// <summary>Font roles of the neon style.</summary>
public enum NeonFont
{
	/// <summary>Unbounded ExtraBold — logo, window titles, primary buttons.</summary>
	Display,
	/// <summary>Unbounded Medium — big numbers (timer, ammo, records).</summary>
	Numbers,
	/// <summary>Golos Text Bold — buttons, list rows.</summary>
	Text,
	/// <summary>Golos Text ExtraBold — small caps captions, chips.</summary>
	TextStrong,
	/// <summary>Golos Text Medium — body text, hints.</summary>
	TextRegular,
}

/// <summary>
/// Fonts of the "Diner neon" UI (UniText font stacks, one static weight each) + the UniText appearance to use with
/// them. Lives in <c>Resources/NeonTheme.asset</c> so runtime-built UI (pause menu, loading curtain, objective banner)
/// gets fonts in a player build too — UniText's own defaults are editor-only. Created by
/// Tools ▸ Crowds ▸ Neon UI ▸ Import Fonts. Colours are in <see cref="NeonPalette"/>.
/// </summary>
[CreateAssetMenu(fileName = "NeonTheme", menuName = "Crowds/UI/Neon Theme")]
public sealed class NeonTheme : ScriptableObject
{
	public const string ResourcePath = "NeonTheme";

	[SerializeField] private UniTextFontStack _display;
	[SerializeField] private UniTextFontStack _numbers;
	[SerializeField] private UniTextFontStack _text;
	[SerializeField] private UniTextFontStack _textStrong;
	[SerializeField] private UniTextFontStack _textRegular;
	[SerializeField, Tooltip("UniText appearance (material settings) used with these fonts. Empty: keep the label's.")]
	private UniTextAppearance _appearance;

	private static NeonTheme _current;
	private static bool _missingLogged;

	/// <summary>The theme from Resources, or null (fonts are then left as they are).</summary>
	public static NeonTheme Current
	{
		get
		{
			if (_current == null)
			{
				_current = Resources.Load<NeonTheme>(ResourcePath);
				if (_current == null && !_missingLogged)
				{
					_missingLogged = true;
					Debug.LogWarning("[NeonTheme] Resources/NeonTheme.asset not found — run Tools ▸ Crowds ▸ Neon UI ▸ Import Fonts.");
				}
			}
			return _current;
		}
	}

	public UniTextAppearance Appearance => _appearance;

	public UniTextFontStack Get(NeonFont font) => font switch
	{
		NeonFont.Display => _display,
		NeonFont.Numbers => _numbers ? _numbers : _display,
		NeonFont.Text => _text,
		NeonFont.TextStrong => _textStrong ? _textStrong : _text,
		NeonFont.TextRegular => _textRegular ? _textRegular : _text,
		_ => _text,
	};

	/// <summary>Puts the role's font (and the theme appearance) on <paramref name="label"/>. False if there's no theme/font.</summary>
	public static bool Apply(UniText label, NeonFont font)
	{
		var theme = Current;
		var stack = theme != null ? theme.Get(font) : null;
		if (label == null || stack == null)
			return false;
		label.FontStack = stack;
		if (theme.Appearance != null && label.Appearance != theme.Appearance)
		{
			try { label.Appearance = theme.Appearance; }
			catch (System.NullReferenceException) { /* provider not created yet — the value is kept */ }
		}
		return true;
	}

#if UNITY_EDITOR
	public void EditorAssign(UniTextFontStack display, UniTextFontStack numbers, UniTextFontStack text,
		UniTextFontStack textStrong, UniTextFontStack textRegular, UniTextAppearance appearance)
	{
		_display = display;
		_numbers = numbers;
		_text = text;
		_textStrong = textStrong;
		_textRegular = textRegular;
		if (appearance != null)
			_appearance = appearance;
	}
#endif
}
