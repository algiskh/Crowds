using UnityEngine;

/// <summary>
/// Colour tokens of the "Diner neon" UI style (Docs/Mockups/MainMenu/README.md, style B): night violet surfaces,
/// cyan / pink neon accents, light only on accents (no gradients). Used by the runtime-built UI and by the
/// editor restyler (Tools ▸ Crowds ▸ Neon UI) for the scene/prefab UI.
/// </summary>
public static class NeonPalette
{
	public static readonly Color Background = Hex(0x120E1F);
	public static readonly Color Shade = Hex(0x0C0916);
	public static readonly Color Panel = Hex(0x171228);
	public static readonly Color Surface = Hex(0x1D1730);
	public static readonly Color SurfaceHover = Hex(0x271F40);
	public static readonly Color Stroke = Hex(0x3A2F57);
	public static readonly Color StrokeLight = Hex(0x5B5478);

	public static readonly Color Cyan = Hex(0x3FE0D0);
	public static readonly Color CyanLight = Hex(0x8FF3EA);
	public static readonly Color Pink = Hex(0xFF4F9A);
	public static readonly Color PinkLight = Hex(0xFFB3D3);
	public static readonly Color PinkPale = Hex(0xFFE3F0);
	public static readonly Color PinkDeep = Hex(0x2A1530);
	public static readonly Color PinkDeepHover = Hex(0x3C1A42);
	public static readonly Color Ammo = Hex(0xFFD166);
	public static readonly Color AmmoDeep = Hex(0x2E2416);

	public static readonly Color Text = Hex(0xF2EEFA);
	public static readonly Color Muted = Hex(0xA9A0C2);

	/// <summary>Frosted-glass tint over the blurred snapshot: the panel colour, see-through enough to show the blur.</summary>
	public static readonly Color GlassTint = WithAlpha(Panel, 0.62f);

	public static Color WithAlpha(Color color, float alpha)
	{
		color.a = alpha;
		return color;
	}

	public static Color Hex(int rgb, float alpha = 1f) =>
		new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
}
