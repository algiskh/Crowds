using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Ray's own car: a compact '90s pickup (Pickup_Ray). Measured from the blueprint Assets/REFs/Vehicles/ford_ranger.gif
	/// (side, scaled to the real 4.68 m) and ford_ranger2.png (front, rear): wheels r 0.34 at z +1.48 / −1.34, round arches
	/// 0.42 topping at 0.80, sills 0.38, belt 1.12-1.18, roof 1.69, body 1.76 wide, roof 1.37, hood 1.19 at the cowl falling to
	/// 1.0 over the lamps, windshield bowed forward (z 1.09 in the middle, 0.92 at the pillars), cab back leaning from z −0.33 to
	/// −0.17, bed −2.24…−0.41 with a dark gap to the cab, door seams z 0.91 / −0.29, a moulding at y 0.67-0.715. Everything on the
	/// sides (moulding, arch lips, seams, rust) is laid on the skin of the body: the sides lean in, a strip at a fixed x would
	/// hang in the air. No badges. See Docs/VehiclesFeature.md.
	/// </summary>
	public static partial class VehicleBuilder
	{
		[MenuItem("Tools/Crowds/Content/Build Ray's Pickup")]
		public static void BuildCompactPickupOnly()
		{
			EnsureVehicleFolders();
			BuildCompactPickup(new Dictionary<string, VehicleInfo>());
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Ray's pickup built.");
		}

		private static void BuildCompactPickup(Dictionary<string, VehicleInfo> vehicles)
		{
			var m = new VehicleMesh();
			const float r = 0.34f, w = 0.21f, wx = 0.755f, zF = 1.48f, zR = -1.34f, hw = 0.88f, hwTop = 0.80f;
			const float nose = 2.28f, tail = -2.24f, bedFront = -0.41f, cabBack = -0.33f, bedTop = 1.155f, bedFloor = 0.70f;
			const float inner = wx - w * 0.5f - 0.01f;
			var archF = new Arch(zF, 0.39f, 0.415f, 2.15f);
			var archR = new Arch(zR, 0.39f, 0.415f, 2.15f);
			Wheels(m, r, w, wx, zF, zR, 0.215f, back: true);
			Chassis(m, 0.74f, 0.32f, 0.42f, -2.1f, 2.0f);
			Tub(m, inner, archF, 0.32f, 0.82f);
			Tub(m, inner, archR, 0.32f, bedFloor - 0.03f); // below the bed floor, the wheel humps close the arch above it

			// Front clip + cab, and the bed. Edges: 0 bottom, 1-4 sides, 5 top.
			var front = new[]
			{
				new BodyKey(cabBack, 0.38f, 1.16f, hw, hwTop, 0.06f, 0.05f),
				new BodyKey(0.95f, 0.38f, 1.18f, hw, hwTop, 0.06f, 0.05f),
				new BodyKey(1.12f, 0.38f, 1.19f, hw, hwTop, 0.06f, 0.08f),
				new BodyKey(1.6f, 0.38f, 1.16f, hw, 0.79f, 0.06f, 0.1f),
				new BodyKey(1.94f, 0.39f, 1.105f, 0.875f, 0.785f, 0.06f, 0.1f),
				new BodyKey(2.12f, 0.46f, 1.06f, 0.86f, 0.78f, 0.06f, 0.08f),
				new BodyKey(2.24f, 0.5f, 1.015f, 0.84f, 0.79f, 0.06f, 0.05f),
				new BodyKey(nose, 0.52f, 0.985f, 0.82f, 0.80f, 0.06f, 0.02f),
			};
			var bed = new[]
			{
				new BodyKey(tail, 0.47f, bedTop, 0.86f, hwTop, 0.06f, 0.03f),
				new BodyKey(-2.15f, 0.44f, bedTop, hw, hwTop, 0.06f, 0.03f),
				new BodyKey(zR - 0.46f, 0.385f, bedTop, hw, hwTop, 0.06f, 0.03f),
				new BodyKey(bedFront, 0.38f, bedTop, hw, hwTop, 0.06f, 0.03f),
			};
			m.BodyFlatArches(front, new[] { archF }, (edge, _) => edge == 0 ? Sw.Under : Sw.Paint, Sw.Paint, Sw.Paint, Sw.Under, inner);
			m.BodyFlatArches(bed, new[] { archR }, (edge, _) => edge == 0 ? Sw.Under : edge == 5 ? null : Sw.Paint, Sw.Paint, Sw.Paint, Sw.Under, inner);
			m.BoxMinMax(Sw.Under, new Vector3(-0.76f, 0.4f, bedFront - 0.01f), new Vector3(0.76f, 1.08f, cabBack + 0.01f)); // in the gap
			BedInside(m, tail, bedFront, 0.70f, bedFloor, bedTop, Sw.Bed, archR);

			// ---- on the skin of the sides
			const float moldY0 = 0.665f, moldY1 = 0.71f, band = 0.05f, proud = 0.012f;
			m.SkinArchLip(Sw.Paint, front, archF, band, proud + 0.004f);
			m.SkinArchLip(Sw.Paint, bed, archR, band, proud + 0.004f);
			// The moulding runs into the arch lips and ends there.
			const float cut = 0.335f;
			m.SkinPatchPair(Sw.Plastic, front, cabBack + 0.005f, zF - cut, moldY0, moldY1, proud);
			m.SkinPatchPair(Sw.Plastic, bed, zR + cut, bedFront - 0.005f, moldY0, moldY1, proud);
			m.SkinPatchPair(Sw.Plastic, bed, tail + 0.005f, zR - cut, moldY0, moldY1, proud);
			const float doorF = 0.91f, doorR = -0.285f, doorLow = 0.45f;
			foreach (float z in new[] { doorF, doorR })
			{
				m.SkinPatchPair(Sw.Black, front, z - 0.006f, z + 0.006f, doorLow, 1.12f, 0.007f); // over the mud
				m.SkinPatchPair(Sw.Black, front, z - 0.006f, z + 0.006f, moldY0, moldY1, proud + 0.002f); // across the moulding
			}
			m.SkinPatchPair(Sw.Black, front, doorR, doorF, doorLow - 0.006f, doorLow + 0.006f, 0.003f);
			m.SkinPatchPair(Sw.Black, front, -0.165f, -0.035f, 0.965f, 1.025f, 0.012f); // handle
			foreach (float s in new[] { -1f, 1f }) // hood seams along its slope
				for (int i = 2; i < front.Length - 1; i++)
				{
					Vector3 H(BodyKey k, float x) => new(s * x, k.Top + 0.003f, k.Z);
					m.Quad(Sw.Black, H(front[i], 0.665f), H(front[i], 0.677f), H(front[i + 1], 0.677f), H(front[i + 1], 0.665f), Vector3.up);
				}

			CompactCab(m);

			// ---- nose: lamps and grille in one picture, amber round the corner, black bumper wrapping to the arches
			m.Decal("front_compact", new Vector3(0, 0.815f, nose + 0.004f), new Vector2(1.6f, 0.33f), Vector3.forward);
			m.SkinPatchPair(Sw.Plastic, front, 2.075f, nose, 0.725f, 0.975f, 0.003f);
			m.SkinPatchPair(Sw.Amber, front, 2.09f, nose - 0.005f, 0.755f, 0.95f, 0.006f);
			Vector2[] Bar(float half, float y0, float y1, float c) =>
				new[] { new Vector2(half - c, y0), new Vector2(half, y0 + c), new Vector2(half, y1 - c), new Vector2(half - c, y1) };
			System.Func<int, int, Sw?> plastic = (_, _) => Sw.Plastic;
			m.Loft(new[] { new Ring(1.955f, Bar(0.895f, 0.45f, 0.735f, 0.03f)), new Ring(2.2f, Bar(0.88f, 0.45f, 0.735f, 0.03f)),
				new Ring(2.3f, Bar(0.82f, 0.46f, 0.73f, 0.03f)), new Ring(2.34f, Bar(0.72f, 0.5f, 0.71f, 0.03f)) }, plastic, Sw.Plastic, Sw.Plastic);
			m.Loft(new[] { new Ring(1.975f, Bar(0.865f, 0.34f, 0.46f, 0.02f)), new Ring(2.16f, Bar(0.84f, 0.34f, 0.46f, 0.02f)),
				new Ring(2.25f, Bar(0.74f, 0.36f, 0.46f, 0.02f)) }, plastic, Sw.Plastic, Sw.Plastic);
			m.Box(Sw.Black, new Vector3(0, 0.655f, 2.34f), new Vector3(0.8f, 0.035f, 0.006f)); // air slot
			m.Decal("plate_a", new Vector3(0, 0.565f, 2.344f), new Vector2(0.26f, 0.13f), Vector3.forward);

			// ---- tail: lamps in the corners of the bed, tailgate, step bumper
			CompactTailLamps(m, bed);
			m.BoxPair(Sw.Black, new Vector3(0.69f, 0.89f, tail - 0.002f), new Vector3(0.01f, 0.5f, 0.006f));
			m.Box(Sw.Black, new Vector3(0, 0.64f, tail - 0.002f), new Vector3(1.38f, 0.01f, 0.006f));
			m.Box(Sw.Paint, new Vector3(0, 0.88f, tail - 0.003f), new Vector3(1.2f, 0.3f, 0.01f)); // pressed panel
			m.Box(Sw.Black, new Vector3(0, 1.085f, tail - 0.004f), new Vector3(0.24f, 0.06f, 0.012f));
			m.BoxMinMax(Sw.Chrome, new Vector3(-0.84f, 0.45f, -2.34f), new Vector3(0.84f, 0.605f, tail + 0.03f));
			m.BoxMinMax(Sw.Black, new Vector3(-0.24f, 0.455f, -2.343f), new Vector3(0.24f, 0.6f, -2.33f));
			m.Decal("plate_b", new Vector3(0, 0.53f, -2.346f), new Vector2(0.27f, 0.13f), Vector3.back);

			// ---- rust: the sills, all along under the doors and in front of the rear wheels; a little behind them
			const float rt = 0.004f, sill = 0.384f, lip = proud + 0.004f;
			// Both sides alike, the front of the car on the right of the picture: the strip goes on in the picture of the mud.
			float mudF = MudSpan(true, archF).z0;
			m.SkinStrip("rust_edge_b", front, mudF - 0.67f, mudF, mudF, sill, sill + 0.23f, rt);
			RustSide(m, "rust_edge_b", bed, rt, sill, 0.21f, zR + 0.46f, bedFront - 0.01f);

			// ---- mud behind the wheels: on the panel, the arch lip and the moulding
			MudBehindArch(m, true, front, archF, sill, band, lip);
			MudBehindArch(m, false, bed, archR, sill, band, lip);
			MudOnStrip(m, true, front, archF, moldY0, moldY1, proud + 0.002f, zF - cut);
			MudOnStrip(m, false, bed, archR, moldY0, moldY1, proud + 0.002f, zR - cut);

			// ---- exhaust: out from under the bumper on the right
			m.Cyl(Sw.Grille, Sw.Grille, new Vector3(ExhaustX, ExhaustY, -2.2f), 0.027f, 0.36f, Vector3.back, 8);
			m.Cyl(Sw.Grille, Sw.Grille, new Vector3(ExhaustX, ExhaustY, -2.37f), 0.034f, 0.1f, Vector3.back, 8);
			m.Cyl(Sw.Under, Sw.Under, new Vector3(ExhaustX, ExhaustY, -2.37f), 0.026f, 0.104f, Vector3.back, 8);

			const float shift = CompactShift;
			m.Translate(new Vector3(0, 0, shift));
			var mesh = SaveMesh(m, "PickupCompact");
			vehicles["Pickup_Ray"] = SaveVehicle("Pickup_Ray", mesh, Variant("Pickup_Ray", new()
			{
				[Sw.Paint] = new(0.13f, 0.43f, 0.42f, 0.3f, 0.5f),
				[Sw.Chrome] = new(0.55f, 0.56f, 0.57f, 0.6f, 0.5f), // the step bumper, dull
			}, Rust.Edges, "steel", "VehicleDetails_Compact", MudLivery),
				new Bounds(new Vector3(0, 0.85f, shift), new Vector3(1.8f, 1.7f, 4.68f)));
		}

		private const float CompactShift = PickupFrontZ - 2.34f, ExhaustX = 0.46f, ExhaustY = 0.375f;

		/// <summary>The end of the exhaust pipe of Pickup_Ray, in the frame of the prefab.</summary>
		internal static readonly Vector3 CompactExhaust = new(ExhaustX, ExhaustY, -2.43f + CompactShift);

		// One lamp in each corner of the bed: the same picture runs over the rear and round the corner onto the side.
		private static void CompactTailLamps(VehicleMesh m, BodyKey[] bed)
		{
			var rect = VehicleMesh.DetailUV("tail_compact");
			if (rect == null) return;
			const float y0 = 0.715f, y1 = 1.012f;
			foreach (float s in new[] { -1f, 1f })
			{
				Vector3[] low = CompactTailLamp(bed, s, y0, 0.011f), high = CompactTailLamp(bed, s, y1, 0.011f);
				Vector3[] lowIn = CompactTailLamp(bed, s, y0, -0.002f), highIn = CompactTailLamp(bed, s, y1, -0.002f);
				float[] u = { 0f, 0.62f, 1f };
				var r = rect.Value;
				Vector2 UV(int i, float v) => new(Mathf.Lerp(r.xMin, r.xMax, u[i]), Mathf.Lerp(r.yMin, r.yMax, v));
				for (int i = 0; i < 2; i++)
				{
					var outward = i == 0 ? Vector3.back : new Vector3(s, 0f, 0f);
					m.TriUV(low[i], low[i + 1], high[i + 1], UV(i, 0f), UV(i + 1, 0f), UV(i + 1, 1f), outward);
					m.TriUV(low[i], high[i + 1], high[i], UV(i, 0f), UV(i + 1, 1f), UV(i, 1f), outward);
					m.Quad(Sw.Black, high[i], high[i + 1], highIn[i + 1], highIn[i], Vector3.up);
					m.Quad(Sw.Black, low[i], low[i + 1], lowIn[i + 1], lowIn[i], Vector3.down);
				}
				m.Quad(Sw.Black, low[0], high[0], highIn[0], lowIn[0], new Vector3(-s, 0f, 0f));
				m.Quad(Sw.Black, low[2], high[2], highIn[2], lowIn[2], Vector3.forward);
			}
		}

		// Three points of the lamp at a height: inner edge on the rear, corner, front edge on the side.
		private static Vector3[] CompactTailLamp(BodyKey[] bed, float s, float y, float t)
		{
			float back = bed[0].Z, front = -2.155f;
			float corner = VehicleMesh.BodySkinX(bed, back, y) + t;
			return new[] { new Vector3(s * 0.7f, y, back - t), new Vector3(s * corner, y, back - t), new Vector3(s * (VehicleMesh.BodySkinX(bed, front, y) + t), y, front) };
		}

		/// <summary>The red part of both tail lamps as a mesh, to light them up (cutscene K1).</summary>
		internal static Mesh CompactTailGlow()
		{
			var bed = new[] { new BodyKey(-2.24f, 0.47f, 1.155f, 0.86f, 0.80f, 0.06f, 0.03f), new BodyKey(-2.15f, 0.44f, 1.155f, 0.88f, 0.80f, 0.06f, 0.03f) };
			var m = new VehicleMesh();
			foreach (float s in new[] { -1f, 1f })
			{
				Vector3[] low = CompactTailLamp(bed, s, 0.868f, 0.014f), high = CompactTailLamp(bed, s, 1.006f, 0.014f);
				for (int i = 0; i < 2; i++)
					m.Quad(Sw.Tail, low[i], low[i + 1], high[i + 1], high[i], i == 0 ? Vector3.back : new Vector3(s, 0f, 0f));
			}
			m.Translate(new Vector3(0f, 0f, CompactShift));
			return m.Build("Pickup_TailGlow");
		}

		// The cab above the belt, quad by quad: both its ends lean, the windshield is bowed in plan (a flat middle, the sides
		// swept back to the pillars).
		private static void CompactCab(VehicleMesh m)
		{
			// From the belt (inside the body) to the roof: half width, height, z of the back wall, of the front at the pillars
			// and in the middle.
			float[] x = { 0.795f, 0.70f, 0.67f, 0.59f }, y = { 1.12f, 1.60f, 1.655f, 1.69f };
			float[] back = { -0.33f, -0.195f, -0.17f, -0.11f }, side = { 0.975f, 0.63f, 0.565f, 0.42f }, mid = { 1.18f, 0.674f, 0.605f, 0.455f };
			// Half width of the flat middle of the windshield. It widens upwards so that the side panes are flat too.
			float[] flat = { 0.42f, 0.62f, 0.6f, 0.53f };
			float At(float[] v, float h)
			{
				int i = h < y[1] ? 0 : h < y[2] ? 1 : 2;
				return Mathf.LerpUnclamped(v[i], v[i + 1], (h - y[i]) / (y[i + 1] - y[i]));
			}
			Vector3 Side(float s, int i, float z) => new(s * x[i], y[i], z);
			for (int i = 0; i < 3; i++)
			{
				foreach (float s in new[] { -1f, 1f })
				{
					m.Quad(Sw.Paint, Side(s, i, back[i]), Side(s, i, side[i]), Side(s, i + 1, side[i + 1]), Side(s, i + 1, back[i + 1]),
						new Vector3(s, i == 0 ? 0.2f : 1f, 0)); // side, roof edge
					m.Quad(Sw.Paint, Side(s, i, side[i]), new Vector3(s * flat[i], y[i], mid[i]), new Vector3(s * flat[i + 1], y[i + 1], mid[i + 1]),
						Side(s, i + 1, side[i + 1]), new Vector3(s * 0.4f, 0.7f, 1f));
				}
				m.Quad(Sw.Paint, new Vector3(-flat[i], y[i], mid[i]), new Vector3(flat[i], y[i], mid[i]), new Vector3(flat[i + 1], y[i + 1], mid[i + 1]),
					new Vector3(-flat[i + 1], y[i + 1], mid[i + 1]), new Vector3(0, 0.7f, 1f));
				m.Quad(Sw.Paint, Side(-1f, i, back[i]), Side(1f, i, back[i]), Side(1f, i + 1, back[i + 1]), Side(-1f, i + 1, back[i + 1]), Vector3.back);
			}
			foreach (float s in new[] { -1f, 1f })
				m.Quad(Sw.Paint, Side(s, 3, back[3]), Side(s, 3, side[3]), new Vector3(s * flat[3], y[3], mid[3]), new Vector3(s * flat[3], y[3], back[3]), Vector3.up);
			m.Quad(Sw.Paint, new Vector3(-flat[3], y[3], back[3]), new Vector3(flat[3], y[3], back[3]), new Vector3(flat[3], y[3], mid[3]), new Vector3(-flat[3], y[3], mid[3]), Vector3.up);

			// Windshield: rubber, then glass, on the same surface.
			Vector3 Wind(float px, float h, float off)
			{
				float ax = Mathf.Abs(px), edge = At(x, h), f = At(flat, h);
				float z = ax <= f ? At(mid, h) : Mathf.Lerp(At(mid, h), At(side, h), (ax - f) / (edge - f));
				return new Vector3(px, h, z) + new Vector3(0, 0.66f, 0.75f) * off;
			}
			Vector3[][] Panes(float inset, float y0, float y1, float off)
			{
				float e0 = At(x, y0) - inset, e1 = At(x, y1) - inset, f0 = At(flat, y0), f1 = At(flat, y1);
				return new[]
				{
					new[] { Wind(-e0, y0, off), Wind(-f0, y0, off), Wind(-f1, y1, off), Wind(-e1, y1, off) },
					new[] { Wind(-f0, y0, off), Wind(f0, y0, off), Wind(f1, y1, off), Wind(-f1, y1, off) },
					new[] { Wind(f0, y0, off), Wind(e0, y0, off), Wind(e1, y1, off), Wind(f1, y1, off) },
				};
			}
			var windN = new Vector3(0, 0.66f, 0.75f);
			foreach (var p in Panes(0.035f, 1.17f, 1.6f, 0.003f))
				m.Quad(Sw.Black, p[0], p[1], p[2], p[3], windN);
			m.GlassPane("windshield", windN, Panes(0.055f, 1.2f, 1.585f, 0.007f));

			// Side window: one pane up to the pillar, in a rubber frame. The sides of the cab are flat up to y 1.60.
			SideGlass(m, y[0], x[0], y[1], x[1], new[] { V(-0.145f, 1.17f), V(-0.085f, 1.598f), V(0.425f, 1.598f), V(0.825f, 1.17f) }, Sw.Black, 0.003f);
			SideGlass(m, y[0], x[0], y[1], x[1], new[] { V(-0.12f, 1.19f), V(-0.065f, 1.578f), V(0.415f, 1.578f), V(0.785f, 1.19f) });
			foreach (float s in new[] { -1f, 1f }) // the rear seam of the door goes on up the cab
			{
				Vector3 On(float z, float h) => new(s * (At(x, h) + 0.003f), h, z);
				m.Quad(Sw.Black, On(-0.291f, 1.14f), On(-0.279f, 1.14f), On(-0.149f, 1.6f), On(-0.161f, 1.6f), new Vector3(s, 0, 0));
			}
			// Rear window on the leaning wall, brake lamp over it.
			void Rear(Sw slot, float inset, float y0, float y1, float off)
			{
				float a = At(x, y0) - inset, b = At(x, y1) - inset, z0 = At(back, y0) - off, z1 = At(back, y1) - off;
				m.Quad(slot, new Vector3(-a, y0, z0), new Vector3(a, y0, z0), new Vector3(b, y1, z1), new Vector3(-b, y1, z1), Vector3.back);
			}
			Rear(Sw.Black, 0.07f, 1.205f, 1.595f, 0.003f);
			Rear(Sw.Glass, 0.09f, 1.225f, 1.575f, 0.006f);
			m.Box(Sw.Tail, new Vector3(0, 1.63f, At(back, 1.63f) - 0.003f), new Vector3(0.16f, 0.025f, 0.02f));
			// Mirrors: the foot goes into the corner of the window, the head on it.
			m.BoxPair(Sw.Plastic, new Vector3(0.83f, 1.21f, 0.68f), new Vector3(0.14f, 0.05f, 0.07f));
			m.BoxPair(Sw.Plastic, new Vector3(0.935f, 1.255f, 0.665f), new Vector3(0.17f, 0.145f, 0.1f));
		}
	}
}
