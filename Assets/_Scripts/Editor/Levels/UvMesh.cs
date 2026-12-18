using System.Collections.Generic;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Small UV-mapped mesh builder for atlas props (Prop_TrashCans, the Main Street utility boxes and rooftop
	/// condensers): flat-shaded quads whose winding is fixed by the outward normal, each face on its own atlas rect.
	/// </summary>
	internal sealed class UvMesh
	{
		private readonly List<Vector3> _v = new();
		private readonly List<Vector2> _uv = new();
		private readonly List<int> _t = new();

		public bool IsEmpty => _t.Count == 0;

		private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 outward)
		{
			if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f)
			{
				(b, c) = (c, b);
				(ub, uc) = (uc, ub);
			}
			int i = _v.Count;
			_v.Add(a); _v.Add(b); _v.Add(c);
			_uv.Add(ua); _uv.Add(ub); _uv.Add(uc);
			_t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
		}

		/// <summary>bl, br, tr, tl as seen from outside; UVs = the rect's corners in the same order.</summary>
		public void Quad(Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, Rect uv, Vector3 outward)
		{
			var u0 = new Vector2(uv.xMin, uv.yMin);
			var u1 = new Vector2(uv.xMax, uv.yMin);
			var u2 = new Vector2(uv.xMax, uv.yMax);
			var u3 = new Vector2(uv.xMin, uv.yMax);
			Tri(bl, br, tr, u0, u1, u2, outward);
			Tri(bl, tr, tl, u0, u2, u3, outward);
		}

		/// <summary>A flat outline filled from <paramref name="hub"/>, a point that sees the whole rim.</summary>
		public void Fan(Vector3 hub, Vector2 hubUv, Vector3[] rim, Vector2[] rimUv, Vector3 outward)
		{
			for (int i = 0; i < rim.Length; i++)
			{
				int j = (i + 1) % rim.Length;
				Tri(hub, rim[i], rim[j], hubUv, rimUv[i], rimUv[j], outward);
			}
		}

		/// <summary>Axis-aligned box, every face on <paramref name="uv"/> (top optional — e.g. under a textured lid).</summary>
		public void Box(Vector3 c, Vector3 size, Rect uv, bool top = true) =>
			Box(c, Vector3.right, Vector3.up, Vector3.forward, size * 0.5f, uv, uv, uv, top ? uv : null, uv);

		/// <summary>
		/// Box in the frame (<paramref name="right"/>, <paramref name="up"/>, <paramref name="forward"/>), half extents
		/// along them. One rect per face; null = no face. The texture stands upright on the four side faces (image top =
		/// <paramref name="up"/>); on the top face the image top points to <paramref name="forward"/>.
		/// </summary>
		public void Box(Vector3 c, Vector3 right, Vector3 up, Vector3 forward, Vector3 half, Rect? front, Rect? back,
			Rect? side, Rect? top, Rect? bottom)
		{
			Face(c, forward, up, half.z, half.x, half.y, right, front);
			Face(c, -forward, up, half.z, half.x, half.y, right, back);
			Face(c, right, up, half.x, half.z, half.y, forward, side);
			Face(c, -right, up, half.x, half.z, half.y, forward, side);
			Face(c, up, forward, half.y, half.x, half.z, right, top);
			Face(c, -up, -forward, half.y, half.x, half.z, right, bottom);
		}

		// One face: outward n at distance d, image "up" along texUp (half size hh), across it half width hw.
		private void Face(Vector3 c, Vector3 n, Vector3 texUp, float d, float hw, float hh, Vector3 across, Rect? uv)
		{
			if (uv == null)
				return;
			var r = Vector3.Cross(n, texUp).normalized; // the viewer's right when facing the face
			var f = c + n * d;
			Quad(f - r * hw - texUp * hh, f + r * hw - texUp * hh, f + r * hw + texUp * hh, f - r * hw + texUp * hh, uv.Value, n);
		}

		/// <summary>Octagonal wheel turning about X: tread quads and two caps.</summary>
		public void Wheel(Vector3 c, float radius, float halfWidth, Rect uv)
		{
			const int sides = 8;
			var u = uv.center;
			for (int i = 0; i < sides; i++)
			{
				float a0 = (i + 0.5f) * Mathf.PI * 2f / sides, a1 = (i + 1.5f) * Mathf.PI * 2f / sides;
				var p0 = new Vector3(0f, Mathf.Sin(a0), Mathf.Cos(a0)) * radius;
				var p1 = new Vector3(0f, Mathf.Sin(a1), Mathf.Cos(a1)) * radius;
				var hx = new Vector3(halfWidth, 0f, 0f);
				var mid = c + (p0 + p1) * 0.5f;
				Quad(c + p0 - hx, c + p1 - hx, c + p1 + hx, c + p0 + hx, uv, mid - c);
				Tri(c + hx, c + p0 + hx, c + p1 + hx, u, u, u, Vector3.right);
				Tri(c - hx, c + p0 - hx, c + p1 - hx, u, u, u, Vector3.left);
			}
		}

		public Mesh ToMesh(string name)
		{
			var mesh = new Mesh { name = name };
			mesh.SetVertices(_v);
			mesh.SetUVs(0, _uv);
			mesh.SetTriangles(_t, 0);
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			return mesh;
		}

		/// <summary>A child object rendering this mesh with <paramref name="material"/>.</summary>
		public GameObject Attach(Transform parent, string name, Material material)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.AddComponent<MeshFilter>().sharedMesh = ToMesh(name);
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = material;
			renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
			return go;
		}
	}
}
