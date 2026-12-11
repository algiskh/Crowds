using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Falling snow for a level: put it on an empty object of the level prefab with a Crowds/Snowfall material. Builds one
/// mesh of random flakes once; the shader moves them and keeps them around the camera, so nothing runs per frame and
/// the whole snowfall is one draw call. Fall speed, wind, size and colour are on the material.
/// The flakes inside the listed headlights' beams light up. See Docs/WinterLevelFeature.md.
/// </summary>
[ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class Snowfall : MonoBehaviour
{
	private const int MaxBeams = 2; // as in Snowfall.shader

	[SerializeField, BoxGroup("Snow"), Required] private Material _material;
	[SerializeField, BoxGroup("Snow"), Range(100, 8000), Tooltip("Flakes in the box around the camera.")]
	private int _flakes = 4500;
	[SerializeField, BoxGroup("Snow"), Range(0.1f, 1f), Tooltip("Phones: flakes × this.")]
	private float _mobileShare = 0.5f;
	[SerializeField, BoxGroup("Headlights"), Tooltip("Spot lights whose beams light the flakes up (up to 2, not moving).")]
	private Light[] _beams = System.Array.Empty<Light>();

	private static readonly int BeamPosId = Shader.PropertyToID("_SnowBeamPos");
	private static readonly int BeamDirId = Shader.PropertyToID("_SnowBeamDir");

	private static readonly int TravelId = Shader.PropertyToID("_Travel");
	private static readonly int StormId = Shader.PropertyToID("_Storm");
	private static readonly int StormDirId = Shader.PropertyToID("_StormDir");

	private Mesh _mesh;
	private MeshRenderer _renderer;
	private MaterialPropertyBlock _block;

	private void OnEnable()
	{
		var renderer = GetComponent<MeshRenderer>();
		_mesh = BuildMesh(Mathf.RoundToInt(_flakes * (Application.isMobilePlatform ? _mobileShare : 1f)));
		GetComponent<MeshFilter>().sharedMesh = _mesh;
		renderer.sharedMaterial = _material;
		renderer.shadowCastingMode = ShadowCastingMode.Off;
		renderer.receiveShadows = false;

		var pos = new Vector4[MaxBeams];
		var dir = new Vector4[MaxBeams];
		for (int i = 0; i < Mathf.Min(MaxBeams, _beams.Length); i++)
		{
			var light = _beams[i];
			if (light == null)
				continue;
			Vector3 p = light.transform.position, d = light.transform.forward;
			pos[i] = new Vector4(p.x, p.y, p.z, light.range);
			dir[i] = new Vector4(d.x, d.y, d.z, Mathf.Cos(light.spotAngle * 0.5f * Mathf.Deg2Rad));
		}
		_renderer = renderer;
		var block = _block = new MaterialPropertyBlock();
		block.SetVectorArray(BeamPosId, pos);
		block.SetVectorArray(BeamDirId, dir);
		renderer.SetPropertyBlock(block);
	}

	/// <summary>
	/// Per-frame override of the material's wind (<see cref="Blizzard"/>): how far the wind has carried the snow so far,
	/// the wind itself, the share of flakes shown and their stretch along the wind.
	/// </summary>
	public void SetStorm(Vector3 travel, Vector3 wind, float share, float stretch)
	{
		if (_renderer == null)
			return;
		_block.SetVector(TravelId, new Vector4(travel.x, -travel.y, travel.z, 1f));
		var dir = new Vector3(wind.x, -wind.y, wind.z).normalized;
		_block.SetVector(StormDirId, dir);
		_block.SetVector(StormId, new Vector4(share, stretch, 0f, 0f));
		_renderer.SetPropertyBlock(_block);
	}

	private void OnDisable()
	{
		if (_mesh == null)
			return;
		GetComponent<MeshFilter>().sharedMesh = null;
		if (Application.isPlaying)
			Destroy(_mesh);
		else
			DestroyImmediate(_mesh);
		_mesh = null;
	}

	// Four vertices per flake, all at its random seed; the shader spreads the corners. The same snow every run.
	private static Mesh BuildMesh(int count)
	{
		var random = new System.Random(4217);
		float R() => (float)random.NextDouble();
		var seeds = new Vector3[count * 4];
		var corners = new Vector2[count * 4];
		var randoms = new Vector4[count * 4];
		var triangles = new int[count * 6];
		for (int i = 0; i < count; i++)
		{
			int v = i * 4, t = i * 6;
			var seed = new Vector3(R(), R(), R());
			var values = new Vector4(R(), R(), R(), R());
			for (int k = 0; k < 4; k++)
			{
				seeds[v + k] = seed;
				randoms[v + k] = values;
				corners[v + k] = new Vector2(k is 1 or 2 ? 1f : -1f, k >= 2 ? 1f : -1f);
			}
			triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
			triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
		}
		var mesh = new Mesh { name = "Snowfall", hideFlags = HideFlags.HideAndDontSave };
		mesh.indexFormat = seeds.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
		mesh.SetVertices(seeds);
		mesh.SetUVs(0, corners);
		mesh.SetUVs(1, randoms);
		mesh.SetTriangles(triangles, 0);
		mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f); // it follows the camera: never culled
		mesh.UploadMeshData(true);
		return mesh;
	}
}
