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

		/// <summary>A conifer 1 m tall: a trunk and ragged tiers of branches.</summary>
		internal Mesh Pine(int seed)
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
					float a = k % sides * Mathf.PI * 2f / sides + seed;
					float l = r * (1f + ragged * Mathf.Sin(k % sides * 2.4f + y0 * 40f + seed));
					return new Vector3(Mathf.Cos(a) * l, y0 - ragged * 0.04f * Mathf.Sin(k % sides * 3.1f), Mathf.Sin(a) * l);
				}
				for (int i = 0; i < sides; i++)
				{
					Vector3 a0 = Rim(i), a1 = Rim(i + 1), tip = new(0f, y1, 0f);
					int f = v.Count;
					v.AddRange(new[] { a0, a1, tip, a0, a1, centre });
					uv.AddRange(new Vector2[6]);
					Tri(v, t, f, f + 1, f + 2, (a0 + a1) * 0.5f - centre + Vector3.up * 0.02f);
					Tri(v, t, f + 3, f + 4, f + 5, Vector3.down);
				}
			}
			Cone(0f, 0.35f, 0.022f, 5, 0f);
			const int tiers = 7;
			for (int i = 0; i < tiers; i++)
			{
				float k = i / (float)tiers;
				Cone(0.13f + k * 0.76f, 0.13f + k * 0.76f + Mathf.Lerp(0.27f, 0.16f, k), Mathf.Lerp(0.2f, 0.04f, k) * R(0.9f, 1.1f), 9, 0.22f);
			}
			return Save("Pine_" + seed, v, null, uv, t);
		}
	}
}
