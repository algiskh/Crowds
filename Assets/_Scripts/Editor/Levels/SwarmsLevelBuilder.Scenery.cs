using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>Scenery of the cemetery (ground, masonry, graves, trees, chapel): visual only, merged by LevelRenderOptimizer.</summary>
	public static partial class SwarmsLevelBuilder
	{
		// Ground layers above the soil, m. Blood decals lie at 0.03: grass and paths stay under them.
		private const float GrassH = 0.01f, PathH = 0.02f, StoneH = 0.04f;

		private static readonly Vector2[][] Paths =
		{
			new[] { new Vector2(-33f, 0f), new Vector2(-24f, 1.6f), new Vector2(-14f, -1.4f), new Vector2(-4f, 0f) },
			new[] { new Vector2(3f, 2f), new Vector2(12f, 8.5f), new Vector2(22f, 10f), new Vector2(34f, 14f) },
			new[] { new Vector2(1f, -4f), new Vector2(5f, -14f), new Vector2(14f, -22f), new Vector2(21f, -34f) },
			new[] { new Vector2(-2.5f, 4f), new Vector2(-9f, 13f), new Vector2(-15f, 21f), new Vector2(-21f, 34f) },
			new[] { new Vector2(-14f, -1.4f), new Vector2(-16f, -11f), new Vector2(-24f, -17f), new Vector2(-34f, -19f) },
		};

		private static Material _soil, _grass, _grassDark, _tuft, _path, _stone, _stoneDark, _moss, _brick, _cap, _iron, _bark;
		private static Material _flame, _graveLamp, _far, _dark;
		private static readonly List<Vector2> PathPoints = new();

		// ================================================================== ground

		private static void Ground(Transform root, Transform deco)
		{
			PathPoints.Clear();
			var paint = new GroundPainter();
			foreach (var path in Paths)
				PaintPath(paint, path, 2.3f);
			// The round clearing in the middle, where the paths meet.
			Blob(paint, _path, PathH, Vector2.zero, 5.2f, 5.2f, 0.1f);
			for (int i = 0; i < 34; i++)
				Flagstone(paint, Dir(i * 137.5f) * (4.6f * Mathf.Sqrt((i + 0.5f) / 34f)), R(0.35f, 0.55f));

			var blobs = new List<(Vector2 c, float r)>();
			for (int i = 0; i < 46; i++)
			{
				var c = new Vector2(R(-31f, 31f), R(-31f, 31f));
				float r = R(3f, 7.5f);
				Blob(paint, _grass, GrassH, c, r, r * R(0.65f, 1.2f), 0.22f);
				blobs.Add((c, r));
			}
			for (int i = 0; i < 11; i++) // the first thing the player sees: green around the clearing
			{
				var c = Dir(i * 360f / 11f + R(-9f, 9f)) * R(8.5f, 12f);
				float r = R(2.8f, 4.4f);
				Blob(paint, _grass, GrassH, c, r, r * R(0.8f, 1.15f), 0.2f);
				blobs.Add((c, r));
			}
			// Darker grass only away from the paths: the two share a height.
			for (int i = 0; i < 90; i++)
			{
				var c = new Vector2(R(-31f, 31f), R(-31f, 31f));
				float r = R(1.4f, 3.4f);
				if (PathDistance(c) > r * 1.5f + 1.5f && c.magnitude > r * 1.5f + 6f)
					Blob(paint, _grassDark, PathH, c, r, r * R(0.7f, 1.2f), 0.25f);
			}
			paint.Build(root, $"{Name}_Paint");
			Tufts(deco, blobs);
		}

		// Uneven gravel path along a smooth curve: both edges wander, flat stones are set into it.
		private static void PaintPath(GroundPainter paint, Vector2[] points, float width)
		{
			var curve = new List<Vector2>();
			for (int i = 0; i + 1 < points.Length; i++)
			{
				// Catmull-Rom segment p1 → p2.
				Vector2 p0 = points[Mathf.Max(0, i - 1)], p1 = points[i], p2 = points[i + 1], p3 = points[Mathf.Min(points.Length - 1, i + 2)];
				int steps = Mathf.CeilToInt((p2 - p1).magnitude / 0.9f);
				for (int s = 0; s < steps; s++)
				{
					float t = s / (float)steps, t2 = t * t, t3 = t2 * t;
					curve.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3));
				}
			}
			curve.Add(points[^1]);
			PathPoints.AddRange(curve);

			Vector2 lastL = default, lastR = default;
			for (int i = 0; i < curve.Count; i++)
			{
				var d = (curve[Mathf.Min(curve.Count - 1, i + 1)] - curve[Mathf.Max(0, i - 1)]).normalized;
				var n = new Vector2(-d.y, d.x);
				var left = curve[i] + n * (width * 0.5f + R(-0.28f, 0.28f));
				var right = curve[i] - n * (width * 0.5f + R(-0.28f, 0.28f));
				if (i > 0)
				{
					paint.Poly(_path, PathH, new[] { lastL, left, right });
					paint.Poly(_path, PathH, new[] { lastL, right, lastR });
				}
				lastL = left;
				lastR = right;
				if (_rng.NextDouble() < 0.8)
					Flagstone(paint, curve[i] + n * R(-0.7f, 0.7f), R(0.25f, 0.46f));
			}
		}

		private static void Flagstone(GroundPainter paint, Vector2 c, float r)
		{
			// Points on an ellipse in angle order: always convex.
			int n = _rng.Next(5, 8);
			float yaw = R(0f, 360f), squash = R(0.65f, 1f);
			Vector2 a = Dir(yaw), b = Dir(yaw + 90f);
			var pts = new Vector2[n];
			for (int i = 0; i < n; i++)
			{
				var d = Dir((i + R(-0.3f, 0.3f)) * 360f / n);
				pts[i] = c + a * (d.x * r) + b * (d.y * r * squash);
			}
			paint.Poly(_rng.NextDouble() < 0.3 ? _stoneDark : _stone, StoneH, pts);
		}

		private static void Blob(GroundPainter paint, Material m, float h, Vector2 c, float rx, float rz, float jitter)
		{
			const int n = 18;
			var pts = new Vector2[n];
			for (int i = 0; i < n; i++)
			{
				var d = Dir(i * 360f / n);
				var p = c + new Vector2(d.x * rx, d.y * rz) * R(1f - jitter, 1f + jitter);
				pts[i] = new Vector2(Mathf.Clamp(p.x, -Half, Half), Mathf.Clamp(p.y, -Half, Half));
			}
			for (int i = 0; i < n; i++)
				paint.Poly(m, h, new[] { c, pts[i], pts[(i + 1) % n] });
		}

		// Low grass blades (visual), inside the grass patches and along the walls; one mesh per quadrant.
		private static void Tufts(Transform deco, List<(Vector2 c, float r)> blobs)
		{
			var v = new List<Vector3>[4];
			for (int q = 0; q < 4; q++)
				v[q] = new List<Vector3>();
			void Tuft(Vector2 p)
			{
				if (Mathf.Abs(p.x) > Half - 0.5f || Mathf.Abs(p.y) > Half - 0.5f || PathDistance(p) < 1.5f || p.magnitude < 5.6f)
					return;
				var list = v[(p.x > 0f ? 1 : 0) + (p.y > 0f ? 2 : 0)];
				int blades = _rng.Next(5, 9);
				for (int b = 0; b < blades; b++)
				{
					var foot = p + Dir(R(0f, 360f)) * R(0f, 0.22f);
					var side = Dir(R(0f, 360f)) * R(0.045f, 0.075f);
					var tip = foot + Dir(R(0f, 360f)) * R(0.04f, 0.16f);
					Vector3 a = To3(foot - side), c = To3(foot + side), t = To3(tip) + Vector3.up * R(0.16f, 0.36f);
					list.AddRange(new[] { a, t, c, a, c, t }); // both faces
				}
			}
			foreach (var (c, r) in blobs)
				for (int i = 0; i < r * r * 1.5f; i++)
					Tuft(c + Dir(R(0f, 360f)) * (r * Mathf.Sqrt(R(0f, 0.95f))));
			foreach (Side side in System.Enum.GetValues(typeof(Side)))
				for (int i = 0; i < 90; i++)
					Tuft(OnWall(side, R(-Half, Half)) + Inward(side) * R(0.55f, BeltDepth + 0.2f));

			for (int q = 0; q < 4; q++)
			{
				var tris = new int[v[q].Count];
				var normals = new Vector3[v[q].Count];
				for (int i = 0; i < tris.Length; i++)
				{
					tris[i] = i;
					normals[i] = Vector3.up; // lit like the ground on both faces
				}
				string name = $"{Name}_Tufts_{q}";
				var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
				mesh.SetVertices(v[q]);
				mesh.normals = normals;
				mesh.SetUVs(0, new Vector2[tris.Length]);
				mesh.SetTriangles(tris, 0);
				mesh.RecalculateBounds();

				var go = new GameObject(name);
				go.transform.SetParent(deco, false);
				go.AddComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(mesh, $"{MeshFolder}/{name}.asset");
				var r = go.AddComponent<MeshRenderer>();
				r.sharedMaterial = _tuft;
				r.shadowCastingMode = ShadowCastingMode.Off;
				r.lightProbeUsage = LightProbeUsage.Off;
				r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			}
		}

		private static float PathDistance(Vector2 p)
		{
			float best = float.MaxValue;
			foreach (var q in PathPoints)
				best = Mathf.Min(best, (q - p).sqrMagnitude);
			return Mathf.Sqrt(best);
		}

		// ================================================================== masonry

		private static void Panel(Transform deco, Side side, float a, float b, float h, bool capped)
		{
			var p = To3(OnWall(side, (a + b) * 0.5f));
			var rot = Facing(side);
			Primitive(PrimitiveType.Cube, "Panel", deco, _brick, p + Vector3.up * (h * 0.5f), rot, new Vector3(b - a, h, WallT));
			Primitive(PrimitiveType.Cube, "Plinth", deco, _cap, p + Vector3.up * 0.14f, rot, new Vector3(b - a, 0.28f, WallT + 0.12f));
			if (capped)
				Primitive(PrimitiveType.Cube, "Cap", deco, _cap, p + Vector3.up * (h + 0.05f), rot * Quaternion.Euler(0f, 0f, R(-0.7f, 0.7f)),
					new Vector3(b - a, 0.12f, WallT + 0.16f));
		}

		private static void Pillar(Transform deco, Side side, float at, float h)
		{
			var p = To3(OnWall(side, at));
			var rot = Facing(side);
			float s = WallT + 0.28f, top = h + 0.32f;
			Primitive(PrimitiveType.Cube, "Pillar", deco, _brick, p + Vector3.up * (top * 0.5f), rot, new Vector3(s, top, s));
			Primitive(PrimitiveType.Cube, "PillarCap", deco, _cap, p + Vector3.up * (top + 0.06f), rot, new Vector3(s + 0.16f, 0.14f, s + 0.16f));
			Primitive(PrimitiveType.Cube, "PillarTop", deco, _cap, p + Vector3.up * (top + 0.2f), rot, new Vector3(s * 0.6f, 0.16f, s * 0.6f));
		}

		// Crumbled end of the wall: three steps down + bricks on the ground around it.
		private static void Broken(Transform deco, Side side, float whole, float end, float h)
		{
			float w = (end - whole) / 3f;
			for (int i = 0; i < 3; i++)
			{
				float a = whole + w * i, b = a + w;
				Panel(deco, side, Mathf.Min(a, b), Mathf.Max(a, b), h * (0.78f - i * 0.24f) + R(-0.06f, 0.06f), capped: false);
			}
			Bricks(deco, OnWall(side, end), 1.1f, 16);
		}

		private static void Bricks(Transform deco, Vector2 c, float r, int count)
		{
			for (int i = 0; i < count; i++)
				Primitive(PrimitiveType.Cube, "Brick", deco, _brick, To3(c + Dir(R(0f, 360f)) * R(0f, r)) + Vector3.up * 0.05f,
					Quaternion.Euler(R(-14f, 14f), R(0f, 360f), R(-14f, 14f)), new Vector3(0.26f, 0.1f, 0.13f) * R(0.9f, 1.5f));
		}

		private static void Corners(Transform deco)
		{
			foreach (float x in new[] { -Half, Half })
				foreach (float z in new[] { -Half, Half })
				{
					float h = (x < 0f || z < 0f ? WallFar : WallNear) + 0.5f;
					var p = V(x, z);
					Primitive(PrimitiveType.Cube, "Corner", deco, _brick, p + Vector3.up * (h * 0.5f), Quaternion.identity, new Vector3(1.2f, h, 1.2f));
					Primitive(PrimitiveType.Cube, "CornerCap", deco, _cap, p + Vector3.up * (h + 0.08f), Quaternion.identity, new Vector3(1.4f, 0.18f, 1.4f));
				}
		}

		// The old main gate: closed wrought-iron leaves between two tall pillars with lanterns, an arch with a cross above.
		private static void MainGate(Transform deco)
		{
			const float h = 3.1f;
			var id = Quaternion.identity;
			foreach (float s in new[] { -1f, 1f })
			{
				var p = V(-Half, s * (GateHalf + 0.2f));
				Primitive(PrimitiveType.Cube, "GatePillar", deco, _brick, p + Vector3.up * (h * 0.5f), id, new Vector3(1.1f, h, 1.1f));
				Primitive(PrimitiveType.Cube, "GatePillarCap", deco, _cap, p + Vector3.up * (h + 0.1f), id, new Vector3(1.4f, 0.22f, 1.4f));
				Primitive(PrimitiveType.Cube, "LanternFoot", deco, _iron, p + Vector3.up * (h + 0.26f), id, new Vector3(0.34f, 0.1f, 0.34f));
				Primitive(PrimitiveType.Cube, "Lantern", deco, _flame, p + Vector3.up * (h + 0.48f), id, new Vector3(0.24f, 0.34f, 0.24f));
				Primitive(PrimitiveType.Cube, "LanternRoof", deco, _iron, p + Vector3.up * (h + 0.7f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.36f, 0.1f, 0.36f));
			}
			// Leaves: bars with spear tips rising to the middle.
			for (float z = -GateHalf + 0.5f; z <= GateHalf - 0.45f; z += 0.24f)
			{
				float top = 2.15f + 0.45f * (1f - Mathf.Abs(z) / GateHalf);
				Primitive(PrimitiveType.Cube, "Bar", deco, _iron, V(-Half, z) + Vector3.up * (top * 0.5f), id, new Vector3(0.05f, top, 0.05f));
				Primitive(PrimitiveType.Cube, "Spear", deco, _iron, V(-Half, z) + Vector3.up * top, Quaternion.Euler(45f, 0f, 0f), new Vector3(0.05f, 0.11f, 0.11f));
			}
			foreach (float y in new[] { 0.25f, 1.2f, 1.95f })
				Primitive(PrimitiveType.Cube, "Rail", deco, _iron, V(-Half, 0f) + Vector3.up * y, id, new Vector3(0.07f, 0.08f, GateHalf * 2f - 0.7f));
			const int n = 10;
			Vector3 Arch(int i) => V(-Half, -Mathf.Cos(Mathf.PI * i / n) * GateHalf) + Vector3.up * (h + 0.1f + Mathf.Sin(Mathf.PI * i / n) * 1.15f);
			for (int i = 0; i < n; i++)
				foreach (float up in new[] { 0f, 0.35f })
					Bar(deco, _iron, Arch(i) + Vector3.up * up, Arch(i + 1) + Vector3.up * up, 0.08f);
			Cross(deco, _iron, V(-Half, 0f) + Vector3.up * (h + 1.6f), Quaternion.Euler(0f, 90f, 0f), 0.9f, 0.1f);
		}

		// Square bar from a to b.
		private static void Bar(Transform parent, Material m, Vector3 a, Vector3 b, float thickness) =>
			Primitive(PrimitiveType.Cube, "Bar", parent, m, (a + b) * 0.5f, Quaternion.LookRotation(b - a),
				new Vector3(thickness, thickness, (b - a).magnitude + thickness * 0.4f));

		// ================================================================== graves

		// Standing headstones, crosses and obelisks along the inner foot of the wall.
		private static void Belt(Transform deco, Side side, float from, float to, bool gated)
		{
			var inward = Inward(side);
			for (float at = from; at <= to; at += R(1.35f, 2.3f))
			{
				if (gated && Mathf.Abs(at) < GateHalf + 1.6f)
					continue;
				var p = To3(OnWall(side, at) + inward * R(1f, 1.35f));
				var rot = Facing(side) * Quaternion.Euler(R(-7f, 7f), R(-9f, 9f), R(-6f, 6f));
				float k = IsFar(side) ? R(0.95f, 1.3f) : R(0.75f, 1f);
				var m = AnyStone();
				switch (_rng.Next(7))
				{
					case 0:
					case 1:
						Primitive(PrimitiveType.Cube, "CrossFoot", deco, _stoneDark, p + Vector3.up * 0.1f, rot, new Vector3(0.7f, 0.24f, 0.5f));
						Cross(deco, m, p + rot * Vector3.up * 0.2f, rot, 1.15f * k, 0.17f);
						break;
					case 2:
						Primitive(PrimitiveType.Cube, "ObeliskFoot", deco, _stoneDark, p + Vector3.up * 0.18f, rot, new Vector3(0.72f, 0.4f, 0.72f));
						Primitive(PrimitiveType.Cube, "Obelisk", deco, m, p + rot * Vector3.up * (0.38f + 0.5f * k), rot, new Vector3(0.36f, k, 0.36f));
						Primitive(PrimitiveType.Cube, "ObeliskTip", deco, m, p + rot * Vector3.up * (0.38f + k), rot * Quaternion.Euler(45f, 0f, 0f), new Vector3(0.35f, 0.25f, 0.25f));
						break;
					default:
						Headstone(deco, m, p, rot, k);
						break;
				}
				if (_rng.NextDouble() < 0.38)
					GraveLight(deco, p + To3Dir(inward) * 0.5f + To3Dir(new Vector2(-inward.y, inward.x)) * R(-0.4f, 0.4f));
			}
		}

		private static Material AnyStone() => _rng.Next(3) switch { 0 => _stoneDark, 1 => _moss, _ => _stone };

		// Slab with a round top on a low foot.
		private static void Headstone(Transform deco, Material m, Vector3 p, Quaternion rot, float k)
		{
			float w = R(0.62f, 0.8f), h = 0.72f * k;
			Primitive(PrimitiveType.Cube, "Foot", deco, _stoneDark, p + Vector3.up * 0.05f, rot, new Vector3(w + 0.2f, 0.16f, 0.36f));
			Primitive(PrimitiveType.Cube, "Stone", deco, m, p + rot * Vector3.up * (h * 0.5f), rot, new Vector3(w, h, 0.16f));
			Primitive(PrimitiveType.Cylinder, "Round", deco, m, p + rot * Vector3.up * h, rot * Quaternion.Euler(90f, 0f, 0f), new Vector3(w, 0.16f, w));
		}

		private static void Cross(Transform deco, Material m, Vector3 p, Quaternion rot, float h, float t)
		{
			Primitive(PrimitiveType.Cube, "CrossV", deco, m, p + rot * Vector3.up * (h * 0.5f), rot, new Vector3(t, h, t));
			Primitive(PrimitiveType.Cube, "CrossH", deco, m, p + rot * Vector3.up * (h * 0.68f), rot, new Vector3(h * 0.62f, t, t * 0.94f));
		}

		// Candles or a red grave lamp: emissive, no light source.
		private static void GraveLight(Transform deco, Vector3 p)
		{
			if (_rng.NextDouble() < 0.5)
			{
				Primitive(PrimitiveType.Cube, "Lamp", deco, _graveLamp, p + Vector3.up * 0.14f, Quaternion.Euler(0f, R(0f, 90f), 0f), new Vector3(0.13f, 0.2f, 0.13f));
				Primitive(PrimitiveType.Cube, "LampLid", deco, _iron, p + Vector3.up * 0.26f, Quaternion.identity, new Vector3(0.16f, 0.05f, 0.16f));
				return;
			}
			for (int i = 0; i < 3; i++)
			{
				float h = R(0.09f, 0.2f);
				var c = p + To3Dir(Dir(i * 120f + R(0f, 60f))) * 0.12f;
				Primitive(PrimitiveType.Cube, "Candle", deco, _cap, c + Vector3.up * (h * 0.5f), Quaternion.identity, new Vector3(0.07f, h, 0.07f));
				Primitive(PrimitiveType.Cube, "Flame", deco, _flame, c + Vector3.up * (h + 0.05f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.05f, 0.1f, 0.05f));
			}
		}

		// Old graves in crooked rows between the paths: all low enough to walk over (no obstacles).
		private static void Graves(Transform props, Transform deco)
		{
			var mounds = new GameObject("MoundsTemp");
			var mound = MoundMesh();
			int count = 0;
			BurstSpots.Clear();
			for (float x = -27.5f; x <= 28f; x += 5f)
				for (float z = -28f; z <= 28f; z += 3.5f)
				{
					var c = new Vector2(x + R(-0.5f, 0.5f), z + R(-0.45f, 0.45f));
					if (_rng.NextDouble() < 0.34 || c.magnitude < 8f || PathDistance(c) < 2.7f || NearBreach(c))
						continue;
					count++;
					// Every fourth grave can burst open (SwarmsLevelBuilder.Bursts.cs): never on the edge of the field.
					if (count % 4 == 2 && Mathf.Max(Mathf.Abs(c.x), Mathf.Abs(c.y)) < 26f)
					{
						BurstSpots.Add((To3(c), Quaternion.Euler(0f, R(-7f, 7f), 0f)));
						continue;
					}
					Grave(deco, mounds.transform, mound, To3(c), Quaternion.Euler(0f, R(-7f, 7f), 0f)); // head toward −X (up on screen)
				}
			if (mounds.transform.childCount > 0)
				Combine(mounds, props, $"{Name}_Mounds", castShadows: false);
			else
				Object.DestroyImmediate(mounds);
			Object.DestroyImmediate(mound);
			Debug.Log($"{Log} {count} graves on the field.");
		}

		private static void Grave(Transform deco, Transform mounds, Mesh mound, Vector3 p, Quaternion rot)
		{
			var m = AnyStone();
			switch (_rng.Next(5))
			{
				case 0:
				case 1: // ledger with a cross carved on it
					var tilt = rot * Quaternion.Euler(R(-2f, 2f), 0f, R(-2.5f, 2.5f));
					Primitive(PrimitiveType.Cube, "Ledger", deco, m, p + Vector3.up * 0.06f, tilt, new Vector3(2.1f, 0.16f, 0.95f));
					Primitive(PrimitiveType.Cube, "Relief", deco, _cap, p + Vector3.up * 0.06f + tilt * new Vector3(0f, 0.09f, 0f), tilt, new Vector3(1.2f, 0.03f, 0.1f));
					Primitive(PrimitiveType.Cube, "Relief", deco, _cap, p + Vector3.up * 0.06f + tilt * new Vector3(-0.28f, 0.09f, 0f), tilt, new Vector3(0.1f, 0.034f, 0.56f));
					break;
				case 2: // stone kerb around overgrown earth
					foreach (float s in new[] { -1f, 1f })
					{
						Primitive(PrimitiveType.Cube, "Kerb", deco, m, p + rot * new Vector3(0f, 0.07f, s * 0.5f), rot, new Vector3(2.2f, 0.16f, 0.14f));
						Primitive(PrimitiveType.Cube, "Kerb", deco, m, p + rot * new Vector3(s * 1.03f, 0.07f, 0f), rot, new Vector3(0.14f, 0.16f, 0.88f));
					}
					Primitive(PrimitiveType.Cube, "Earth", deco, _grassDark, p + Vector3.up * 0.04f, rot, new Vector3(1.94f, 0.1f, 0.88f));
					break;
				default: // mound
					var go = new GameObject("Mound");
					go.transform.SetParent(mounds, false);
					go.transform.SetPositionAndRotation(p, rot);
					go.transform.localScale = new Vector3(R(1f, 1.15f), R(0.8f, 1.1f), R(0.9f, 1.1f));
					go.AddComponent<MeshFilter>().sharedMesh = mound;
					go.AddComponent<MeshRenderer>().sharedMaterial = _rng.NextDouble() < 0.5 ? _soil : _grassDark;
					break;
			}
			// At the head: a stone fallen flat, or the stump of a broken one.
			var head = p + rot * new Vector3(-1.45f, 0f, 0f);
			double roll = _rng.NextDouble();
			if (roll < 0.35)
				Primitive(PrimitiveType.Cube, "Fallen", deco, m, head + Vector3.up * 0.07f, Quaternion.Euler(R(-4f, 4f), R(-40f, 40f), R(-5f, 5f)), new Vector3(0.95f, 0.14f, 0.66f));
			else if (roll < 0.7)
			{
				Primitive(PrimitiveType.Cube, "Stump", deco, m, head + Vector3.up * 0.1f, rot * Quaternion.Euler(0f, 0f, R(-8f, 8f)), new Vector3(0.16f, 0.26f, 0.7f));
				Primitive(PrimitiveType.Cube, "Shard", deco, m, head + new Vector3(R(-0.6f, -0.3f), 0.05f, R(-0.4f, 0.4f)), Quaternion.Euler(R(-10f, 10f), R(0f, 360f), 0f), new Vector3(0.4f, 0.1f, 0.3f));
			}
			if (_rng.NextDouble() < 0.28)
				GraveLight(deco, p + rot * new Vector3(-1f, 0.12f, R(-0.2f, 0.2f)));
		}

		// Low-poly grave mound: 2.1 × 0.95 m, 0.24 m high, flat-shaded.
		private static Mesh MoundMesh()
		{
			const int n = 10;
			var v = new List<Vector3>();
			var t = new List<int>();
			Vector3 Ring(int i, float k, float y) => new(Mathf.Cos(i * Mathf.PI * 2f / n) * 1.05f * k, y, Mathf.Sin(i * Mathf.PI * 2f / n) * 0.48f * k);
			void Tri(Vector3 a, Vector3 b, Vector3 c)
			{
				if (Vector3.Cross(b - a, c - a).y < 0f)
					(b, c) = (c, b);
				t.AddRange(new[] { v.Count, v.Count + 1, v.Count + 2 });
				v.AddRange(new[] { a, b, c });
			}
			for (int i = 0; i < n; i++)
			{
				Vector3 a = Ring(i, 1f, 0f), b = Ring(i + 1, 1f, 0f), c = Ring(i, 0.62f, 0.2f), d = Ring(i + 1, 0.62f, 0.2f);
				Tri(a, b, c);
				Tri(b, d, c);
				Tri(c, d, new Vector3(0f, 0.24f, 0f));
			}
			var mesh = new Mesh();
			mesh.SetVertices(v);
			mesh.SetUVs(0, new Vector2[v.Count]);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateNormals();
			return mesh;
		}

		// ================================================================== outside the wall

		private static void Outside(Transform deco)
		{
			// Dark field around the cemetery, lost in the fog.
			var field = new GroundPainter();
			const float far = 95f, e = Half + WallT * 0.5f;
			field.Rect(_far, -0.03f, -far, -e, -far, far);
			field.Rect(_far, -0.03f, e, far, -far, far);
			field.Rect(_far, -0.03f, -e, e, -far, -e);
			field.Rect(_far, -0.03f, -e, e, e, far);
			// Grass creeping over the edges of the aprons.
			foreach (var (side, at, _, _) in Breaches)
			{
				var outward = -Inward(side);
				var along = new Vector2(-outward.y, outward.x);
				var mouth = OnWall(side, at);
				for (float d = 0.9f; d < ApronDepth + 0.4f; d += 0.75f)
					foreach (float s in new[] { -1f, 1f })
						GrassPatch(field, mouth + outward * d + along * (s * (BreachWidth * 0.5f + 0.25f)), R(0.6f, 1.15f));
				for (float s = -BreachWidth * 0.5f; s <= BreachWidth * 0.5f; s += 0.7f)
					GrassPatch(field, mouth + outward * (ApronDepth + 0.2f) + along * s, R(0.7f, 1.3f));
			}
			field.Build(deco, $"{Name}_Field");

			// Bare trees only behind the far walls: on the camera side they would cover the view.
			foreach (var (x, z, h) in new[]
			         {
				         (-39f, -31f, 6.5f), (-41f, -9f, 7.5f), (-38.5f, 11f, 6f), (-42f, 29f, 7f), (-47f, 18f, 8f),
				         (-27f, -39f, 6.5f), (-4f, -41f, 7.5f), (7f, -38.5f, 5.5f), (30f, -40f, 7f), (-44f, -42f, 8f),
			         })
				Tree(deco, V(x, z), h);

			Chapel(deco, new Vector2(-49f, 2.5f));

			// Forgotten stones out in the field.
			for (int i = 0; i < 26; i++)
			{
				var side = i % 2 == 0 ? Side.West : Side.South;
				float along = R(-32f, 32f);
				bool blocked = side == Side.West && Mathf.Abs(along) < 4f;
				foreach (var b in Breaches)
					blocked |= b.side == side && Mathf.Abs(along - b.at) < BreachWidth * 0.5f + 1f;
				if (blocked)
					continue;
				var p = To3(OnWall(side, along) - Inward(side) * R(2.5f, 9f));
				var rot = Facing(side) * Quaternion.Euler(R(-10f, 10f), R(-15f, 15f), R(-9f, 9f));
				if (i % 5 == 0)
					Cross(deco, _stoneDark, p, rot, 1.3f, 0.17f);
				else
					Headstone(deco, _stoneDark, p, rot, 1.1f);
			}
		}

		private static void GrassPatch(GroundPainter paint, Vector2 c, float r)
		{
			var pts = new Vector2[7];
			for (int i = 0; i < pts.Length; i++)
				pts[i] = c + Dir((i + R(-0.3f, 0.3f)) * 360f / pts.Length) * r;
			paint.Poly(_far, 0.045f, pts);
		}

		/// <summary>
		/// The thousands of cubes of the masonry, stones and trees become a few meshes: 17 m cells (frustum culling) ×
		/// flat / low / tall (only the tall ones can hide the player, see SeeThroughCulling; the flat ones cast no shadow).
		/// </summary>
		private static void MergeDeco(Transform deco)
		{
			const float cell = 17f;
			var groups = new Dictionary<string, (GameObject temp, bool shadows)>();
			var parts = new List<MeshRenderer>();
			foreach (var r in deco.GetComponentsInChildren<MeshRenderer>())
				if (!r.name.StartsWith(Name)) // the ground paint and the tufts are meshes already
					parts.Add(r);
			foreach (var r in parts)
			{
				var b = r.bounds;
				float top = b.max.y - FloorY;
				string kind = top > 1.2f ? "Tall" : top > 0.32f ? "Low" : "Flat";
				string key = $"{Name}_{kind}_{Mathf.FloorToInt(b.center.x / cell)}_{Mathf.FloorToInt(b.center.z / cell)}";
				if (!groups.TryGetValue(key, out var g))
					groups[key] = g = (new GameObject(key), kind != "Flat");
				r.transform.SetParent(g.temp.transform, true);
			}
			foreach (var pair in groups)
				Combine(pair.Value.temp, deco.parent, pair.Key, pair.Value.shadows);
			Debug.Log($"{Log} {parts.Count} parts merged into {groups.Count} meshes.");
		}

		// Bare old tree of square branches.
		private static void Tree(Transform deco, Vector3 foot, float height)
		{
			void Grow(Vector3 p, Vector3 dir, float length, float thickness, int depth)
			{
				var end = p + dir * length;
				Bar(deco, _bark, p, end, thickness);
				if (depth == 0)
					return;
				int children = depth > 2 ? 3 : 2;
				float spin = R(0f, 360f);
				for (int i = 0; i < children; i++)
				{
					var side = Quaternion.AngleAxis(spin + i * 360f / children, Vector3.up) * Vector3.forward;
					var next = (dir * 1.1f + side * R(0.55f, 1f) + Vector3.up * 0.15f).normalized;
					Grow(end - dir * (length * R(0f, 0.18f)), next, length * R(0.62f, 0.8f), thickness * 0.6f, depth - 1);
				}
			}
			Grow(foot - Vector3.up * 0.1f, new Vector3(R(-0.12f, 0.12f), 1f, R(-0.12f, 0.12f)).normalized, height * 0.36f, 0.42f, 4);
		}

		// Small stone chapel behind the main gate: gable roof, dark door, a lit round window, a cross.
		private static void Chapel(Transform deco, Vector2 c)
		{
			var root = Child(deco, "Chapel");
			root.SetPositionAndRotation(To3(c), Quaternion.Euler(0f, 90f, 0f)); // front (+Z) looks at the gate (+X)
			var id = Quaternion.identity;
			Primitive(PrimitiveType.Cube, "Body", root, _stoneDark, new Vector3(0f, 2f, 0f), id, new Vector3(6f, 4f, 8f));
			Primitive(PrimitiveType.Cube, "Plinth", root, _cap, new Vector3(0f, 0.25f, 0f), id, new Vector3(6.4f, 0.5f, 8.4f));
			foreach (float s in new[] { -1f, 1f })
			{
				Primitive(PrimitiveType.Cube, "Buttress", root, _cap, new Vector3(s * 3f, 2f, 3.9f), id, new Vector3(0.7f, 4.2f, 0.7f));
				Vector3 eave = new(s * 3.5f, 3.8f, 0f), ridge = new(0f, 6.4f, 0f);
				Primitive(PrimitiveType.Cube, "Roof", root, _iron, (eave + ridge) * 0.5f, Quaternion.FromToRotation(Vector3.right, (ridge - eave).normalized * -s),
					new Vector3((ridge - eave).magnitude + 0.1f, 0.22f, 8.8f));
			}
			for (int i = 0; i < 5; i++) // gable: stacked courses under the slopes
				Primitive(PrimitiveType.Cube, "Gable", root, _stoneDark, new Vector3(0f, 4.2f + i * 0.42f, 0f), id, new Vector3(5.6f - i * 1.1f, 0.44f, 7.9f));
			Primitive(PrimitiveType.Cube, "Door", root, _dark, new Vector3(0f, 1.3f, 4.02f), id, new Vector3(1.5f, 2.4f, 0.06f));
			Primitive(PrimitiveType.Cylinder, "DoorTop", root, _dark, new Vector3(0f, 2.5f, 4.02f), Quaternion.Euler(90f, 0f, 0f), new Vector3(1.5f, 0.06f, 1.5f));
			Primitive(PrimitiveType.Cylinder, "Window", root, _flame, new Vector3(0f, 4.35f, 4f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.9f, 0.08f, 0.9f));
			Cross(root, _iron, new Vector3(0f, 6.4f, 3.9f), id, 1.3f, 0.13f);
		}

		// ================================================================== materials

		// Names matter for the footsteps (FootstepSurfaces.Classify): soil / grass / gravel.
		private static void CreateGraveMaterials()
		{
			_soil = Textured("Grave_Soil", new Color(0.33f, 0.27f, 0.2f), LevelTextures.Concrete, 2.4f);
			_grass = Textured("Grave_Grass", new Color(0.25f, 0.33f, 0.16f), LevelTextures.Grass, 3f);
			_grassDark = Textured("Grave_GrassDark", new Color(0.17f, 0.25f, 0.13f), LevelTextures.Grass, 2.2f);
			_far = Textured("Grave_GrassFar", new Color(0.14f, 0.19f, 0.12f), LevelTextures.Grass, 4f);
			_path = Textured("Grave_PathGravel", new Color(0.42f, 0.38f, 0.31f), LevelTextures.Asphalt, 1.6f);
			_stone = Textured("Grave_Stone", new Color(0.55f, 0.55f, 0.52f), LevelTextures.Concrete, 1.5f);
			_stoneDark = Textured("Grave_StoneDark", new Color(0.37f, 0.38f, 0.38f), LevelTextures.Concrete, 1.5f);
			_moss = Textured("Grave_StoneMoss", new Color(0.4f, 0.46f, 0.33f), LevelTextures.Concrete, 1.5f);
			_brick = Textured("Grave_Brick", new Color(0.62f, 0.5f, 0.46f), LevelTextures.BrickRed, 2f);
			_cap = Textured("Grave_Cap", new Color(0.5f, 0.48f, 0.43f), LevelTextures.Concrete, 1.5f);
			_tuft = Flat("Grave_Tuft", new Color(0.31f, 0.4f, 0.17f), 0.05f);
			_iron = Flat("Grave_Iron", new Color(0.07f, 0.075f, 0.08f), 0.35f);
			_bark = Flat("Grave_Bark", new Color(0.13f, 0.11f, 0.1f), 0.05f);
			_dark = Flat("Grave_Dark", new Color(0.02f, 0.02f, 0.025f), 0f);
			_flame = Mat("Grave_Flame", new Color(1f, 0.75f, 0.35f), 0f, 0.2f, new Color(3.2f, 1.9f, 0.7f));
			_graveLamp = Mat("Grave_LampRed", new Color(0.8f, 0.1f, 0.06f), 0f, 0.4f, new Color(2.4f, 0.3f, 0.12f));
		}

		private static Material Textured(string name, Color average, string texture, float metres)
		{
			var m = Mat(name, average, 0f, 0.08f);
			LevelSurfaces.Tex(m, texture, average, metres);
			return m;
		}

		private static Material Flat(string name, Color color, float smoothness)
		{
			var m = Mat(name, color, 0f, smoothness);
			m.SetColor("_BaseColor", color);
			m.SetColor("_Color", color);
			EditorUtility.SetDirty(m);
			return m;
		}
	}
}
