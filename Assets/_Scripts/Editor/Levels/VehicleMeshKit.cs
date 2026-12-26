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

	/// <summary>
	/// Which rust decals of a mesh show on a palette variant (VehicleMesh.PaletteMaterial): the rust_edge_* / rust_spot_*
	/// atlas items are laid over the variant's Paint colour when on, plain Paint when off — so one mesh with rust
	/// decals has clean and rusty colour variants.
	/// </summary>
	[Flags]
	internal enum Rust
	{
		None = 0,
		Edges = 1, // rust_edge_*: sills, panel bottoms
		Spots = 2, // rust_spot_*: patches on doors, hood, bed
		All = Edges | Spots,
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
		/// <summary>
		/// The cut doesn't lift the body's bottom chamfer with it: the side stays flat down to the arch edge. For deep
		/// chamfers (a V hull), which would otherwise sink the side above the wheel. Only <see cref="VehicleMesh.Body"/>.
		/// </summary>
		public readonly bool FlatSide;

		public Arch(float z, float y, float radius, float square = 2f, bool flatSide = false)
		{
			Z = z; Y = y; Radius = radius; Square = square; FlatSide = flatSide;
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
		public const int FlatArchSegments = 8; // arch outline segments of BodyFlatArches (even: the crown is a vertex)
		public const int SlotPx = 16;   // texels per slot side (exact down to mip 4)
		public const int TexSize = 512; // palette block (Grid × SlotPx, bottom-left) + the detail atlas around it

		// Detail atlas (lights, grilles, plates): ArtSource/make_vehicle_details.py, editable PNGs.
		public const string DetailsFolder = "Assets/Textures/Vehicles";
		public const string DetailsAlbedo = DetailsFolder + "/VehicleDetails_Albedo.png";
		public const string DetailsMS = DetailsFolder + "/VehicleDetails_MS.png";
		public const string DetailsEmission = DetailsFolder + "/VehicleDetails_Emission.png";
		public const string DetailsLayout = DetailsFolder + "/VehicleDetails_Layout.txt";
		// Liveries: pictures laid over the atlas of one variant (VehicleDetails_<name>.png/.txt, ids are unique across all).
		private static readonly string[] Liveries = { "VehicleDetails_Sheriff", "VehicleDetails_Compact", "VehicleDetails_Mud" };
		private static Dictionary<string, Rect> _details;

		private readonly List<Vector3> _v = new(), _n = new();
		private readonly List<Vector2> _uv = new();
		private readonly List<int> _t = new();

		public int Triangles => _t.Count / 3;

		public void MapPanels(Action<IList<Vector3>, IList<Vector3>, IList<Vector2>, IList<int>> map) =>
			map(_v, _n, _uv, _t);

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
					ReadLayout(DetailsLayout);
				foreach (string livery in Liveries)
					if (File.Exists($"{DetailsFolder}/{livery}.txt"))
						ReadLayout($"{DetailsFolder}/{livery}.txt");
			}
			if (_details.TryGetValue(id, out var r)) return r;
			Debug.LogError($"[VehicleMesh] Detail '{id}' is not in {DetailsLayout}.");
			return null;
		}

		private static void ReadLayout(string path)
		{
			foreach (string line in File.ReadAllLines(path))
			{
				if (line.StartsWith("#") || string.IsNullOrWhiteSpace(line)) continue;
				var f = line.Split(' ');
				float x = float.Parse(f[1]), y = float.Parse(f[2]), w = float.Parse(f[3]), h = float.Parse(f[4]);
				_details[f[0]] = new Rect(x / TexSize, 1f - (y + h) / TexSize, w / TexSize, h / TexSize);
			}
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

		public void TriUV(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 outward)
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
		public void Decal(string id, Vector3 c, Vector2 size, Vector3 normal, bool flipU = false) =>
			DecalOn(id, c, size, normal, Vector3.up, 0f, flipU);

		/// <summary>
		/// Decal on any face: <paramref name="normal"/> out of the face, the picture's up toward <paramref name="up"/>
		/// (projected on the face), turned by <paramref name="spin"/> degrees about the normal. For hoods, roofs, slopes.
		/// </summary>
		public void DecalOn(string id, Vector3 c, Vector2 size, Vector3 normal, Vector3 up, float spin = 0f, bool flipU = false)
		{
			var rect = DetailUV(id);
			if (rect == null) return;
			var r = rect.Value;
			normal.Normalize();
			var upDir = Vector3.ProjectOnPlane(up, normal);
			if (upDir.sqrMagnitude < 1e-6f) upDir = Vector3.ProjectOnPlane(Vector3.forward, normal);
			upDir = Quaternion.AngleAxis(spin, normal) * upDir.normalized;
			var right = Vector3.Cross(normal, upDir).normalized * (size.x * 0.5f);
			var up_ = upDir * (size.y * 0.5f);
			var upVec = up_;
			float u0 = flipU ? r.xMax : r.xMin, u1 = flipU ? r.xMin : r.xMax;
			var p00 = c - right - upVec; var p10 = c + right - upVec; var p11 = c + right + upVec; var p01 = c - right + upVec;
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

		/// <summary>
		/// Windscreen: flat convex panes on one plane (listed in order round the outline), sharing one atlas picture
		/// stretched over their common bounds, bottom edge level — a split windscreen is several panes.
		/// </summary>
		public void GlassPane(string id, Vector3 normal, params Vector3[][] panes)
		{
			var rect = DetailUV(id);
			if (rect == null) return;
			var r = rect.Value;
			normal.Normalize();
			var up = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
			var right = Vector3.Cross(normal, up);
			Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
			Vector2 Flat(Vector3 p) => new(Vector3.Dot(p, right), Vector3.Dot(p, up));
			foreach (var pane in panes)
			foreach (var p in pane)
			{
				min = Vector2.Min(min, Flat(p));
				max = Vector2.Max(max, Flat(p));
			}
			Vector2 UV(Vector3 p)
			{
				var f = Flat(p);
				return new Vector2(Mathf.Lerp(r.xMin, r.xMax, Mathf.InverseLerp(min.x, max.x, f.x)),
					Mathf.Lerp(r.yMin, r.yMax, Mathf.InverseLerp(min.y, max.y, f.y)));
			}
			foreach (var pane in panes)
				for (int i = 1; i < pane.Length - 1; i++)
					TriUV(pane[0], pane[i], pane[i + 1], UV(pane[0]), UV(pane[i]), UV(pane[i + 1]), normal);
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
		/// Wheel on the X axis at <paramref name="c"/>: tread + shoulder + sidewall down to the rim, whitewall band
		/// optional, then ONE flat polygon of radius <paramref name="rimR"/> textured with the "rim" atlas item — the rim,
		/// its openings, nuts and cap are all in the picture (each variant's palette gets its own rim picture from the
		/// rim library, VehicleMesh.PaletteMaterial). No inner face unless <paramref name="back"/> (seen from low behind the car). ~(3·seg + seg−2) triangles.
		/// </summary>
		public void Wheel(Vector3 c, float r, float w, float side, Sw tire, float rimR, float whitewall = 0f, int seg = 10,
			bool back = false)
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
			}
			for (int i = 1; back && i < seg - 1; i++)
				Tri(tire, inner + D(0) * r, inner + D(i) * r, inner + D(i + 1) * r, -ax);
			// The rim disc: a seg-gon fan from its first corner, UVs on the inscribed circle of the "rim" item (the
			// picture's +V up, its +U toward the nose on both sides — the pictures are symmetric enough).
			var rect = DetailUV("rim");
			if (rect == null) return;
			var rc = rect.Value.center;
			float ru = rect.Value.width * 0.5f * 0.97f, rv = rect.Value.height * 0.5f * 0.97f;
			var disc = face + ax * 0.002f;
			Vector2 UV(Vector3 d) => new(rc.x + d.z * ru, rc.y + d.y * rv);
			for (int i = 1; i < seg - 1; i++)
				TriUV(disc + D(0) * rimR, disc + D(i) * rimR, disc + D(i + 1) * rimR, UV(D(0)), UV(D(i)), UV(D(i + 1)), ax);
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
					if (h <= 0f || Mathf.Abs(z - a.Z) >= a.Radius - 0.001f || h <= bottom) continue;
					if (a.FlatSide) // only what the cut leaves of the chamfer
						key.ChamferBottom = Mathf.Max(0.01f, key.ChamferBottom - (h - bottom));
					bottom = h;
				}
				rings.Add(new Ring(z, BodySide(key, bottom, extra)));
			}
			for (int i = 0; i < rings.Count - 1; i++)
				mids.Add((rings[i].Z + rings[i + 1].Z) * 0.5f);
			Loft(rings, (seg, edge) => face(edge, mids[seg]), capStart, capEnd);
		}

		/// <summary>
		/// Lower body like <see cref="Body"/>, but the wheel arches don't slice the whole section: rings only at the keys
		/// and at the arch ends, so hood, trunk and shoulders stay a few big faces. The side below the arch tops (an
		/// extra break height) is left out over each arch and replaced by one flat fender panel per side with the arch
		/// cut out of it (zipper triangulation between its top line and the arch outline), plus a thin lip of
		/// <paramref name="lip"/> from the skin in to <paramref name="lipInner"/> (the wheel tub) along the cut.
		/// Edge ids as in <see cref="Body"/> (the arch-top break is one more side edge; extra heights must lie above it).
		/// </summary>
		public void BodyFlatArches(BodyKey[] keys, Arch[] arches, Func<int, float, Sw?> face, Sw? capStart, Sw? capEnd,
			Sw lip, float lipInner)
		{
			float archTop = 0f;
			foreach (var a in arches)
				archTop = Mathf.Max(archTop, a.Y + a.Radius);
			var zs = new List<float>();
			foreach (var k in keys) zs.Add(k.Z);
			foreach (var a in arches)
			{
				zs.Add(a.Z - a.Radius);
				zs.Add(a.Z + a.Radius);
			}
			zs.Sort();
			var rings = new List<Ring>();
			float last = float.NegativeInfinity;
			foreach (float z in zs)
			{
				if (z < keys[0].Z - 1e-4f || z > keys[^1].Z + 1e-4f || z - last < 0.001f) continue;
				last = z;
				rings.Add(new Ring(z, BodySide(KeyAt(keys, z), KeyAt(keys, z).Bottom, archTop)));
			}
			// Side edges 0 (bottom), 1 (bottom chamfer) and 2 (side up to the arch-top break) are the ones the arches cut.
			const int lowerEdges = 2;
			bool InArch(float z)
			{
				foreach (var a in arches)
					if (z > a.Z - a.Radius && z < a.Z + a.Radius)
						return true;
				return false;
			}
			Loft(rings, (seg, edge) =>
			{
				float mid = (rings[seg].Z + rings[seg + 1].Z) * 0.5f;
				return edge <= lowerEdges && InArch(mid) ? null : face(edge, mid);
			}, capStart, capEnd);

			// Skin x at (z, y) on the side edge below the break — same formula as BodySide, so the panel meets the loft.
			float SkinX(float z, float y)
			{
				var k = KeyAt(keys, z);
				float y1 = Mathf.Min(k.Bottom + k.ChamferBottom, k.Top);
				float y2 = Mathf.Max(k.Top - k.ChamferTop, y1);
				return Mathf.Lerp(k.HalfWidth, k.TopHalfWidth, Mathf.InverseLerp(y1, y2, Mathf.Clamp(y, y1, y2)));
			}
			foreach (var a in arches)
			{
				float z0 = a.Z - a.Radius, z1 = a.Z + a.Radius;
				float yb = KeyAt(keys, z0).Bottom, ybEnd = KeyAt(keys, z1).Bottom;
				// Arch outline (z, y) from the front end over the top to the back end: superellipse sampled by angle.
				// 8 segments over the half turn (22.5°): smooth next to the 10-sided tyre, half the triangles of 16.
				const int samples = FlatArchSegments;
				var curve = new List<Vector2>();
				for (int i = 0; i <= samples; i++)
				{
					float t = Mathf.PI * i / samples;
					float c = Mathf.Cos(t), sn = Mathf.Sin(t);
					curve.Add(new Vector2(a.Z - Mathf.Sign(c) * a.Radius * Mathf.Pow(Mathf.Abs(c), 2f / a.Square),
						a.Y + a.Radius * Mathf.Pow(Mathf.Abs(sn), 2f / a.Square)));
				}
				curve[0] = new Vector2(z0, a.Y);
				curve[samples] = new Vector2(z1, a.Y);
				int top = samples / 2;
				curve[top] = new Vector2(a.Z, a.Y + a.Radius);
				for (int i = 0; i <= samples; i++) // an axle below the sill: the panel ends with the body, no spikes at the feet
					curve[i] = new Vector2(curve[i].x, Mathf.Max(curve[i].y, KeyAt(keys, curve[i].x).Bottom));
				// Panel top line: the arch ends, the ring z's in between and the arch crown (so no T-junctions).
				var topLine = new List<float> { z0, a.Z, z1 };
				foreach (var r in rings)
					if (r.Z > z0 + 0.001f && r.Z < z1 - 0.001f && Mathf.Abs(r.Z - a.Z) > 0.001f)
						topLine.Add(r.Z);
				topLine.Sort();

				foreach (float sx in new[] { 1f, -1f })
				{
					Vector3 P(Vector2 zy) => new(sx * SkinX(zy.x, zy.y), zy.y, zy.x);
					var outward = new Vector3(sx, 0f, 0f);
					// Front half: top line z0 → crown over the outline z0 (arch foot) → crown; back half likewise.
					var frontTop = new List<Vector2>();
					var backTop = new List<Vector2>();
					foreach (float z in topLine)
					{
						if (z <= a.Z + 0.0005f) frontTop.Add(new Vector2(z, archTop));
						if (z >= a.Z - 0.0005f) backTop.Add(new Vector2(z, archTop));
					}
					var frontCurve = curve.GetRange(0, top + 1);
					var backCurve = curve.GetRange(top, samples - top + 1);
					// Both halves start at the arch foot: from a crown that touches the top line the panel would fan
					// across the opening.
					backTop.Reverse();
					backCurve.Reverse();
					// Each half in the colour of the body there (a door may end over the wheel).
					Zipper(face(2, (z0 + a.Z) * 0.5f) ?? Sw.Paint, frontTop, frontCurve, P, outward);
					Zipper(face(2, (z1 + a.Z) * 0.5f) ?? Sw.Paint, backTop, backCurve, P, outward);

					// Lip along the cut: the foot steps (body bottom → arch foot) and the outline.
					var chain = new List<Vector2> { new(z0, yb) };
					chain.AddRange(curve);
					chain.Add(new Vector2(z1, ybEnd));
					var centre = new Vector2(a.Z, a.Y);
					for (int i = 0; i < chain.Count - 1; i++)
					{
						Vector2 p0 = chain[i], p1 = chain[i + 1], m = (p0 + p1) * 0.5f;
						var d = p1 - p0;
						var nrm = new Vector2(-d.y, d.x);
						if (Vector2.Dot(nrm, centre - m) < 0f) nrm = -nrm;
						var o0 = P(p0); var o1 = P(p1);
						var i0 = new Vector3(sx * lipInner, p0.y, p0.x);
						var i1 = new Vector3(sx * lipInner, p1.y, p1.x);
						Quad(lip, o0, o1, i1, i0, new Vector3(0f, nrm.y, nrm.x));
					}
				}
			}
		}

		/// <summary>
		/// Skin x of a <see cref="Body"/>/<see cref="BodyFlatArches"/> lower body at (z, y): the <see cref="BodySide"/>
		/// profile with its chamfers (bottom = key bottom; over the arches the fender panel uses the same side line).
		/// </summary>
		public static float BodySkinX(BodyKey[] keys, float z, float y)
		{
			var k = KeyAt(keys, z);
			float yb = k.Bottom, yt = Mathf.Max(k.Top, yb + 0.02f);
			float y1 = Mathf.Min(yb + k.ChamferBottom, yt), y2 = Mathf.Max(yt - k.ChamferTop, y1);
			if (y < y1)
				return Mathf.Lerp(k.HalfWidth - k.ChamferBottom * 0.6f, k.HalfWidth, Mathf.InverseLerp(yb, y1, y));
			if (y > y2)
				return Mathf.Lerp(k.TopHalfWidth, Mathf.Max(0.05f, k.TopHalfWidth - k.ChamferTop * 0.8f), Mathf.InverseLerp(y2, yt, y));
			return Mathf.Lerp(k.HalfWidth, k.TopHalfWidth, Mathf.InverseLerp(y1, y2, y));
		}

		/// <summary>
		/// Thin plate hugging both sides of a lower body (door seams, mouldings, handles, sill strips): z0..z1 × y0..y1,
		/// its face <paramref name="t"/> off the skin and broken at the profile's chamfer heights and the key z's, so it
		/// follows the tumblehome and the chamfers instead of standing off them like a box at a fixed x. y1 is kept
		/// 4 mm under the body top at each z.
		/// </summary>
		public void SkinPatchPair(Sw s, BodyKey[] keys, float z0, float z1, float y0, float y1, float t)
		{
			var zs = new List<float> { z0, z1 };
			foreach (var k in keys)
				if (k.Z > z0 + 0.001f && k.Z < z1 - 0.001f)
					zs.Add(k.Z);
			zs.Sort();
			// Rows per z: y0, the two chamfer breaks (clamped into the span), the top.
			float[] Rows(float z)
			{
				var k = KeyAt(keys, z);
				float top = Mathf.Min(y1, Mathf.Max(k.Top, k.Bottom + 0.02f) - 0.004f);
				float b1 = Mathf.Clamp(k.Bottom + k.ChamferBottom, y0, top), b2 = Mathf.Clamp(k.Top - k.ChamferTop, y0, top);
				return new[] { y0, b1, Mathf.Max(b1, b2), top };
			}
			var rows = new List<float[]>();
			foreach (float z in zs) rows.Add(Rows(z));
			foreach (float sx in new[] { 1f, -1f })
			{
				Vector3 O(float z, float y) => new(sx * (BodySkinX(keys, z, y) + t), y, z);
				Vector3 I(float z, float y) => new(sx * (BodySkinX(keys, z, y) - 0.003f), y, z);
				var outX = new Vector3(sx, 0f, 0f);
				for (int i = 0; i < zs.Count - 1; i++)
				{
					float za = zs[i], zb = zs[i + 1];
					float[] ra = rows[i], rb = rows[i + 1];
					for (int j = 0; j < 3; j++)
						if (ra[j + 1] - ra[j] > 1e-4f || rb[j + 1] - rb[j] > 1e-4f)
							Quad(s, O(za, ra[j]), O(zb, rb[j]), O(zb, rb[j + 1]), O(za, ra[j + 1]), outX);
					Quad(s, O(za, ra[0]), O(zb, rb[0]), I(zb, rb[0]), I(za, ra[0]), Vector3.down);
					Quad(s, O(za, ra[3]), O(zb, rb[3]), I(zb, rb[3]), I(za, ra[3]), Vector3.up);
				}
				for (int e = 0; e < 2; e++)
				{
					int idx = e == 0 ? 0 : zs.Count - 1;
					float z = zs[idx];
					float[] r = rows[idx];
					var nz = new Vector3(0f, 0f, e == 0 ? -1f : 1f);
					for (int j = 0; j < 3; j++)
						if (r[j + 1] - r[j] > 1e-4f)
							Quad(s, O(z, r[j]), O(z, r[j + 1]), I(z, r[j + 1]), I(z, r[j]), nz);
				}
			}
		}

		/// <summary>
		/// Lip round an arch of <see cref="BodyFlatArches"/> on both sides, <paramref name="band"/> wide, its face
		/// <paramref name="t"/> off the skin at every point, closed to the skin on both edges and at the feet — unlike
		/// <see cref="ArchLip"/>, which stands at one x and leaves a side that leans in. From the body bottom up.
		/// </summary>
		public void SkinArchLip(Sw s, BodyKey[] keys, Arch a, float band, float t)
		{
			var pts = LipOutline(keys, a, band);
			int n = pts.Count - 1;
			foreach (float sx in new[] { 1f, -1f })
			{
				Vector3 O(Vector2 p) => new(sx * (BodySkinX(keys, p.x, p.y) + t), p.y, p.x);
				Vector3 I(Vector2 p) => new(sx * (BodySkinX(keys, p.x, p.y) - 0.004f), p.y, p.x);
				for (int i = 0; i < n; i++)
				{
					var (e0, f0) = pts[i];
					var (e1, f1) = pts[i + 1];
					var mid = new Vector2(a.Z, a.Y) - (e0 + e1) * 0.5f;
					Quad(s, O(e0), O(e1), O(f1), O(f0), new Vector3(sx, 0f, 0f));
					Quad(s, O(e0), O(e1), I(e1), I(e0), new Vector3(0f, mid.y, mid.x));
					Quad(s, O(f0), O(f1), I(f1), I(f0), new Vector3(0f, -mid.y, -mid.x));
				}
				foreach (var (e, f) in new[] { pts[0], pts[n] })
					Quad(s, O(e), O(f), I(f), I(e), Vector3.down);
			}
		}

		/// <summary>
		/// Detail-atlas decal <paramref name="id"/> wrapped onto one side (<paramref name="sx"/> ±1) of a lower body over
		/// z0..z1 × y0..y1, <paramref name="t"/> off the skin: bent at the chamfer heights and the key z's like
		/// <see cref="SkinPatchPair"/>, u along z (to the viewer's right, as <see cref="Decal"/>), v up.
		/// </summary>
		public void SkinDecal(string id, BodyKey[] keys, float sx, float z0, float z1, float y0, float y1, float t)
		{
			var rect = DetailUV(id);
			if (rect == null) return;
			var r = rect.Value;
			var zs = new List<float> { z0, z1 };
			foreach (var k in keys)
				if (k.Z > z0 + 0.001f && k.Z < z1 - 0.001f)
					zs.Add(k.Z);
			zs.Sort();
			var ys = new List<float> { y0, y1 };
			var km = KeyAt(keys, (z0 + z1) * 0.5f);
			foreach (float b in new[] { km.Bottom + km.ChamferBottom, km.Top - km.ChamferTop })
				if (b > y0 + 0.001f && b < y1 - 0.001f)
					ys.Add(b);
			ys.Sort();
			Vector3 P(float z, float y) => new(sx * (BodySkinX(keys, z, y) + t), y, z);
			Vector2 UV(float z, float y)
			{
				float u = Mathf.InverseLerp(z0, z1, z);
				return new Vector2(Mathf.Lerp(r.xMin, r.xMax, sx > 0f ? u : 1f - u), Mathf.Lerp(r.yMin, r.yMax, Mathf.InverseLerp(y0, y1, y)));
			}
			var outward = new Vector3(sx, 0f, 0f);
			for (int i = 0; i < zs.Count - 1; i++)
				for (int j = 0; j < ys.Count - 1; j++)
				{
					float za = zs[i], zb = zs[i + 1], ya = ys[j], yb = ys[j + 1];
					TriUV(P(za, ya), P(zb, ya), P(zb, yb), UV(za, ya), UV(zb, ya), UV(zb, yb), outward);
					TriUV(P(za, ya), P(zb, yb), P(za, yb), UV(za, ya), UV(zb, yb), UV(za, yb), outward);
				}
		}

		// Outline of an arch of BodyFlatArches widened by `band`, (z, y), from the rear foot over the top; not below the body.
		private static Vector2[] ArchOutline(BodyKey[] keys, Arch a, float band)
		{
			var pts = new Vector2[FlatArchSegments + 1];
			for (int i = 0; i < pts.Length; i++)
			{
				float angle = Mathf.PI * i / FlatArchSegments, cos = Mathf.Cos(angle), sin = Mathf.Sin(angle), r = a.Radius + band;
				float z = a.Z - Mathf.Sign(cos) * r * Mathf.Pow(Mathf.Abs(cos), 2f / a.Square);
				pts[i] = new Vector2(z, Mathf.Max(a.Y + r * Mathf.Pow(Mathf.Abs(sin), 2f / a.Square), KeyAt(keys, z).Bottom));
			}
			return pts;
		}

		// Both edges of a lip round an arch, with one more point in each foot at the chamfer of the body: a straight piece from
		// the bottom edge up would cut under the skin.
		private static List<(Vector2 edge, Vector2 far)> LipOutline(BodyKey[] keys, Arch a, float band)
		{
			Vector2[] near = ArchOutline(keys, a, 0f), far = ArchOutline(keys, a, band);
			var pts = new List<(Vector2, Vector2)>();
			int n = near.Length - 1;
			void Foot(int from, int to)
			{
				var k = KeyAt(keys, near[from].x);
				float s = Mathf.InverseLerp(near[from].y, near[to].y, k.Bottom + k.ChamferBottom);
				pts.Add((Vector2.Lerp(near[from], near[to], s), Vector2.Lerp(far[from], far[to], s)));
			}
			for (int i = 0; i <= n; i++)
			{
				if (i == n) Foot(n, n - 1);
				pts.Add((near[i], far[i]));
				if (i == 0) Foot(0, 1);
			}
			return pts;
		}

		/// <summary>
		/// Picture of a piece of the side (z0..z1 × y0..y1) laid on the skin on both sides, the front of the car always on
		/// the right of the picture. Follows the bottom edge of the body and goes round the arch <paramref name="a"/> widened
		/// by <paramref name="band"/> (its lip), so the picture may reach over the wheel.
		/// </summary>
		public void SkinPicture(string id, BodyKey[] keys, float z0, float z1, float y0, float y1, float t, Arch a, float band = 0f,
			float yMax = float.MaxValue)
		{
			var rect = DetailUV(id);
			if (rect == null) return;
			var arch = ArchOutline(keys, a, band);
			var zs = new List<float> { z0, z1 };
			foreach (var k in keys) zs.Add(k.Z);
			foreach (var p in arch) zs.Add(p.x);
			zs.RemoveAll(z => z < z0 || z > z1);
			zs.Sort();
			float[] Column(float z)
			{
				var k = KeyAt(keys, z);
				float low = k.Bottom;
				for (int i = 0; i < arch.Length - 1; i++)
					if (z >= arch[i].x && z <= arch[i + 1].x)
						low = Mathf.Max(low, Mathf.Lerp(arch[i].y, arch[i + 1].y, Mathf.InverseLerp(arch[i].x, arch[i + 1].x, z)));
				float high = Mathf.Min(y1, yMax);
				low = Mathf.Min(Mathf.Max(low, y0), high);
				return new[] { low, Mathf.Clamp(k.Bottom + k.ChamferBottom, low, high), Mathf.Clamp(k.Top - k.ChamferTop, low, high), high };
			}
			foreach (float sx in new[] { 1f, -1f })
				for (int i = 0; i < zs.Count - 1; i++)
				{
					if (zs[i + 1] - zs[i] < 0.001f) continue;
					float[] a0 = Column(zs[i]), a1 = Column(zs[i + 1]);
					for (int j = 0; j < 3; j++)
						SidePiece(rect.Value, keys, sx, t, z0, z1, y0, y1, new Vector2(zs[i], a0[j]), new Vector2(zs[i + 1], a1[j]),
							new Vector2(zs[i + 1], a1[j + 1]), new Vector2(zs[i], a0[j + 1]));
				}
		}

		/// <summary>The same picture on the rear half of a lip of <see cref="SkinArchLip"/> (<paramref name="t"/> = a bit more than the lip's).</summary>
		public void LipPicture(string id, BodyKey[] keys, float z0, float z1, float y0, float y1, float t, Arch a, float band)
		{
			var rect = DetailUV(id);
			if (rect == null) return;
			var pts = LipOutline(keys, a, band);
			foreach (float sx in new[] { 1f, -1f })
				for (int i = 0; i < pts.Count - 1 && pts[i + 1].edge.x <= Mathf.Min(z1, a.Z); i++)
					SidePiece(rect.Value, keys, sx, t, z0, z1, y0, y1, pts[i].edge, pts[i + 1].edge, pts[i + 1].far, pts[i].far);
		}

		/// <summary>A picture of z0..z1 × y0..y1 on both sides, shown up to <paramref name="zMax"/>, the front of the car on its right.</summary>
		public void SkinStrip(string id, BodyKey[] keys, float z0, float z1, float zMax, float y0, float y1, float t)
		{
			var rect = DetailUV(id);
			if (rect == null) return;
			var zs = new List<float> { Mathf.Max(z0, keys[0].Z), zMax };
			foreach (var k in keys)
				if (k.Z > zs[0] + 0.001f && k.Z < zMax - 0.001f)
					zs.Add(k.Z);
			zs.Sort();
			foreach (float sx in new[] { 1f, -1f })
				for (int i = 0; i < zs.Count - 1; i++)
				{
					BodyKey k0 = KeyAt(keys, zs[i]), k1 = KeyAt(keys, zs[i + 1]);
					Vector2 a = new(zs[i], Mathf.Clamp(k0.Bottom + k0.ChamferBottom, y0, y1)), b = new(zs[i + 1], Mathf.Clamp(k1.Bottom + k1.ChamferBottom, y0, y1));
					SidePiece(rect.Value, keys, sx, t, z0, z1, y0, y1, new Vector2(zs[i], y0), new Vector2(zs[i + 1], y0), b, a);
					SidePiece(rect.Value, keys, sx, t, z0, z1, y0, y1, a, b, new Vector2(zs[i + 1], y1), new Vector2(zs[i], y1));
				}
		}

		// Quad of points (z, y) on the skin, UVs = its place in the picture.
		private void SidePiece(Rect r, BodyKey[] keys, float sx, float t, float z0, float z1, float y0, float y1, params Vector2[] q)
		{
			Vector3 P(Vector2 p) => new(sx * (BodySkinX(keys, p.x, p.y) + t), p.y, p.x);
			Vector2 UV(Vector2 p) => new(Mathf.Lerp(r.xMin, r.xMax, Mathf.InverseLerp(z0, z1, p.x)), Mathf.Lerp(r.yMin, r.yMax, Mathf.InverseLerp(y0, y1, p.y)));
			for (int i = 1; i < 3; i++)
				if (Vector3.Cross(P(q[i]) - P(q[0]), P(q[i + 1]) - P(q[0])).sqrMagnitude > 1e-10f)
					TriUV(P(q[0]), P(q[i]), P(q[i + 1]), UV(q[0]), UV(q[i]), UV(q[i + 1]), new Vector3(sx, 0f, 0f));
		}

		// Triangulates the strip between two z-monotone chains, up or down in z (same first z, same last point or z).
		private void Zipper(Sw s, List<Vector2> top, List<Vector2> bottom, Func<Vector2, Vector3> P, Vector3 outward)
		{
			int i = 0, j = 0;
			while (i < top.Count - 1 || j < bottom.Count - 1)
			{
				bool advanceTop = j >= bottom.Count - 1 || (i < top.Count - 1 && Mathf.Abs(top[i + 1].x - top[0].x) <= Mathf.Abs(bottom[j + 1].x - top[0].x));
				if (advanceTop)
				{
					Tri(s, P(top[i]), P(top[i + 1]), P(bottom[j]), outward);
					i++;
				}
				else
				{
					Tri(s, P(top[i]), P(bottom[j]), P(bottom[j + 1]), outward);
					j++;
				}
			}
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
			Dictionary<Sw, Swatch> @base, Dictionary<Sw, Swatch> overrides, Rust rust, string rim,
			string[] liveries, Action<Texture2D, Texture2D> finishAtlas = null)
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
			var paint = overrides != null && overrides.TryGetValue(Sw.Paint, out var po) ? po
				: @base.TryGetValue(Sw.Paint, out var pb) ? pb : new Swatch(Color.grey, 0f, 0.5f);
			LayRust(albedo, ms, paint, rust);
			LayRim(albedo, ms, rim);
			foreach (string livery in liveries)
				LayLivery(albedo, ms, livery, s => overrides != null && overrides.TryGetValue(s, out var lo) ? lo : @base[s]);
			finishAtlas?.Invoke(albedo, ms);
			string albedoPath = $"{texFolder}/{name}_Albedo.png", msPath = $"{texFolder}/{name}_MS.png";
			File.WriteAllBytes(albedoPath, albedo.EncodeToPNG());
			File.WriteAllBytes(msPath, ms.EncodeToPNG());
			UnityEngine.Object.DestroyImmediate(albedo);
			UnityEngine.Object.DestroyImmediate(ms);
			var albedoTex = ImportPalette(albedoPath, true);
			var msTex = ImportPalette(msPath, false);
			// The glow map belongs to the plain atlas: a livery replaces some of its lamps.
			var emissionTex = liveries.Length == 0 && finishAtlas == null ? ImportPalette(DetailsEmission, true) : null;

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

		public const string DetailsRust = DetailsFolder + "/VehicleDetails_Rust.png";
		public const string RimLibrary = DetailsFolder + "/VehicleDetails_Rims.png";
		public const string RimLibraryIndex = DetailsFolder + "/VehicleDetails_Rims.txt";

		/// <summary>
		/// Copies the rim picture <paramref name="style"/> of the rim library (VehicleDetails_Rims.png/.txt: square
		/// pictures left to right, with metallic/smoothness) into the "rim" atlas item, padding included.
		/// </summary>
		private static void LayRim(Texture2D albedo, Texture2D ms, string style)
		{
			if (!File.Exists(RimLibraryIndex) || !File.Exists(RimLibrary) || !File.Exists(DetailsLayout)) return;
			int index = -1, i = 0;
			float metallic = 0f, smooth = 0.4f;
			foreach (string line in File.ReadAllLines(RimLibraryIndex))
			{
				if (line.StartsWith("#") || string.IsNullOrWhiteSpace(line)) continue;
				var f = line.Split(' ');
				if (f[0] == style)
				{
					index = i;
					metallic = float.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture);
					smooth = float.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture);
				}
				i++;
			}
			if (index < 0)
			{
				Debug.LogError($"[VehicleMesh] Rim style '{style}' is not in {RimLibraryIndex}.");
				return;
			}
			int x = 0, y = 0, w = 0, h = 0;
			foreach (string line in File.ReadAllLines(DetailsLayout))
				if (line.StartsWith("rim "))
				{
					var f = line.Split(' ');
					x = int.Parse(f[1]); y = int.Parse(f[2]); w = int.Parse(f[3]); h = int.Parse(f[4]);
				}
			if (w == 0) return;
			var lib = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
			if (!lib.LoadImage(File.ReadAllBytes(RimLibrary)) || lib.width < (index + 1) * w)
			{
				Debug.LogError($"[VehicleMesh] {RimLibrary} is out of date: run ArtSource/make_vehicle_details.py.");
				UnityEngine.Object.DestroyImmediate(lib);
				return;
			}
			try
			{
				var m = new Color(metallic, 0f, 0f, smooth);
				for (int py = y - AtlasPad; py < y + h + AtlasPad; py++)
				for (int px = x - AtlasPad; px < x + w + AtlasPad; px++)
				{
					if (px < 0 || py < 0 || px >= TexSize || py >= TexSize) continue;
					int sx = Mathf.Clamp(px - x, 0, w - 1), sy = Mathf.Clamp(py - y, 0, h - 1); // pad = edge replicate
					var c = lib.GetPixel(index * w + sx, lib.height - 1 - sy);
					c.a = 1f;
					albedo.SetPixel(px, TexSize - 1 - py, c);
					ms.SetPixel(px, TexSize - 1 - py, m);
				}
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(lib);
			}
		}

		/// <summary>
		/// Lays the pictures of a livery (VehicleDetails_&lt;name&gt;.png, rects + base slot in the .txt) over atlas items this
		/// variant doesn't use; where a picture is transparent the panel's own paint (the base slot) shows.
		/// </summary>
		private static void LayLivery(Texture2D albedo, Texture2D ms, string livery, Func<Sw, Swatch> swatch)
		{
			var source = LoadSource($"{DetailsFolder}/{livery}.png", false);
			try
			{
				foreach (string line in File.ReadAllLines($"{DetailsFolder}/{livery}.txt"))
				{
					if (line.StartsWith("#") || string.IsNullOrWhiteSpace(line)) continue;
					var f = line.Split(' ');
					int x = int.Parse(f[1]), y = int.Parse(f[2]), w = int.Parse(f[3]), h = int.Parse(f[4]);
					var inv = System.Globalization.CultureInfo.InvariantCulture;
					var paint = swatch((Sw)Enum.Parse(typeof(Sw), f[5]));
					var paintMs = new Color(paint.Metallic, 0f, 0f, paint.Smoothness);
					var inkMs = new Color(float.Parse(f[6], inv), 0f, 0f, float.Parse(f[7], inv));
					for (int py = y - AtlasPad; py < y + h + AtlasPad; py++)
					for (int px = x - AtlasPad; px < x + w + AtlasPad; px++)
					{
						if (px < 0 || py < 0 || px >= TexSize || py >= TexSize) continue;
						var c = source.GetPixel(Mathf.Clamp(px, x, x + w - 1), TexSize - 1 - Mathf.Clamp(py, y, y + h - 1));
						float a = c.a;
						c = Color.Lerp(paint.Color, c, a);
						c.a = 1f;
						albedo.SetPixel(px, TexSize - 1 - py, c);
						ms.SetPixel(px, TexSize - 1 - py, Color.Lerp(paintMs, inkMs, a));
					}
				}
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(source);
			}
		}

		private const int AtlasPad = 4; // make_vehicle_details.py PAD: replicated border around every item
		private const float RustSmoothness = 0.12f;

		/// <summary>
		/// Repaints every rust_* atlas item (with its padding) as the variant's paint, with the rust of
		/// VehicleDetails_Rust.png laid over it by alpha when <paramref name="rust"/> includes that kind (edges/spots).
		/// </summary>
		private static void LayRust(Texture2D albedo, Texture2D ms, Swatch paint, Rust rust)
		{
			if (!File.Exists(DetailsLayout))
				return;
			Texture2D source = null;
			try
			{
				foreach (string line in File.ReadAllLines(DetailsLayout))
				{
					if (!line.StartsWith("rust_")) continue;
					var f = line.Split(' ');
					int x = int.Parse(f[1]), y = int.Parse(f[2]), w = int.Parse(f[3]), h = int.Parse(f[4]);
					bool on = (rust & (f[0].StartsWith("rust_edge") ? Rust.Edges : Rust.Spots)) != 0;
					if (on && source == null)
						source = LoadSource(DetailsRust, false);
					var pc = paint.Color;
					var pm = new Color(paint.Metallic, 0f, 0f, paint.Smoothness);
					for (int py = y - AtlasPad; py < y + h + AtlasPad; py++)
					for (int px = x - AtlasPad; px < x + w + AtlasPad; px++)
					{
						if (px < 0 || py < 0 || px >= TexSize || py >= TexSize) continue;
						int ty = TexSize - 1 - py; // layout is top-left origin, textures bottom-left
						var c = pc;
						var m = pm;
						if (on)
						{
							var r = source.GetPixel(px, ty);
							c = Color.Lerp(pc, new Color(r.r, r.g, r.b, 1f), r.a);
							m = Color.Lerp(pm, new Color(0f, 0f, 0f, RustSmoothness), r.a);
						}
						c.a = 1f;
						albedo.SetPixel(px, ty, c);
						ms.SetPixel(px, ty, m);
					}
				}
			}
			finally
			{
				if (source != null) UnityEngine.Object.DestroyImmediate(source);
			}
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
