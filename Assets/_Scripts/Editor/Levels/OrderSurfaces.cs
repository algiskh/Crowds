using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// The ordered textures (Docs/TextureOrder.html, ArtSource/make_order_textures.py → Assets/Textures/Order) on the
	/// materials that used to be one flat colour — Tools ▸ Crowds ▸ Level Tools ▸ Apply Ordered Textures. Safe to re-run.
	/// One table: material → texture, how it is laid, size in metres and the average colour the material keeps.
	/// The builders that reset a material call <see cref="Dress"/>; those that bake meshes call <see cref="FitMesh"/> /
	/// <see cref="FitMeshes"/>, so a rebuild keeps the look. See Docs/LevelSurfacesFeature.md ▸ Ordered textures.
	/// </summary>
	internal static class OrderSurfaces
	{
		private const string Log = "[OrderSurfaces]";
		private const string Textures = "Assets/Textures/Order";
		private const string Materials = "Assets/_Materials";
		private const string WorldUv = "_CROWDS_WORLD_UV";

		private enum Uv
		{
			World,   // world box projection (Crowds/Lit See-Through, things that don't move)
			Mesh,    // the mesh's own UVs; metres = metres of UV per repeat (1 on 0..1 cubes = the whole picture)
			Box,     // metric box UVs written into the mesh (no usable UVs, plain URP Lit)
			Picture, // every big enough face gets the whole picture, upright; metres = width of one copy (0 = one copy)
			Plank,   // every face gets one random board of the texture, lengthwise; metres = boards in the picture
		}

		private sealed class Entry
		{
			public readonly string Texture;
			public readonly Uv Uv;
			public readonly float Metres, MetresV, MinWidth, MinHeight, Dim, Glow, Offset;
			public readonly Color Average;
			public readonly bool Flat, Coloured, Cutout;

			public Entry(string texture, Uv uv, float metres, Color average, float MetresV = 0f, float MinWidth = 0.3f,
				float MinHeight = 0.3f, bool Flat = false, bool Coloured = false, float Dim = 1f, float Glow = 0f,
				bool Cutout = false, float Offset = 0f)
			{
				Texture = texture; Uv = uv; Metres = metres; Average = average;
				this.MetresV = MetresV; this.MinWidth = MinWidth; this.MinHeight = MinHeight; this.Flat = Flat;
				this.Coloured = Coloured; this.Dim = Dim; this.Glow = Glow; this.Cutout = Cutout; this.Offset = Offset;
			}
		}

		// Coloured = the picture keeps its own colours (× Dim); otherwise it is tinted to the average colour.
		// Flat = horizontal faces get the picture too. Glow = emission through the same picture.
		private static readonly Dictionary<string, Entry> Table = new()
		{
			// Nature
			["Level/Roadside_Pine"] = new("Pine_Needles", Uv.World, 2f, new(.105f, .236f, .184f)),
			["Level/Roadside_Spruce"] = new("Pine_Needles", Uv.World, 2f, new(.165f, .314f, .217f)),
			["Level/Tunnel_Pine"] = new("Pine_Needles", Uv.Box, 2f, new(.055f, .095f, .06f)),
			["Cutscene/Park_Pine"] = new("Pine_Needles", Uv.Box, 2f, new(.055f, .09f, .06f)),
			["Cutscene/Counter_Needles"] = new("Pine_Needles", Uv.Box, 2f, new(.1f, .17f, .1f)),
			["Level/Trailer_Tuft"] = new("Grass_Blades", Uv.World, 0.6f, new(.36f, .5f, .2f)),
			["Level/Grave_Tuft"] = new("Grass_Blades", Uv.World, 0.6f, new(.31f, .4f, .17f)),
			["Level/Tunnel_Tuft"] = new("Grass_Blades", Uv.World, 0.6f, new(.2f, .3f, .13f)),
			["Cutscene/Roof_Mountain"] = new("Mountain_Forest", Uv.Mesh, 120f, new(.12f, .155f, .17f)),
			["Cutscene/Roof_Field"] = new("Mountain_Forest", Uv.Mesh, 120f, new(.15f, .2f, .15f)),
			["Cutscene/Dawn_Mountain"] = new("Mountain_Forest", Uv.Box, 120f, new(.13f, .17f, .16f)),
			["Suburb/Suburb_PoolWater"] = new("Pool_Water", Uv.World, 2f, new(.24f, .66f, .86f)),
			["Suburb/Suburb_PoolWaterDeep"] = new("Pool_Water", Uv.World, 2f, new(.13f, .47f, .72f)),
			["Level/Level_Sludge"] = new("Sludge_Toxic", Uv.World, 2f, new(.12f, .14f, .08f)),
			// Metal
			["Level/Highway_Blue"] = new("Container_Panel", Uv.Picture, 2.4f, new(.06f, .34f, .52f), MinHeight: 1.5f),
			["Level/Highway_Rust"] = new("Container_Panel", Uv.Picture, 2.4f, new(.65f, .14f, .075f), MinHeight: 1.5f),
			["Level/Highway_Ochre"] = new("Container_Panel", Uv.Picture, 2.4f, new(.97f, .56f, .06f), MinHeight: 1.5f),
			["Level/Diner_Steel"] = new("Steel_Brushed", Uv.World, 1.2f, new(.78f, .8f, .82f)),
			["Level/Cold_FridgeSteel"] = new("Steel_Brushed", Uv.World, 1.2f, new(.7f, .73f, .76f)),
			["Level/Cold_Chrome"] = new("Steel_Brushed", Uv.World, 1.2f, new(.8f, .82f, .85f)),
			["Level/Diner_Chrome"] = new("Steel_Brushed", Uv.World, 1.2f, new(.9f, .9f, .92f)),
			["Level/Ball_Metal"] = new("Steel_Brushed", Uv.World, 1.2f, new(.5f, .52f, .55f)),
			["Cutscene/Diner_InSteel"] = new("Steel_Brushed", Uv.Mesh, 1.2f, new(.5f, .52f, .55f)),
			["Level/Diner_RedTrim"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.75f, .06f, .08f)),
			["Level/Town_TrimDark"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.24f, .22f, .2f)),
			["Level/Town_FrameDark"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.09f, .09f, .1f)),
			["Level/Mall_RackBlue"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.1f, .28f, .62f)),
			["Level/Mall_RackOrange"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.95f, .45f, .08f)),
			["Suburb/Suburb_BarricadeOrange"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.95f, .45f, .08f)),
			["Level/Level_BoardRail"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.75f, .1f, .1f)),
			["Level/Mall_GuardYellow"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.98f, .8f, .1f)),
			["Level/Tunnel_Band"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.78f, .34f, .08f)),
			["Level/Cold_PanelBlue"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.1f, .3f, .65f)),
			["Level/Level_HazardYellow"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(1f, .78f, .1f)),
			["Level/Level_HazardBlack"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.06f, .06f, .06f)),
			["Level/Level_GateSteel"] = new("Gate_Slats", Uv.Mesh, 0.5f, new(.33f, .36f, .38f), MetresV: 1f),
			["Level/Level_PipeSupply"] = new("Pipe_Paint_Rust", Uv.World, 1f, new(.5f, .17f, .1f)),
			["Level/Level_PipeReturn"] = new("Pipe_Paint_Rust", Uv.World, 1f, new(.36f, .38f, .4f)),
			["Level/Level_OutletPipe"] = new("Pipe_Paint_Rust", Uv.World, 1f, new(.3f, .27f, .23f)),
			["Level/Cold_CableTray"] = new("CableTray_Perforated", Uv.World, 0.5f, new(.38f, .4f, .42f)),
			["Level/Tutorial_CableTray"] = new("CableTray_Perforated", Uv.World, 0.5f, new(.38f, .4f, .42f)),
			["Level/Level_Speaker"] = new("Grille_Speaker", Uv.World, 0.4f, new(.05f, .05f, .06f)),
			["Level/Level_ScoreboardHousing"] = new("Grille_Speaker", Uv.World, 0.4f, new(.06f, .06f, .07f)),
			["Level/Grave_Iron"] = new("Wrought_Iron", Uv.World, 0.8f, new(.07f, .075f, .08f)),
			["Level/Town_Iron"] = new("Wrought_Iron", Uv.World, 0.8f, new(.07f, .07f, .075f)),
			["Level/Level_ControlSteel"] = new("Control_Panel", Uv.Picture, 0.9f, new(.28f, .33f, .36f), MinWidth: 0.85f, MinHeight: 0.85f, MetresV: 0.95f, Coloured: true),
			["Level/Cold_PipeInsulated"] = new("Pipe_Insulation", Uv.World, 0.8f, new(.86f, .87f, .87f)),
			// Buildings
			["Level/Level_OuterWall"] = new("Wall_SandwichPanel", Uv.World, 2.4f, new(.84f, .85f, .86f)),
			["Level/Level_OuterWallTrim"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.66f, .67f, .69f)),
			["Level/Mall_WallPanel"] = new("Wall_SandwichPanel", Uv.World, 2.4f, new(.78f, .79f, .8f)),
			["Level/Mall_WallTrim"] = new("Metal_Painted_Worn", Uv.World, 1.5f, new(.92f, .92f, .9f)),
			["Level/Mall_FreezerBody"] = new("Wall_SandwichPanel", Uv.World, 2.4f, new(.85f, .87f, .9f)),
			["Cutscene/Counter_ArenaWall"] = new("Wall_SandwichPanel", Uv.Mesh, 2.4f, new(.55f, .56f, .58f)),
			["Level/Diner_Roof"] = new("Roof_Membrane", Uv.World, 4f, new(.25f, .25f, .27f)),
			["Cutscene/Counter_ArenaRoof"] = new("Roof_Membrane", Uv.Mesh, 0.2f, new(.33f, .36f, .4f), MetresV: 0.09f),
			["Suburb/Suburb_Glass"] = new("Window_House", Uv.Picture, 0f, new(.11f, .15f, .21f), Coloured: true),
			["Level/Diner_WindowWarm"] = new("Window_Lit", Uv.World, 2.4f, new(.95f, .8f, .5f), Coloured: true, Dim: 0.5f, Glow: 0.95f),
			["Level/Town_GlassLit"] = new("Window_Lit", Uv.Picture, 0f, new(.9f, .75f, .45f), Coloured: true, Dim: 0.5f, Glow: 0.95f),
			["Level/Town_GlassShop"] = new("Shop_Display", Uv.Picture, 2.6f, new(.216f, .27f, .324f), MinWidth: 1f, MinHeight: 1.5f, Coloured: true, Glow: 0.35f),
			["Suburb/Suburb_Door_Navy"] = new("Door_House", Uv.Picture, 0f, new(.12f, .18f, .35f), MinWidth: 0.9f, MinHeight: 1.9f),
			["Suburb/Suburb_Door_Red"] = new("Door_House", Uv.Picture, 0f, new(.58f, .12f, .1f), MinWidth: 0.9f, MinHeight: 1.9f),
			["Suburb/Suburb_Door_Black"] = new("Door_House", Uv.Picture, 0f, new(.08f, .08f, .09f), MinWidth: 0.9f, MinHeight: 1.9f),
			["Suburb/Suburb_Door_Green"] = new("Door_House", Uv.Picture, 0f, new(.14f, .32f, .2f), MinWidth: 0.9f, MinHeight: 1.9f),
			["Level/Town_Shutter"] = new("Shutter_Roll", Uv.World, 1.2f, new(.716f, .729f, .742f)),
			["Level/Town_AwningCream"] = new("Awning_Stripes", Uv.Picture, 1.6f, new(.85f, .8f, .68f), MinHeight: 0.02f, Flat: true),
			["Level/Town_AwningGreen"] = new("Awning_Stripes", Uv.Picture, 1.6f, new(.12f, .36f, .22f), MinHeight: 0.02f, Flat: true),
			["Level/Town_AwningBlue"] = new("Awning_Stripes", Uv.Picture, 1.6f, new(.14f, .26f, .5f), MinHeight: 0.02f, Flat: true),
			["Level/Town_AwningRed"] = new("Awning_Stripes", Uv.Picture, 1.6f, new(.62f, .1f, .1f), MinHeight: 0.02f, Flat: true),
			["Level/Diner_Awning"] = new("Awning_Stripes", Uv.Picture, 1.6f, new(.8f, .1f, .1f), MinHeight: 0.02f, Flat: true),
			["Level/Tunnel_Cap"] = new("Tunnel_Panel", Uv.World, 2f, new(.22f, .22f, .22f)),
			["Cutscene/Diner_Ceiling"] = new("Plaster_Ceiling", Uv.Mesh, 1.2f, new(.34f, .32f, .29f)),
			["Cutscene/Diner_FloorWhite"] = new("Floor_Checker_Vinyl", Uv.Mesh, 0.5f, new(.56f, .54f, .48f)),
			["Cutscene/Diner_FloorBlack"] = new("Floor_Checker_Vinyl", Uv.Mesh, 1f, new(.045f, .045f, .05f)),
			["Suburb/Suburb_FenceWood"] = new("Wood_Planks_Raw", Uv.Plank, 8f, new(.661f, .478f, .33f)),
			["Suburb/Suburb_FenceWoodDark"] = new("Wood_Planks_Raw", Uv.Plank, 8f, new(.49f, .353f, .239f)),
			// Props
			["Level/Level_SeatRed"] = new("Stadium_Seat", Uv.Mesh, 1f, new(.62f, .12f, .12f)),
			["Level/Level_SeatBlue"] = new("Stadium_Seat", Uv.Mesh, 1f, new(.12f, .22f, .55f)),
			["Level/Ball_SeatBlue"] = new("Stadium_Seat", Uv.Mesh, 1f, new(.12f, .27f, .6f)),
			["Level/Ball_SeatRed"] = new("Stadium_Seat", Uv.Mesh, 1f, new(.6f, .12f, .12f)),
			["Level/Level_Board"] = new("Board_Ads", Uv.Picture, 2.2f, new(.94f, .94f, .91f), MinHeight: 0.6f, Coloured: true),
			["Level/Level_StageDeck"] = new("Stage_Deck", Uv.World, 2f, new(.17f, .17f, .2f)),
			["Level/Mall_WireDeck"] = new("Wire_Deck", Uv.Box, 0.6f, new(.55f, .57f, .6f), Cutout: true),
			["Level/Cold_FridgeDoor"] = new("Freezer_Door", Uv.Picture, 0f, new(.86f, .88f, .9f), MinWidth: 0.6f, MinHeight: 1f),
			["Level/Mall_FreezerDead"] = new("Freezer_Goods", Uv.Picture, 0f, new(.32f, .4f, .46f), MinWidth: 0.35f, MinHeight: 0.35f, Flat: true, Coloured: true, Dim: 0.75f, Glow: 0.12f),
			["Level/Mall_FreezerGlow"] = new("Freezer_Goods", Uv.Picture, 0f, new(.75f, .9f, 1f), MinWidth: 0.35f, MinHeight: 0.35f, Flat: true, Coloured: true, Glow: 0.9f),
			["Level/Cold_Interior"] = new("Freezer_Goods", Uv.Picture, 0f, new(.75f, .9f, 1f), MinWidth: 0.35f, MinHeight: 0.35f, Flat: true, Coloured: true, Glow: 0.9f),
			["Level/Mall_BoxWhite"] = new("Carton_White", Uv.Picture, 0.9f, new(.9f, .9f, .87f), MetresV: 0.9f, Flat: true, Coloured: true),
			["Level/Mall_Belt"] = new("Belt_Rubber", Uv.World, 0.5f, new(.12f, .12f, .13f)),
			["Suburb/Suburb_TrampolinePad"] = new("Belt_Rubber", Uv.World, 0.5f, new(.15f, .35f, .78f)),
			["Level/Mall_Counter"] = new("Checkout_Counter", Uv.World, 1f, new(.3f, .32f, .36f)),
			["Level/Cold_Booth"] = new("Checkout_Counter", Uv.World, 1f, new(.8f, .8f, .76f)),
			["Level/Mall_Register"] = new("Checkout_Counter", Uv.World, 1f, new(.82f, .82f, .8f)),
			["Level/Tunnel_BagBrown"] = new("Bag_Plastic", Uv.Mesh, 1f, new(.36f, .22f, .12f)),
			["Level/Tunnel_BagBlue"] = new("Bag_Plastic", Uv.Mesh, 1f, new(.14f, .24f, .42f)),
			["Level/Tunnel_BagRed"] = new("Bag_Plastic", Uv.Mesh, 1f, new(.5f, .1f, .1f)),
			["Suburb/Suburb_HazmatBag"] = new("Bag_Plastic", Uv.World, 0.8f, new(1f, .85f, .1f)),
			["Suburb/Suburb_HazmatYellow"] = new("Tarp_Hazmat", Uv.World, 1.5f, new(.98f, .78f, .08f)),
			["Suburb/Suburb_HazmatOrange"] = new("Tarp_Hazmat", Uv.World, 1.5f, new(.95f, .38f, .05f)),
			["Level/ArmyCanvas"] = new("Canvas_Army", Uv.Mesh, 1f, new(.24f, .28f, .135f)),
			["Cutscene/Counter_Blanket"] = new("Blanket_Plaid", Uv.Mesh, 0.8f, new(.46f, .16f, .13f)),
			// Road and floor paint
			["Level/Diner_LineWhite"] = new("Paint_Road", Uv.World, 2f, new(.88f, .88f, .84f)),
			["Level/Diner_LineYellow"] = new("Paint_Road", Uv.World, 2f, new(.95f, .75f, .12f)),
			["Level/Town_LineWhite"] = new("Paint_Road", Uv.World, 2f, new(.85f, .85f, .82f)),
			["Level/Town_LineYellow"] = new("Paint_Road", Uv.World, 2f, new(.92f, .72f, .15f)),
			["Suburb/Suburb_LineYellow"] = new("Paint_Road", Uv.World, 2f, new(.95f, .76f, .12f)),
			["Level/Cold_LineYellow"] = new("Paint_Road", Uv.World, 2f, new(.95f, .75f, .1f)),
			["Level/Cold_LineWhite"] = new("Paint_Road", Uv.World, 2f, new(.88f, .88f, .85f)),
			["Level/Mall_PaintYellow"] = new("Paint_Road", Uv.World, 2f, new(.95f, .78f, .1f)),
			["Level/Tutorial_PaintYellow"] = new("Paint_Road", Uv.World, 2f, new(.95f, .75f, .12f)),
			["Level/Tutorial_PaintWhite"] = new("Paint_Road", Uv.World, 2f, new(.85f, .85f, .82f)),
			// Cutscenes: rounded boxes with UVs in metres
			["Cutscene/Counter_Wall"] = new("RV_WallVinyl", Uv.Mesh, 1.2f, new(.66f, .58f, .45f)),
			["Cutscene/Counter_Ceiling"] = new("RV_WallVinyl", Uv.Mesh, 1.2f, new(.72f, .67f, .57f)),
			["Cutscene/Counter_Paint"] = new("RV_WallVinyl", Uv.Mesh, 1.2f, new(.8f, .75f, .64f)),
			["Cutscene/Counter_Seat"] = new("RV_SeatFabric", Uv.Mesh, 0.6f, new(.36f, .25f, .18f)),
			["Cutscene/Counter_Dash"] = new("Dash_Plastic", Uv.Mesh, 0.5f, new(.17f, .14f, .125f)),
			["Cutscene/Counter_DashTop"] = new("Dash_Plastic", Uv.Mesh, 0.5f, new(.1f, .085f, .08f)),
			["Cutscene/Room_Curtain"] = new("Curtain_Fabric", Uv.Mesh, 0.8f, new(.42f, .36f, .27f)),
			["Cutscene/Room_Blind"] = new("Blinds_Enamel", Uv.Mesh, 0.6f, new(.72f, .68f, .58f)),
			["Cutscene/Room_Enamel"] = new("Blinds_Enamel", Uv.Mesh, 0.6f, new(.7f, .69f, .64f)),
			["Cutscene/Counter_ArenaDoor"] = new("Arena_Entrance", Uv.Mesh, 1.5f, new(1.5f, 1.25f, .85f), MetresV: 2.3f, Offset: 0.5f, Coloured: true),
			["Cutscene/Dawn_PlantSteel"] = new("Plant_Facade", Uv.Mesh, 1f, new(.36f, .42f, .44f)),
			["Cutscene/Roof_RoofDark"] = new("Town_Roofs", Uv.Mesh, 0.5f, new(.15f, .15f, .17f)),
			["Cutscene/Roof_RoofBrown"] = new("Town_Roofs", Uv.Mesh, 0.5f, new(.23f, .17f, .14f)),
		};

		private static readonly Dictionary<string, Color> Means = new();

		// ================================================================== menu

		[MenuItem("Tools/Crowds/Level Tools/Apply Ordered Textures")]
		public static void ApplyAll()
		{
			int dressed = 0;
			foreach (var key in Table.Keys)
			{
				var m = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/{key}.mat");
				if (m == null)
				{
					Debug.LogWarning($"{Log} {key} not found.");
					continue;
				}
				Dress(m);
				dressed++;
			}
			PatchVending();

			var done = new HashSet<(Mesh, int)>();
			foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs" }))
				FitMeshes(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)), done);
			foreach (var guid in AssetDatabase.FindAssets("Cutscene_ t:Scene", new[] { "Assets/Scenes" }))
			{
				var scene = EditorSceneManager.OpenPreviewScene(AssetDatabase.GUIDToAssetPath(guid));
				foreach (var root in scene.GetRootGameObjects())
					FitMeshes(root, done);
				EditorSceneManager.ClosePreviewScene(scene);
			}
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} {dressed} materials dressed, {done.Count} submeshes fitted.");
		}

		// ================================================================== materials

		/// <summary>Puts the ordered texture on a material from the table; anything else is left alone.</summary>
		internal static Material Dress(Material m)
		{
			if (m == null || Find(m) is not { } e)
				return m;
			string path = PathOf(e.Texture);
			var texture = path == null ? null : LevelTextures.Load(path);
			if (texture == null)
				return m; // not delivered yet: the flat colour stays

			var mean = MeanOf(path);
			float Tint(float want, float has) => Mathf.Min(1f, want / Mathf.Max(has, 0.02f));
			var tint = e.Coloured
				? new Color(e.Dim, e.Dim, e.Dim, 1f)
				: new Color(Tint(e.Average.r, mean.r), Tint(e.Average.g, mean.g), Tint(e.Average.b, mean.b), 1f);
			var scale = e.Uv switch
			{
				Uv.Picture or Uv.Plank => Vector2.one,
				_ => new Vector2(1f / e.Metres, 1f / (e.MetresV > 0f ? e.MetresV : e.Metres)),
			};
			foreach (var map in new[] { "_BaseMap", "_MainTex" })
			{
				if (!m.HasProperty(map))
					continue;
				m.SetTexture(map, texture);
				m.SetTextureScale(map, scale);
				m.SetTextureOffset(map, Vector2.one * e.Offset);
			}
			m.SetColor("_BaseColor", tint);
			if (m.HasProperty("_Color"))
				m.SetColor("_Color", tint);

			if (m.shader.keywordSpace.FindKeyword(WorldUv).isValid)
			{
				if (e.Uv == Uv.World) m.EnableKeyword(WorldUv);
				else m.DisableKeyword(WorldUv);
			}
			else if (e.Uv == Uv.World)
				Debug.LogWarning($"{Log} {m.name}: {m.shader.name} has no world UVs.");

			if (e.Glow > 0f)
			{
				m.EnableKeyword("_EMISSION");
				m.SetTexture("_EmissionMap", texture);
				m.SetColor("_EmissionColor", Color.white * e.Glow);
			}
			if (e.Cutout)
			{
				m.SetFloat("_AlphaClip", 1f);
				m.SetFloat("_Cutoff", 0.4f);
				m.EnableKeyword("_ALPHATEST_ON");
				m.SetOverrideTag("RenderType", "TransparentCutout");
				m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
			}
			EditorUtility.SetDirty(m);
			return m;
		}

		private static Entry Find(Material m)
		{
			string path = AssetDatabase.GetAssetPath(m);
			return path.StartsWith(Materials + "/") && path.EndsWith(".mat") &&
			       Table.TryGetValue(path.Substring(Materials.Length + 1, path.Length - Materials.Length - 5), out var e) ? e : null;
		}

		private static string PathOf(string name)
		{
			foreach (var ext in new[] { "jpg", "png" })
				if (File.Exists($"{Textures}/{name}.{ext}"))
					return $"{Textures}/{name}.{ext}";
			return null;
		}

		// Mean colour of the file (sRGB, like LevelTextures.Mean), opaque pixels only.
		private static Color MeanOf(string path)
		{
			if (Means.TryGetValue(path, out var mean))
				return mean;
			var t = new Texture2D(2, 2);
			t.LoadImage(File.ReadAllBytes(path));
			double r = 0, g = 0, b = 0, n = 0;
			foreach (var p in t.GetPixels32())
			{
				if (p.a < 128) continue;
				r += p.r; g += p.g; b += p.b; n += 255;
			}
			Object.DestroyImmediate(t);
			return Means[path] = new Color((float)(r / n), (float)(g / n), (float)(b / n));
		}

		// ================================================================== mesh UVs

		internal static void FitMeshes(IEnumerable<GameObject> roots)
		{
			var done = new HashSet<(Mesh, int)>();
			foreach (var root in roots)
				FitMeshes(root, done);
		}

		/// <summary>UVs for the Box / Picture / Plank materials in every baked mesh under <paramref name="root"/>.</summary>
		internal static void FitMeshes(GameObject root, HashSet<(Mesh, int)> done = null)
		{
			if (root == null)
				return;
			done ??= new HashSet<(Mesh, int)>();
			foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
			{
				if (!renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null ||
				    !AssetDatabase.GetAssetPath(filter.sharedMesh).EndsWith(".asset"))
					continue; // built-in primitives already have the whole picture on every face
				FitMesh(filter.sharedMesh, renderer.sharedMaterials, done);
			}
		}

		/// <summary>A shared cube shows one stretched picture on any length; repeats need a baked mesh of its own.</summary>
		internal static bool NeedsOwnMesh(Mesh mesh, Material material) =>
			!AssetDatabase.GetAssetPath(mesh).EndsWith(".asset") && Find(material) is { } e &&
			(e.Uv is Uv.Box or Uv.Plank || e.Uv == Uv.Picture && (e.Metres > 0f || e.MetresV > 0f));

		internal static void FitMesh(Mesh mesh, IReadOnlyList<Material> materials, HashSet<(Mesh, int)> done = null)
		{
			Vector3[] verts = null;
			Vector2[] uvs = null;
			for (int s = 0; s < mesh.subMeshCount && s < materials.Count; s++)
			{
				if (materials[s] == null || Find(materials[s]) is not { Uv: Uv.Box or Uv.Picture or Uv.Plank } e || done?.Add((mesh, s)) == false)
					continue;
				verts ??= mesh.vertices;
				uvs ??= mesh.uv.Length == verts.Length ? mesh.uv : new Vector2[verts.Length];
				var tris = mesh.GetTriangles(s);
				if (e.Uv == Uv.Box)
					BoxUvs(verts, uvs, tris);
				else
					foreach (var face in Faces(verts.Length, tris))
						FitFace(verts, uvs, face, e);
			}
			if (uvs == null)
				return;
			mesh.uv = uvs;
			if (AssetDatabase.Contains(mesh))
				EditorUtility.SetDirty(mesh);
		}

		// Metres on the plane of each triangle's dominant axis. Shared vertices keep the first triangle's choice.
		private static void BoxUvs(Vector3[] verts, Vector2[] uvs, int[] tris)
		{
			var set = new HashSet<int>();
			for (int i = 0; i < tris.Length; i += 3)
			{
				var n = Vector3.Cross(verts[tris[i + 1]] - verts[tris[i]], verts[tris[i + 2]] - verts[tris[i]]);
				n = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
				for (int k = 0; k < 3; k++)
				{
					if (!set.Add(tris[i + k]))
						continue;
					var p = verts[tris[i + k]];
					uvs[tris[i + k]] = n.y >= Mathf.Max(n.x, n.z) ? new Vector2(p.x, p.z) : n.x >= n.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
				}
			}
		}

		// Triangles joined by shared vertices: one side of a baked cube is one face.
		private static IEnumerable<List<int>> Faces(int vertexCount, int[] tris)
		{
			var parent = new Dictionary<int, int>();
			int Root(int v)
			{
				if (!parent.TryGetValue(v, out int p)) { parent[v] = v; return v; }
				return p == v ? v : parent[v] = Root(p);
			}
			for (int i = 0; i < tris.Length; i += 3)
			{
				parent[Root(tris[i + 1])] = Root(tris[i]);
				parent[Root(tris[i + 2])] = Root(tris[i]);
			}
			var groups = new Dictionary<int, List<int>>();
			for (int i = 0; i < tris.Length; i++)
			{
				int root = Root(tris[i]);
				if (!groups.TryGetValue(root, out var list))
					groups[root] = list = new List<int>();
				list.Add(tris[i]);
			}
			return groups.Values;
		}

		private static void FitFace(Vector3[] verts, Vector2[] uvs, List<int> face, Entry e)
		{
			var n = Vector3.zero;
			for (int i = 0; i < face.Count; i += 3)
				n += Vector3.Cross(verts[face[i + 1]] - verts[face[i]], verts[face[i + 2]] - verts[face[i]]);
			n.Normalize();
			bool flat = Mathf.Abs(n.y) > 0.9f;
			// Right and up as seen by someone looking at the face.
			var right = Vector3.Cross(flat ? Vector3.forward : Vector3.up, -n).normalized;
			var up = Vector3.Cross(-n, right);

			Vector2 min = Vector2.one * float.MaxValue, max = Vector2.one * float.MinValue;
			foreach (int v in face)
			{
				var p = new Vector2(Vector3.Dot(verts[v], right), Vector3.Dot(verts[v], up));
				min = Vector2.Min(min, p);
				max = Vector2.Max(max, p);
			}
			var size = Vector2.Max(max - min, Vector2.one * 1e-4f);

			if (e.Uv == Uv.Plank)
			{
				// Random board, the grain along the face.
				var c = verts[face[0]];
				int board = Mathf.Abs(Mathf.RoundToInt(c.x * 73f + c.y * 31f + c.z * 137f)) % Mathf.RoundToInt(e.Metres);
				bool lying = size.x > size.y;
				foreach (int v in face)
				{
					var q = (new Vector2(Vector3.Dot(verts[v], right), Vector3.Dot(verts[v], up)) - min) / size;
					if (lying) q = new Vector2(q.y, q.x);
					float length = Mathf.Min(1f, (lying ? size.x : size.y) / 1.8f);
					uvs[v] = new Vector2((board + 0.1f + q.x * 0.8f) / e.Metres, q.y * length);
				}
				return;
			}

			bool picture = size.x >= e.MinWidth && size.y >= e.MinHeight && (!flat || e.Flat);
			float nu = e.Metres > 0f ? Mathf.Max(1f, Mathf.Round(size.x / e.Metres)) : 1f;
			float nv = e.MetresV > 0f ? Mathf.Max(1f, Mathf.Round(size.y / e.MetresV)) : 1f;
			foreach (int v in face)
			{
				var q = (new Vector2(Vector3.Dot(verts[v], right), Vector3.Dot(verts[v], up)) - min) / size;
				// Edges and small pieces: a calm patch of the picture instead of a squeezed copy.
				uvs[v] = picture ? new Vector2(q.x * nu, q.y * nv) : new Vector2(0.03f + q.x * 0.02f, 0.5f + q.y * 0.02f);
			}
		}

		// ================================================================== vending machine

		private const string Hockey = "Assets/_Prefabs/Levels/Level_03_Hockey.prefab";

		/// <summary>The photo front over the modelled one; the machine lies on its back, so the front looks up.</summary>
		internal static void VendingFront(Transform machine, float width, float height, float length)
		{
			const string name = "Level_VendingFront";
			string path = $"{Materials}/Level/{name}.mat";
			var texture = LevelTextures.Load($"{Textures}/Vending_Front.jpg");
			if (texture == null)
				return;
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
				AssetDatabase.CreateAsset(m = new Material(SeeThroughShader.FindLit()) { name = name }, path);
			m.SetTexture("_BaseMap", texture);
			m.SetColor("_BaseColor", Color.white);
			m.SetFloat("_Smoothness", 0.5f);
			EditorUtility.SetDirty(m);

			var old = machine.Find("Front");
			if (old != null)
				Object.DestroyImmediate(old.gameObject);
			var front = GameObject.CreatePrimitive(PrimitiveType.Quad);
			front.name = "Front";
			Object.DestroyImmediate(front.GetComponent<Collider>());
			front.transform.SetParent(machine, false);
			front.transform.localPosition = new Vector3(0f, height + 0.04f, 0f);
			front.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
			front.transform.localScale = new Vector3(width, length, 1f);
			var renderer = front.GetComponent<MeshRenderer>();
			renderer.sharedMaterial = m;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			front.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
		}

		// The built hockey level gets the front without a rebuild.
		private static void PatchVending()
		{
			if (!File.Exists(Hockey))
				return;
			var root = PrefabUtility.LoadPrefabContents(Hockey);
			try
			{
				foreach (var t in root.GetComponentsInChildren<Transform>(true))
					if (t.name == "VendingMachine_Overturned")
					{
						VendingFront(t, 0.95f, 0.8f, 1.85f);
						PrefabUtility.SaveAsPrefabAsset(root, Hockey);
						return;
					}
				Debug.LogWarning($"{Log} No vending machine in {Hockey}.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}
	}
}
