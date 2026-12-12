using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the auto-aim target marker (ECS.TargetMarkerSystem, Docs/AutoAimFeature.md): a ring on the floor around the
/// target and an arrow over it that shows through a crowd. Two tiny unlit meshes, two draw calls, nothing per enemy.
/// </summary>
public static class TargetMarker
{
	private const float RingLift = 0.12f; // over the blob shadows
	private const float ArrowGap = 0.35f;
	private const int RingSegments = 40;

	private static readonly int ColorId = Shader.PropertyToID("_Color");
	private static readonly int ZTestId = Shader.PropertyToID("_ZTest");
	private static readonly Color32 White = new(255, 255, 255, 255);
	private static readonly Color32 Outline = new(0, 0, 0, 170);

	private static Material _ringMaterial, _arrowMaterial;
	private static Mesh _ring, _arrow;

	/// <param name="feet">The target's middle at floor height.</param>
	/// <param name="top">World height of the target's top.</param>
	/// <param name="pop">Size multiplier: &gt; 1 right after the target changes.</param>
	public static void Draw(Vector3 feet, float radius, float top, Color color, float pop, Camera camera)
	{
		if (!Ensure())
			return;
		_ringMaterial.SetColor(ColorId, color);
		_arrowMaterial.SetColor(ColorId, color);

		float size = radius * pop;
		Draw(_ring, _ringMaterial, Matrix4x4.TRS(feet + Vector3.up * RingLift, Quaternion.identity, new Vector3(size, 1f, size)));
		Draw(_arrow, _arrowMaterial, Matrix4x4.TRS(new Vector3(feet.x, top + ArrowGap, feet.z), camera.transform.rotation,
			Vector3.one * pop));
	}

	private static void Draw(Mesh mesh, Material material, Matrix4x4 matrix)
	{
		var rp = new RenderParams(material)
		{
			shadowCastingMode = ShadowCastingMode.Off,
			receiveShadows = false,
			worldBounds = new Bounds(matrix.GetPosition(), Vector3.one * 8f),
		};
		Graphics.RenderMesh(rp, mesh, 0, matrix);
	}

	private static bool Ensure()
	{
		if (_ringMaterial != null && _arrowMaterial != null && _ring != null && _arrow != null)
			return true;
		var shader = Resources.Load<Shader>("TargetMarker");
		if (shader == null)
			return false;
		_ringMaterial = new Material(shader) { name = "TargetRing", hideFlags = HideFlags.HideAndDontSave };
		_arrowMaterial = new Material(shader) { name = "TargetArrow", hideFlags = HideFlags.HideAndDontSave };
		_arrowMaterial.SetFloat(ZTestId, (float)CompareFunction.Always);
		_arrowMaterial.renderQueue = (int)RenderQueue.Transparent + 60;
		_ring = BuildRing();
		_arrow = BuildArrow();
		return true;
	}

	// Outer radius 1 on XZ: a dark band with a white one over it.
	private static Mesh BuildRing()
	{
		var vertices = new List<Vector3>();
		var colors = new List<Color32>();
		var triangles = new List<int>();
		Band(0.80f, 1.04f, Outline);
		Band(0.85f, 0.99f, White);
		return Build("TargetRing", vertices, colors, triangles);

		void Band(float inner, float outer, Color32 color)
		{
			int start = vertices.Count;
			for (int i = 0; i <= RingSegments; i++)
			{
				float a = i * Mathf.PI * 2f / RingSegments;
				var direction = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
				vertices.Add(direction * inner);
				vertices.Add(direction * outer);
				colors.Add(color);
				colors.Add(color);
				if (i == RingSegments)
					break;
				int v = start + i * 2;
				triangles.AddRange(new[] { v, v + 1, v + 2, v + 2, v + 1, v + 3 });
			}
		}
	}

	// Points down at the origin, in the XY plane (turned to the camera by the matrix).
	private static Mesh BuildArrow()
	{
		var vertices = new List<Vector3>
		{
			new(0f, -0.09f, 0f), new(-0.36f, 0.48f, 0f), new(0.36f, 0.48f, 0f),
			new(0f, 0f, 0f), new(-0.27f, 0.43f, 0f), new(0.27f, 0.43f, 0f),
		};
		var colors = new List<Color32> { Outline, Outline, Outline, White, White, White };
		return Build("TargetArrow", vertices, colors, new List<int> { 0, 1, 2, 3, 4, 5 });
	}

	private static Mesh Build(string name, List<Vector3> vertices, List<Color32> colors, List<int> triangles)
	{
		var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
		mesh.SetVertices(vertices);
		mesh.SetColors(colors);
		mesh.SetTriangles(triangles, 0);
		mesh.UploadMeshData(true);
		return mesh;
	}
}
