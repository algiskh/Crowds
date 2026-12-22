using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Small "what is it made of" textures for the level builders (Assets/Textures, power-of-two, low detail — the
	/// raw sources live outside Assets in ArtSource/Textures). <see cref="Apply"/> pins the importer to a small max
	/// size with mipmaps, block compression and repeat wrap, then puts the texture on a Lit (See-Through) material.
	/// </summary>
	internal static class LevelTextures
	{
		private const string Folder = "Assets/Textures";
		internal const string Ice = Folder + "/Ice.jpg";                         // seamless, 512
		internal const string CardboardMarked = Folder + "/Cardboard_Marked.jpg"; // box side with handling marks, 512×256
		internal const string CardboardPlain = Folder + "/Cardboard_Plain.jpg";   // 256
		internal const string PlasticWrap = Folder + "/Plastic_Wrap.jpg";         // grey film, tinted per material, 256
		internal const string PalletWood = Folder + "/Pallet_Wood.jpg";           // pallet top, 256
		// Suburb houses — greyscale, tinted per material; seamless on both axes, 256. The houses have metric planar
		// UVs (SuburbBuilder.PlanarUVs), so the material tiling = 1 / metres per tile.
		internal const string SidingLap = Folder + "/Siding_Lap.jpg";             // clapboard, 8 boards per tile
		internal const string SidingPanel = Folder + "/Siding_Panel.jpg";         // wide panels, 2 per tile
		internal const string Stucco = Folder + "/Stucco.jpg";                    // rough render
		internal const string RoofShingles = Folder + "/Roof_Shingles.jpg";       // shingles, 8 rows per tile
		internal const string WoodPaintedWhite = Folder + "/Wood_PaintedWhite.jpg"; // old white-painted boards, grain along V (ArtSource/make_level_textures.py)
		// Level surfaces (LevelSurfaces, made by ArtSource/make_level_textures.py from Assets/REFs), seamless, 512.
		// Used with world UVs (_CROWDS_WORLD_UV): tiling = 1 / metres per texture.
		internal const string Concrete = Folder + "/Concrete.jpg";               // smooth cast concrete, greyscale
		internal const string Asphalt = Folder + "/Asphalt.jpg";                 // fine aggregate, greyscale
		internal const string TileWhite = Folder + "/Tile_White.jpg";            // 8×8 square tiles, greyscale
		internal const string TileBroken = Folder + "/Tile_Broken.jpg";          // 8×8 glazed tiles, some broken; colour
		internal const string Snow = Folder + "/Snow.jpg";                       // fresh snow, greyscale (winter level)
		// Lawn grass (ArtSource/make_level_textures.py `grass`, ref Assets/REFs/Textures/grass.jpg): 256, colour divided by its mean
		// (≈ grey on average, a hint of hue variation), tinted per material — LevelSurfaces.ApplyGrass.
		internal const string Grass = Folder + "/Grass.jpg";
		// Hedge leaves (make_level_textures.py `hedge`, ArtSource/Textures/bush.jpg): 256, colour-neutralised like the
		// grass, tinted per material — Suburb_Hedge / Suburb_HedgeTop via LevelSurfaces.ApplyStreet.
		internal const string Hedge = Folder + "/Hedge.jpg";
		// Main Street (TownLevelBuilder) + Dinery: ArtSource/make_level_textures.py from ArtSource/Textures. World UVs.
		internal const string BrickRed = Folder + "/Brick_Red.jpg";               // old red brick, colour, 512
		internal const string BrickPainted = Folder + "/Brick_Painted.jpg";       // painted brick, greyscale (tinted), 256
		internal const string MetalCorrugated = Folder + "/Metal_Corrugated.jpg"; // corrugated sheet, ribs along V, greyscale, 256
		internal const string Sandbags = Folder + "/Sandbags.jpg";                 // sandbag wall (REFs/Textures/sandbags_texture), greyscale, 256
		internal const string GlassFrosted = Folder + "/Glass_Frosted.jpg";       // rippled glass, greyscale, 256
		internal const string RoofClay = Folder + "/Roof_Clay.jpg";               // clay roof tiles, colour, 256
		// Prop atlases (mesh UVs, not world UVs).
		internal const string Dumpster = Folder + "/Dumpster.jpg";                // DumpsterBuilder atlas, 512
		internal const string TownSigns = Folder + "/Town_Signs.png";             // 2×8 signboards 512×128, 1024
		// Fake (non-opening) doors / windows of the Main Street facades (REFs door*/window*), n cells side by side.
		internal const string TownDoors = Folder + "/Town_Doors.jpg";             // 4 doors, 1024×512
		internal const string TownWindows = Folder + "/Town_Windows.jpg";         // 5 windows, 1024×512
		// Manhole / alley drain / storm grate (REFs Sewer2 / SewerSmall1 / Sewer1), 1024×256 — TownLevelBuilder.SewerCell.
		internal const string TownSewer = Folder + "/Town_Sewer.jpg";
		// Warning signs (3 × 256² + grey) over 4 barrier-tape rows (1024×64), 1024×512 — WarningKit.
		internal const string WarningAtlas = Folder + "/Warning_Atlas.png";
		// Wheelie bins: green + grey variants (512 each) + rubber, 1024×512 — SuburbLevelsBuilder.TrashCan.
		internal const string TrashCans = Folder + "/TrashCan_Atlas.jpg";
		// Main Street wall boxes (meter bank / enclosure / rusty panel) + rooftop condensers, 1024×512 — TownLevelBuilder.UtilityCell.
		internal const string TownUtility = Folder + "/Town_Utility.jpg";
		internal const string MetalGalvanized = Folder + "/Metal_Galvanized.jpg"; // galvanized steel, streaks along V, greyscale, 256

		internal const string Bark = Folder + "/Bark.jpg";                         // tree bark, grain along V, greyscale, 256
		internal const string TireTracks = Folder + "/Tire_Tracks.png";            // 4 tire treads stacked, along U, alpha, 512×256 (TireTracks.cs)

		/// <summary>Mean brightness (sRGB, 0..1) of each greyscale texture: tint = wanted average colour / mean.</summary>
		internal static float Mean(string path) => path switch
		{
			SidingLap => 0.86f,
			SidingPanel => 0.835f,
			Stucco => 0.80f,
			RoofShingles => 0.585f,
			WoodPaintedWhite => 0.878f,
			Concrete => 0.62f,
			Asphalt => 0.697f,
			TileWhite => 0.775f,
			TileBroken => 0.664f,
			Grass => 0.793f,
			Hedge => 0.725f,
			BrickPainted => 0.798f,
			MetalCorrugated => 0.768f,
			Sandbags => 0.704f,
			GlassFrosted => 0.741f,
			MetalGalvanized => 0.718f,
			Snow => 0.88f,
			Bark => 0.62f,
			_ => 1f,
		};

		/// <summary>Tint that keeps <paramref name="average"/> as the material's average colour on a greyscale texture.</summary>
		internal static Color TintFor(string path, Color average)
		{
			float mean = Mean(path);
			return new Color(Mathf.Min(1f, average.r / mean), Mathf.Min(1f, average.g / mean), Mathf.Min(1f, average.b / mean), 1f);
		}

		/// <summary>Puts <paramref name="path"/> on <paramref name="material"/> as the albedo, tinted and tiled.</summary>
		internal static void Apply(Material material, string path, Color tint, float tiling = 1f)
		{
			var texture = Load(path);
			if (material == null || texture == null)
				return;
			material.SetTexture("_BaseMap", texture);
			material.SetTexture("_MainTex", texture);
			material.SetTextureScale("_BaseMap", Vector2.one * tiling);
			material.SetTextureScale("_MainTex", Vector2.one * tiling);
			material.SetColor("_BaseColor", tint);
			material.SetColor("_Color", tint);
			EditorUtility.SetDirty(material);
		}

		internal static Texture2D Load(string path)
		{
			var importer = AssetImporter.GetAtPath(path) as TextureImporter;
			if (importer == null)
			{
				AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
				importer = AssetImporter.GetAtPath(path) as TextureImporter;
			}
			if (importer == null)
			{
				Debug.LogWarning($"[LevelTextures] {path} not found — the material stays untextured.");
				return null;
			}
			bool order = path.StartsWith(Folder + "/Order/"); // ordered textures (OrderSurfaces): already at their size
			int maxSize = order ? path.EndsWith("/Wall_Art.png") ? 1024 : 512 : path is TownSigns or TownDoors or TownWindows or TownSewer or WarningAtlas or TrashCans or TownUtility ? 1024 :
				path is Ice or Snow or CardboardMarked or Concrete or Asphalt or TileWhite or TileBroken or BrickRed or Dumpster or TireTracks ? 512 : 256;
			var alpha = path == TireTracks || order && path.EndsWith(".png") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
			bool dirty = importer.textureType != TextureImporterType.Default || importer.maxTextureSize != maxSize ||
			             !importer.mipmapEnabled || importer.wrapMode != TextureWrapMode.Repeat ||
			             importer.textureCompression != TextureImporterCompression.Compressed || importer.anisoLevel != 1 ||
			             importer.isReadable || importer.alphaSource != alpha || importer.npotScale != TextureImporterNPOTScale.ToNearest;
			if (dirty)
			{
				importer.textureType = TextureImporterType.Default;
				importer.sRGBTexture = true;
				importer.alphaSource = alpha;
				importer.maxTextureSize = maxSize;
				importer.mipmapEnabled = true;
				importer.wrapMode = TextureWrapMode.Repeat;
				importer.filterMode = FilterMode.Bilinear;
				importer.anisoLevel = 1;
				importer.isReadable = false;
				importer.npotScale = TextureImporterNPOTScale.ToNearest;
				importer.textureCompression = TextureImporterCompression.Compressed;
				importer.SaveAndReimport();
			}
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}
	}
}
