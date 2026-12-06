using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Colour slots of the vehicle palette (VehicleMeshKit). Each slot is one 4×4 texel block of an 8×8 grid in the
	/// palette texture; a face of a vehicle mesh samples the centre of its slot. Variants (paint colours, the hazmat
	/// van, the olive military truck) are separate palette textures/materials on the same mesh.
	/// </summary>
	internal enum Sw
	{
		Paint, Paint2, Paint3, Glass, Tire, Rim, Hub, Chrome, Black, Plastic, Under, Head, Tail, Amber, Plate, Bed,
		Grille, White, RimWhite, IceBlue, PaleBlue, MailBlue, MailRed, AwningPink, Waffle, Strawberry, Vanilla, Mint,
		Lemon, Choco, Canvas, Wood, Count,
	}

	/// <summary>One colour slot: albedo, metallic, smoothness.</summary>
	internal readonly struct Swatch
	{
		public readonly Color Color;
		public readonly float Metallic, Smoothness;

		public Swatch(Color color, float metallic, float smoothness)
		{
			Color = color; Metallic = metallic; Smoothness = smoothness;
		}

		public Swatch(float r, float g, float b, float metallic, float smoothness) : this(new Color(r, g, b), metallic, smoothness) { }
	}

	/// <summary>A loft cross-section: the right half (x &gt; 0) of a closed ring at Z, listed bottom → top.</summary>
	internal readonly struct Ring
	{
		public readonly float Z;
		public readonly Vector2[] Right;

		public Ring(float z, Vector2[] right)
		{
			Z = z; Right = right;
		}
	}

	/// <summary>Key section of a lower body (interpolated between keys): bottom/top height, half widths, chamfers.</summary>
	internal struct BodyKey
	{
		public float Z, Bottom, Top, HalfWidth, TopHalfWidth, ChamferBottom, ChamferTop;

		public BodyKey(float z, float bottom, float top, float halfWidth, float topHalfWidth, float chamferBottom = 0.06f,
			float chamferTop = 0.05f)
		{
			Z = z; Bottom = bottom; Top = top; HalfWidth = halfWidth; TopHalfWidth = topHalfWidth;
			ChamferBottom = chamferBottom; ChamferTop = chamferTop;
		}

		public static BodyKey Lerp(BodyKey a, BodyKey b, float z)
		{
			float t = Mathf.Approximately(a.Z, b.Z) ? 0f : Mathf.Clamp01((z - a.Z) / (b.Z - a.Z));
			return new BodyKey(z, Mathf.Lerp(a.Bottom, b.Bottom, t), Mathf.Lerp(a.Top, b.Top, t),
				Mathf.Lerp(a.HalfWidth, b.HalfWidth, t), Mathf.Lerp(a.TopHalfWidth, b.TopHalfWidth, t),
				Mathf.Lerp(a.ChamferBottom, b.ChamferBottom, t), Mathf.Lerp(a.ChamferTop, b.ChamferTop, t));
		}
	}

	/// <summary>Wheel arch cut into a lower body: wheel centre Z/height, arch radius, squareness (2 = round, 4+ = flat top).</summary>
	internal readonly struct Arch
	{
		public readonly float Z, Y, Radius, Square;

		public Arch(float z, float y, float radius, float square = 2f)
		{
			Z = z; Y = y; Radius = radius; Square = square;
		}

		/// <summary>Height of the arch edge above the ground at z, or -1 outside the arch.</summary>
		public float HeightAt(float z)
		{
			float dz = Mathf.Abs(z - Z);
			if (dz > Radius) return -1f;
			// Superellipse |dz/R|^p + |dy/R|^p = 1.
			float u = dz / Radius;
			return Y + Radius * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(u, Square)), 1f / Square);
		}
	}

	/// <summary>
	/// Builds a low-poly vehicle mesh with flat-shaded faces whose UVs point at palette slots (<see cref="Sw"/>): one
	/// mesh + one material per vehicle variant (one draw call) instead of a submesh per colour. Model frame: front +Z,
	/// up +Y, ground at y = 0. Shapes: boxes, low-segment cylinders, spheres, cones, convex side extrusions and lofts
	/// (cross-sections along Z, for tapering bodies and greenhouses, with wheel-arch cuts).
	/// </summary>
	internal sealed class VehicleMesh
	{
		public const int Grid = 8;      // 8×8 slots
		public const int ArchSamples = 6; // loft bands across a wheel arch
		public const int SlotPx = 16;   // texels per slot side (exact down to mip 4)
		public const int TexSize = 512; // palette block (Grid × SlotPx, bottom-left) + the detail atlas around it

		// Detail atlas (lights, grilles, plates): ArtSource/make_vehicle_details.py, editable PNGs.
		public const string DetailsFolder = "Assets/Textures/Vehicles";
		public const string DetailsAlbedo = DetailsFolder + "/VehicleDetails_Albedo.png";
		public const string DetailsMS = DetailsFolder + "/VehicleDetails_MS.png";
		public const string DetailsEmission = DetailsFolder + "/VehicleDetails_Emission.png";
		public const string DetailsLayout = DetailsFolder + "/VehicleDetails_Layout.txt";
		private static Dictionary<string, Rect> _details;

		private readonly List<Vector3> _v = new(), _n = new();
		private readonly List<Vector2> _uv = new();
		private readonly List<int> _t = new();

		public int Triangles => _t.Count / 3;

		public static Vector2 SlotUV(Sw s)
		{
			int i = (int)s;
			return new Vector2((i % Grid + 0.5f) * SlotPx / TexSize, (i / Grid + 0.5f) * SlotPx / TexSize);
		}

		/// <summary>UV rect of a detail atlas item (VehicleDetails_Layout.txt), or null with an error if it is missing.</summary>
		public static Rect? DetailUV(string id)
		{
			if (_details == null)
			{
				_details = new Dictionary<string, Rect>();
				if (!File.Exists(DetailsLayout))
					Debug.LogError($"[VehicleMesh] {DetailsLayout} not found: run ArtSource/make_vehicle_details.py.");
				else
					foreach (string line in File.ReadAllLines(DetailsLayout))
					{
						if (line.StartsWith("#") || string.IsNullOrWhiteSpace(line)) continue;
						var f = line.Split(' ');
						float x = float.Parse(f[1]), y = float.Parse(f[2]), w = float.Parse(f[3]), h = float.Parse(f[4]);
						_details[f[0]] = new Rect(x / TexSize, 1f - (y + h) / TexSize, w / TexSize, h / TexSize);
					}
			}
			if (_details.TryGetValue(id, out var r)) return r;
			Debug.LogError($"[VehicleMesh] Detail '{id}' is not in {DetailsLayout}.");
			return null;
		}

		/// <summary>Forget the cached layout (re-read on the next build).</summary>
		public static void ResetDetails() => _details = null;

		// ------------------------------------------------------------------ triangles

		/// <summary>Triangle facing along `outward` (winding flipped to match); degenerate triangles are dropped.</summary>
		public void Tri(Sw s, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
		{
			var n = Vector3.Cross(b - a, c - a);
			if (n.sqrMagnitude < 1e-12f) return;
			if (Vector3.Dot(n, outward) < 0f)
			{
				(b, c) = (c, b);
				n = -n;
			}
			n.Normalize();
			var uv = SlotUV(s);
			int i = _v.Count;
			_v.Add(a); _v.Add(b); _v.Add(c);
			_n.Add(n); _n.Add(n); _n.Add(n);
			_uv.Add(uv); _uv.Add(uv); _uv.Add(uv);
			_t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
		}

		private void TriUV(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 outward)
		{
			var n = Vector3.Cross(b - a, c - a);
			if (n.sqrMagnitude < 1e-12f) return;
			if (Vector3.Dot(n, outward) < 0f)
			{
				(b, c) = (c, b);
				(ub, uc) = (uc, ub);
				n = -n;
			}
			n.Normalize();
			int i = _v.Count;
			_v.Add(a); _v.Add(b); _v.Add(c);
			_n.Add(n); _n.Add(n); _n.Add(n);
			_uv.Add(ua); _uv.Add(ub); _uv.Add(uc);
			_t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
		}

		/// <summary>
		/// Flat textured quad of the detail atlas item <paramref name="id"/>, centred at <paramref name="c"/>, facing
		/// <paramref name="normal"/> (horizontal), upright, as seen from outside (u runs to the viewer's right).
		/// <paramref name="flipU"/> mirrors the picture (the mirrored lamp of a pair).
		/// </summary>
		public void Decal(string id, Vector3 c, Vector2 size, Vector3 normal, bool flipU = false)
		{
			var rect = DetailUV(id);
			if (rect == null) return;
			var r = rect.Value;
			normal.Normalize();
			var right = Vector3.Cross(normal, Vector3.up).normalized * (size.x * 0.5f);
			var up = Vector3.up * (size.y * 0.5f);
			float u0 = flipU ? r.xMax : r.xMin, u1 = flipU ? r.xMin : r.xMax;
			var p00 = c - right - up; var p10 = c + right - up; var p11 = c + right + up; var p01 = c - right + up;
			var t00 = new Vector2(u0, r.yMin); var t10 = new Vector2(u1, r.yMin);
			var t11 = new Vector2(u1, r.yMax); var t01 = new Vector2(u0, r.yMax);
			TriUV(p00, p10, p11, t00, t10, t11, normal);
			TriUV(p00, p11, p01, t00, t11, t01, normal);
		}

		/// <summary>
		/// Decal on both sides (x mirrored). Atlas pictures are drawn with the car's outer side on the right (u = 1),
		/// so each copy is flipped when its outer side lands on the viewer's left.
		/// </summary>
		public void DecalPair(string id, Vector3 c, Vector2 size, Vector3 normal)
		{
			foreach (float sx in new[] { 1f, -1f })
			{
				var cc = new Vector3(Mathf.Abs(c.x) * sx, c.y, c.z);
				bool asGiven = (c.x >= 0f) == (sx > 0f);
				var n = asGiven ? normal : new Vector3(-normal.x, normal.y, normal.z);
				var right = Vector3.Cross(n, Vector3.up);
				Decal(id, cc, size, n, right.x * sx < 0f);
			}
		}

		public void Quad(Sw s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
		{
			Tri(s, a, b, c, outward);
			Tri(s, a, c, d, outward);
		}

		// ------------------------------------------------------------------ primitives

		/// <summary>Axis box (optionally rotated about its centre). Faces in `skip` (e.g. Vector3.down) are left out.</summary>
		public void Box(Sw s, Vector3 c, Vector3 size, Quaternion? rot = null, params Vector3[] skip)
		{
			var q = rot ?? Quaternion.identity;
			var h = size * 0.5f;
			Vector3 P(float x, float y, float z) => c + q * new Vector3(x * h.x, y * h.y, z * h.z);
			void Face(Vector3 n, Vector3 a, Vector3 b, Vector3 cc, Vector3 d)
			{
				foreach (var k in skip)
					if (k == n) return;
				Quad(s, a, b, cc, d, q * n);
			}
			Face(Vector3.right, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));
			Face(Vector3.left, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
			Face(Vector3.up, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
			Face(Vector3.down, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
			Face(Vector3.forward, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
			Face(Vector3.back, P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1));
		}

		/// <summary>Box between two corners.</summary>
		public void BoxMinMax(Sw s, Vector3 min, Vector3 max) => Box(s, (min + max) * 0.5f, max - min);

		/// <summary>Box mirrored on both sides (x and -x).</summary>
		public void BoxPair(Sw s, Vector3 c, Vector3 size, Quaternion? rot = null)
		{
			Box(s, c, size, rot);
			var m = rot.HasValue ? new Quaternion(rot.Value.x, -rot.Value.y, -rot.Value.z, rot.Value.w) : (Quaternion?)null;
			Box(s, new Vector3(-c.x, c.y, c.z), size, m);
		}

		/// <summary>Cylinder of radius r, length len, centred at c, along `axis`. Caps in `cap` (null = open).</summary>
		public void Cyl(Sw side, Sw? cap, Vector3 c, float r, float len, Vector3 axis, int seg = 12, float phase = 0f)
		{
			axis.Normalize();
			var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
			var w = Vector3.Cross(axis, u);
			var a0 = c - axis * (len * 0.5f);
			var a1 = c + axis * (len * 0.5f);
			for (int i = 0; i < seg; i++)
			{
				float t0 = phase + Mathf.PI * 2f * i / seg, t1 = phase + Mathf.PI * 2f * (i + 1) / seg;
				var d0 = u * Mathf.Cos(t0) + w * Mathf.Sin(t0);
				var d1 = u * Mathf.Cos(t1) + w * Mathf.Sin(t1);
				Quad(side, a0 + d0 * r, a1 + d0 * r, a1 + d1 * r, a0 + d1 * r, d0 + d1);
				if (cap.HasValue)
				{
					Tri(cap.Value, a1, a1 + d0 * r, a1 + d1 * r, axis);
					Tri(cap.Value, a0, a0 + d0 * r, a0 + d1 * r, -axis);
				}
			}
		}

		/// <summary>
		/// Low-poly road wheel on an X axle at <paramref name="c"/>, outer face toward <paramref name="side"/> (+1 / −1):
		/// tread band, rounded shoulder, sidewall ring (optional whitewall ring), a dished rim (cone fan, centre sunk
		/// inward) and a small hub cap. No inner face (hidden by the wheel well). A flat sits on the ground.
		/// About 7 × seg triangles (seg 10 → 76) instead of four capped cylinders.
		/// </summary>
		public void Wheel(Vector3 c, float r, float w, float side, Sw tire, Sw rim, float rimR, Sw hub, float hubR,
			float whitewall = 0f, int seg = 10)
		{
			var ax = new Vector3(side, 0, 0);
			float shoulder = Mathf.Min(0.06f, w * 0.25f), rShoulder = r * 0.9f;
			var inner = c - ax * (w * 0.5f);
			var tread = c + ax * (w * 0.5f - shoulder);
			var face = c + ax * (w * 0.5f);
			Vector3 D(int i)
			{
				float t = Mathf.PI / seg + Mathf.PI * 2f * i / seg; // a flat between π ± π/seg (the ground)
				return new Vector3(0, Mathf.Cos(t), Mathf.Sin(t));
			}
			for (int i = 0; i < seg; i++)
			{
				var d0 = D(i);
				var d1 = D(i + 1);
				var n = d0 + d1;
				Quad(tire, inner + d0 * r, tread + d0 * r, tread + d1 * r, inner + d1 * r, n);
				Quad(tire, tread + d0 * r, face + d0 * rShoulder, face + d1 * rShoulder, tread + d1 * r, n + ax);
				if (whitewall > rimR)
				{
					Quad(tire, face + d0 * rShoulder, face + d0 * whitewall, face + d1 * whitewall, face + d1 * rShoulder, ax);
					Quad(Sw.White, face + d0 * whitewall, face + d0 * rimR, face + d1 * rimR, face + d1 * whitewall, ax);
				}
				else
					Quad(tire, face + d0 * rShoulder, face + d0 * rimR, face + d1 * rimR, face + d1 * rShoulder, ax);
				Tri(rim, face - ax * 0.035f, face + d0 * rimR, face + d1 * rimR, ax);
			}
			// Hub cap: a low 6-sided cone standing on the sunk rim centre.
			var hubBase = face - ax * 0.03f;
			var hubTop = face + ax * 0.01f;
			for (int i = 0; i < 6; i++)
			{
				float t0 = Mathf.PI * 2f * i / 6, t1 = Mathf.PI * 2f * (i + 1) / 6;
				var d0 = new Vector3(0, Mathf.Cos(t0), Mathf.Sin(t0));
				var d1 = new Vector3(0, Mathf.Cos(t1), Mathf.Sin(t1));
				Tri(hub, hubTop, hubBase + d0 * hubR, hubBase + d1 * hubR, ax + (d0 + d1) * 0.3f);
			}
		}

		/// <summary>
		/// Flare lip following a wheel arch on both sides: a band <paramref name="band"/> wide around the opening, standing
		/// <paramref name="proud"/> out of the body side at |x| = <paramref name="x"/>, from where the arch leaves the body
		/// bottom <paramref name="bottom"/>. Face + underside, ArchSamples segments.
		/// </summary>
		public void ArchLip(Sw s, Arch a, float bottom, float x, float proud, float band)
		{
			float rise = Mathf.Clamp01((bottom - a.Y) / a.Radius);
			float t0 = Mathf.Asin(Mathf.Pow(rise, a.Square * 0.5f));
			var pts = new Vector2[ArchSamples + 1]; // (z, y) on the arch edge
			for (int i = 0; i <= ArchSamples; i++)
			{
				float t = Mathf.Lerp(t0, Mathf.PI - t0, (float)i / ArchSamples);
				float c = Mathf.Cos(t), sn = Mathf.Sin(t);
				pts[i] = new Vector2(a.Z + Mathf.Sign(c) * a.Radius * Mathf.Pow(Mathf.Abs(c), 2f / a.Square),
					a.Y + a.Radius * Mathf.Pow(Mathf.Abs(sn), 2f / a.Square));
			}
			foreach (float side in new[] { -1f, 1f })
			{
				float x0 = side * x, x1 = side * (x + proud);
				for (int i = 0; i < ArchSamples; i++)
				{
					Vector2 p0 = pts[i], p1 = pts[i + 1];
					Vector2 n0 = (p0 - new Vector2(a.Z, a.Y)).normalized * band, n1 = (p1 - new Vector2(a.Z, a.Y)).normalized * band;
					var a0 = new Vector3(x1, p0.y, p0.x); var a1 = new Vector3(x1, p1.y, p1.x);
					var b0 = new Vector3(x1, p0.y + n0.y, p0.x + n0.x); var b1 = new Vector3(x1, p1.y + n1.y, p1.x + n1.x);
					Quad(s, a0, a1, b1, b0, new Vector3(side, 0, 0));
					var c0 = new Vector3(x0, p0.y, p0.x); var c1 = new Vector3(x0, p1.y, p1.x);
					var mid = new Vector2(a.Z, a.Y) - (p0 + p1) * 0.5f;
					Quad(s, c0, c1, a1, a0, new Vector3(0, mid.y, mid.x));
					// Outer edge of the band (top of the lip), facing away from the wheel.
					var d0 = new Vector3(x0, b0.y, b0.z); var d1 = new Vector3(x0, b1.y, b1.z);
					Quad(s, b0, b1, d1, d0, new Vector3(0, -mid.y, -mid.x));
				}
			}
		}

		/// <summary>Cylinder mirrored on both sides.</summary>
		public void CylPair(Sw side, Sw? cap, Vector3 c, float r, float len, Vector3 axis, int seg = 12, float phase = 0f)
		{
			Cyl(side, cap, c, r, len, axis, seg, phase);
			Cyl(side, cap, new Vector3(-c.x, c.y, c.z), r, len, new Vector3(-axis.x, axis.y, axis.z), seg, phase);
		}

		/// <summary>Low-poly UV sphere (optionally squashed by `scale`).</summary>
		public void Sphere(Sw s, Vector3 c, float r, int seg = 10, int rings = 6, Vector3? scale = null)
		{
			var k = scale ?? Vector3.one;
			Vector3 P(int i, int j)
			{
				float th = Mathf.PI * j / rings, ph = Mathf.PI * 2f * i / seg;
				var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
				return c + Vector3.Scale(d * r, k);
			}
			for (int j = 0; j < rings; j++)
				for (int i = 0; i < seg; i++)
				{
					var a = P(i, j); var b = P(i + 1, j); var cc = P(i + 1, j + 1); var d = P(i, j + 1);
					var mid = (a + b + cc + d) * 0.25f - c;
					Quad(s, a, b, cc, d, mid);
				}
		}

		/// <summary>Cone with the apex at `apex`, opening upward to radius r at height h, with a flat cap.</summary>
		public void Cone(Sw s, Vector3 apex, float r, float h, int seg = 12)
		{
			var top = apex + new Vector3(0, h, 0);
			for (int i = 0; i < seg; i++)
			{
				float a0 = Mathf.PI * 2f * i / seg, a1 = Mathf.PI * 2f * (i + 1) / seg;
				var p0 = top + new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
				var p1 = top + new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
				var mid = (p0 + p1) * 0.5f - top;
				Tri(s, apex, p0, p1, (mid.normalized * h + Vector3.down * r).normalized);
				Tri(s, top, p0, p1, Vector3.up);
			}
		}

		/// <summary>Convex polygon given as (z, y), extruded along X from x0 to x1.</summary>
		public void Extrude(Sw s, Vector2[] zy, float x0, float x1, Sw? sides = null)
		{
			float lo = Mathf.Min(x0, x1), hi = Mathf.Max(x0, x1);
			Vector3 P(float x, Vector2 q) => new(x, q.y, q.x);
			Vector2 c = Vector2.zero;
			foreach (var p in zy) c += p;
			c /= zy.Length;
			for (int i = 1; i < zy.Length - 1; i++)
			{
				Tri(s, P(lo, zy[0]), P(lo, zy[i]), P(lo, zy[i + 1]), Vector3.left);
				Tri(s, P(hi, zy[0]), P(hi, zy[i]), P(hi, zy[i + 1]), Vector3.right);
			}
			for (int i = 0; i < zy.Length; i++)
			{
				var a = zy[i];
				var e = zy[(i + 1) % zy.Length];
				var edge = e - a;
				var n2 = new Vector2(edge.y, -edge.x);
				if (Vector2.Dot(n2, (a + e) * 0.5f - c) < 0f) n2 = -n2;
				Quad(sides ?? s, P(lo, a), P(hi, a), P(hi, e), P(lo, e), new Vector3(0, n2.y, n2.x));
			}
		}

		/// <summary>Convex polygon given as (x, y), extruded along Z from z0 to z1 (front/back plates, grilles).</summary>
		public void ExtrudeZ(Sw s, Vector2[] xy, float z0, float z1)
		{
			float lo = Mathf.Min(z0, z1), hi = Mathf.Max(z0, z1);
			Vector3 P(float z, Vector2 q) => new(q.x, q.y, z);
			Vector2 c = Vector2.zero;
			foreach (var p in xy) c += p;
			c /= xy.Length;
			for (int i = 1; i < xy.Length - 1; i++)
			{
				Tri(s, P(lo, xy[0]), P(lo, xy[i]), P(lo, xy[i + 1]), Vector3.back);
				Tri(s, P(hi, xy[0]), P(hi, xy[i]), P(hi, xy[i + 1]), Vector3.forward);
			}
			for (int i = 0; i < xy.Length; i++)
			{
				var a = xy[i];
				var e = xy[(i + 1) % xy.Length];
				var edge = e - a;
				var n2 = new Vector2(edge.y, -edge.x);
				if (Vector2.Dot(n2, (a + e) * 0.5f - c) < 0f) n2 = -n2;
				Quad(s, P(lo, a), P(hi, a), P(hi, e), P(lo, e), new Vector3(n2.x, n2.y, 0));
			}
		}

		// ------------------------------------------------------------------ lofts

		/// <summary>
		/// Loft through rings (sorted by Z, same point count). Ring = right half mirrored: right points bottom → top, then
		/// the left ones top → bottom. `face(segment, edge)` picks the slot of each band: edge 0 = bottom, 1..n-1 = the
		/// side edges from the bottom, n = top (n = right point count); null leaves the band open. Caps: null = open.
		/// </summary>
		public void Loft(IList<Ring> rings, Func<int, int, Sw?> face, Sw? capStart, Sw? capEnd)
		{
			int n = rings[0].Right.Length;
			Vector3[] Full(Ring r)
			{
				var p = new Vector3[n * 2];
				for (int i = 0; i < n; i++)
				{
					p[i] = new Vector3(r.Right[i].x, r.Right[i].y, r.Z);
					p[n * 2 - 1 - i] = new Vector3(-r.Right[i].x, r.Right[i].y, r.Z);
				}
				return p;
			}
			// Ring edge k (0..2n-1) goes from point k to k+1; map it to the caller's edge id.
			int EdgeId(int k)
			{
				if (k < n - 1) return k + 1;          // right side
				if (k == n - 1) return n;             // top
				if (k == 2 * n - 1) return 0;         // bottom
				return 2 * n - 1 - k;                 // left side (mirror of the right)
			}

			var prev = Full(rings[0]);
			for (int s = 0; s < rings.Count - 1; s++)
			{
				var next = Full(rings[s + 1]);
				for (int k = 0; k < 2 * n; k++)
				{
					var slot = face(s, EdgeId(k));
					if (!slot.HasValue) continue;
					int k1 = (k + 1) % (2 * n);
					var a = prev[k]; var b = prev[k1]; var c = next[k1]; var d = next[k];
					// Outward = ring tangent × loft direction (the ring runs counter-clockwise in x/y, the loft along +z).
					var t = (b - a) + (c - d);
					var l = (d - a) + (c - b);
					var outward = Vector3.Cross(t, l);
					if (outward.sqrMagnitude < 1e-10f) continue;
					Quad(slot.Value, a, b, c, d, outward);
				}
				prev = next;
			}
			if (capStart.HasValue) Cap(capStart.Value, Full(rings[0]), Vector3.back);
			if (capEnd.HasValue) Cap(capEnd.Value, Full(rings[^1]), Vector3.forward);
		}

		private void Cap(Sw s, Vector3[] p, Vector3 outward)
		{
			var c = Vector3.zero;
			foreach (var v in p) c += v;
			c /= p.Length;
			for (int i = 0; i < p.Length; i++)
				Tri(s, c, p[i], p[(i + 1) % p.Length], outward);
		}

		/// <summary>
		/// Right half of a body ring: bottom chamfer, side (with extra break heights for two-tone lines/creases, clamped),
		/// shoulder chamfer. Always 4 + extra.Length points, so every ring of one loft matches.
		/// </summary>
		public static Vector2[] BodySide(BodyKey k, float bottom, params float[] extra)
		{
			float yb = bottom;
			float yt = Mathf.Max(k.Top, yb + 0.02f);
			float y1 = Mathf.Min(yb + k.ChamferBottom, yt);
			float y2 = Mathf.Max(yt - k.ChamferTop, y1);
			float X(float y) => Mathf.Lerp(k.HalfWidth, k.TopHalfWidth, Mathf.InverseLerp(y1, y2, y));
			var pts = new List<Vector2> { new(k.HalfWidth - k.ChamferBottom * 0.6f, yb), new(k.HalfWidth, y1) };
			foreach (float e in extra)
			{
				float y = Mathf.Clamp(e, y1, y2);
				pts.Add(new Vector2(X(y), y));
			}
			pts.Add(new Vector2(k.TopHalfWidth, y2));
			pts.Add(new Vector2(Mathf.Max(0.05f, k.TopHalfWidth - k.ChamferTop * 0.8f), yt));
			return pts.ToArray();
		}

		/// <summary>
		/// Lower body: key sections interpolated along Z, the bottom raised over the wheel arches (with vertical steps
		/// where the arch starts below the body bottom). Extra break heights become side edges 2.. (see BodySide).
		/// </summary>
		public void Body(BodyKey[] keys, Arch[] arches, Func<int, float, Sw?> face, Sw? capStart, Sw? capEnd,
			params float[] extra)
		{
			var zs = new List<float>();
			foreach (var k in keys) zs.Add(k.Z);
			foreach (var a in arches)
			{
				// Sections only where the arch rises above the body bottom, spaced by angle along the superellipse
				// (dense in the corners of square arches, sparse on the flat top) — ArchSamples bands per arch.
				float b = KeyAt(keys, a.Z).Bottom;
				float rise = (b - a.Y) / a.Radius;
				float t0 = rise <= 0f ? 0f : rise >= 1f ? Mathf.PI * 0.5f : Mathf.Asin(Mathf.Pow(rise, a.Square * 0.5f));
				for (int i = 0; i <= ArchSamples; i++)
				{
					float t = Mathf.Lerp(t0, Mathf.PI - t0, (float)i / ArchSamples);
					float c = Mathf.Cos(t);
					float z = a.Z + Mathf.Sign(c) * a.Radius * Mathf.Pow(Mathf.Abs(c), 2f / a.Square);
					if (i == 0) z += 0.001f; else if (i == ArchSamples) z -= 0.001f;
					zs.Add(z);
				}
				if (rise <= 0f) // the arch starts below the body bottom: vertical steps at its ends
				{
					zs.Add(a.Z - a.Radius - 0.002f);
					zs.Add(a.Z + a.Radius + 0.002f);
				}
			}
			zs.Sort();
			float zMin = keys[0].Z, zMax = keys[^1].Z;
			var rings = new List<Ring>();
			var mids = new List<float>(); // per segment: mid z (for the face callback)
			float last = float.NegativeInfinity;
			foreach (float z in zs)
			{
				if (z < zMin - 1e-4f || z > zMax + 1e-4f || z - last < 0.001f) continue;
				last = z;
				var key = KeyAt(keys, z);
				float bottom = key.Bottom;
				foreach (var a in arches)
				{
					float h = a.HeightAt(z);
					if (h > 0f && Mathf.Abs(z - a.Z) < a.Radius - 0.001f) bottom = Mathf.Max(bottom, h);
				}
				rings.Add(new Ring(z, BodySide(key, bottom, extra)));
			}
			for (int i = 0; i < rings.Count - 1; i++)
				mids.Add((rings[i].Z + rings[i + 1].Z) * 0.5f);
			Loft(rings, (seg, edge) => face(edge, mids[seg]), capStart, capEnd);
		}

		private static BodyKey KeyAt(BodyKey[] keys, float z)
		{
			if (z <= keys[0].Z) return keys[0];
			for (int i = 0; i < keys.Length - 1; i++)
				if (z <= keys[i + 1].Z)
					return BodyKey.Lerp(keys[i], keys[i + 1], z);
			return keys[^1];
		}

		// ------------------------------------------------------------------ output

		public void Translate(Vector3 d)
		{
			for (int i = 0; i < _v.Count; i++) _v[i] += d;
		}

		/// <summary>Stretches everything built so far across (X) by <paramref name="k"/>; normals follow.</summary>
		public void ScaleX(float k)
		{
			for (int i = 0; i < _v.Count; i++)
			{
				var v = _v[i];
				_v[i] = new Vector3(v.x * k, v.y, v.z);
				var n = _n[i];
				_n[i] = new Vector3(n.x / k, n.y, n.z).normalized;
			}
		}

		public Mesh Build(string name)
		{
			var mesh = new Mesh { name = name };
			if (_v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
			mesh.SetVertices(_v);
			mesh.SetNormals(_n);
			mesh.SetUVs(0, _uv);
			mesh.SetTriangles(_t, 0);
			mesh.RecalculateBounds();
			return mesh;
		}

		// ------------------------------------------------------------------ palette

		/// <summary>
		/// Writes the palette textures of a variant (albedo, and metallic R + smoothness A) and the Lit See-Through
		/// material using them; colours come from `base` with `overrides` on top. Returns the material.
		/// </summary>
		public static Material PaletteMaterial(string matFolder, string texFolder, string name,
			Dictionary<Sw, Swatch> @base, Dictionary<Sw, Swatch> overrides)
		{
			var albedo = LoadSource(DetailsAlbedo, false);
			var ms = LoadSource(DetailsMS, true);
			for (int i = 0; i < Grid * Grid; i++)
			{
				var s = (Sw)Mathf.Min(i, (int)Sw.Count - 1);
				Swatch sw = overrides != null && overrides.TryGetValue(s, out var o) ? o
					: @base.TryGetValue(s, out var b) ? b : new Swatch(Color.magenta, 0f, 0f);
				var c = sw.Color; c.a = 1f;
				var m = new Color(sw.Metallic, 0f, 0f, sw.Smoothness);
				for (int y = 0; y < SlotPx; y++)
					for (int x = 0; x < SlotPx; x++)
					{
						int px = (i % Grid) * SlotPx + x, py = (i / Grid) * SlotPx + y;
						albedo.SetPixel(px, py, c);
						ms.SetPixel(px, py, m);
					}
			}
			string albedoPath = $"{texFolder}/{name}_Albedo.png", msPath = $"{texFolder}/{name}_MS.png";
			File.WriteAllBytes(albedoPath, albedo.EncodeToPNG());
			File.WriteAllBytes(msPath, ms.EncodeToPNG());
			UnityEngine.Object.DestroyImmediate(albedo);
			UnityEngine.Object.DestroyImmediate(ms);
			var albedoTex = ImportPalette(albedoPath, true);
			var msTex = ImportPalette(msPath, false);
			var emissionTex = ImportPalette(DetailsEmission, true);

			string matPath = $"{matFolder}/{name}.mat";
			var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
			if (mat == null)
			{
				mat = new Material(SeeThroughShader.FindLit()) { name = name };
				AssetDatabase.CreateAsset(mat, matPath);
			}
			mat.SetColor("_BaseColor", Color.white);
			mat.SetColor("_Color", Color.white);
			mat.SetTexture("_BaseMap", albedoTex);
			mat.SetTexture("_MainTex", albedoTex);
			mat.SetTexture("_MetallicGlossMap", msTex);
			// Lamp glow: the emission map is assigned, the Emission toggle and colour stay as set by hand (off at first).
			if (mat.GetTexture("_EmissionMap") != emissionTex)
			{
				mat.SetTexture("_EmissionMap", emissionTex);
				mat.SetColor("_EmissionColor", Color.white);
				mat.DisableKeyword("_EMISSION");
				mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
			}
			mat.EnableKeyword("_METALLICSPECGLOSSMAP");
			mat.SetFloat("_Metallic", 1f);
			mat.SetFloat("_Smoothness", 1f);
			mat.SetFloat("_GlossMapScale", 1f);
			mat.enableInstancing = true;
			EditorUtility.SetDirty(mat);
			return mat;
		}

		/// <summary>Detail atlas source PNG read from disk (no importer flags needed), 512×512, or a grey fallback.</summary>
		private static Texture2D LoadSource(string path, bool linear)
		{
			var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear);
			if (!File.Exists(path) || !tex.LoadImage(File.ReadAllBytes(path)) || tex.width != TexSize || tex.height != TexSize)
			{
				Debug.LogError($"[VehicleMesh] {path} missing or not {TexSize}×{TexSize}: run ArtSource/make_vehicle_details.py.");
				tex.Reinitialize(TexSize, TexSize);
				var fill = new Color[TexSize * TexSize];
				for (int i = 0; i < fill.Length; i++) fill[i] = new Color(0.35f, 0.35f, 0.35f, 0.3f);
				tex.SetPixels(fill);
			}
			return tex;
		}

		// Bilinear + mips: the decals stay smooth; palette faces sample one slot centre (constant UV → mip 0).
		private static Texture2D ImportPalette(string path, bool srgb)
		{
			AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
			if (AssetImporter.GetAtPath(path) is TextureImporter imp)
			{
				bool dirty = imp.sRGBTexture != srgb || !imp.mipmapEnabled || imp.filterMode != FilterMode.Bilinear
				             || imp.textureCompression != TextureImporterCompression.Compressed
				             || imp.wrapMode != TextureWrapMode.Clamp || imp.npotScale != TextureImporterNPOTScale.None;
				if (dirty)
				{
					imp.textureType = TextureImporterType.Default;
					imp.sRGBTexture = srgb;
					imp.mipmapEnabled = true;
					imp.filterMode = FilterMode.Bilinear;
					imp.wrapMode = TextureWrapMode.Clamp;
					imp.npotScale = TextureImporterNPOTScale.None;
					imp.textureCompression = TextureImporterCompression.Compressed;
					imp.alphaSource = TextureImporterAlphaSource.FromInput;
					imp.SaveAndReimport();
				}
			}
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}
	}
}
