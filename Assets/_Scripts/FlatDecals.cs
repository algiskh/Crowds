using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>
/// The cheap way to draw blood stains (GraphicsQuality.FlatBlood, Docs/GraphicsQuality.md): instead of a URP
/// DecalProjector each, every stain of one material is a quad on the floor in one shared mesh — one draw call.
/// <see cref="Decal"/> registers itself here when shown flat; its transform, size, atlas cell and fade stay where they
/// are for projectors, so DecalSystem and BloodPoolSystem don't know the difference. A stain lies flat at one height:
/// it doesn't climb steps and walls, and there is none where no floor is found under it.
/// </summary>
public sealed class FlatDecals : MonoBehaviour
{
	private const float Lift = 0.03f;      // above the floor, over the snow prints' hollows
	private const float SearchDown = 2.4f; // stains are requested at body height, like the projector's 2 m box
	private const float SearchUp = 0.4f;
	private const int StartCapacity = 256;
	private const int MaxCapacity = 16384; // 16-bit indices

	private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
	private static readonly int SourceMapId = Shader.PropertyToID("Base_Map"); // the decal shader graph's
	private static readonly int FogDensityId = Shader.PropertyToID("_FogDensity");

	[StructLayout(LayoutKind.Sequential)]
	private struct Vertex
	{
		public Vector3 Position; // world
		public Vector3 Data;     // uv, opacity
	}

	private static readonly VertexAttributeDescriptor[] Layout =
	{
		new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
		new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3),
	};
	private const MeshUpdateFlags NoChecks = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices |
		MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

	private static readonly Dictionary<Material, FlatDecals> Batches = new();

	private readonly List<Decal> _decals = new(StartCapacity);
	private Vertex[] _vertices;
	private Mesh _mesh;
	private Material _material;
	private MeshRenderer _renderer;
	private int _dirtyFrom = int.MaxValue, _dirtyTo = -1; // quads to upload
	private float _fog = -1f;

	/// <summary>The batch of this decal material in the running scene (made on first use); null if it can't be drawn flat.</summary>
	public static FlatDecals For(Material source)
	{
		if (source == null)
			return null;
		if (Batches.TryGetValue(source, out var batch) && batch != null)
			return batch;
		var shader = Resources.Load<Shader>("FlatDecal");
		if (shader == null || !source.HasProperty(SourceMapId))
			return null;
		var go = new GameObject("FlatDecals");
		batch = go.AddComponent<FlatDecals>();
		batch.Setup(new Material(shader) { name = "FlatDecals", hideFlags = HideFlags.HideAndDontSave }, source.GetTexture(SourceMapId));
		Batches[source] = batch;
		return batch;
	}

	private void Setup(Material material, Texture atlas)
	{
		_material = material;
		_material.SetTexture(BaseMapId, atlas);
		_mesh = new Mesh { name = "FlatDecals", hideFlags = HideFlags.HideAndDontSave };
		_mesh.MarkDynamic();
		gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
		_renderer = gameObject.AddComponent<MeshRenderer>();
		_renderer.sharedMaterial = _material;
		_renderer.shadowCastingMode = ShadowCastingMode.Off;
		_renderer.receiveShadows = false;
		_renderer.lightProbeUsage = LightProbeUsage.Off;
		_renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
		Resize(StartCapacity);
	}

	private void OnDestroy()
	{
		Destroy(_mesh);
		Destroy(_material);
	}

	private void Resize(int capacity)
	{
		System.Array.Resize(ref _vertices, capacity * 4);
		var indices = new ushort[capacity * 6];
		for (int i = 0; i < capacity; i++)
		{
			int v = i * 4, t = i * 6;
			indices[t] = (ushort)v; indices[t + 1] = (ushort)(v + 1); indices[t + 2] = (ushort)(v + 2);
			indices[t + 3] = (ushort)v; indices[t + 4] = (ushort)(v + 2); indices[t + 5] = (ushort)(v + 3);
		}
		_mesh.Clear();
		_mesh.SetVertexBufferParams(_vertices.Length, Layout);
		_mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
		_mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
		_dirtyFrom = 0; // everything again
		_dirtyTo = capacity - 1;
	}

	/// <summary>Adds a stain; returns its place, kept in <see cref="Decal.FlatIndex"/>.</summary>
	public void Add(Decal decal)
	{
		if (_decals.Count == _vertices.Length / 4)
		{
			if (_decals.Count >= MaxCapacity)
				return;
			Resize(_decals.Count * 2);
		}
		decal.FlatIndex = _decals.Count;
		decal.FlatDirty = true;
		_decals.Add(decal);
	}

	/// <summary>The last stain takes the freed place.</summary>
	public void Remove(Decal decal)
	{
		int i = decal.FlatIndex, last = _decals.Count - 1;
		decal.FlatIndex = -1;
		if (i < 0 || i > last || _decals[i] != decal)
			return;
		if (i != last)
		{
			_decals[i] = _decals[last];
			_decals[i].FlatIndex = i;
			System.Array.Copy(_vertices, last * 4, _vertices, i * 4, 4);
			Touch(i);
		}
		System.Array.Clear(_vertices, last * 4, 4); // all at one point: nothing to see
		Touch(last);
		_decals.RemoveAt(last);
	}

	private void Touch(int quad)
	{
		_dirtyFrom = Mathf.Min(_dirtyFrom, quad);
		_dirtyTo = Mathf.Max(_dirtyTo, quad);
	}

	// After the systems (Update): stains that were shown, faded, sucked into a pool or carried with a floor sector.
	private void LateUpdate()
	{
		for (int i = 0; i < _decals.Count; i++)
		{
			var decal = _decals[i];
			var t = decal.transform;
			bool moved = t.hasChanged;
			if (!moved && !decal.FlatDirty)
				continue;
			t.hasChanged = false;
			decal.FlatDirty = false;
			Write(i, decal, t);
			Touch(i);
		}

		_renderer.enabled = _decals.Count > 0;
		if (_dirtyTo >= _dirtyFrom)
		{
			_mesh.SetVertexBufferData(_vertices, _dirtyFrom * 4, _dirtyFrom * 4, (_dirtyTo - _dirtyFrom + 1) * 4, 0, NoChecks);
			_dirtyFrom = int.MaxValue;
			_dirtyTo = -1;
		}
		float fog = RenderSettings.fog ? RenderSettings.fogDensity : 0f;
		if (!Mathf.Approximately(fog, _fog))
		{
			_fog = fog;
			_material.SetFloat(FogDensityId, fog);
		}
	}

	private void Write(int i, Decal decal, Transform t)
	{
		int v = i * 4;
		var center = t.position;
		// Sliding into a pool moves a stain every frame: the floor is looked for again only after a real move.
		if (!decal.FlatGroundKnown || (center - decal.FlatGroundAt).sqrMagnitude > 0.25f)
		{
			decal.FlatGroundKnown = true;
			decal.FlatGroundAt = center;
			decal.FlatOnGround = TryGetGround(center, out decal.FlatGroundY);
		}
		decal.GetFlat(out var size, out var uvScale, out var uvBias, out float fade);
		if (!decal.FlatOnGround || fade <= 0f)
		{
			System.Array.Clear(_vertices, v, 4);
			return;
		}
		center.y = decal.FlatGroundY + Lift;
		// The projector looks down: its X and Y axes lie on the floor.
		Vector3 right = t.right, ahead = t.up;
		right.y = ahead.y = 0f;
		right = right.normalized * (size.x * 0.5f);
		ahead = ahead.normalized * (size.y * 0.5f);
		Set(v, center - right - ahead, 0f, 0f);
		Set(v + 1, center - right + ahead, 0f, 1f);
		Set(v + 2, center + right + ahead, 1f, 1f);
		Set(v + 3, center + right - ahead, 1f, 0f);

		void Set(int index, Vector3 position, float x, float y) => _vertices[index] = new Vertex
		{
			Position = position,
			Data = new Vector3(x * uvScale.x + uvBias.x, y * uvScale.y + uvBias.y, fade),
		};
	}

	/// <summary>One quad of its own (a blood pool): a child lying on the floor under <paramref name="parent"/>, 1 × 1 m.</summary>
	public static MeshRenderer CreateQuad(Transform parent, Texture texture)
	{
		var shader = Resources.Load<Shader>("FlatDecal");
		if (shader == null || !TryGetGround(parent.position, out float y))
			return null;
		if (s_quad == null)
		{
			s_quad = new Mesh { name = "FlatDecalQuad", hideFlags = HideFlags.HideAndDontSave };
			s_quad.SetVertices(new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) });
			s_quad.SetUVs(0, new[] { new Vector3(0f, 0f, 1f), new Vector3(0f, 1f, 1f), new Vector3(1f, 1f, 1f), new Vector3(1f, 0f, 1f) });
			s_quad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
		}
		var go = new GameObject("FlatDecalQuad");
		go.transform.SetParent(parent, false);
		go.transform.SetPositionAndRotation(new Vector3(parent.position.x, y + Lift + 0.005f, parent.position.z), Quaternion.identity);
		go.AddComponent<MeshFilter>().sharedMesh = s_quad;
		var renderer = go.AddComponent<MeshRenderer>();
		var material = new Material(shader) { name = "FlatDecalQuad", hideFlags = HideFlags.HideAndDontSave };
		material.SetTexture(BaseMapId, texture);
		material.SetFloat(FogDensityId, RenderSettings.fog ? RenderSettings.fogDensity : 0f);
		material.renderQueue = shader.renderQueue + 1; // over the stains
		renderer.sharedMaterial = material;
		renderer.shadowCastingMode = ShadowCastingMode.Off;
		renderer.receiveShadows = false;
		renderer.lightProbeUsage = LightProbeUsage.Off;
		renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
		return renderer;
	}
	private static Mesh s_quad;
	internal static readonly int OpacityId = Shader.PropertyToID("_Opacity");

	// The highest floor under the point: the baked footstep maps know the visible surface, the navmesh is the fallback.
	internal static bool TryGetGround(Vector3 position, out float y)
	{
		y = float.MinValue;
		var maps = FootstepSurfaceMap.Active;
		for (int i = 0; i < maps.Count; i++)
			if (maps[i].TryGet(position, out _, out float surface) && surface > y &&
			    surface >= position.y - SearchDown && surface <= position.y + SearchUp)
				y = surface;
		if (y > float.MinValue)
			return true;
		if (!NavMesh.SamplePosition(position + Vector3.down * (SearchDown * 0.5f), out var hit, SearchDown * 0.6f, NavMesh.AllAreas))
			return false;
		y = hit.position.y;
		float dx = hit.position.x - position.x, dz = hit.position.z - position.z;
		return dx * dx + dz * dz < 1f;
	}
}
