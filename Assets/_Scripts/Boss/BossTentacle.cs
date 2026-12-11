using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A boss's flexible tentacle (view + attack tuning). The tentacle is a procedural tube rebuilt every frame along a
/// spine that blends between poses: idle sway → rearing up (windup, trembling) → whip slam along the ground →
/// lying on the ground → slow snake-like retract. The ground telegraph (a strip of <see cref="Reach"/> × <see cref="Width"/>) shows
/// where it will land: orange while it still tracks the player, red with a growing fill once it has locked its aim
/// (the last <see cref="CommitTime"/> s: the time to step aside). The state machine and the hit live in
/// <c>ECS.BossSystem</c>; this component only draws what it is told. Pivot = the tentacle's root inside the body,
/// <see cref="BaseHeight"/> above the floor. See Docs/BossFeature.md.
/// </summary>
public sealed class BossTentacle : MonoBehaviour
{
	private const int Rings = 18;
	private const int Sides = 10;
	private const float DeathTime = 0.6f;
	// Retract: bends of the snake-like body.
	private const float SlitherLag = 0.45f;   // how much later the tip moves than the root (share of the retract)
	private const float SlitherWaves = 1.35f; // bends along the body
	private const float SlitherSpeed = 5f;    // rad/s, the bends run from the root to the tip
	private const float SlitherWidth = 0.5f;  // m to each side
	private const float SlitherHump = 0.12f;  // m, slight rise of the bends off the floor

	[SerializeField, BoxGroup("Attack"), Min(1f), Tooltip("Strike length from the root along the ground (m).")]
	private float _reach = 8.5f;
	[SerializeField, BoxGroup("Attack"), Min(0.2f), Tooltip("Width of the hit strip (m).")]
	private float _width = 1.5f;
	[SerializeField, BoxGroup("Attack"), Min(0f)] private float _damage = 30f;
	[SerializeField, BoxGroup("Attack"), Min(0.1f), Tooltip("Rearing up before the strike (s), telegraph shown.")]
	private float _windup = 1.25f;
	[SerializeField, BoxGroup("Attack"), Min(0f), Tooltip("Last part of the windup with the aim locked (s): the dodge window.")]
	private float _commitTime = 0.6f;
	[SerializeField, BoxGroup("Attack"), Min(0.02f)] private float _strikeTime = 0.16f;
	[SerializeField, BoxGroup("Attack"), Min(0f), Tooltip("Lies on the ground after the slam (s).")]
	private float _downTime = 0.7f;
	[SerializeField, BoxGroup("Attack"), Min(0.05f)] private float _retractTime = 1.6f;
	[SerializeField, BoxGroup("Attack"), Tooltip("Pause between strikes (s), random in [x, y].")]
	private Vector2 _cooldown = new(2f, 4f);
	[SerializeField, BoxGroup("Attack"), Min(0f), Tooltip("Pause after the player enters the boss's platform (s).")]
	private float _firstDelay = 2f;
	[SerializeField, BoxGroup("Attack"), Tooltip("Effect at the tip on impact (EffectsHolder id).")]
	private string _impactEffectId = "FatmanMelee";
	[SerializeField, BoxGroup("Attack"), Tooltip("Effect along the strip on impact (EffectsHolder id).")]
	private string _trailEffectId = "blood";
	[SerializeField, BoxGroup("Attack"), Tooltip("Slime puddles left along the strip on impact (the blood blob's trail). Null = none.")]
	private MoldTrail _puddle;
	[SerializeField, BoxGroup("Attack"), Min(0.1f)] private float _puddleRadius = 0.7f;
	[SerializeField, BoxGroup("Attack"), Min(0.1f)] private float _puddleLifetime = 4.5f;

	[SerializeField, BoxGroup("Shape"), Min(0f), Tooltip("Height of the pivot above the floor (m).")]
	private float _baseHeight = 0.9f;
	[SerializeField, BoxGroup("Shape"), Min(0.5f)] private float _idleHeight = 2.4f;
	[SerializeField, BoxGroup("Shape"), Min(0.5f)] private float _rearHeight = 3.8f;
	[SerializeField, BoxGroup("Shape"), Min(0.01f)] private float _baseRadius = 0.36f;
	[SerializeField, BoxGroup("Shape"), Min(0.01f)] private float _tipRadius = 0.06f;

	[SerializeField, BoxGroup("Views"), Required] private MeshFilter _meshFilter;
	[SerializeField, BoxGroup("Views"), Tooltip("Ground strip: a unit mesh from z 0 to 1, x ±0.5 (scaled to width × reach).")]
	private Transform _telegraph;
	[SerializeField, BoxGroup("Views")] private Renderer _telegraphRenderer;
	[SerializeField, BoxGroup("Views"), Tooltip("Child of the telegraph, same mesh; its z scale = the lock progress.")]
	private Transform _telegraphFill;
	[SerializeField, BoxGroup("Views")] private Renderer _telegraphFillRenderer;
	[SerializeField, BoxGroup("Views")] private Color _trackColor = new(1f, 0.6f, 0.2f, 0.3f);
	[SerializeField, BoxGroup("Views")] private Color _lockColor = new(1f, 0.15f, 0.2f, 0.55f);
	[SerializeField, BoxGroup("Views")] private Color _fillColor = new(1f, 0.1f, 0.15f, 0.8f);

	private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

	private Mesh _mesh;
	private Vector3[] _vertices;
	private Vector3[] _normals;
	private readonly Vector3[] _spine = new Vector3[Rings];
	private readonly float[] _radii = new float[Rings];
	private MaterialPropertyBlock _block;
	private Vector3 _dir = Vector3.forward;
	private float _time;
	private float _dying = -1f;

	public float Reach => _reach;
	public float Width => _width;
	public float Damage => _damage;
	public float Windup => _windup;
	public float CommitTime => Mathf.Min(_commitTime, _windup);
	public float StrikeTime => _strikeTime;
	public float DownTime => _downTime;
	public float RetractTime => _retractTime;
	public float FirstDelay => _firstDelay;
	public string ImpactEffectId => _impactEffectId;
	public string TrailEffectId => _trailEffectId;
	public MoldTrail Puddle => _puddle;
	public float PuddleRadius => _puddleRadius;
	public float PuddleLifetime => _puddleLifetime;

	/// <summary>
	/// Pause before the next strike. <paramref name="rate"/> &gt; 1 = strikes that many times more often: the whole cycle
	/// gets shorter at the cost of the pause only, so the telegraph and the dodge window never change.
	/// </summary>
	public float NextCooldown(float rate)
	{
		float pause = Random.Range(Mathf.Min(_cooldown.x, _cooldown.y), Mathf.Max(_cooldown.x, _cooldown.y));
		float strike = _windup + _strikeTime + _downTime + _retractTime;
		return Mathf.Max(0.3f, (strike + pause) / Mathf.Max(0.01f, rate) - strike);
	}

	/// <summary>Root of the tentacle on the floor (world).</summary>
	public Vector3 FloorBase => transform.position - Vector3.up * _baseHeight;

	private void Awake()
	{
		EnsureMesh();
		HideTelegraph();
	}

	/// <summary>Back to the idle tentacle (spawn / pool reuse).</summary>
	public void ResetView()
	{
		_dying = -1f;
		_time = 0f;
		gameObject.SetActive(true);
		EnsureMesh();
		HideTelegraph();
	}

	/// <summary>
	/// Draws the tentacle in <paramref name="phase"/> at progress <paramref name="t"/> (0..1) toward
	/// <paramref name="direction"/> (flat). <paramref name="dt"/> = game time step (0 while frozen).
	/// </summary>
	public void SetPose(BossTentaclePhase phase, float t, Vector3 direction, float dt)
	{
		if (_dying >= 0f)
			return;
		EnsureMesh();
		_time += dt;
		direction.y = 0f;
		if (direction.sqrMagnitude > 1e-4f)
		{
			direction.Normalize();
			// Idle: turns its tip toward the player slowly; windup: catches up fast; strike onwards: exact.
			float turn = phase == BossTentaclePhase.Idle ? 1.5f : phase == BossTentaclePhase.Windup ? 7f : 1000f;
			_dir = Vector3.RotateTowards(_dir, direction, turn * Mathf.Max(dt, 0.0001f), 0f);
			if (phase >= BossTentaclePhase.Strike)
				_dir = direction;
		}

		t = Mathf.Clamp01(t);
		for (int i = 0; i < Rings; i++)
		{
			float s = i / (Rings - 1f);
			Vector3 p;
			switch (phase)
			{
				case BossTentaclePhase.Windup:
				{
					float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.45f));
					p = Vector3.Lerp(Idle(s), Rear(s), a);
					p.z += Mathf.Sin(_time * 32f + s * 5f) * 0.07f * s * t; // tremble, stronger toward the strike
					break;
				}
				case BossTentaclePhase.Strike:
				{
					// Whip: the root goes first, the tip lags and arrives last; arcs over instead of cutting through.
					float ts = Mathf.Clamp01(t * 1.5f - s * 0.5f);
					float e = ts * ts;
					p = Vector3.Lerp(Rear(s), Slam(s), e);
					p.y += Mathf.Sin(Mathf.PI * e) * 1.1f * s;
					break;
				}
				case BossTentaclePhase.Down:
					p = Lying(s, t);
					break;
				case BossTentaclePhase.Retract:
				{
					// Snake: the root pulls first, the tip is dragged along the floor and lifts last, while waves
					// run down the body. The waves fade in and out, so it joins the lying and the idle poses.
					float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * (1f + SlitherLag) - s * SlitherLag));
					Vector3 lying = Lying(s, 1f), idle = Idle(s);
					p = Vector3.Lerp(lying, idle, e);
					p.y = Mathf.Lerp(lying.y, idle.y, e * e);
					float wave = Mathf.Sin(Mathf.PI * t) * Mathf.SmoothStep(0f, 1f, s / 0.3f);
					float phase01 = s * SlitherWaves * Mathf.PI * 2f - _time * SlitherSpeed;
					p.z += Mathf.Sin(phase01) * SlitherWidth * wave;
					p.y += (0.5f + 0.5f * Mathf.Cos(phase01)) * SlitherHump * wave;
					break;
				}
				default:
					p = Idle(s);
					break;
			}
			_spine[i] = p;
			// Peristaltic bulge running up the tentacle.
			_radii[i] = Mathf.Lerp(_baseRadius, _tipRadius, Mathf.Pow(s, 0.8f)) * (1f + 0.07f * Mathf.Sin(_time * 6f - s * 10f));
		}
		ToWorld();
		Rebuild(1f);
	}

	/// <summary>
	/// Ground telegraph toward <paramref name="direction"/>: <paramref name="locked"/> = the aim no longer follows the
	/// player, <paramref name="fill"/> = lock progress (0..1).
	/// </summary>
	public void ShowTelegraph(Vector3 direction, bool locked, float fill)
	{
		if (_telegraph == null)
			return;
		direction.y = 0f;
		if (direction.sqrMagnitude < 1e-4f)
			return;
		if (!_telegraph.gameObject.activeSelf)
			_telegraph.gameObject.SetActive(true);
		_telegraph.SetPositionAndRotation(FloorBase + Vector3.up * 0.04f, Quaternion.LookRotation(direction.normalized));
		_telegraph.localScale = new Vector3(_width, 1f, _reach);

		_block ??= new MaterialPropertyBlock();
		var color = locked ? _lockColor : _trackColor;
		if (locked)
			color.a *= 0.75f + 0.25f * Mathf.Sin(_time * 28f);
		SetColor(_telegraphRenderer, color);

		if (_telegraphFill != null)
		{
			bool showFill = locked && fill > 0.001f;
			if (_telegraphFill.gameObject.activeSelf != showFill)
				_telegraphFill.gameObject.SetActive(showFill);
			if (showFill)
			{
				_telegraphFill.localScale = new Vector3(1f, 1f, Mathf.Clamp01(fill));
				SetColor(_telegraphFillRenderer, _fillColor);
			}
		}
	}

	public void HideTelegraph()
	{
		if (_telegraph != null && _telegraph.gameObject.activeSelf)
			_telegraph.gameObject.SetActive(false);
	}

	/// <summary>The boss died: the tentacle shrivels and sinks, then switches off.</summary>
	public void Die()
	{
		if (_dying >= 0f || !gameObject.activeInHierarchy)
			return;
		_dying = 0f;
		HideTelegraph();
	}

	private void Update()
	{
		if (_dying < 0f)
			return;
		_dying += Time.deltaTime;
		float k = Mathf.Clamp01(_dying / DeathTime);
		if (k >= 1f)
		{
			_dying = -1f;
			gameObject.SetActive(false);
			return;
		}
		// Slumps toward the floor while it thins out.
		float floor = transform.position.y - _baseHeight;
		for (int i = 0; i < Rings; i++)
			_spine[i].y = Mathf.Lerp(_spine[i].y, floor + _radii[i] * 0.5f, Time.deltaTime * 6f);
		Rebuild(1f - k * k);
	}

	// ------------------------------------------------------------------ poses (x = forward, y = up, z = right)

	private Vector3 Idle(float s) => new(
		0.45f * s * s + Mathf.Sin(_time * 1.1f + s * 2.2f) * 0.22f * s,
		_idleHeight * s,
		Mathf.Sin(_time * 1.4f + s * 2.6f) * 0.35f * s);

	// Reared back, the tip hooked forward over the root.
	private Vector3 Rear(float s) => new(
		-1.3f * Mathf.Sin(Mathf.PI * s * 0.85f) + 1.9f * s * s * s,
		_rearHeight * s + 0.3f * Mathf.Sin(Mathf.PI * s),
		0f);

	// Slammed: drops from the root to the floor within the first fifth, then lies along the strike line.
	private Vector3 Slam(float s)
	{
		float r = Mathf.Lerp(_baseRadius, _tipRadius, Mathf.Pow(s, 0.8f));
		float down = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s / 0.22f));
		return new Vector3(_reach * s, Mathf.Lerp(0.15f, -_baseHeight + r * 0.8f, down), 0f);
	}

	// Lying after the slam, writhing a little.
	private Vector3 Lying(float s, float t)
	{
		var p = Slam(s);
		p.z += Mathf.Sin(_time * 9f + s * 7f) * 0.08f * s * (1f - 0.5f * t);
		return p;
	}

	private void ToWorld()
	{
		var origin = transform.position;
		var right = Vector3.Cross(Vector3.up, _dir);
		for (int i = 0; i < Rings; i++)
		{
			var p = _spine[i];
			_spine[i] = origin + _dir * p.x + Vector3.up * p.y + right * p.z;
		}
	}

	// ------------------------------------------------------------------ mesh

	private void EnsureMesh()
	{
		if (_mesh != null)
			return;
		_mesh = new Mesh { name = "BossTentacle" };
		_mesh.MarkDynamic();
		int ring = Sides + 1;
		_vertices = new Vector3[Rings * ring + 1];
		_normals = new Vector3[_vertices.Length];
		var uv = new Vector2[_vertices.Length];
		var tris = new int[(Rings - 1) * Sides * 6 + Sides * 3];
		int ti = 0;
		for (int i = 0; i < Rings; i++)
		for (int j = 0; j <= Sides; j++)
		{
			uv[i * ring + j] = new Vector2(j / (float)Sides, i / (Rings - 1f));
			if (i == Rings - 1 || j == Sides)
				continue;
			int a = i * ring + j, b = a + 1, c = a + ring, d = c + 1;
			tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
			tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
		}
		int tip = _vertices.Length - 1;
		uv[tip] = new Vector2(0.5f, 1f);
		int last = (Rings - 1) * ring;
		for (int j = 0; j < Sides; j++)
		{
			tris[ti++] = last + j; tris[ti++] = tip; tris[ti++] = last + j + 1;
		}
		_mesh.vertices = _vertices;
		_mesh.uv = uv;
		_mesh.triangles = tris;
		if (_meshFilter != null)
			_meshFilter.sharedMesh = _mesh;

		// A pose before the first frame (prefab preview / first render).
		for (int i = 0; i < Rings; i++)
		{
			float s = i / (Rings - 1f);
			_spine[i] = Idle(s);
			_radii[i] = Mathf.Lerp(_baseRadius, _tipRadius, Mathf.Pow(s, 0.8f));
		}
		ToWorld();
		Rebuild(1f);
	}

	// Tube along _spine (world) with parallel-transported frames, written in local space.
	private void Rebuild(float radiusScale)
	{
		if (_mesh == null)
			return;
		var tr = transform;
		int ring = Sides + 1;
		Vector3 normal = Vector3.Cross(Vector3.up, _dir);
		if (normal.sqrMagnitude < 1e-4f)
			normal = Vector3.right;
		for (int i = 0; i < Rings; i++)
		{
			var prev = _spine[Mathf.Max(0, i - 1)];
			var next = _spine[Mathf.Min(Rings - 1, i + 1)];
			var tangent = next - prev;
			tangent = tangent.sqrMagnitude > 1e-6f ? tangent.normalized : Vector3.up;
			normal -= tangent * Vector3.Dot(normal, tangent);
			normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.Cross(tangent, Vector3.forward).normalized;
			var binormal = Vector3.Cross(tangent, normal);
			float r = _radii[i] * radiusScale;
			for (int j = 0; j <= Sides; j++)
			{
				float a = j * Mathf.PI * 2f / Sides;
				var n = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
				_vertices[i * ring + j] = tr.InverseTransformPoint(_spine[i] + n * r);
				_normals[i * ring + j] = tr.InverseTransformDirection(n);
			}
		}
		var end = _spine[Rings - 1];
		var endDir = (end - _spine[Rings - 2]).normalized;
		_vertices[^1] = tr.InverseTransformPoint(end + endDir * _radii[Rings - 1] * radiusScale);
		_normals[^1] = tr.InverseTransformDirection(endDir);
		_mesh.vertices = _vertices;
		_mesh.normals = _normals;
		_mesh.RecalculateBounds();
	}

	private void SetColor(Renderer renderer, Color color)
	{
		if (renderer == null)
			return;
		_block ??= new MaterialPropertyBlock();
		renderer.GetPropertyBlock(_block);
		_block.SetColor(BaseColorId, color);
		renderer.SetPropertyBlock(_block);
	}

#if UNITY_EDITOR
	private void OnDrawGizmosSelected()
	{
		Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.6f);
		var b = transform.position - Vector3.up * _baseHeight;
		Gizmos.DrawWireSphere(b, _reach);
	}
#endif
}
