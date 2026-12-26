using UnityEngine;

/// <summary>
/// Exhaust smoke of a car moved by a <see cref="CutsceneMover"/>: puffs left where the pipe was at that moment, growing,
/// rising and fading. Like the rest of a cutscene a pure function of the time (a ParticleSystem can't be scrubbed along a
/// moving car), all puffs in one mesh. Lies on an object at the origin of the car's parent. Docs/CutsceneFeature.md.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class CutsceneExhaust : MonoBehaviour
{
	[SerializeField] private CutsceneMover _car;
	[SerializeField, Tooltip("End of the pipe, in the frame of the car.")] private Vector3 _pipe;
	[SerializeField, Tooltip("The engine runs from x to y, s.")] private Vector2 _running;
	[SerializeField, Min(1f), Tooltip("Puffs a second.")] private float _rate = 11f;
	[SerializeField, Min(0.1f)] private float _life = 1.7f;
	[SerializeField, Tooltip("Width of a puff at birth and at the end, m.")] private Vector2 _size = new(0.14f, 0.95f);
	[SerializeField, Tooltip("At the pipe (lit by the tail lamps) and later.")] private Color _near = new(0.42f, 0.2f, 0.19f, 0.5f), _far = new(0.3f, 0.31f, 0.37f, 0.3f);

	[SerializeField, Tooltip("How a puff flies away from the pipe: spread to the sides (x), up (y) and along the car (z), m.")] private Vector3 _throw = new(0.3f, 0f, -0.75f);
	[SerializeField, Tooltip("Breath of a person: every x seconds, for y seconds. Zero = all the time.")] private Vector2 _beat;

	private Mesh _mesh;
	private Vector3[] _vertices;
	private Vector2[] _uv;
	private Color[] _colors;

	public void Set(CutsceneMover car, Vector3 pipe, Vector2 running)
	{
		_car = car;
		_pipe = pipe;
		_running = running;
	}

	public void Evaluate(float time, Transform view)
	{
		int count = Mathf.CeilToInt(_rate * _life) + 1;
		if (_mesh == null || _vertices == null || _vertices.Length != count * 4)
			Create(count);
		// The mesh is in the axes of its parent, which may be turned.
		Vector3 right = transform.InverseTransformDirection(view.right), up = transform.InverseTransformDirection(view.up), ahead = transform.InverseTransformDirection(view.forward);
		int first = Mathf.Max(0, Mathf.CeilToInt((time - _life - _running.x) * _rate));
		bool any = false;
		for (int k = 0; k < count; k++)
		{
			int puff = first + k;
			float born = _running.x + puff / _rate, age = (time - born) / _life;
			float size = 0f, turn = 0f;
			var center = Vector3.zero;
			var color = Color.clear;
			if (age >= 0f && age < 1f && born < _running.y && _car != null && (_beat.x <= 0f || Mathf.Repeat(born - _running.x, _beat.x) < _beat.y))
			{
				any = true;
				float seconds = age * _life, a = Noise(puff, 1f), b = Noise(puff, 2f), c = Noise(puff, 3f);
				center = _car.PointAt(born, _pipe, out var rotation) + rotation * new Vector3((a - 0.5f) * _throw.x, _throw.y, _throw.z) * (1f - Mathf.Exp(-2.2f * seconds));
				center.y += 0.2f * seconds + 0.16f * seconds * seconds + (b - 0.5f) * 0.1f * seconds;
				size = Mathf.Lerp(_size.x, _size.y, Mathf.Sqrt(age)) * Mathf.Lerp(0.8f, 1.25f, c);
				turn = (a * 360f + (b - 0.5f) * 70f * seconds) * Mathf.Deg2Rad;
				color = Color.Lerp(_near, _far, age * 2.5f);
				color.a *= Mathf.Clamp01(age * 12f) * (1f - age) * (1f - age);
			}
			Vector3 x = (right * Mathf.Cos(turn) + up * Mathf.Sin(turn)) * (size * 0.5f), y = Vector3.Cross(ahead, x);
			// The picture is 2 × 2 different clouds.
			var corner = new Vector2(puff & 1, puff >> 1 & 1) * 0.5f;
			for (int i = 0; i < 4; i++)
			{
				float u = i is 1 or 2 ? 1f : 0f, v = i > 1 ? 1f : 0f;
				_vertices[k * 4 + i] = center + x * (u * 2f - 1f) + y * (v * 2f - 1f);
				_uv[k * 4 + i] = corner + new Vector2(u, v) * 0.5f;
				_colors[k * 4 + i] = color;
			}
		}
		GetComponent<MeshRenderer>().enabled = any;
		if (!any)
			return;
		_mesh.vertices = _vertices;
		_mesh.uv = _uv;
		_mesh.colors = _colors;
		_mesh.RecalculateBounds();
	}

	private static float Noise(int puff, float seed) => Mathf.Repeat(Mathf.Sin(puff * 12.9898f + seed * 78.233f) * 43758.547f, 1f);

	private void Create(int count)
	{
		_vertices = new Vector3[count * 4];
		_uv = new Vector2[count * 4];
		_colors = new Color[count * 4];
		var triangles = new int[count * 6];
		for (int k = 0; k < count; k++)
		{
			int t = k * 6, v = k * 4;
			triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
			triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
		}
		Release();
		_mesh = new Mesh { name = "Exhaust", hideFlags = HideFlags.HideAndDontSave, vertices = _vertices, triangles = triangles };
		_mesh.MarkDynamic();
		GetComponent<MeshFilter>().sharedMesh = _mesh;
	}

	private void OnDestroy() => Release();

	private void Release()
	{
		if (_mesh != null)
			DestroyImmediate(_mesh);
	}
}
