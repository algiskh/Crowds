using System;
using UnityEngine;

/// <summary>
/// Parking-lot lamps going out at dawn (K2 «Ночная смена»): each lamp (its glowing heads and its light on the asphalt) goes out at
/// its own moment with a short warm afterglow; one of them flickers first and throws sparks. Like the rest of a cutscene a pure
/// function of the time (<see cref="Evaluate"/>, called by CutscenePlayer once the camera is placed): the sparks are thrown
/// ballistically from the lamp, all in one mesh, like CutsceneExhaust's smoke. Lies on an object at the origin. Docs/CutsceneFeature.md.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class CutsceneLamps : MonoBehaviour
{
	[Serializable]
	public struct Lamp
	{
		public Light Light;
		public float Intensity;
		public Renderer[] Glows;
		[Tooltip("Goes out, s from the start of the cutscene.")] public float Off;
		[Tooltip("Flickers from this moment until Off; 0 = burns steadily.")] public float FlickerFrom;
	}

	[Serializable]
	public struct Burst
	{
		public float Time;
		[Min(1)] public int Count;
		[Tooltip("Speed of the sparks at 1.")] public float Power;
	}

	[SerializeField] private Lamp[] _lamps = Array.Empty<Lamp>();
	[SerializeField] private Burst[] _bursts = Array.Empty<Burst>();
	[SerializeField, Tooltip("Where the sparks fly from (under the flickering head).")] private Vector3 _sparkFrom;
	[SerializeField, Tooltip("The sparks die on it.")] private float _ground;
	[SerializeField, ColorUsage(false, true)] private Color _emission = new(3f, 2.6f, 1.9f);
	[SerializeField] private Color _lit = new(1f, 0.92f, 0.75f), _dark = new(0.2f, 0.2f, 0.19f);
	[SerializeField, ColorUsage(true, true), Tooltip("Sparks at birth and at the end: bright enough for the bloom.")] private Color _hot = new(4f, 2.5f, 0.9f, 1f), _cool = new(2.6f, 0.55f, 0.06f, 1f);

	// Seen from 30 m away: a spark is a streak 7 cm wide, as long as it flies in 0.07 s.
	private const float Afterglow = 0.45f, Streak = 0.07f, Width = 0.07f;
	private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor"), BaseColor = Shader.PropertyToID("_BaseColor");
	private MaterialPropertyBlock _block;
	private Mesh _mesh;
	private Vector3[] _vertices;
	private Color[] _colors;

	public void Set(Lamp[] lamps, Burst[] bursts, Vector3 sparkFrom, float ground) =>
		(_lamps, _bursts, _sparkFrom, _ground) = (lamps, bursts, sparkFrom, ground);

	public Lamp[] Lamps => _lamps;

	/// <summary>How bright a lamp is, 0..1 (a bit above 1 in the flash of a spark).</summary>
	public float Level(int index, float time)
	{
		var lamp = _lamps[index];
		if (time >= lamp.Off)
		{
			float s = time - lamp.Off;
			return s < Afterglow ? 0.55f * Mathf.Exp(-s * 9f) * (1f - s / Afterglow) : 0f;
		}
		if (lamp.FlickerFrom <= 0f || time < lamp.FlickerFrom)
			return 1f;
		foreach (var b in _bursts)
			if (time >= b.Time && time < b.Time + 0.07f)
				return 1.6f;
		// Ever more often and longer out as the end comes near; steps of 1/17 s, like a failing ballast.
		float u = Mathf.InverseLerp(lamp.FlickerFrom, lamp.Off, time);
		int slot = Mathf.FloorToInt(time * 17f);
		bool dark = Noise(slot, 1f) < 0.18f + 0.5f * u;
		return dark ? 0.04f + 0.12f * Noise(slot, 2f) : 0.7f + 0.3f * Noise(slot, 3f);
	}

	public void Evaluate(float time, Transform view)
	{
		_block ??= new MaterialPropertyBlock();
		for (int i = 0; i < _lamps.Length; i++)
		{
			float level = Level(i, time);
			var lamp = _lamps[i];
			if (lamp.Light != null)
			{
				lamp.Light.enabled = level > 0.005f;
				lamp.Light.intensity = lamp.Intensity * level;
			}
			// Dying, the tube goes orange.
			var warm = Color.Lerp(new Color(1f, 0.45f, 0.18f), Color.white, Mathf.Clamp01(level));
			var emission = _emission * warm * level;
			emission.a = 1f;
			_block.SetColor(EmissionColor, emission);
			_block.SetColor(BaseColor, Color.Lerp(_dark, _lit, Mathf.Clamp01(level)));
			if (lamp.Glows != null)
				foreach (var glow in lamp.Glows)
					if (glow != null)
						glow.SetPropertyBlock(_block);
		}
		Sparks(time, view);
	}

	private void Sparks(float time, Transform view)
	{
		int count = 0;
		foreach (var b in _bursts)
			count += b.Count;
		if (_mesh == null || _vertices == null || _vertices.Length != count * 4)
			Create(count);
		bool any = false;
		int k = 0;
		var gravity = new Vector3(0f, -9.8f, 0f);
		for (int bi = 0; bi < _bursts.Length; bi++)
		{
			var burst = _bursts[bi];
			for (int j = 0; j < burst.Count; j++, k++)
			{
				int id = bi * 997 + j;
				float born = burst.Time + Noise(id, 1f) * 0.12f, life = Mathf.Lerp(0.45f, 1.15f, Noise(id, 2f)), s = time - born;
				Vector3 head = Vector3.zero, tail = Vector3.zero;
				var color = Color.clear;
				if (s >= 0f && s < life)
				{
					float angle = Noise(id, 3f) * Mathf.PI * 2f, speed = Mathf.Lerp(1.2f, 4.2f, Noise(id, 4f)) * burst.Power;
					var velocity = new Vector3(Mathf.Cos(angle) * speed, Mathf.Lerp(-1.5f, 1.8f, Noise(id, 5f)) * burst.Power, Mathf.Sin(angle) * speed);
					var start = _sparkFrom + new Vector3(Noise(id, 6f) - 0.5f, 0f, Noise(id, 7f) - 0.5f) * 0.3f;
					Vector3 At(float t) => start + velocity * ((1f - Mathf.Exp(-1.4f * t)) / 1.4f) + gravity * (0.5f * t * t);
					head = At(s);
					tail = At(Mathf.Max(0f, s - Streak));
					if (head.y > _ground)
					{
						any = true;
						float age = s / life, twinkle = 0.65f + 0.35f * Mathf.Sin(time * 60f + id);
						color = Color.Lerp(_hot, _cool, age * 1.6f);
						color.a = Mathf.Pow(1f - age, 1.5f) * twinkle;
					}
				}
				var along = head - tail;
				var side = Vector3.Cross(along.sqrMagnitude > 1e-6f ? along : view.up, view.forward).normalized * (Width * 0.5f);
				_vertices[k * 4] = tail - side;
				_vertices[k * 4 + 1] = tail + side;
				_vertices[k * 4 + 2] = head + side;
				_vertices[k * 4 + 3] = head - side;
				for (int i = 0; i < 4; i++)
					_colors[k * 4 + i] = color;
			}
		}
		GetComponent<MeshRenderer>().enabled = any;
		if (!any)
			return;
		_mesh.vertices = _vertices;
		_mesh.colors = _colors;
		_mesh.RecalculateBounds();
	}

	private static float Noise(int n, float seed) => Mathf.Repeat(Mathf.Sin(n * 12.9898f + seed * 78.233f) * 43758.547f, 1f);

	private void Create(int count)
	{
		_vertices = new Vector3[count * 4];
		_colors = new Color[count * 4];
		var uv = new Vector2[count * 4];
		var triangles = new int[count * 6];
		for (int k = 0; k < count; k++)
		{
			int t = k * 6, v = k * 4;
			triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
			triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
			uv[v] = new Vector2(0f, 0f); uv[v + 1] = new Vector2(1f, 0f); uv[v + 2] = new Vector2(1f, 1f); uv[v + 3] = new Vector2(0f, 1f);
		}
		Release();
		_mesh = new Mesh { name = "Sparks", hideFlags = HideFlags.HideAndDontSave, vertices = _vertices, uv = uv, triangles = triangles };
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
