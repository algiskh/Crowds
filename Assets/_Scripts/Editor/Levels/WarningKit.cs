using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Warning signs and yellow barrier tape for the level builders (Main Street / Curfew facades and chain-link fences,
	/// the chain-link gate, Backyards biohazard site). Everything is one atlas (Assets/Textures/Warning_Atlas.png,
	/// ArtSource/make_level_textures.py `warning`) on one material, collected in a <see cref="Batch"/> of flat quads and
	/// emitted as ONE in-memory mesh: put it under a temp root that the builder bakes (VenueKit.Combine), so it lands in
	/// an already baked mesh as one more submesh. See Docs/MainStreetLevelFeature.md.
	/// </summary>
	internal static class WarningKit
	{
		internal enum Sign { Caution, Danger, Biohazard }
		internal enum Tape { Caution, KeepOut, Warning, KeepOutSmall }

		private const string MaterialName = "Warning_Signs";
		// Photo aspect (w / h) of each sign: its square atlas cell is stretched back to this on the quad.
		private static readonly float[] SignAspects = { 457f / 325f, 440f / 304f, 597f / 436f };
		// A tape row is 1024×64 px: one row of texture covers 16 tape widths along the tape.
		private const float TapeRowAspect = 16f;
		private const float Inset = 2f / 512f; // keeps the mips of a cell off its neighbours

		private static Material _material;

		internal static Material Material
		{
			get
			{
				if (_material != null)
					return _material;
				_material = KeyLevelBuilder.Mat(MaterialName, Color.white, 0.05f, 0.3f);
				LevelTextures.Apply(_material, LevelTextures.WarningAtlas, Color.white);
				return _material;
			}
		}

		internal static Rect SignCell(Sign s) => new((int)s * 0.25f + Inset, 0.5f + Inset, 0.25f - 2f * Inset, 0.5f - 2f * Inset);
		private static readonly Rect BackCell = new(0.75f + 0.02f, 0.52f, 0.2f, 0.46f); // plain galvanised grey

		private static Rect TapeRow(Tape t)
		{
			float top = 1f - (256f + (int)t * 64f) / 512f;
			return new Rect(0f, top - 64f / 512f + Inset, 1f, 64f / 512f - 2f * Inset);
		}

		/// <summary>Collects quads; <see cref="Emit"/> turns them into one mesh object with the warning material.</summary>
		internal sealed class Batch
		{
			private readonly List<Vector3> _v = new();
			private readonly List<Vector3> _n = new();
			private readonly List<Vector2> _uv = new();
			private readonly List<int> _t = new();

			public bool IsEmpty => _v.Count == 0;

			/// <summary>Quad centred at <paramref name="c"/>, spanning <paramref name="right"/> × <paramref name="up"/>
			/// (unit vectors) by w × h, facing right × up's normal; <paramref name="twoSided"/> adds the back face.</summary>
			public void Quad(Vector3 c, Vector3 right, Vector3 up, float w, float h, Rect uv, bool twoSided = false)
			{
				var hw = right * (w * 0.5f);
				var hh = up * (h * 0.5f);
				var n = Vector3.Cross(up, right).normalized; // faces the viewer that sees right → +x, up → +y
				Add(new[] { c - hw - hh, c + hw - hh, c + hw + hh, c - hw + hh }, n,
					new[] { new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMin, uv.yMax) });
				if (twoSided)
				{
					var off = -n * 0.002f;
					Add(new[] { c + hw - hh + off, c - hw - hh + off, c - hw + hh + off, c + hw + hh + off }, -n,
						new[] { new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMin, uv.yMax) });
				}
			}

			private void Add(Vector3[] p, Vector3 n, Vector2[] uv)
			{
				int b = _v.Count;
				for (int i = 0; i < 4; i++)
				{
					_v.Add(p[i]);
					_n.Add(n);
					_uv.Add(uv[i]);
				}
				// Winding so the front faces n: triangle (a, b, c) faces Cross(b − a, c − a) (clockwise seen from the front).
				if (Vector3.Dot(Vector3.Cross(p[1] - p[0], p[2] - p[0]), n) >= 0f)
					_t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
				else
					_t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
			}

			/// <summary>
			/// Metal sign plate on a surface: printed face toward <paramref name="normal"/>, grey back 1 cm behind,
			/// width <paramref name="width"/> (height from the photo aspect), turned in its plane by
			/// <paramref name="roll"/> degrees (hung a little askew).
			/// </summary>
			public void SignPlate(Vector3 c, Vector3 normal, float width, Sign kind, float roll = 0f)
			{
				normal = normal.normalized;
				var right = Vector3.Cross(Vector3.up, normal).normalized;
				if (right.sqrMagnitude < 0.5f)
					right = Vector3.right;
				var up = Vector3.Cross(normal, right);
				var q = Quaternion.AngleAxis(roll, normal);
				right = q * right;
				up = q * up;
				float h = width / SignAspects[(int)kind];
				Quad(c, -right, up, width, h, SignCell(kind));                  // −right: seen from the front, text reads left→right
				Quad(c - normal * 0.01f, right, up, width, h, BackCell);
			}

			/// <summary>Sign on a thin post standing at <paramref name="foot"/> (grey square post 4 cm).</summary>
			public void SignPost(Vector3 foot, Vector3 facing, Sign kind, float width = 0.6f, float height = 1.55f, float roll = 0f)
			{
				facing.y = 0f;
				facing.Normalize();
				float h = width / SignAspects[(int)kind];
				Post(foot, height, 0.045f);
				SignPlate(foot + Vector3.up * (height - h * 0.5f - 0.05f) + facing * 0.03f, facing, width, kind, roll);
			}

			/// <summary>Square grey post (4 side quads + top) from <paramref name="foot"/> up <paramref name="height"/>.</summary>
			public void Post(Vector3 foot, float height, float size)
			{
				var c = foot + Vector3.up * (height * 0.5f);
				float s = size * 0.5f;
				foreach (var n in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
				{
					var right = Vector3.Cross(Vector3.up, n);
					Quad(c + n * s, -right, Vector3.up, size, height, BackCell);
				}
				Quad(foot + Vector3.up * height, Vector3.right, Vector3.forward, size, size, BackCell);
			}

			/// <summary>
			/// Tape stuck flat on a surface: starts at <paramref name="start"/>, runs <paramref name="length"/> along
			/// <paramref name="dir"/> (in the surface plane), printed side toward <paramref name="normal"/>. Split into
			/// pieces of one atlas row so the print repeats; <paramref name="phase"/> 0..1 shifts where the print starts.
			/// </summary>
			public void TapeFlat(Vector3 start, Vector3 dir, Vector3 normal, float length, Tape row, float width = 0.12f,
				float phase = 0f, bool twoSided = false)
			{
				dir = dir.normalized;
				normal = normal.normalized;
				var up = Vector3.Cross(dir, normal).normalized; // across the tape (Quad(dir, up) then faces normal)
				var uv = TapeRow(row);
				float period = width * TapeRowAspect;
				float u = Mathf.Repeat(phase, 1f), s = 0f;
				while (s < length - 0.001f)
				{
					float piece = Mathf.Min(length - s, (1f - u) * period);
					var r = new Rect(u, uv.yMin, piece / period, uv.height);
					Quad(start + dir * (s + piece * 0.5f), dir, up, piece, width, r, twoSided);
					s += piece;
					u = 0f;
				}
			}

			/// <summary>Tape strung between two points with a sag in the middle (both faces printed).</summary>
			public void TapeLine(Vector3 a, Vector3 b, Tape row, float sag = 0.08f, float width = 0.09f)
			{
				const int pieces = 4;
				var flat = b - a;
				flat.y = 0f;
				var normal = Vector3.Cross(flat.normalized, Vector3.up); // horizontal, across the line
				Vector3 P(float t) => Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));
				float phase = 0f;
				for (int i = 0; i < pieces; i++)
				{
					var p0 = P(i / (float)pieces);
					var p1 = P((i + 1) / (float)pieces);
					float len = (p1 - p0).magnitude;
					TapeFlat(p0, p1 - p0, normal, len, row, width, phase, twoSided: true);
					phase += len / (width * TapeRowAspect);
				}
			}

			/// <summary>Tape cordon around a rectangle: posts at the corners, sagging tape between them.</summary>
			public void TapeCordon(Vector3 centre, Vector2 halfSize, float yaw, Tape row, float height = 0.95f)
			{
				var q = Quaternion.Euler(0f, yaw, 0f);
				var corners = new[]
				{
					centre + q * new Vector3(-halfSize.x, 0f, -halfSize.y), centre + q * new Vector3(halfSize.x, 0f, -halfSize.y),
					centre + q * new Vector3(halfSize.x, 0f, halfSize.y), centre + q * new Vector3(-halfSize.x, 0f, halfSize.y),
				};
				for (int i = 0; i < 4; i++)
				{
					Post(corners[i], height + 0.1f, 0.05f);
					TapeLine(corners[i] + Vector3.up * height, corners[(i + 1) % 4] + Vector3.up * height, row,
						0.05f + 0.04f * (i % 2));
				}
			}

			/// <summary>The collected quads as one GameObject (mesh in memory: bake it with the parent).</summary>
			public GameObject Emit(Transform parent, string name)
			{
				if (IsEmpty)
					return null;
				var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
				mesh.SetVertices(_v);
				mesh.SetNormals(_n);
				mesh.SetUVs(0, _uv);
				mesh.SetTriangles(_t, 0);
				mesh.RecalculateBounds();
				var go = new GameObject(name);
				go.transform.SetParent(parent, false);
				go.AddComponent<MeshFilter>().sharedMesh = mesh;
				go.AddComponent<MeshRenderer>().sharedMaterial = Material;
				return go;
			}
		}

		/// <summary>
		/// Taped-up shop window / door: a few strips of tape over the rectangle (centre <paramref name="c"/>, width
		/// <paramref name="w"/> along <paramref name="along"/>, height <paramref name="h"/>, facing
		/// <paramref name="normal"/>). <paramref name="hash"/> 0..1 picks the style: neat horizontal bands, a neat X,
		/// or strips slapped on crooked (some short, some at steep angles).
		/// </summary>
		internal static void TapeOver(Batch batch, Vector3 c, Vector3 along, Vector3 normal, float w, float h, float hash, int seed)
		{
			// Read left → right from the front: `along` = the viewer's right.
			along = Vector3.Cross(normal, Vector3.up).normalized;
			var tapes = new[] { Tape.Caution, Tape.KeepOut, Tape.Warning, Tape.KeepOutSmall };
			var row = tapes[seed & 3];
			float width = 0.13f;
			if (hash < 0.3f)
			{
				// Neat: two or three level bands across the whole width.
				int bands = h > 2f ? 3 : 2;
				for (int i = 0; i < bands; i++)
				{
					float y = (i + 1f) / (bands + 1f) * h - h * 0.5f;
					batch.TapeFlat(c + Vector3.up * y - along * (w * 0.5f), along, normal, w, row, width, Rnd(seed, i));
				}
			}
			else if (hash < 0.55f)
			{
				// Neat X corner to corner (+ a level band on wide bays).
				foreach (float sy in new[] { -1f, 1f })
				{
					var p0 = c - along * (w * 0.5f) + Vector3.up * (sy * h * 0.5f);
					var p1 = c + along * (w * 0.5f) - Vector3.up * (sy * h * 0.5f);
					batch.TapeFlat(p0, p1 - p0, normal, (p1 - p0).magnitude, row, width, Rnd(seed, (int)sy + 5));
				}
				if (w > 3.5f)
					batch.TapeFlat(c - along * (w * 0.5f), along, normal, w, row, width, Rnd(seed, 9));
			}
			else
			{
				// Crooked: 2–4 strips at random tilts, starting anywhere along the left half, some cut short.
				int n = 2 + (int)(Rnd(seed, 1) * 3f);
				for (int i = 0; i < n; i++)
				{
					float tilt = Mathf.Lerp(-28f, 28f, Rnd(seed, 10 + i));
					if (Mathf.Abs(tilt) < 5f)
						tilt += 9f;
					var dir = Quaternion.AngleAxis(tilt, normal) * along;
					float y = Mathf.Lerp(-0.35f, 0.35f, Rnd(seed, 20 + i)) * h;
					float x0 = -w * 0.5f + Rnd(seed, 30 + i) * w * 0.25f;
					// Length: to the far side of the rectangle (≤ its width), sometimes torn off early.
					float full = (w * 0.5f - x0) / Mathf.Max(0.3f, Mathf.Cos(tilt * Mathf.Deg2Rad));
					float len = full * (Rnd(seed, 40 + i) < 0.35f ? Mathf.Lerp(0.35f, 0.7f, Rnd(seed, 50 + i)) : 1f);
					// Clip to the rectangle height.
					float s = Mathf.Sin(tilt * Mathf.Deg2Rad);
					if (Mathf.Abs(s) > 0.01f)
						len = Mathf.Min(len, ((s > 0f ? h * 0.5f : -h * 0.5f) - y) / s);
					if (len < 0.4f)
						continue;
					// Each strip slightly in front of the previous one (they overlap).
					var start = c + along * x0 + Vector3.up * y + normal * (0.003f * i);
					batch.TapeFlat(start, dir, normal, len, row, width, Rnd(seed, 60 + i));
				}
			}
		}

		private static float Rnd(int seed, int i)
		{
			unchecked
			{
				uint h = (uint)(seed * 374761393) ^ (uint)(i * 668265263) ^ 0x27d4eb2fu;
				h = (h ^ (h >> 15)) * 2246822519u;
				h ^= h >> 13;
				return (h & 0xffffff) / (float)0x1000000;
			}
		}
	}
}
