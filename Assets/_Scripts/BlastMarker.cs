using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the danger circle of an enemy grenade on the floor (ECS.GrenadeWarningSystem, Docs/GrenadeFeature.md): a ring at the
/// blast radius, a faint fill and a second fill that grows from the middle and reaches the ring at the blast.
/// Unlit meshes on the target marker's shader, three draw calls per grenade.
/// </summary>
public static class BlastMarker
{
	private const float Lift = 0.1f; // over the blob shadows and the blood
	private const int Segments = 48;

	private static readonly int ColorId = Shader.PropertyToID("_Color");

	private static Material _material;
	private static Mesh _ring, _disc;
	private static MaterialPropertyBlock _props;

	/// <param name="center">Landing point at floor height.</param>
	/// <param name="progress">0 = just thrown, 1 = blows up now.</param>
	public static void Draw(Vector3 center, float radius, float progress, Color color)
	{
		if (!Ensure())
			return;
		progress = Mathf.Clamp01(progress);
		Draw(_disc, center, radius, 0f, color, 0.14f);
		Draw(_disc, center, radius * progress, 0.01f, color, 0.24f);
		Draw(_ring, center, radius, 0.02f, color, 0.95f);
	}

	private static void Draw(Mesh mesh, Vector3 center, float radius, float lift, Color color, float alpha)
	{
		color.a = alpha;
		_props.SetColor(ColorId, color);
		var position = center + Vector3.up * (Lift + lift);
		var rp = new RenderParams(_material)
		{
			matProps = _props,
			shadowCastingMode = ShadowCastingMode.Off,
			receiveShadows = false,
			worldBounds = new Bounds(position, new Vector3(radius * 2f, 0.5f, radius * 2f)),
		};
		Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.TRS(position, Quaternion.identity, new Vector3(radius, 1f, radius)));
	}

	private static bool Ensure()
	{
		_props ??= new MaterialPropertyBlock();
		if (_material != null && _ring != null && _disc != null)
			return true;
		var shader = Resources.Load<Shader>("TargetMarker");
		if (shader == null)
			return false;
		_material = new Material(shader) { name = "BlastMarker", hideFlags = HideFlags.HideAndDontSave };
		_ring = Band("BlastRing", 0.95f, 1f);
		_disc = Band("BlastDisc", 0f, 0.95f);
		return true;
	}

	private static Mesh Band(string name, float inner, float outer)
	{
		var vertices = new List<Vector3>();
		var colors = new List<Color32>();
		var triangles = new List<int>();
		for (int i = 0; i <= Segments; i++)
		{
			float a = i * Mathf.PI * 2f / Segments;
			var direction = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
			vertices.Add(direction * inner);
			vertices.Add(direction * outer);
			colors.Add(new Color32(255, 255, 255, 255));
			colors.Add(new Color32(255, 255, 255, 255));
			if (i == Segments)
				break;
			int v = i * 2;
			triangles.AddRange(new[] { v, v + 1, v + 2, v + 2, v + 1, v + 3 });
		}
		var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
		mesh.SetVertices(vertices);
		mesh.SetColors(colors);
		mesh.SetTriangles(triangles, 0);
		mesh.UploadMeshData(true);
		return mesh;
	}
}
