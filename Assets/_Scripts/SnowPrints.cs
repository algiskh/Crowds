using System.Collections.Generic;
using System.Runtime.InteropServices;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Footprints in deep snow for a level: put it on an empty object with a Crowds/Snow Print material;
/// ECS.SnowPrintSystem adds the prints. Not DecalSystem on purpose: a DecalProjector per print would cost hundreds of
/// projectors. All prints are one mesh — a ring of quads, the oldest overwritten — so one draw call; a new print
/// uploads its four vertices and nothing else. Their age and fading are computed in the shader.
/// See Docs/WinterLevelFeature.md.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class SnowPrints : MonoBehaviour
{
	[SerializeField, Required] private Material _material;
	[SerializeField, Range(64, 4096), Tooltip("Prints kept; the oldest go first.")] private int _capacity = 1400;
	[SerializeField, Range(0.1f, 1f), Tooltip("Phones: capacity × this.")] private float _mobileShare = 0.5f;
	[SerializeField, Tooltip("Half width / half length of a print with its rim, m.")] private Vector2 _size = new(0.17f, 0.32f);
	[SerializeField, Min(0f), Tooltip("Above the snow, m.")] private float _lift = 0.04f;

	private static readonly int StateId = Shader.PropertyToID("_PrintState");

	[StructLayout(LayoutKind.Sequential)]
	private struct Vertex
	{
		public Vector3 Position; // world
		public Vector4 Data;     // corner x, y (-1..1), time of birth, serial number
		public Vector2 Forward;  // world XZ
	}

	private static readonly VertexAttributeDescriptor[] Layout =
	{
		new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
		new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
		new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2),
	};
	private const MeshUpdateFlags NoChecks = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices |
		MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

	public static SnowPrints Active { get; private set; }

	private Mesh _mesh;
	private MeshRenderer _renderer;
	private MaterialPropertyBlock _block;
	private Vertex[] _vertices;
	private int _count, _serial, _uploaded;

	private void OnEnable()
	{
		_count = Mathf.RoundToInt(_capacity * (Application.isMobilePlatform ? _mobileShare : 1f));
		_vertices = new Vertex[_count * 4]; // all at one point: nothing to see
		_serial = _uploaded = 0;
		var indices = new ushort[_count * 6];
		for (int i = 0; i < _count; i++)
		{
			int v = i * 4, t = i * 6;
			indices[t] = (ushort)v; indices[t + 1] = (ushort)(v + 1); indices[t + 2] = (ushort)(v + 2);
			indices[t + 3] = (ushort)v; indices[t + 4] = (ushort)(v + 2); indices[t + 5] = (ushort)(v + 3);
		}
		_mesh = new Mesh { name = "SnowPrints", hideFlags = HideFlags.HideAndDontSave };
		_mesh.MarkDynamic();
		_mesh.SetVertexBufferParams(_vertices.Length, Layout);
		_mesh.SetVertexBufferData(_vertices, 0, 0, _vertices.Length);
		_mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
		_mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);

		GetComponent<MeshFilter>().sharedMesh = _mesh;
		_renderer = GetComponent<MeshRenderer>();
		_renderer.sharedMaterial = _material;
		_renderer.shadowCastingMode = ShadowCastingMode.Off;
		_renderer.receiveShadows = false;
		_renderer.enabled = false; // until the first print
		_block = new MaterialPropertyBlock();
		Active = this;
	}

	private void OnDisable()
	{
		if (Active == this)
			Active = null;
		GetComponent<MeshFilter>().sharedMesh = null;
		Destroy(_mesh);
	}

	/// <summary>A new print at <paramref name="ground"/>, toes toward <paramref name="forward"/> (flat, normalised).</summary>
	public void Add(Vector3 ground, Vector3 forward) => Add(ground, forward, Time.time);

	/// <summary>The same with its time of birth (Time.time); until a birth in the future the print just stays.</summary>
	public void Add(Vector3 ground, Vector3 forward, float birth)
	{
		ground.y += _lift;
		var right = new Vector3(forward.z, 0f, -forward.x) * _size.x;
		var ahead = forward * _size.y;
		var flat = new Vector2(forward.x, forward.z);
		int v = _serial % _count * 4;
		Set(v, ground - right - ahead, -1f, -1f);
		Set(v + 1, ground - right + ahead, -1f, 1f);
		Set(v + 2, ground + right + ahead, 1f, 1f);
		Set(v + 3, ground + right - ahead, 1f, -1f);
		_serial++;

		void Set(int i, Vector3 position, float x, float y) => _vertices[i] = new Vertex
		{
			Position = position,
			Data = new Vector4(x, y, birth, _serial),
			Forward = flat,
		};
	}

	private void LateUpdate()
	{
		if (_serial == 0)
			return;
		_renderer.enabled = true;
		// The prints of this frame (the ring may wrap: then in two pieces).
		for (int left = Mathf.Min(_serial - _uploaded, _count), at = _serial - left; left > 0;)
		{
			int first = at % _count, n = Mathf.Min(left, _count - first);
			_mesh.SetVertexBufferData(_vertices, first * 4, first * 4, n * 4, 0, NoChecks);
			at += n;
			left -= n;
		}
		_uploaded = _serial;
		_block.SetVector(StateId, new Vector4(Time.time, _serial, _count, RenderSettings.fog ? RenderSettings.fogDensity : 0f));
		_renderer.SetPropertyBlock(_block);
	}
}
