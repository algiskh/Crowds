using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A mob boss's charge (view + tuning), driven by ECS.BossChargeSystem: the boss stops and turns to the player, a
/// ground strip shows where it will run (tracks the player, then locks = the dodge window), then it rushes along the
/// strip. Running into a car or a wall stuns it. Sits on the mob prefab next to <see cref="Boss"/>.
/// See Docs/BossFeature.md ▸ Charge.
/// </summary>
public sealed class BossCharge : MonoBehaviour
{
	[SerializeField, BoxGroup("Charge"), Tooltip("Starts when the player is this far away (min, max), m.")]
	private Vector2 _range = new(5f, 19f);
	[SerializeField, BoxGroup("Charge"), Min(1f), Tooltip("Length of the run (m). An obstacle up to 3 m past its end is still run into.")] private float _length = 21f;
	[SerializeField, BoxGroup("Charge"), Min(1f)] private float _speed = 15f;
	[SerializeField, BoxGroup("Charge"), Min(0.2f), Tooltip("Width of the hit strip (m).")] private float _width = 2.2f;
	[SerializeField, BoxGroup("Charge"), Min(0f)] private float _damage = 35f;
	[SerializeField, BoxGroup("Charge"), Min(0.1f), Tooltip("Telegraph before the run (s).")] private float _windup = 1.3f;
	[SerializeField, BoxGroup("Charge"), Min(0f), Tooltip("Last part of the windup with the direction locked (s): the dodge window.")]
	private float _commitTime = 0.55f;
	[SerializeField, BoxGroup("Charge"), Min(0f), Tooltip("Stands dazed after running into an obstacle (s).")]
	private float _stunTime = 2.6f;
	[SerializeField, BoxGroup("Charge"), Min(0f), Tooltip("Catches its breath after a run that hit nothing (s).")]
	private float _recoverTime = 0.8f;
	[SerializeField, BoxGroup("Charge"), Min(0f), Tooltip("Second phase (Boss.RageHealth): celebrates this long after such a run instead (s).")]
	private float _celebrateTime = 2.6f;
	[SerializeField, BoxGroup("Charge"), Min(0f), Tooltip("The blobs (Boss.BroodAfterCharge) come out this long after the celebration starts (s).")]
	private float _broodDelay = 0.7f;
	[SerializeField, BoxGroup("Charge"), Tooltip("Pause between charges (s), random in [x, y].")]
	private Vector2 _cooldown = new(5f, 7.5f);
	[SerializeField, BoxGroup("Charge"), Tooltip("Effect where it hits the player or an obstacle (EffectsHolder id).")]
	private string _impactEffectId = "FatmanMelee";

	[SerializeField, BoxGroup("Sound"), Tooltip("One of them at the start of the windup.")] private AudioClip[] _attackSounds;
	[SerializeField, BoxGroup("Sound"), Tooltip("One of them when it smashes a car.")] private AudioClip[] _vehicleHitSounds;

	[SerializeField, BoxGroup("Views"), Required, Tooltip("Ground strip: a unit mesh, x ±0.5, z 0..1.")]
	private Transform _telegraph;
	[SerializeField, BoxGroup("Views"), Required] private Renderer _telegraphRenderer;
	[SerializeField, BoxGroup("Views"), Required, Tooltip("Child of the telegraph; its z scale = the lock progress.")]
	private Transform _telegraphFill;
	[SerializeField, BoxGroup("Views"), Required] private Renderer _telegraphFillRenderer;
	[SerializeField, BoxGroup("Views")] private Color _trackColor = new(1f, 0.6f, 0.2f, 0.3f);
	[SerializeField, BoxGroup("Views")] private Color _lockColor = new(1f, 0.15f, 0.2f, 0.55f);
	[SerializeField, BoxGroup("Views")] private Color _fillColor = new(1f, 0.1f, 0.15f, 0.8f);

	private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
	private MaterialPropertyBlock _block;

	public float MinRange => _range.x;
	public float MaxRange => _range.y;
	public float Length => _length;
	public float Speed => _speed;
	public float Width => _width;
	public float Damage => _damage;
	public float Windup => _windup;
	public float CommitTime => Mathf.Min(_commitTime, _windup);
	public float StunTime => _stunTime;
	public float RecoverTime => _recoverTime;
	public float CelebrateTime => _celebrateTime;
	public float BroodDelay => Mathf.Min(_broodDelay, _celebrateTime);
	public string ImpactEffectId => _impactEffectId;
	public AudioClip[] AttackSounds => _attackSounds;
	public AudioClip[] VehicleHitSounds => _vehicleHitSounds;
	public float NextCooldown() => Random.Range(_cooldown.x, _cooldown.y);

	private UnityEngine.AI.NavMeshAgent _agent;

	private void OnEnable() // pool reuse
	{
		HideTelegraph();
		SetRunning(false);
	}

	/// <summary>
	/// The run moves the boss itself (BossChargeSystem.Advance keeps it on the navmesh), so its NavMeshAgent is off meanwhile:
	/// the agents push each other apart, and a player in the way (pressed against a car) would hold the boss on the spot.
	/// </summary>
	public void SetRunning(bool running)
	{
		if (_agent == null && !TryGetComponent(out _agent))
			return;
		if (_agent.enabled == !running)
			return;
		_agent.enabled = !running;
		if (!running && _agent.isOnNavMesh)
			_agent.Warp(transform.position);
	}

	/// <summary>Strip from the boss along <paramref name="direction"/>, <paramref name="length"/> m; <paramref name="fill"/> 0..1 = the lock progress.</summary>
	public void ShowTelegraph(Vector3 direction, float length, bool locked, float fill)
	{
		if (!_telegraph.gameObject.activeSelf)
			_telegraph.gameObject.SetActive(true);
		_telegraph.SetPositionAndRotation(transform.position + Vector3.up * 0.06f, Quaternion.LookRotation(direction));
		float scale = Mathf.Max(0.01f, transform.lossyScale.x); // the strip is in metres, the boss is scaled
		_telegraph.localScale = new Vector3(_width / scale, 1f, length / scale);
		var color = locked ? _lockColor : _trackColor;
		if (locked)
			color.a *= 0.75f + 0.25f * Mathf.Sin(Time.time * 28f);
		SetColor(_telegraphRenderer, color);

		bool showFill = locked && fill > 0.001f;
		if (_telegraphFill.gameObject.activeSelf != showFill)
			_telegraphFill.gameObject.SetActive(showFill);
		if (!showFill)
			return;
		_telegraphFill.localScale = new Vector3(1f, 1f, Mathf.Clamp01(fill));
		SetColor(_telegraphFillRenderer, _fillColor);
	}

	public void HideTelegraph()
	{
		if (_telegraph != null && _telegraph.gameObject.activeSelf)
			_telegraph.gameObject.SetActive(false);
	}

	private void SetColor(Renderer target, Color color)
	{
		_block ??= new MaterialPropertyBlock();
		_block.SetColor(BaseColorId, color);
		target.SetPropertyBlock(_block);
	}
}
