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
			// Riveted sheet seams.
			foreach (float z in new[] { -2.05f, -0.9f, 1.15f, 2.05f })
				m.BoxPair(Sw.Grille, new Vector3(half + 0.003f, 1.65f, z), new Vector3(0.008f, 1.8f, 0.02f));
			m.BoxPair(Sw.Grille, new Vector3(half + 0.003f, 1.32f, 0f), new Vector3(0.008f, 0.02f, 5.6f));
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
			// Corrugated lower sheets.
			for (float y = 0.75f; y < split - 0.08f; y += 0.16f)
				m.BoxPair(Sw.Grille, new Vector3(half + 0.002f, y, 0f), new Vector3(0.006f, 0.012f, z1 - z0 - 0.35f));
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
			float rust = half + 0.012f;
			RustSide(m, "rust_edge_a", rust, y0 + 0.16f, 0.24f, z0 + 0.15f, -0.95f);
			RustSide(m, "rust_edge_b", rust, y0 + 0.16f, 0.24f, 0.25f, 0.5f, -1f);
			RustSide(m, "rust_edge_b", rust, y0 + 0.16f, 0.24f, 1.5f, z1 - 0.15f);
			m.DecalPair("rust_spot_a", new Vector3(rust, 1.1f, -1.55f), new Vector2(0.4f, 0.5f), Vector3.right);
			m.DecalPair("rust_spot_b", new Vector3(rust, 1.1f, 1.75f), new Vector2(0.55f, 0.42f), Vector3.right);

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
				V(z0, y0), V(z1 - 0.35f, y0), V(z1, y0 + 0.45f), V(z1, 1.75f), V(z1 - 0.45f, y1), V(z0 + 0.15f, y1), V(z0, y1 - 0.15f),
			};
			Shell(m, profile, half, (y0, 0.95f, Sw.Paint), (0.95f, 1.07f, Sw.Paint2), (1.07f, 1.17f, Sw.Paint),
				(1.17f, 1.23f, Sw.Paint2), (1.23f, 2.45f, Sw.Paint), (2.45f, 2.55f, Sw.Paint2), (2.55f, y1, Sw.Paint));
			for (float y = 1.36f; y < 2.4f; y += 0.13f)
				m.BoxPair(Sw.Bed, new Vector3(half + 0.001f, y, -0.1f), new Vector3(0.005f, 0.01f, 6.2f));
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
			m.Extrude(Sw.Paint, new[] { V(z1, 2.1f), V(2.35f, 2.2f), V(2.75f, 2.5f), V(2.45f, y1), V(z1, y1) }, -half, half);
			m.BoxPair(Sw.Glass, new Vector3(half + 0.005f, 2.6f, 2.0f), new Vector3(0.015f, 0.35f, 0.7f));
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
			m.Box(Sw.Glass, new Vector3(0f, 2.15f, z0 - 0.005f), new Vector3(1.4f, 0.6f, 0.015f));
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
			vehicles["Motorhome_Cream"] = SaveVehicle("Motorhome_Cream", mesh, Variant("Motorhome_Cream", new()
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
				int n = r > 0.5f ? steps : 3;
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

		// The outline extruded over the width, cut into horizontal colour bands.
		private static void Shell(VehicleMesh m, Vector2[] profile, float half, params (float y0, float y1, Sw s)[] bands)
		{
			foreach (var (y0, y1, s) in bands)
			{
				var band = ClipY(ClipY(profile, y0, above: true), y1, above: false);
				if (band.Length >= 3)
					m.Extrude(s, band, -half, half);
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
					m.Wheel(new Vector3(side * (half + 0.03f - w * 0.5f), r, z), r, w, side, Sw.Tire, r * 0.58f);
			float a = Mathf.Min(axles) - r - 0.07f, b = Mathf.Max(axles) + r + 0.07f, mid = (a + b) * 0.5f;
			m.BoxPair(Sw.Under, new Vector3(half + 0.004f, (bottom + top) * 0.5f, mid), new Vector3(0.012f, top - bottom, b - a));
			m.BoxPair(fender, new Vector3(half + 0.04f, top + 0.02f, mid), new Vector3(0.1f, 0.05f, b - a + 0.1f));
			foreach (float z in new[] { a - 0.02f, b + 0.02f })
				m.BoxPair(fender, new Vector3(half + 0.04f, (bottom + top) * 0.5f + 0.02f, z), new Vector3(0.1f, top - bottom, 0.05f));
		}

		// Framed window with drawn-back curtains; side ±1 = one side, 0 = both.
		private static void Window(VehicleMesh m, float half, float side, float y, float z, float length, float height)
		{
			foreach (float s in side == 0f ? new[] { -1f, 1f } : new[] { side })
			{
				m.Box(Sw.Chrome, new Vector3(s * (half + 0.008f), y, z), new Vector3(0.024f, height + 0.1f, length + 0.1f));
				m.Box(Sw.Glass, new Vector3(s * (half + 0.016f), y, z), new Vector3(0.018f, height, length));
				foreach (float e in new[] { -1f, 1f })
					m.Box(Sw.Vanilla, new Vector3(s * (half + 0.018f), y, z + e * (length * 0.5f - 0.08f)), new Vector3(0.018f, height, 0.14f));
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
				// The outline bulges between the two heights: take the window out to its middle.
				var centre = new Vector3(0f, y, front ? Mathf.Max((low.x + high.x) * 0.5f, EndZ(profile, y, true)) :
					Mathf.Min((low.x + high.x) * 0.5f, EndZ(profile, y, false)));
				m.Box(Sw.Chrome, centre, new Vector3(width + 0.1f, up.magnitude + 0.1f, 0.03f), rotation);
				m.Box(Sw.Glass, centre, new Vector3(width, up.magnitude, 0.05f), rotation);
			}
		}

		// Entrance on +X: frame, panel, window, handle, folding step.
		private static void Door(VehicleMesh m, float half, float bottom, float z, Sw panel, bool roundWindow)
		{
			const float width = 0.72f, height = 1.75f;
			float y0 = bottom + 0.08f, y = y0 + height * 0.5f;
			m.Box(Sw.Chrome, new Vector3(half + 0.01f, y, z), new Vector3(0.03f, height + 0.08f, width + 0.08f));
			m.Box(panel, new Vector3(half + 0.018f, y, z), new Vector3(0.03f, height, width));
			if (roundWindow)
			{
				m.Cyl(Sw.Chrome, Sw.Chrome, new Vector3(half + 0.03f, y + 0.42f, z), 0.2f, 0.03f, Vector3.right, 12);
				m.Cyl(Sw.Glass, Sw.Glass, new Vector3(half + 0.036f, y + 0.42f, z), 0.16f, 0.03f, Vector3.right, 12);
			}
			else
				m.Box(Sw.Glass, new Vector3(half + 0.026f, y + 0.4f, z), new Vector3(0.03f, 0.55f, width - 0.26f));
			m.Box(Sw.Black, new Vector3(half + 0.05f, y - 0.08f, z - width * 0.5f + 0.09f), new Vector3(0.04f, 0.05f, 0.12f));
			m.Box(Sw.Grille, new Vector3(half + 0.2f, 0.28f, z), new Vector3(0.4f, 0.05f, width));
			foreach (float e in new[] { -1f, 1f })
				m.Box(Sw.Black, new Vector3(half + 0.2f, 0.14f, z + e * (width * 0.5f - 0.04f)), new Vector3(0.05f, 0.28f, 0.04f));
		}

		private static void RoofVent(VehicleMesh m, float roof, float z) =>
			m.Box(Sw.White, new Vector3(0f, roof + 0.06f, z), new Vector3(0.45f, 0.14f, 0.45f));

		private static void AirConditioner(VehicleMesh m, float roof, float z)
		{
			m.Box(Sw.White, new Vector3(0f, roof + 0.13f, z), new Vector3(0.75f, 0.28f, 1.0f));
			m.Box(Sw.Plastic, new Vector3(0f, roof + 0.14f, z), new Vector3(0.77f, 0.1f, 0.7f));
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
				vehicles[name] = SaveVehicle(name, mesh, Variant(name, colours, rust), footprint);
		}
	}
}
