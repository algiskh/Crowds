using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>
/// Blob shadows: a soft dark disc under each mob instead of a real shadow (mobs don't cast into the shadow map any
/// more — one less pass over every skinned/VAT body). Callers collect one matrix per character with <see cref="Add"/>
/// and draw them all with <see cref="Draw"/> — one instanced draw call per 1023 blobs. Shader
/// <c>Resources/BlobShadow.shader</c> ("Crowds/Blob Shadow": opacity / softness), material
/// <c>Resources/BlobShadowMaterial.mat</c> (instancing on: keeps the shader's instancing variant in builds).
/// Used by ECS.BlobShadowSystem (gameplay mobs), MenuBackdrop (menu walkers) and ConvoyTraffic (the army column). See Docs/BlobShadowFeature.md.
/// </summary>
public static class BlobShadows
{
	/// <summary>Height above the character's feet: over the street layers (curbs/islands ≤ 9 cm), under the ankles.</summary>
	public const float Lift = 0.1f;
	private const int BatchSize = 1023;

	private static Material _material;
	private static Mesh _mesh;
	private static bool _missing;
	private static readonly int FogDensityId = Shader.PropertyToID("_BlobFogDensity");
	private static readonly Dictionary<Object, float> RadiusCache = new();

	/// <summary>Disc radius for a mob prefab: its NavMeshAgent footprint ×1.25 (0.5 → 0.63 m, Fatman 1 → 1.25 m).</summary>
	public static float RadiusFor(Component prefab)
	{
		if (prefab == null)
			return 0.6f;
		if (RadiusCache.TryGetValue(prefab, out float radius))
			return radius;
		radius = 0.6f;
		if (prefab.TryGetComponent<NavMeshAgent>(out var agent))
		{
			var scale = prefab.transform.lossyScale;
			radius = Mathf.Clamp(agent.radius * Mathf.Max(scale.x, scale.z) * 1.25f, 0.4f, 1.6f);
		}
		RadiusCache[prefab] = radius;
		return radius;
	}

	/// <summary>Queues a blob at <paramref name="feet"/> (world, ground level).</summary>
	public static void Add(List<Matrix4x4> matrices, Vector3 feet, float radius)
	{
		float size = radius * 2f;
		matrices.Add(Matrix4x4.TRS(new Vector3(feet.x, feet.y + Lift, feet.z), Quaternion.identity, new Vector3(size, 1f, size)));
	}

	/// <summary>Queues an oval blob, <paramref name="size"/> = its full width and length (a vehicle).</summary>
	public static void Add(List<Matrix4x4> matrices, Vector3 ground, Quaternion rotation, Vector2 size)
	{
		ground.y += Lift;
		matrices.Add(Matrix4x4.TRS(ground, rotation, new Vector3(size.x, 1f, size.y)));
	}

	public static void Draw(List<Matrix4x4> matrices, int layer = 0)
	{
		int count = matrices.Count;
		if (count == 0 || !Ensure())
			return;

		var bounds = new Bounds(matrices[0].GetPosition(), Vector3.one * 4f);
		for (int i = 1; i < count; i++)
			bounds.Encapsulate(matrices[i].GetPosition());
		bounds.Expand(4f);

		var rp = new RenderParams(_material)
		{
			layer = layer,
			shadowCastingMode = ShadowCastingMode.Off,
			receiveShadows = false,
			worldBounds = bounds,
		};
		// Fog fade done by the shader itself (see the note in BlobShadow.shader); exp² like every fog in the game.
		Shader.SetGlobalFloat(FogDensityId, RenderSettings.fog ? RenderSettings.fogDensity : 0f);
		for (int start = 0; start < count; start += BatchSize)
			Graphics.RenderMeshInstanced(rp, _mesh, 0, matrices, Mathf.Min(BatchSize, count - start), start);
	}

	private static bool Ensure()
	{
		if (_material != null && _mesh != null)
			return true;
		if (_missing)
			return false;
		// A material asset, not new Material(shader): with Graphics ▸ Instancing Variants = Strip Unused, a build keeps a
		// shader's instancing variant only if some material asset in the build enables instancing on it (a runtime-only
		// material relies on luck there).
		var source = Resources.Load<Material>("BlobShadowMaterial");
		if (source == null || source.shader == null || !source.shader.isSupported)
		{
			_missing = true;
			Debug.LogWarning("[BlobShadows] Resources/BlobShadowMaterial.mat missing or its shader unsupported — no blob shadows.");
			return false;
		}
		_material = new Material(source) { name = "BlobShadow (runtime)", enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
		_mesh = BuildQuad();
		return true;
	}

	// Unit quad on XZ (normal up), UV 0..1 across it.
	private static Mesh BuildQuad()
	{
		var mesh = new Mesh { name = "BlobShadowQuad", hideFlags = HideFlags.HideAndDontSave };
		mesh.SetVertices(new[]
		{
			new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f),
		});
		mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
		mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
		mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
		mesh.RecalculateBounds();
		return mesh;
	}

	/// <summary>Turns real shadow casting off on every renderer under <paramref name="root"/> (the blob replaces it).</summary>
	public static void DisableRealShadows(GameObject root)
	{
		foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
			renderer.shadowCastingMode = ShadowCastingMode.Off;
	}
}
