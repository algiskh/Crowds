using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Travel trailers and a motorhome for the trailer park level, after Assets/REFs/Props/trailer1–5 (no brands):
	///   Trailer_Silver                          — polished aluminium, round ends, tandem axle (trailer1);
	///   Trailer_Retro_Blue / _Red / _Turquoise  — two-tone "canned ham", one axle, gas bottles on the tongue
	///                                             (trailer2–4; the turquoise one is rusty);
	///   Trailer_Travel                          — boxy '80s trailer with maroon stripes and an AC unit (trailer5);
	///   Motorhome_Cream                         — van cab under an overcab bunk, the same stripes.
	/// Same rules as the other street vehicles: one mesh + one palette material, carving obstacle, bullet blocker.
	/// Front (tongue / cab) faces +Z, the entrance door is on +X. Tools ▸ Crowds ▸ Content ▸ Build Trailers.
	/// </summary>
	public static partial class VehicleBuilder
	{
		private const float TongueLength = 1.15f;

		[MenuItem("Tools/Crowds/Content/Build Trailers")]
		public static void BuildTrailersOnly()
		{
			EnsureVehicleFolders();
			BuildTrailers(new Dictionary<string, VehicleInfo>());
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Trailers built.");
		}

		private static void BuildTrailers(Dictionary<string, VehicleInfo> vehicles)
		{
			BuildSilverTrailer(vehicles);
			BuildRetroTrailer(vehicles);
			BuildTravelTrailer(vehicles);
			BuildMotorhome(vehicles);
		}

		// ------------------------------------------------------------------ models

		private static void BuildSilverTrailer(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float half = 1.2f, z0 = -3.1f, z1 = 3.1f, y0 = 0.5f, y1 = 2.75f;
			var profile = RoundedProfile(z0, z1, y0, y1, 1.0f, 1.0f, 0.25f);
			Shell(m, profile, half, (y0, 0.72f, Sw.Paint2), (0.72f, y1, Sw.Paint));
			TrailerWheels(m, half, 0.36f, y0, Sw.Paint2, -0.75f, 0.1f);
			Window(m, half, 1.0f, 1.85f, -1.85f, 1.1f, 0.6f);
			Window(m, half, -1f, 1.85f, 0.3f, 1.3f, 0.6f);
			Window(m, half, 0f, 1.85f, 2.35f, 0.75f, 0.55f);
			EndWindow(m, profile, 1.75f, 1.5f, 0.55f);
			Door(m, half, y0, 1.35f, Sw.Paint, false);
			RoofVent(m, y1, 0.6f);
			AirConditioner(m, y1, -1.1f);
			TailLights(m, profile, 0.8f);
			Tongue(m, z1, y0, bottles: true);
			SaveTrailer(vehicles, m, "Trailer_Silver", z0, z1, half, y1 + 0.3f, ("Trailer_Silver", new()
			{
				[Sw.Paint] = new(0.78f, 0.8f, 0.83f, 0.35f, 0.75f),
				[Sw.Paint2] = new(0.42f, 0.44f, 0.47f, 0.3f, 0.5f),
			}, Rust.None));
		}

		private static void BuildRetroTrailer(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float half = 1.15f, z0 = -2.3f, z1 = 2.3f, y0 = 0.48f, y1 = 2.6f, split = 1.4f;
			var profile = RoundedProfile(z0, z1, y0, y1, 0.95f, 0.8f, 0.3f);
			Shell(m, profile, half, (y0, split, Sw.Paint), (split, y1, Sw.Paint2));
			m.BoxPair(Sw.Chrome, new Vector3(half + 0.008f, split, 0f), new Vector3(0.02f, 0.06f, z1 - z0 - 0.02f));
			TrailerWheels(m, half, 0.36f, y0, Sw.Paint, -0.35f);
			Window(m, half, 1f, 1.9f, -1.2f, 1.0f, 0.55f);
			Window(m, half, -1f, 1.9f, -0.9f, 1.0f, 0.55f);
			Window(m, half, -1f, 1.9f, 0.9f, 1.0f, 0.55f);
			EndWindow(m, profile, 1.85f, 1.4f, 0.5f);
			Door(m, half, y0, 0.95f, Sw.Wood, true);
			// Striped canvas over the kitchen window.
			for (int i = 0; i < 5; i++)
				m.Box(i % 2 == 0 ? Sw.Paint : Sw.White, new Vector3(half + 0.22f, 2.22f, -1.2f - 0.5f + 0.25f * i),
					new Vector3(0.5f, 0.03f, 0.25f), Quaternion.Euler(0f, 0f, -25f));
			RoofVent(m, y1, 0.2f);
			TailLights(m, profile, 0.85f);
			Tongue(m, z1, y0, bottles: true);

			Dictionary<Sw, Swatch> Colours(Color low, Color high) => new()
			{
				[Sw.Paint] = new(low, 0.05f, 0.45f),
				[Sw.Paint2] = new(high, 0.05f, 0.45f),
			};
			SaveTrailer(vehicles, m, "Trailer_Retro", z0, z1, half, y1 + 0.15f,
				("Trailer_Retro_Blue", Colours(new Color(0.28f, 0.45f, 0.62f), new Color(0.78f, 0.79f, 0.77f)), Rust.None),
				("Trailer_Retro_Red", Colours(new Color(0.66f, 0.13f, 0.12f), new Color(0.9f, 0.89f, 0.84f)), Rust.None),
				("Trailer_Retro_Turquoise", Colours(new Color(0.3f, 0.6f, 0.58f), new Color(0.83f, 0.78f, 0.64f)), Rust.All));
		}

		private static void BuildTravelTrailer(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float half = 1.22f, z0 = -3.3f, z1 = 3.3f, y0 = 0.55f, y1 = 2.8f;
			var profile = new[]
			{
				V(z0, y0), V(z1 - 0.35f, y0), V(z1, y0 + 0.45f), V(z1, 1.71f), V(z1 - 0.02f, 1.80f),
				V(z1 - 0.39f, y1 - 0.13f), V(z1 - 0.46f, y1 - 0.04f), V(z1 - 0.56f, y1),
				V(z0 + 0.22f, y1), V(z0 + 0.11f, y1 - 0.03f), V(z0 + 0.03f, y1 - 0.11f), V(z0, y1 - 0.22f),
			};
			Shell(m, profile, half, (y0, 0.95f, Sw.Paint), (0.95f, 1.07f, Sw.Paint2), (1.07f, 1.17f, Sw.Paint),
				(1.17f, 1.23f, Sw.Paint2), (1.23f, 2.45f, Sw.Paint), (2.45f, 2.55f, Sw.Paint2), (2.55f, y1, Sw.Paint));
			TrailerWheels(m, half, 0.36f, y0, Sw.White, -0.85f, 0f);
			Window(m, half, 1f, 1.9f, -2.0f, 1.3f, 0.65f);
			Window(m, half, 1f, 1.9f, -0.3f, 0.8f, 0.5f);
			Window(m, half, -1f, 1.9f, -2.0f, 1.2f, 0.65f);
			Window(m, half, -1f, 1.9f, 0.9f, 1.6f, 0.65f);
			EndWindow(m, profile, 1.7f, 1.5f, 0.5f);
			Door(m, half, y0, 1.35f, Sw.White, false);
			m.Cyl(Sw.Paint2, Sw.Black, new Vector3(half + 0.09f, y1 - 0.12f, -0.6f), 0.08f, 4.6f, Vector3.forward, 8); // rolled awning
			AirConditioner(m, y1, 0.2f);
			RoofVent(m, y1, -1.9f);
			TailLights(m, profile, 0.8f);
			Tongue(m, z1, y0, bottles: true);
			SaveTrailer(vehicles, m, "Trailer_Travel", z0, z1, half, y1 + 0.3f, ("Trailer_Travel", new()
			{
				[Sw.Paint] = new(0.8f, 0.79f, 0.75f, 0.05f, 0.35f),
				[Sw.Paint2] = new(0.42f, 0.11f, 0.14f, 0.05f, 0.35f),
				[Sw.Bed] = new(0.6f, 0.59f, 0.56f, 0.05f, 0.3f),
			}, Rust.None));
		}

		private static void BuildMotorhome(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float half = 1.22f, z0 = -3.5f, z1 = 1.5f, y0 = 0.6f, y1 = 3.0f, cab = 1.0f;
			var profile = new[] { V(z0, y0), V(z1, y0), V(z1, y1), V(z0 + 0.15f, y1), V(z0, y1 - 0.15f) };
			Shell(m, profile, half, (y0, 1.1f, Sw.Paint), (1.1f, 1.24f, Sw.Paint2), (1.24f, 1.32f, Sw.Paint),
				(1.32f, 1.4f, Sw.Paint3), (1.4f, y1, Sw.Paint));
			// Bunk over the cab.
			var bunk = new[] { V(z1, 2.1f), V(2.35f, 2.2f), V(2.61f, 2.36f), V(2.70f, 2.47f),
				V(2.72f, 2.57f), V(2.69f, 2.69f), V(2.56f, 2.89f), V(2.46f, 2.97f), V(2.32f, y1), V(z1, y1) };
			m.Extrude(Sw.Paint, bunk, -half, half);
			Window(m, half, 0f, 2.6f, 2.0f, 0.7f, 0.35f);
			// Van cab: hood, raked windshield, doors.
			m.Extrude(Sw.Paint, new[] { V(z1, 0.55f), V(3.45f, 0.55f), V(3.5f, 1.1f), V(2.75f, 1.35f), V(z1, 1.4f) }, -cab, cab);
			m.Extrude(Sw.Glass, new[] { V(z1, 1.38f), V(2.75f, 1.33f), V(2.2f, 2.14f), V(z1, 2.12f) }, -cab + 0.05f, cab - 0.05f);
			m.BoxPair(Sw.Paint2, new Vector3(cab + 0.004f, 1.17f, 2.3f), new Vector3(0.01f, 0.12f, 1.6f));
			foreach (float z in new[] { 1.62f, 2.55f })
				m.BoxPair(Sw.Black, new Vector3(cab + 0.004f, 0.98f, z), new Vector3(0.01f, 0.8f, 0.02f));
			m.BoxPair(Sw.Chrome, new Vector3(cab + 0.02f, 1.22f, 1.75f), new Vector3(0.03f, 0.04f, 0.14f));
			m.BoxPair(Sw.Plastic, new Vector3(cab + 0.16f, 1.6f, 2.5f), new Vector3(0.22f, 0.28f, 0.1f));
			m.Box(Sw.Grille, new Vector3(0f, 0.88f, 3.48f), new Vector3(1.0f, 0.32f, 0.04f), Quaternion.Euler(-5f, 0f, 0f));
			m.BoxPair(Sw.Head, new Vector3(0.72f, 0.88f, 3.48f), new Vector3(0.32f, 0.22f, 0.04f), Quaternion.Euler(-5f, 0f, 0f));
			m.Box(Sw.Chrome, new Vector3(0f, 0.58f, 3.55f), new Vector3(2.05f, 0.18f, 0.14f));
			Chassis(m, 0.9f, 0.35f, 0.62f, z0 + 0.1f, 3.3f);
			TrailerWheels(m, half, 0.4f, y0, Sw.Paint, -1.9f);
			TrailerWheels(m, cab, 0.4f, 0.55f, Sw.Paint, 2.85f);
			Window(m, half, 1f, 2.1f, -2.4f, 1.3f, 0.65f);
			Window(m, half, -1f, 2.1f, -2.2f, 1.5f, 0.65f);
			Window(m, half, -1f, 2.1f, 0.2f, 1.1f, 0.65f);
			Panel(m, Sw.Chrome, new Vector3(0, 2.15f, z0 - 0.015f), Vector3.back, Vector3.up, 1.5f, 0.7f, 0.1f, 0.02f);
			Panel(m, Sw.Glass, new Vector3(0, 2.15f, z0 - 0.02f), Vector3.back, Vector3.up, 1.4f, 0.6f, 0.06f, 0);
			Door(m, half, y0, 0.2f, Sw.White, false);
			AirConditioner(m, y1, -1.0f);
			RoofVent(m, y1, -2.5f);
			TailLights(m, profile, 0.85f);
			// Ladder at the back.
			foreach (float x in new[] { 0.75f, 1.05f })
				m.Box(Sw.Chrome, new Vector3(x, 1.9f, z0 - 0.07f), new Vector3(0.03f, 2.2f, 0.03f));
			for (int i = 0; i < 6; i++)
				m.Box(Sw.Chrome, new Vector3(0.9f, 1.0f + i * 0.35f, z0 - 0.07f), new Vector3(0.3f, 0.025f, 0.025f));
			var mesh = SaveMesh(m, "Motorhome_Cream");
			vehicles["Motorhome_Cream"] = SaveVehicle("Motorhome_Cream", mesh, TrailerVariant("Motorhome_Cream", new()
			{
				[Sw.Paint] = new(0.86f, 0.82f, 0.72f, 0.05f, 0.4f),
				[Sw.Paint2] = new(0.55f, 0.3f, 0.14f, 0.05f, 0.4f),
				[Sw.Paint3] = new(0.85f, 0.52f, 0.18f, 0.05f, 0.4f),
			}, rim: "steel_white"), MinMax(new Vector3(-half, 0f, z0 - 0.1f), new Vector3(half, y1 + 0.3f, 3.62f)));
		}

		// ------------------------------------------------------------------ parts

		// Side outline (z, y) with rounded top corners and small bottom ones; convex, counter-clockwise from the bottom back.
		private static Vector2[] RoundedProfile(float z0, float z1, float y0, float y1, float rBack, float rFront, float rLow)
		{
			const int steps = 6;
			var points = new List<Vector2>();
			void Corner(float z, float y, float r, float from)
			{
				int n = r > 0.5f ? steps : r < 0.15f ? 2 : 3;
				for (int i = 0; i <= n; i++)
				{
					float a = (from + 90f * i / n) * Mathf.Deg2Rad;
					points.Add(V(z + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r));
				}
			}
			Corner(z0 + rLow, y0 + rLow, rLow, 180f);
			Corner(z1 - rLow, y0 + rLow, rLow, 270f);
			Corner(z1 - rFront, y1 - rFront, rFront, 0f);
			Corner(z0 + rBack, y1 - rBack, rBack, 90f);
			return points.ToArray();
		}

		// Keep the wheel and palette UVs from the vehicle atlas. Use the space between them for sheet metal.
		private const int TrailerSize = 256;
		private static readonly RectInt Siding = new(36, 164, 168, 92);
		private static readonly RectInt Accent = new(0, 124, 172, 40);
		private static readonly RectInt Roofing = new(104, 32, 152, 88);

		private static Material TrailerVariant(string name, Dictionary<Sw, Swatch> colours, Rust rust = Rust.None,
			string rim = "steel")
		{
			string matName = $"Veh_{name}";
			BuiltMaterials.Add(matName);
			bool silver = name == "Trailer_Silver";
			void Finish(Texture2D albedo, Texture2D ms)
			{
				// Bake weathering into the ribs so even the clean variants have uninterrupted siding.
				var rimRect = VehicleMesh.DetailUV("rim").Value;
				var edge = VehicleMesh.DetailUV("rust_edge_b").Value;
				var spot = VehicleMesh.DetailUV("rust_spot_a").Value;
				foreach (var tex in new[] { albedo, ms })
				{
					var pixels = new Color[TrailerSize * TrailerSize];
					for (int y = 0; y < TrailerSize; y++)
					for (int x = 0; x < TrailerSize; x++)
					{
						float u = (x + 0.5f) / TrailerSize, v = (y + 0.5f) / TrailerSize;
						const float pad = 2f / TrailerSize;
						bool keep = (x < 64 && y < 64) || (u >= rimRect.xMin - pad && u <= rimRect.xMax + pad &&
							v >= rimRect.yMin - pad && v <= rimRect.yMax + pad);
						pixels[y * TrailerSize + x] = keep
							? tex.GetPixelBilinear(u, v)
							: tex.GetPixel(8, 8);
					}
					if (rust == Rust.All)
					{
						void Patch(Rect source, int left, int bottom, int w, int h)
						{
							for (int j = 0; j < h; j++)
							for (int i = 0; i < w; i++)
								pixels[(Siding.y + bottom + j) * TrailerSize + Siding.x + left + i] =
									tex.GetPixelBilinear(source.x + source.width * (i + 0.5f) / w,
										source.y + source.height * (j + 0.5f) / h);
						}
						for (int i = 0; i < 5; i++) Patch(edge, 10 + i * 29, 8, 29, 10);
						Patch(spot, 22, 19, 16, 20);
						Patch(spot, 135, 16, 20, 19);
					}
					tex.Reinitialize(TrailerSize, TrailerSize, TextureFormat.RGBA32, false);
					tex.SetPixels(pixels);
				}

				void Sheet(RectInt area, Swatch paint, bool roof)
				{
					for (int j = 0; j < area.height; j++)
					for (int i = 0; i < area.width; i++)
					{
						int x = Mathf.Clamp(i - 4, 0, area.width - 9);
						int y = Mathf.Clamp(j - 4, 0, area.height - 9);
						int seam = x % (roof ? 24 : 40);
						int rib = y % (silver || roof ? 20 : 5);
						float grain = Mathf.PerlinNoise(x * 0.31f, y * 0.55f) - 0.5f;
						float stain = Mathf.PerlinNoise(x * 0.11f, y * 0.038f) - 0.5f;
						float light = 1f + grain * 0.09f + stain * 0.13f;
						if (rib == 0) light -= silver || roof ? 0.08f : 0.14f;
						if (rib == 1) light += 0.055f;
						if (seam == 0) light -= 0.17f;
						if (seam == 1) light += 0.08f;
						if (seam == 2 && y % 6 == 2) light -= 0.28f;
						if (!roof) light -= 0.12f * Mathf.Clamp01(1f - y / 12f);
						bool worn = rust == Rust.All && area.Equals(Siding);
						var c = (worn ? albedo.GetPixel(area.x + i, area.y + j) : paint.Color) * light;
						c.a = 1f;
						albedo.SetPixel(area.x + i, area.y + j, c);
						var gloss = worn ? ms.GetPixel(area.x + i, area.y + j) : new Color(paint.Metallic, 0, 0, paint.Smoothness);
						gloss.a = Mathf.Clamp01(gloss.a + (light - 1f) * 0.65f);
						ms.SetPixel(area.x + i, area.y + j, gloss);
					}
				}
				Sheet(Siding, colours[Sw.Paint], false);
				Sheet(Accent, colours[Sw.Paint2], false);
				Sheet(Roofing, colours[name.StartsWith("Trailer_Retro") ? Sw.Paint2 : Sw.Paint], true);
			}
			return VehicleMesh.PaletteMaterial(MatFolder, PaletteFolder, matName, BasePalette(), colours, rust, rim,
				System.Array.Empty<string>(), Finish);
		}

		private static Vector2 SheetUV(RectInt area, float u, float v) =>
			new((area.x + 4.5f + u * (area.width - 9)) / TrailerSize,
				(area.y + 4.5f + v * (area.height - 9)) / TrailerSize);

		// Outer skin only. The sloped edge trim joins the inset side panels to the roof and end sheets.
		private static void Shell(VehicleMesh m, Vector2[] profile, float half, params (float y0, float y1, Sw s)[] bands)
		{
			const float bevel = 0.055f;
			float z0 = profile[0].x, z1 = z0;
			var inset = new Vector2[profile.Length];
			for (int i = 0; i < profile.Length; i++)
			{
				var p = profile[i];
				z0 = Mathf.Min(z0, p.x);
				z1 = Mathf.Max(z1, p.x);
				var a = Vector2.Perpendicular((p - profile[(i + profile.Length - 1) % profile.Length]).normalized);
				var b = Vector2.Perpendicular((profile[(i + 1) % profile.Length] - p).normalized);
				inset[i] = p + (a + b) * (bevel / (1f + Vector2.Dot(a, b)));
			}

			Vector3 Point(float x, Vector2 p) => new(x, p.y, p.x);
			float Along(float z) => Mathf.InverseLerp(z0, z1, z);
			float Up(float y) => Mathf.InverseLerp(bands[0].y0, bands[^1].y1, y);
			foreach (var (y0, y1, s) in bands)
			{
				var band = ClipY(ClipY(inset, y0, true), y1, false);
				Vector2 UV(Vector2 p) => s == Sw.Paint3 ? VehicleMesh.SlotUV(s) :
					SheetUV(s == Sw.Paint ? Siding : Accent, Along(p.x), Up(p.y));
				foreach (float side in new[] { -1f, 1f })
				for (int i = 2; i < band.Length; i++)
					m.TriUV(Point(side * half, band[0]), Point(side * half, band[i - 1]), Point(side * half, band[i]),
						UV(band[0]), UV(band[i - 1]), UV(band[i]), Vector3.right * side);
			}

			float edge = half - bevel;
			for (int i = 0; i < profile.Length; i++)
			{
				int next = (i + 1) % profile.Length;
				var a = profile[i];
				var b = profile[next];
				var normal = new Vector3(0, a.x - b.x, b.y - a.y).normalized;
				foreach (float side in new[] { -1f, 1f })
					m.Quad(Sw.Chrome, Point(side * half, inset[i]), Point(side * half, inset[next]),
						Point(side * edge, b), Point(side * edge, a), normal + Vector3.right * side);
				if (normal.y > 0.7f)
				{
					Vector2 Roof(Vector3 p) => SheetUV(Roofing, Along(p.z), Mathf.InverseLerp(-edge, edge, p.x));
					var l = Point(-edge, a);
					var r = Point(edge, a);
					var t = Point(edge, b);
					var u = Point(-edge, b);
					m.TriUV(l, r, t, Roof(l), Roof(r), Roof(t), normal);
					m.TriUV(l, t, u, Roof(l), Roof(t), Roof(u), normal);
					continue;
				}
				foreach (var (low, high, sw) in bands)
				{
					if (Mathf.Max(a.y, b.y) < low || Mathf.Min(a.y, b.y) > high) continue;
					Vector2 Clamp(Vector2 p) => Mathf.Approximately(a.y, b.y) ? p :
						Vector2.Lerp(a, b, (Mathf.Clamp(p.y, low, high) - a.y) / (b.y - a.y));
					var c = Clamp(a);
					var d = Clamp(b);
					m.Quad(sw, Point(-edge, c), Point(edge, c), Point(edge, d), Point(-edge, d), normal);
				}
			}
		}

		private static Vector2[] ClipY(Vector2[] polygon, float y, bool above)
		{
			var result = new List<Vector2>();
			bool Inside(Vector2 p) => above ? p.y >= y : p.y <= y;
			for (int i = 0; i < polygon.Length; i++)
			{
				var a = polygon[i];
				var b = polygon[(i + 1) % polygon.Length];
				if (Inside(a))
					result.Add(a);
				if (Inside(a) != Inside(b))
					result.Add(Vector2.Lerp(a, b, (y - a.y) / (b.y - a.y)));
			}
			return result.ToArray();
		}

		// Z of the outline's end (front: the largest z) at the height y.
		private static float EndZ(Vector2[] profile, float y, bool front)
		{
			float best = front ? float.MinValue : float.MaxValue;
			for (int i = 0; i < profile.Length; i++)
			{
				var a = profile[i];
				var b = profile[(i + 1) % profile.Length];
				if (Mathf.Min(a.y, b.y) > y || Mathf.Max(a.y, b.y) < y)
					continue;
				float z = Mathf.Approximately(a.y, b.y) ? (front ? Mathf.Max(a.x, b.x) : Mathf.Min(a.x, b.x))
					: Mathf.Lerp(a.x, b.x, (y - a.y) / (b.y - a.y));
				best = front ? Mathf.Max(best, z) : Mathf.Min(best, z);
			}
			return best;
		}

		// Wheels half sunk in the side: a dark well behind each and one fender lip over the whole axle group.
		private static void TrailerWheels(VehicleMesh m, float half, float r, float bottom, Sw fender, params float[] axles)
		{
			float w = 0.22f, top = r * 2f + 0.08f;
			foreach (float z in axles)
				foreach (float side in new[] { -1f, 1f })
					m.Wheel(new Vector3(side * (half + 0.03f - w * 0.5f), r, z), r, w, side, Sw.Tire, r * 0.58f, seg: 16, back: true);
			// A circular opening on each end, joined by a short straight crown for tandem wheels.
			float radius = top - r, start = Mathf.Asin((bottom - r) / radius);
			float first = Mathf.Min(axles), last = Mathf.Max(axles);
			foreach (float side in new[] { -1f, 1f })
			{
				Vector3 Point(float x, float z, float angle, float rad) =>
					new(side * (half + x), r + Mathf.Sin(angle) * rad, z + Mathf.Cos(angle) * rad);
				var hub = new Vector3(side * (half + 0.015f), bottom, (first + last) * 0.5f);
				void Lip(float za, float a, float zb, float b)
				{
					var p = Point(0.085f, za, a, radius);
					var q = Point(0.085f, zb, b, radius);
					var outerP = Point(0.07f, za, a, radius + 0.048f);
					var outerQ = Point(0.07f, zb, b, radius + 0.048f);
					var back = Vector3.right * side * 0.07f;
					var n = new Vector3(0, Mathf.Sin((a + b) / 2), Mathf.Cos((a + b) / 2));
					m.Tri(Sw.Under, hub, p - back, q - back, back);
					m.Quad(Sw.Under, p - back, q - back, q, p, -n);
					m.Quad(fender, p, q, outerQ, outerP, back);
					m.Quad(fender, outerP, outerQ, outerQ - back, outerP - back, n);
				}
				const float crown = Mathf.PI / 2;
				for (int i = 0; i < 5; i++)
				{
					float a = Mathf.Lerp(start, crown, i / 5f), b = Mathf.Lerp(start, crown, (i + 1) / 5f);
					Lip(last, a, last, b);
					Lip(first, Mathf.PI - b, first, Mathf.PI - a);
				}
				if (last > first) Lip(first, crown, last, crown);
			}
		}

		// Thin rounded panel with its back embedded into the wall.
		private static void Panel(VehicleMesh m, Sw sw, Vector3 centre, Vector3 normal, Vector3 up,
			float width, float height, float radius, float depth)
		{
			var right = Vector3.Cross(up, normal);
			var outline = RoundedProfile(-width / 2, width / 2, -height / 2, height / 2, radius, radius, radius);
			Vector3 P(Vector2 p) => centre + right * p.x + up * p.y;
			for (int i = 0; i < outline.Length; i++)
			{
				var a = P(outline[i]);
				var b = P(outline[(i + 1) % outline.Length]);
				m.Tri(sw, centre, a, b, normal);
				if (depth > 0)
					m.Quad(sw, a, b, b - normal * depth, a - normal * depth, Vector3.Cross(b - a, normal));
			}
		}

		// Framed window with drawn-back curtains; side ±1 = one side, 0 = both.
		private static void Window(VehicleMesh m, float half, float side, float y, float z, float length, float height)
		{
			foreach (float s in side == 0f ? new[] { -1f, 1f } : new[] { side })
			{
				var n = Vector3.right * s;
				var c = new Vector3(s * half, y, z);
				Panel(m, Sw.Chrome, c + n * 0.02f, n, Vector3.up, length + 0.1f, height + 0.1f, 0.11f, 0.024f);
				Panel(m, Sw.Black, c + n * 0.022f, n, Vector3.up, length + 0.035f, height + 0.035f, 0.08f, 0);
				Panel(m, Sw.Glass, c + n * 0.025f, n, Vector3.up, length, height, 0.065f, 0);
				foreach (float e in new[] { -1f, 1f })
					m.Box(Sw.Vanilla, new Vector3(s * (half + 0.018f), y, z + e * (length * 0.5f - 0.08f)), new Vector3(0.018f, height - 0.045f, 0.14f));
				m.Box(Sw.Chrome, new Vector3(s * (half + 0.02f), y, z), new Vector3(0.018f, height, 0.03f));
			}
		}

		// Windows on both ends, laid on the outline between two heights.
		private static void EndWindow(VehicleMesh m, Vector2[] profile, float y, float width, float height)
		{
			foreach (bool front in new[] { false, true })
			{
				var low = V(EndZ(profile, y - height * 0.5f, front), y - height * 0.5f);
				var high = V(EndZ(profile, y + height * 0.5f, front), y + height * 0.5f);
				var up = new Vector3(0f, high.y - low.y, high.x - low.x);
				var outward = new Vector3(0f, 0f, front ? 1f : -1f);
				var rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.Cross(up, outward), up), up);
				// Move the entire frame clear of any bend between the sill and the header.
				var centre = new Vector3(0, y, (low.x + high.x) / 2);
				var n = rotation * Vector3.forward;
				float offset = 0;
				foreach (var p in profile)
					if (p.y >= low.y && p.y <= high.y)
						offset = Mathf.Max(offset, Vector3.Dot(new Vector3(0, p.y, p.x) - centre, n));
				centre += n * offset;
				Panel(m, Sw.Chrome, centre + n * 0.025f, n, up.normalized, width + 0.1f, up.magnitude + 0.1f, 0.11f, 0.06f + offset);
				Panel(m, Sw.Glass, centre + n * 0.03f, n, up.normalized, width, up.magnitude, 0.07f, 0);
			}
		}

		// Entrance on +X: frame, panel, window, handle, folding step.
		private static void Door(VehicleMesh m, float half, float bottom, float z, Sw panel, bool roundWindow)
		{
			const float width = 0.72f, height = 1.75f;
			float y0 = bottom + 0.08f, y = y0 + height * 0.5f;
			Panel(m, Sw.Chrome, new Vector3(half + 0.025f, y, z), Vector3.right, Vector3.up, width + 0.08f, height + 0.08f, 0.105f, 0.03f);
			Panel(m, panel, new Vector3(half + 0.033f, y, z), Vector3.right, Vector3.up, width, height, 0.07f, 0.01f);
			foreach (float dy in new[] { -0.55f, 0.55f })
				m.Cyl(Sw.Chrome, Sw.Chrome, new Vector3(half + 0.045f, y + dy, z + width / 2), 0.022f, 0.14f, Vector3.up, 6);
			if (roundWindow)
			{
				m.Cyl(Sw.Chrome, Sw.Chrome, new Vector3(half + 0.03f, y + 0.42f, z), 0.2f, 0.03f, Vector3.right, 12);
				m.Cyl(Sw.Glass, Sw.Glass, new Vector3(half + 0.036f, y + 0.42f, z), 0.16f, 0.03f, Vector3.right, 12);
			}
			else
				Panel(m, Sw.Glass, new Vector3(half + 0.041f, y + 0.4f, z), Vector3.right, Vector3.up, width - 0.26f, 0.55f, 0.05f, 0.01f);
			m.Box(Sw.Black, new Vector3(half + 0.05f, y - 0.08f, z - width * 0.5f + 0.09f), new Vector3(0.04f, 0.05f, 0.12f));
			m.Box(Sw.Grille, new Vector3(half + 0.2f, 0.28f, z), new Vector3(0.4f, 0.05f, width));
			foreach (float e in new[] { -1f, 1f })
				m.Box(Sw.Black, new Vector3(half + 0.2f, 0.14f, z + e * (width * 0.5f - 0.04f)), new Vector3(0.05f, 0.28f, 0.04f));
		}

		private static void RoofVent(VehicleMesh m, float roof, float z)
		{
			var c = new Vector3(0f, roof, z);
			Panel(m, Sw.Plastic, c + Vector3.up * 0.05f, Vector3.up, Vector3.forward, 0.54f, 0.54f, 0.08f, 0.06f);
			Panel(m, Sw.White, c + Vector3.up * 0.13f, Vector3.up, Vector3.forward, 0.48f, 0.48f, 0.075f, 0.085f);
			Panel(m, Sw.PaleBlue, c + Vector3.up * 0.14f, Vector3.up, Vector3.forward, 0.38f, 0.38f, 0.055f, 0.012f);
		}

		private static void AirConditioner(VehicleMesh m, float roof, float z)
		{
			var c = new Vector3(0f, roof, z);
			Panel(m, Sw.Plastic, c + Vector3.up * 0.17f, Vector3.up, Vector3.forward, 0.72f, 0.96f, 0.12f, 0.18f);
			Panel(m, Sw.White, c + Vector3.up * 0.26f, Vector3.up, Vector3.forward, 0.76f, 1f, 0.14f, 0.1f);
			var fan = c + new Vector3(0, 0.265f, -0.12f);
			m.Cyl(Sw.Grille, Sw.Under, fan, 0.26f, 0.016f, Vector3.up, 16);
			for (int i = -3; i <= 3; i++)
			{
				float offset = i * 0.065f;
				float span = 2f * Mathf.Sqrt(0.26f * 0.26f - offset * offset);
				m.Box(Sw.Chrome, fan + new Vector3(0, 0.014f, offset), new Vector3(span, 0.016f, 0.022f));
			}
			m.Cyl(Sw.Plastic, Sw.Plastic, fan + Vector3.up * 0.02f, 0.07f, 0.02f, Vector3.up, 10);
			for (int i = 0; i < 4; i++)
				m.Box(Sw.Grille, c + new Vector3(0, 0.26f, 0.23f + i * 0.05f), new Vector3(0.5f, 0.012f, 0.023f));
		}

		private static void TailLights(VehicleMesh m, Vector2[] profile, float y)
		{
			float z = EndZ(profile, y, false);
			m.BoxPair(Sw.Tail, new Vector3(0.85f, y, z - 0.01f), new Vector3(0.14f, 0.2f, 0.05f));
			m.Box(Sw.Plate, new Vector3(0f, y, z - 0.01f), new Vector3(0.32f, 0.16f, 0.03f));
			m.Box(Sw.Chrome, new Vector3(0f, 0.52f, z - 0.02f), new Vector3(1.9f, 0.12f, 0.12f));
		}

		// A-frame drawbar on a jack, gas bottles, corner stands: the trailer is parked, not hitched.
		private static void Tongue(VehicleMesh m, float z1, float bottom, bool bottles)
		{
			Chassis(m, 0.85f, bottom - 0.16f, bottom + 0.02f, -z1 + 0.2f, z1 - 0.2f);
			float y = bottom - 0.06f, length = Mathf.Sqrt(TongueLength * TongueLength + 0.75f * 0.75f);
			float yaw = Mathf.Atan2(0.75f, TongueLength) * Mathf.Rad2Deg;
			foreach (float s in new[] { -1f, 1f })
				m.Box(Sw.Black, new Vector3(s * 0.375f, y, z1 + TongueLength * 0.5f - 0.1f), new Vector3(0.08f, 0.1f, length),
					Quaternion.Euler(0f, -s * yaw, 0f));
			m.Box(Sw.Grille, new Vector3(0f, y + 0.04f, z1 + TongueLength - 0.08f), new Vector3(0.14f, 0.14f, 0.26f));
			m.Box(Sw.Grille, new Vector3(0f, y * 0.5f + 0.15f, z1 + TongueLength - 0.35f), new Vector3(0.07f, y + 0.3f, 0.07f));
			m.Box(Sw.Black, new Vector3(0f, 0.02f, z1 + TongueLength - 0.35f), new Vector3(0.24f, 0.04f, 0.24f));
			foreach (float z in new[] { -z1 + 0.45f, z1 - 0.45f })
				m.BoxPair(Sw.Black, new Vector3(0.9f, bottom * 0.5f, z), new Vector3(0.07f, bottom, 0.07f));
			if (!bottles)
				return;
			// Against the front wall, standing in a tray that spans the two beams, a strap round both.
			float bz = z1 + 0.17f, tray = y + 0.07f;
			m.Box(Sw.Black, new Vector3(0f, tray, bz), new Vector3(1.3f, 0.05f, 0.36f));
			m.Box(Sw.Black, new Vector3(0f, tray + 0.06f, bz + 0.17f), new Vector3(0.72f, 0.09f, 0.025f));
			m.Box(Sw.Grille, new Vector3(0f, tray + 0.34f, bz + 0.155f), new Vector3(0.68f, 0.045f, 0.02f));
			foreach (float s in new[] { -1f, 1f })
				m.Box(Sw.Grille, new Vector3(s * 0.335f, tray + 0.34f, bz - 0.01f), new Vector3(0.02f, 0.045f, 0.34f));
			foreach (float x in new[] { -0.17f, 0.17f })
			{
				m.Cyl(Sw.White, null, new Vector3(x, tray + 0.25f, bz), 0.15f, 0.46f, Vector3.up, 10);
				m.Sphere(Sw.White, new Vector3(x, tray + 0.48f, bz), 0.15f, 10, 4, new Vector3(1f, 0.5f, 1f));
				m.Box(Sw.Chrome, new Vector3(x, tray + 0.6f, bz), new Vector3(0.06f, 0.1f, 0.06f));
			}
		}

		private static Bounds MinMax(Vector3 min, Vector3 max) => new((min + max) * 0.5f, max - min);

		// One mesh, one prefab per colour variant.
		private static void SaveTrailer(Dictionary<string, VehicleInfo> vehicles, VehicleMesh m, string meshName, float z0,
			float z1, float half, float top, params (string name, Dictionary<Sw, Swatch> colours, Rust rust)[] variants)
		{
			var mesh = SaveMesh(m, meshName);
			var footprint = MinMax(new Vector3(-half, 0f, z0), new Vector3(half, top, z1 + TongueLength));
			foreach (var (name, colours, rust) in variants)
				vehicles[name] = SaveVehicle(name, mesh, TrailerVariant(name, colours, rust), footprint);
		}
	}
}
