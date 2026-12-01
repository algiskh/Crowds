using LightSide;
using MPUIKIT;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Builders for the "Diner neon" UI elements (MPImage shapes + UniText), shared by the runtime-built UI
/// (PauseMenu, LoadingScreen, ObjectiveBanner, MainMenuController extras) and the editor restyler
/// (Tools ▸ Crowds ▸ Neon UI). Shape rules from the mockup: rectangles with a 2 px outline, pills = radius half the
/// height, neon glow = a second, larger MPImage behind with a wide falloff; no gradients.
/// </summary>
public static class NeonUi
{
	public const float PanelRadius = 36f;
	public const float StrokeWidth = 2f;

	// ---------------------------------------------------------------- shapes

	public static MPImage Shape(string name, Transform parent, Color color, float radius, float outline = 0f,
		Color outlineColor = default)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var image = go.AddComponent<MPImage>();
		image.DrawShape = DrawShape.Rectangle;
		SetRadius(image, radius);
		image.StrokeWidth = 0f;
		image.OutlineWidth = outline;
		image.OutlineColor = outlineColor;
		image.FalloffDistance = 1f;
		image.color = color;
		return image;
	}

	public static void SetRadius(MPImage image, float radius)
	{
		if (image == null)
			return;
		image.DrawShape = DrawShape.Rectangle;
		var rectangle = image.Rectangle;
		rectangle.CornerRadius = new Vector4(radius, radius, radius, radius);
		image.Rectangle = rectangle;
	}

	/// <summary>Panel / card: dark violet fill, 2 px violet outline, rounded.</summary>
	public static void StylePanel(MPImage panel, float radius = PanelRadius, float alpha = 0.86f)
	{
		if (panel == null)
			return;
		panel.sprite = null;
		panel.type = Image.Type.Simple;
		SetRadius(panel, radius);
		panel.StrokeWidth = 0f;
		panel.OutlineWidth = StrokeWidth;
		panel.OutlineColor = NeonPalette.Stroke;
		panel.FalloffDistance = 1f;
		panel.color = NeonPalette.WithAlpha(NeonPalette.Panel, alpha);
	}

	/// <summary>
	/// Soft neon halo behind <paramref name="target"/>: an MPImage <paramref name="spread"/> px larger on every side,
	/// with a falloff as wide, so it fades out from the target's edge. Placed as the target's previous sibling (outside
	/// any layout of the target's own children) and ignored by a parent layout group.
	/// </summary>
	public static MPImage GlowBehind(RectTransform target, Color color, float alpha, float radius,
		float spread = NeonButton.GlowSpread)
	{
		var glow = Shape(target.name + "_Glow", target.parent, NeonPalette.WithAlpha(color, alpha), radius + spread);
		glow.FalloffDistance = spread * 1.6f;
		glow.raycastTarget = false;
		glow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
		var rect = glow.rectTransform;
		rect.SetSiblingIndex(target.GetSiblingIndex());
		rect.anchorMin = target.anchorMin;
		rect.anchorMax = target.anchorMax;
		rect.pivot = target.pivot;
		rect.anchoredPosition = target.anchoredPosition;
		rect.sizeDelta = target.sizeDelta + Vector2.one * (spread * 2f);
		return glow;
	}

	/// <summary>Halo as a stretched child (first sibling) of <paramref name="parent"/> — follows the parent's size.</summary>
	public static MPImage GlowChild(RectTransform parent, Color color, float alpha, float radius,
		float spread = NeonButton.GlowSpread)
	{
		var glow = Shape("Glow", parent, NeonPalette.WithAlpha(color, alpha), radius + spread);
		glow.FalloffDistance = spread * 1.6f;
		glow.raycastTarget = false;
		glow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
		var rect = glow.rectTransform;
		rect.SetAsFirstSibling();
		Stretch(rect, -spread);
		return glow;
	}

	// ---------------------------------------------------------------- text

	public static UniText Label(string name, Transform parent, string text, NeonFont font, float size, Color color,
		HorizontalAlignment align = HorizontalAlignment.Center)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var label = go.AddComponent<UniText>();
		StyleLabel(label, font, size, color, align);
		label.raycastTarget = false;
		label.Text = text;
		return label;
	}

	public static void StyleLabel(UniText label, NeonFont font, float size, Color color,
		HorizontalAlignment align = HorizontalAlignment.Center)
	{
		if (label == null)
			return;
		if (!NeonTheme.Apply(label, font))
			BorrowFont(label);
		if (size > 0f)
		{
			label.AutoSize = false; // an explicit size wins over the label's old auto-size range
			label.FontSize = size;
		}
		label.HorizontalAlignment = align;
		label.VerticalAlignment = VerticalAlignment.Middle;
		label.color = color;
	}

	/// <summary>No theme: borrow the font from a label already in the scene (the old runtime-UI fallback).</summary>
	public static void BorrowFont(UniText label)
	{
		if (label.FontStack != null)
			return;
		foreach (var candidate in Object.FindObjectsByType<UniText>(FindObjectsInactive.Include, FindObjectsSortMode.None))
		{
			if (candidate == label || candidate.FontStack == null)
				continue;
			label.FontStack = candidate.FontStack;
			if (candidate.Appearance != null)
			{
				try { label.Appearance = candidate.Appearance; }
				catch (System.NullReferenceException) { /* provider not created yet — the value is kept */ }
			}
			return;
		}
#if UNITY_EDITOR
		if (UniTextSettings.DefaultFontStack != null)
			label.FontStack = UniTextSettings.DefaultFontStack;
#endif
	}

	// ---------------------------------------------------------------- buttons

	/// <summary>New pill button (root: Button + LayoutElement of <paramref name="size"/>; children Glow, Body, Label).</summary>
	public static NeonButton Button(Transform parent, string name, string text, NeonButton.Variant variant,
		Vector2 size, UnityAction onClick, NeonFont font = NeonFont.Text, float fontSize = 0f)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var rect = (RectTransform)go.transform;
		rect.sizeDelta = size;
		var layout = go.AddComponent<LayoutElement>();
		layout.preferredWidth = size.x;
		layout.preferredHeight = size.y;
		layout.minHeight = size.y;
		var button = go.AddComponent<Button>();
		if (onClick != null)
			button.onClick.AddListener(onClick);

		if (fontSize <= 0f)
			fontSize = variant == NeonButton.Variant.Primary ? size.y * 0.3f : size.y * 0.32f;
		if (variant == NeonButton.Variant.Primary && font == NeonFont.Text)
			font = NeonFont.Display;
		var label = Label("Label", go.transform, text, font, fontSize, NeonPalette.Text);
		Stretch(label.rectTransform, 0f);
		return Decorate(button, variant, label);
	}

	/// <summary>
	/// Turns an existing button into a neon pill: its own Image/MPImage is removed, Glow and Body children are added
	/// under the existing content, the first UniText child becomes the label (font role <paramref name="font"/>).
	/// Idempotent: a button that already has a NeonButton just switches variant/font.
	/// </summary>
	/// <param name="radius">Fixed corner radius when <paramref name="pill"/> is off (list rows, tiles).</param>
	public static NeonButton Convert(Button button, NeonButton.Variant variant, NeonFont font, float fontSize = 0f,
		bool pill = true, float radius = 24f)
	{
		if (button == null)
			return null;
		var label = button.GetComponentInChildren<UniText>(true);
		if (label != null)
		{
			StyleLabel(label, font, fontSize, NeonPalette.Text, label.HorizontalAlignment);
			if (variant == NeonButton.Variant.Primary)
				NeonTheme.Apply(label, NeonFont.Display);
		}

		var existing = button.GetComponent<NeonButton>();
		if (existing != null)
		{
			var oldBody = button.transform.Find("Body");
			var oldGlow = button.transform.Find("Glow");
			existing.Setup(variant, oldBody != null ? oldBody.GetComponent<MPImage>() : null,
				oldGlow != null ? oldGlow.GetComponent<MPImage>() : null, label, pill);
			if (!pill)
				FixRadius(existing, radius);
			return existing;
		}

		var own = button.GetComponent<Graphic>();
		if (own != null)
		{
			if (Application.isPlaying)
				Object.Destroy(own);
			else
				Object.DestroyImmediate(own, true);
		}
		var neon = Decorate(button, variant, label, pill);
		if (!pill)
			FixRadius(neon, radius);
		return neon;
	}

	private static void FixRadius(NeonButton neon, float radius)
	{
		var body = neon.transform.Find("Body");
		var glow = neon.transform.Find("Glow");
		if (body != null)
			SetRadius(body.GetComponent<MPImage>(), radius);
		if (glow != null)
			SetRadius(glow.GetComponent<MPImage>(), radius + NeonButton.GlowSpread);
	}

	private static NeonButton Decorate(Button button, NeonButton.Variant variant, UniText label, bool pill = true)
	{
		var rect = (RectTransform)button.transform;
		var body = Shape("Body", rect, NeonPalette.Surface, 0f, StrokeWidth, NeonPalette.Stroke);
		body.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
		Stretch(body.rectTransform, 0f);
		body.rectTransform.SetAsFirstSibling();
		var glow = GlowChild(rect, NeonPalette.Cyan, 0f, 0f); // first sibling → behind the body
		glow.name = "Glow";

		var neon = button.GetComponent<NeonButton>();
		if (neon == null)
			neon = button.gameObject.AddComponent<NeonButton>();
		neon.Setup(variant, body, glow, label, pill);
		return neon;
	}

	// ---------------------------------------------------------------- layout

	public static void Stretch(RectTransform rect, float inset)
	{
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.offsetMin = new Vector2(inset, inset);
		rect.offsetMax = new Vector2(-inset, -inset);
	}

	public static RectTransform Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
	{
		rect.anchorMin = rect.anchorMax = anchor;
		rect.pivot = pivot;
		rect.anchoredPosition = position;
		rect.sizeDelta = size;
		return rect;
	}

	public static CanvasScaler Scaler(GameObject canvasObject)
	{
		var scaler = canvasObject.GetComponent<CanvasScaler>();
		if (scaler == null)
			scaler = canvasObject.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;
		return scaler;
	}
}
