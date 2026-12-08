using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Town_Utility atlas (ArtSource/make_level_textures.py utility → Assets/Textures/Town_Utility.jpg, 1024×512): wall
	/// boxes (meter bank, grey enclosure, rusty high-voltage panel) and the condenser faces (grille, riveted panel, fan
	/// from above). Cells mirror UTILITY_CELLS; shared by the Main Street / Curfew buildings, the Dinery kitchen roof and
	/// the Cold Storage fridge compressors.
	/// </summary>
	internal static class UtilityAtlas
	{
		// Pixel rect (x0, y0, x1, y1; y down) → UV rect, 2 px inside against mip bleeding.
		private static Rect Cell(int x0, int y0, int x1, int y1) =>
			Rect.MinMaxRect((x0 + 2f) / 1024f, 1f - (y1 - 2f) / 512f, (x1 - 2f) / 1024f, 1f - (y0 + 2f) / 512f);

		public static readonly Rect Meters = Cell(0, 0, 128, 256), Enclosure = Cell(128, 0, 320, 256),
			GreySide = Cell(320, 0, 384, 256), Rust = Cell(384, 0, 584, 256), RustSide = Cell(584, 0, 648, 256),
			AcFront = Cell(648, 0, 968, 256), Fan = Cell(0, 256, 256, 512), AcSide = Cell(256, 256, 512, 448);

		/// <summary>
		/// A Lit See-Through material on the atlas (KeyLevelBuilder.Mat: created once, kept), its texture and tint
		/// re-applied on every run. <paramref name="tint"/> multiplies the photo (the condensers are beige).
		/// </summary>
		public static Material Material(string name, Color tint, float metallic = 0.2f, float smoothness = 0.35f)
		{
			var m = KeyLevelBuilder.Mat(name, tint, metallic, smoothness);
			m.SetFloat("_Metallic", metallic);
			m.SetFloat("_Smoothness", smoothness);
			LevelTextures.Apply(m, LevelTextures.TownUtility, tint);
			return m;
		}

		/// <summary>
		/// Condenser box (centre <paramref name="c"/>, half extents along right / up / forward), one fan picture per unit:
		/// top-discharge (<paramref name="topFan"/>: the fan on top, plain riveted panels all round) or side-discharge
		/// (the grille with the fan outlet on the +forward face only, plain panels on the others and the top). No bottom.
		/// </summary>
		public static void Condenser(UvMesh m, Vector3 c, Vector3 right, Vector3 forward, Vector3 half, bool topFan) =>
			m.Box(c, right, Vector3.up, forward, half, topFan ? AcSide : AcFront, AcSide, AcSide, topFan ? Fan : AcSide, null);
	}
}
