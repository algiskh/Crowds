using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Allied soldier NPC: view + stats (prefab built by Tools ▸ Crowds ▸ Content ▸ Build Ally Soldier). Behaviour lives in
/// ECS.AllySystem. The body is a <see cref="PlayerAnimator"/> (strafe blend trees, gun in the hand, reload, hit) with
/// its own controller, plus what the player doesn't have: the lowered-gun mode, idle variants and two deaths.
/// See Docs/AllySoldierFeature.md.
/// </summary>
public sealed class AllySoldier : MonoBehaviour
{
	public const string LowReadyParam = "LowReady";
	public const string IdleVariantParam = "IdleVariant";
	public const string DeathVariantParam = "DeathVariant";
	public const int DeathVariants = 2;

	private static readonly int LowReady = Animator.StringToHash(LowReadyParam);
	private static readonly int IdleVariant = Animator.StringToHash(IdleVariantParam);
	private static readonly int DeathVariant = Animator.StringToHash(DeathVariantParam);

	[BoxGroup("Parts"), Required]
	[SerializeField] private PlayerAnimator _body;
	[BoxGroup("Parts"), Required, Tooltip("Disabled in the prefab; AllySystem enables it once the navmesh is baked.")]
	[SerializeField] private NavMeshAgent _agent;

	[BoxGroup("Parts"), Tooltip("Arrow + health bar over the head.")]
	[SerializeField] private AllyIndicator _indicator;

	[BoxGroup("Stats"), Required, Tooltip("Magazine size and reload time come from here; the reserve is infinite.")]
	[SerializeField] private GunConfig _gun;
	[BoxGroup("Stats"), MinValue(1)]
	[SerializeField] private float _maxHealth = 300f;
	[BoxGroup("Stats"), MinValue(0), Tooltip("Seconds without damage after a hit (like the player's): a crowd doesn't kill at once.")]
	[SerializeField] private float _hitInvulnerability = 0.4f;
	[BoxGroup("Stats"), MinValue(0.5f), Tooltip("Catch-up speed limit, m/s (the player runs 5.5).")]
	[SerializeField] private float _maxSpeed = 6.6f;

	[BoxGroup("Combat"), MinValue(1), Tooltip("A mob this close to the soldier or the player = combat: gun up, strafing.")]
	[SerializeField] private float _alertRange = 15f;
	[BoxGroup("Combat"), MinValue(1)]
	[SerializeField] private float _fireRange = 13f;
	[BoxGroup("Combat"), MinValue(0.1f), Tooltip("Seconds without mobs around before the gun is lowered.")]
	[SerializeField] private float _calmDelay = 2f;

	[BoxGroup("Animation"), Range(0, 1), Tooltip("Calm standing pose: 0 = Rifle Idle, 1 = Rifle Idle 2 (looks around).")]
	[SerializeField] private int _idleVariant;
	[BoxGroup("Animation"), MinValue(0.1f), Tooltip("Upper-body layer fade, weight per second.")]
	[SerializeField] private float _layerFade = 5f;

	[BoxGroup("Voice"), Tooltip("Called out at the start of every reload; each soldier of a squad has his own. Empty = silent.")]
	[SerializeField] private AudioClip _reloadVoice;
	[BoxGroup("Voice"), Range(0f, 1f)]
	[SerializeField] private float _voiceVolume = 1f;

	private const float VoiceDistance = 16f; // the listener hangs ~15 m over the field

	private AudioSource _voice;
	private Animator _animator;
	private int _upperLayer = -1;
	private float _upperWeight;

	public PlayerAnimator Body => _body;
	public NavMeshAgent Agent => _agent;
	public AllyIndicator Indicator => _indicator;
	public GunConfig Gun => _gun;
	public float MaxHealth => _maxHealth;
	public float HitInvulnerability => _hitInvulnerability;
	public float MaxSpeed => _maxSpeed;
	public float AlertRange => _alertRange;
	public float FireRange => _fireRange;
	public float CalmDelay => _calmDelay;

	/// <summary>Called once by AllySystem: gun in the hand, calm idle.</summary>
	public void Setup()
	{
		_animator = _body.Animator;
		_upperLayer = _animator.GetLayerIndex(PlayerAnimator.UpperBodyLayer);
		_body.SetWeapon(_gun);
		_animator.SetBool(LowReady, true);
		_animator.SetFloat(IdleVariant, _idleVariant);
		if (_upperLayer >= 0)
			_animator.SetLayerWeight(_upperLayer, 0f);
	}

	/// <summary>
	/// Per-frame pose. Calm (<paramref name="combat"/> false): standing = full-body idle; moving = running legs with the
	/// idle's lowered gun on the upper-body layer. Combat: the player's aim/strafe set.
	/// </summary>
	public void SetPose(Vector3 velocity, bool combat, bool reloading)
	{
		velocity.y = 0f;
		float speed = velocity.magnitude;
		bool moving = speed > 0.4f;
		Vector3 local = moving ? transform.InverseTransformDirection(velocity / speed) : Vector3.zero;
		_body.SetLocomotion(new Vector2(local.x, local.z), moving ? speed : 0f);
		_body.SetReloading(reloading, _gun.ReloadTime);
		_animator.SetBool(LowReady, !combat);

		_upperWeight = Mathf.MoveTowards(_upperWeight, combat || moving || reloading ? 1f : 0f, _layerFade * Time.deltaTime);
		if (_upperLayer >= 0)
			_animator.SetLayerWeight(_upperLayer, _upperWeight);
	}

	public void PlayReloadVoice()
	{
		if (_reloadVoice == null)
			return;
		if (_voice == null)
		{
			_voice = gameObject.AddComponent<AudioSource>();
			_voice.playOnAwake = false;
			_voice.spatialBlend = 0.5f;
			_voice.minDistance = VoiceDistance;
			_voice.priority = 32; // over the shots
		}
		_voice.clip = _reloadVoice;
		_voice.volume = _voiceVolume;
		_voice.Play();
	}

	/// <summary>Calm standing pose: 0 = Rifle Idle … 1 = Rifle Idle 2 (looks around).</summary>
	public void SetIdleVariant(float value) => _animator.SetFloat(IdleVariant, value);

	public void Die(int variant)
	{
		if (_voice != null)
			_voice.Stop();
		_animator.SetInteger(DeathVariant, variant);
		_body.SetDead(true);
	}
}
