using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Smooth small shapes for the props of a cutscene, seen from up close: rounded boxes, tapered boxes, a CRT screen. UVs are
	/// in metres. Equal shapes share a mesh; all of them live in one container asset, made anew by <see cref="Begin"/>.
	/// </summary>
	internal sealed class SoftMesh
	{
		private readonly string _path;
		private readonly Dictionary<string, Mesh> _meshes = new();
		private bool _created;

		private SoftMesh(string path) => _path = path;

		internal static SoftMesh Begin(string path)
		{
			AssetDatabase.DeleteAsset(path);
			return new SoftMesh(path);
		}

		private Mesh Save(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
		{
			var mesh = new Mesh { name = name };
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			if (n != null)
				mesh.SetNormals(n);
			else
				mesh.RecalculateNormals();
			return Keep(mesh);
		}

		/// <summary>Stores a ready mesh with the others.</summary>
		internal Mesh Keep(Mesh mesh)
		{
			mesh.RecalculateTangents();
			mesh.RecalculateBounds();
			if (_created)
				AssetDatabase.AddObjectToAsset(mesh, _path);
			else
				AssetDatabase.CreateAsset(mesh, _path);
			_created = true;
			return _meshes[mesh.name] = mesh;
		}

		// Adds a triangle facing outward.
		private static void Tri(List<Vector3> v, List<int> t, int a, int b, int c, Vector3 outward)
		{
			bool flip = Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), outward) < 0f;
			t.Add(a);
			t.Add(flip ? c : b);
			t.Add(flip ? b : c);
		}

		/// <param name="steps">Segments of a rounded edge, each side of its middle; 1 = a low-poly chamfer.</param>
		internal Mesh RoundedBox(Vector3 size, float radius, int steps = 4)
		{
			string name = $"Box_{size.x:0.000}_{size.y:0.000}_{size.z:0.000}_{radius:0.000}_{steps}";
			if (_meshes.TryGetValue(name, out var ready))
				return ready;
			Vector3 half = size * 0.5f;
			radius = Mathf.Min(radius, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.999f);
			Vector3 inner = half - Vector3.one * radius;
			var v = new List<Vector3>();
			var n = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			float Coordinate(int axis, int i) => i <= steps ? -half[axis] + radius * i / steps : inner[axis] + radius * (i - steps - 1) / steps;
			int count = steps * 2 + 2;
			for (int axis = 0; axis < 3; axis++)
				foreach (float side in new[] { -1f, 1f })
				{
					int a = (axis + 1) % 3, b = (axis + 2) % 3, first = v.Count;
					for (int i = 0; i < count; i++)
						for (int j = 0; j < count; j++)
						{
							Vector3 p = default;
							p[axis] = side * half[axis];
							p[a] = Coordinate(a, i);
							p[b] = Coordinate(b, j);
							var q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
							var normal = (p - q).normalized;
							v.Add(q + normal * radius);
							n.Add(normal);
							// Y runs up the texture on the walls, Z on the top and the bottom.
							uv.Add(axis == 1 ? new Vector2(p.x, p.z) : axis == 0 ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
						}
					Vector3 outward = default;
					outward[axis] = side;
					for (int i = 0; i + 1 < count; i++)
						for (int j = 0; j + 1 < count; j++)
						{
							int p = first + i * count + j;
							Tri(v, t, p, p + count, p + count + 1, outward);
							Tri(v, t, p, p + count + 1, p + 1, outward);
						}
				}
			return Save(name, v, n, uv, t);
		}

		/// <summary>A part of a rounded box, for two materials: the flat middles of its two sides across X, or all the rest.</summary>
		internal Mesh Upholstered(Vector3 size, float radius, bool middles)
		{
			string name = $"Upholstered_{size.x:0.000}_{size.y:0.000}_{size.z:0.000}_{radius:0.000}_{middles}";
			if (_meshes.TryGetValue(name, out var ready))
				return ready;
			var mesh = Object.Instantiate(RoundedBox(size, radius, 1));
			mesh.name = name;
			var n = mesh.normals;
			var part = new List<int>();
			int[] all = mesh.triangles;
			for (int i = 0; i < all.Length; i += 3)
				if (Mathf.Min(Mathf.Abs(n[all[i]].x), Mathf.Min(Mathf.Abs(n[all[i + 1]].x), Mathf.Abs(n[all[i + 2]].x))) > 0.99f == middles)
					part.AddRange(new[] { all[i], all[i + 1], all[i + 2] });
			mesh.SetTriangles(part, 0);
			return Keep(mesh);
		}

		/// <summary>Box with a smaller bottom (a takeaway carton), open or closed, standing on y = 0.</summary>
		internal Mesh Tapered(Vector2 bottom, Vector2 top, float height, bool lid)
		{
			string name = $"Tapered_{bottom.x:0.000}_{top.x:0.000}_{top.y:0.000}_{height:0.000}_{lid}";
			if (_meshes.TryGetValue(name, out var ready))
				return ready;
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
			{
				int i = v.Count;
				v.AddRange(new[] { a, b, c, d });
				uv.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
				Tri(v, t, i, i + 1, i + 2, outward);
				Tri(v, t, i, i + 2, i + 3, outward);
			}
			Vector3 P(float x, float z, bool up) => up ? new Vector3(x * top.x * 0.5f, height, z * top.y * 0.5f) : new Vector3(x * bottom.x * 0.5f, 0f, z * bottom.y * 0.5f);
			foreach (float s in new[] { -1f, 1f })
			{
				Quad(P(-1, s, false), P(1, s, false), P(1, s, true), P(-1, s, true), Vector3.forward * s);
				Quad(P(s, -1, false), P(s, 1, false), P(s, 1, true), P(s, -1, true), Vector3.right * s);
				if (!lid) // the inside
				{
					Quad(P(-1, s, false), P(1, s, false), P(1, s, true), P(-1, s, true), Vector3.back * s);
					Quad(P(s, -1, false), P(s, 1, false), P(s, 1, true), P(s, -1, true), Vector3.left * s);
				}
			}
			Quad(P(-1, -1, false), P(1, -1, false), P(1, 1, false), P(-1, 1, false), lid ? Vector3.down : Vector3.up);
			if (lid)
				Quad(P(-1, -1, true), P(1, -1, true), P(1, 1, true), P(-1, 1, true), Vector3.up);
			return Save(name, v, null, uv, t);
		}

		/// <summary>
		/// Closed takeaway carton, wider at the top, with a roof of two flaps. UVs = Wok_Box.jpg, the unfolded box:
		/// the front (and the back) in the middle, its flap above, the two sides left and right of it.
		/// </summary>
		internal Mesh Carton(Vector2 bottom, Vector2 top, float height, float ridge, float roof)
		{
			string name = $"Carton_{bottom.x:0.000}_{top.x:0.000}_{height:0.000}_{roof:0.000}";
			if (_meshes.TryGetValue(name, out var ready))
				return ready;
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			// Corners: bottom left, bottom right, top right, top left as seen from outside; the picture's rect likewise.
			void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Rect r)
			{
				int i = v.Count;
				v.AddRange(new[] { a, b, c, d });
				uv.AddRange(new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) });
				Tri(v, t, i, i + 1, i + 2, outward);
				Tri(v, t, i, i + 2, i + 3, outward);
			}
			Rect front = Rect.MinMaxRect(0.262f, 0.07f, 0.748f, 0.74f), flap = Rect.MinMaxRect(0.262f, 0.75f, 0.748f, 0.98f);
			Rect left = Rect.MinMaxRect(0.052f, 0.10f, 0.245f, 0.74f), right = Rect.MinMaxRect(0.765f, 0.10f, 0.955f, 0.74f);
			Rect blank = Rect.MinMaxRect(0.09f, 0.78f, 0.17f, 0.86f); // plain paper of a side flap
			Vector2 b2 = bottom * 0.5f, t2 = top * 0.5f;
			float peak = height + roof, r2 = ridge * 0.5f;
			foreach (float s in new[] { -1f, 1f })
			{
				// Seen from −Z the right hand is +X, from +Z it is −X.
				float x = -s;
				Vector3 Z(float side, Vector2 half, float y) => new(side * x * half.x, y, s * half.y);
				Quad(Z(-1, b2, 0f), Z(1, b2, 0f), Z(1, t2, height), Z(-1, t2, height), Vector3.forward * s, front);
				Quad(Z(-1, t2, height), Z(1, t2, height), Z(1, new Vector2(t2.x, r2), peak), Z(-1, new Vector2(t2.x, r2), peak), new Vector3(0f, 1f, s), flap);
				// Seen from +X the right hand is +Z.
				Vector3 X(float side, Vector2 half, float y) => new(s * half.x, y, side * s * half.y);
				Quad(X(-1, b2, 0f), X(1, b2, 0f), X(1, t2, height), X(-1, t2, height), Vector3.right * s, s > 0f ? right : left);
				Quad(X(-1, t2, height), X(1, t2, height), X(1, new Vector2(t2.x, r2), peak), X(-1, new Vector2(t2.x, r2), peak), Vector3.right * s, blank);
			}
			Quad(new Vector3(-b2.x, 0f, -b2.y), new Vector3(b2.x, 0f, -b2.y), new Vector3(b2.x, 0f, b2.y), new Vector3(-b2.x, 0f, b2.y), Vector3.down, blank);
			Quad(new Vector3(-t2.x, peak, -r2), new Vector3(t2.x, peak, -r2), new Vector3(t2.x, peak, r2), new Vector3(-t2.x, peak, r2), Vector3.up, blank);
			return Save(name, v, null, uv, t);
		}

		/// <summary>Bulging screen with round corners in the XY plane, seen from −Z, UV 0–1.</summary>
		internal Mesh Screen(float width, float height, float bulge)
		{
			const int around = 144, rings = 3;
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			float hw = width * 0.5f, hh = height * 0.5f;
			for (int ring = 0; ring <= rings; ring++)
				for (int i = 0; i < around; i++)
				{
					float a = i * Mathf.PI * 2f / around, c = Mathf.Cos(a), s = Mathf.Sin(a);
					// A squircle: round corners, nearly straight sides.
					const float power = 9f;
					float k = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(c), power) + Mathf.Pow(Mathf.Abs(s), power), 1f / power);
					float x = c * k * ring / rings, y = s * k * ring / rings;
					v.Add(new Vector3(x * hw, y * hh, -bulge * (1f - x * x * 0.5f - y * y * 0.5f)));
					uv.Add(new Vector2(x * 0.5f + 0.5f, y * 0.5f + 0.5f));
				}
			for (int ring = 0; ring < rings; ring++)
				for (int i = 0; i < around; i++)
				{
					int a = ring * around + i, b = ring * around + (i + 1) % around;
					if (ring > 0)
						Tri(v, t, a, b, b + around, Vector3.back);
					Tri(v, t, a, b + around, a + around, Vector3.back);
				}
			return Save("Screen", v, null, uv, t);
		}

		internal const float PhoneLength = 0.1075f, PhoneThickness = 0.0212f;

		/// <summary>The cell phone lying on its back, its top toward +Z. The outline is measured from the front view of
		/// ArtSource/Textures/cell_phone.png, the pictures of the sides are in the atlas Cell_Phone.jpg (make_cutscene_media.py, PHONE).</summary>
		internal Mesh Phone()
		{
			if (_meshes.TryGetValue("Phone", out var ready))
				return ready;
			// From the top down: how far along the phone, half of its width there; both in lengths of the phone.
			var half = new Vector2[]
			{
				new(0f, 0.03f), new(0.004f, 0.085f), new(0.012f, 0.135f), new(0.023f, 0.17f), new(0.04f, 0.188f), new(0.08f, 0.199f), new(0.2f, 0.207f), new(0.42f, 0.211f),
				new(0.65f, 0.204f), new(0.85f, 0.192f), new(0.93f, 0.186f), new(0.965f, 0.178f), new(0.982f, 0.16f), new(0.993f, 0.118f), new(1f, 0.05f),
			};
			int rows = half.Length, n = rows * 2;
			var rim = new Vector2[n]; // x, z; clockwise from above
			for (int i = 0; i < rows; i++)
			{
				rim[i] = new Vector2(half[i].y, 0.5f - half[i].x) * PhoneLength;
				rim[n - 1 - i] = new Vector2(-rim[i].x, rim[i].y);
			}
			var outward = new Vector2[n];
			for (int i = 0; i < n; i++)
			{
				Vector2 along = rim[(i + 1) % n] - rim[(i + n - 1) % n];
				outward[i] = new Vector2(-along.y, along.x).normalized;
			}
			const float wide = 0.4217f * PhoneLength, t0 = PhoneThickness * 0.25f, t1 = PhoneThickness * 0.74f;
			// s, r = 0..1 across and up a view; a little inside its edge.
			Vector2 At(RectInt view, float s, float r) => new((view.x + Mathf.Lerp(0.012f, 0.988f, s) * view.width) / 512f,
				1f - (view.y + (1f - Mathf.Lerp(0.008f, 0.992f, r)) * view.height) / 512f);
			RectInt front = new(2, 6, 211, 500), right = new(217, 6, 98, 500), left = new(319, 6, 98, 500), back = new(421, 6, 89, 202),
				top = new(421, 214, 89, 33), bottom = new(421, 253, 89, 33);
			var v = new List<Vector3>();
			var normals = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();

			// Front and back: a flat middle and a bevel, both seen on the picture of that side.
			foreach (bool up in new[] { true, false })
			{
				Vector3 axis = up ? Vector3.up : Vector3.down;
				int first = v.Count;
				void Add(Vector2 p, float y, Vector3 normal)
				{
					v.Add(new Vector3(p.x, y, p.y));
					normals.Add(normal.normalized);
					uv.Add(At(up ? front : back, 0.5f + (up ? p.x : -p.x) / wide, 0.5f + p.y / PhoneLength));
				}
				float flat = up ? PhoneThickness : 0f;
				Add(Vector2.zero, flat, axis);
				for (int i = 0; i < n; i++)
				{
					var side = new Vector3(outward[i].x, 0f, outward[i].y);
					Add(rim[i] - outward[i] * 0.0035f, flat, axis);
					Add(rim[i], up ? t1 : t0, axis * 0.35f + side);
				}
				for (int i = 0; i < n; i++)
				{
					int a = first + 1 + i * 2, b = first + 1 + (i + 1) % n * 2;
					Tri(v, t, first, a, b, axis);
					Vector3 o = axis + new Vector3(outward[i].x, 0f, outward[i].y);
					Tri(v, t, a, a + 1, b + 1, o);
					Tri(v, t, a, b + 1, b, o);
				}
			}

			// The band between them, each piece from the view it faces.
			for (int i = 0; i < n; i++)
			{
				int k = (i + 1) % n, first = v.Count;
				Vector2 faces = outward[i] + outward[k];
				bool flank = Mathf.Abs(faces.x) > Mathf.Abs(faces.y);
				foreach (int c in new[] { i, k })
					foreach (float y in new[] { t0, t1 })
					{
						v.Add(new Vector3(rim[c].x, y, rim[c].y));
						normals.Add(new Vector3(outward[c].x, 0f, outward[c].y));
						float depth = y / PhoneThickness, x = rim[c].x / wide, z = 0.5f + rim[c].y / PhoneLength;
						uv.Add(flank ? faces.x > 0f ? At(right, 1f - depth, z) : At(left, depth, z) : faces.y > 0f ? At(top, 0.5f - x, depth) : At(bottom, 0.5f + x, depth));
					}
				var o = new Vector3(faces.x, 0f, faces.y);
				Tri(v, t, first, first + 1, first + 3, o);
				Tri(v, t, first, first + 3, first + 2, o);
			}
			return Save("Phone", v, normals, uv, t);
		}

		/// <summary>A conifer 1 m tall: a trunk and ragged tiers of branches.</summary>
		internal Mesh Pine(int seed) => Keep(PineShape(seed));

		internal static Mesh PineShape(int seed, bool trunk = true)
		{
			var random = new System.Random(seed);
			float R(float min, float max) => min + (float)random.NextDouble() * (max - min);
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			void Cone(float y0, float y1, float r, int sides, float ragged)
			{
				var centre = new Vector3(0f, y0 + (y1 - y0) * 0.2f, 0f);
				Vector3 Rim(int k)
				{
					// Stagger the whorls. Alternate hanging branch tips with short, high notches.
					float a = k % sides * Mathf.PI * 2f / sides + seed + y0 * 13f;
					float l = r * (1f + ragged * Mathf.Sin(k % sides * 2.4f + y0 * 40f + seed));
					bool notch = (k % sides) % 2 != 0 && ragged > 0;
					float y = y0 + (notch ? .19f : -.055f) * r;
					if (notch) l *= .74f;
					return new Vector3(Mathf.Cos(a) * l, y - ragged * .075f * Mathf.Sin(k % sides * 3.1f), Mathf.Sin(a) * l);
				}
				for (int i = 0; i < sides; i++)
				{
					Vector3 a0 = Rim(i), a1 = Rim(i + 1), tip = new(.016f * y1 * Mathf.Sin(seed), y1, .018f * y1 * Mathf.Cos(seed));
					int f = v.Count;
					v.AddRange(new[] { a0, a1, tip, a0, a1, centre });
					uv.AddRange(new Vector2[6]);
					Tri(v, t, f, f + 1, f + 2, (a0 + a1) * 0.5f - centre + Vector3.up * 0.02f);
					Tri(v, t, f + 3, f + 4, f + 5, Vector3.down);
				}
			}
			if (trunk)
				Cone(0f, 0.35f, 0.022f, 5, 0f);
			const int tiers = 7;
			for (int i = 0; i < tiers; i++)
			{
				float k = i / (float)tiers;
				Cone(0.13f + k * 0.76f, 0.13f + k * 0.76f + Mathf.Lerp(0.27f, 0.16f, k), Mathf.Lerp(0.2f, 0.04f, k) * R(0.9f, 1.1f), 12, 0.16f);
			}
			var mesh = new Mesh { name = "Pine_" + seed };
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateNormals();
			return mesh;
		}

		/// <summary>The trunk of a conifer 1 m tall alone, for a bark material (PineShape without its own trunk goes over it).</summary>
		internal static Mesh PineTrunkShape()
		{
			const int sides = 7;
			var rings = new[] { (y: 0f, r: 0.031f), (y: 0.035f, r: 0.023f), (y: 0.4f, r: 0.012f) }; // wider at the roots
			var v = new List<Vector3>();
			var t = new List<int>();
			foreach (var (y, r) in rings)
				for (int i = 0; i < sides; i++)
				{
					float a = i * Mathf.PI * 2f / sides;
					v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
				}
			for (int k = 0; k + 1 < rings.Length; k++)
				for (int i = 0; i < sides; i++)
				{
					int a = k * sides + i, b = k * sides + (i + 1) % sides;
					t.AddRange(new[] { a, a + sides, b, b, a + sides, b + sides });
				}
			var mesh = new Mesh { name = "Pine_Trunk" };
			mesh.SetVertices(v);
			mesh.SetUVs(0, new Vector2[v.Count]);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateNormals();
			return mesh;
		}
	}
}
