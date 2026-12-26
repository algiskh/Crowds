using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Liquidator view (T-013 probe): a body driven like the allied soldier's (<see cref="PlayerAnimator"/>: gun in the hand,
/// reload, hit) with its own controller: walk / run in eight directions, a crouch behind cover, a grenade toss, six deaths.
/// The visor glows brighter on dark levels (<see cref="NightLighting.Active"/>).
/// Lives on a mob prefab next to <see cref="Mob"/> (collider + health bar), spawned from a <see cref="LiquidatorPost"/>.
/// Behaviour: ECS.LiquidatorSystem. Built by Tools ▸ Crowds ▸ Content ▸ Build Liquidator. See Docs/LiquidatorFeature.md.
/// </summary>
public sealed class Liquidator : MonoBehaviour
{
	public const string CrouchParam = "Crouch";
	public const string LowReadyParam = "LowReady";
	public const string DeathVariantParam = "DeathVariant";
	public const string SprintParam = "Sprint";

	// States Death_0 … Death_5 of the controller.
	private const int HeadshotFront = 0, FromBack = 1, FromFront = 2, FromRight = 3, HeadshotBack = 4, Crouched = 5;
	public const int DeathVariants = 6;

	private static readonly int Crouch = Animator.StringToHash(CrouchParam);
	private static readonly int LowReady = Animator.StringToHash(LowReadyParam);
	private static readonly int DeathVariant = Animator.StringToHash(DeathVariantParam);
	private static readonly int Sprint = Animator.StringToHash(SprintParam);

	private const float StandHeight = 2f, CrouchHeight = 1.15f;
	private const float DuckBend = 32f;
	private const float PeerLean = 16f, PeerYaw = 38f;
	private const float LaserWidth = 0.03f, LaserLockedWidth = 0.08f;

	[BoxGroup("Parts"), Required]
	[SerializeField] private PlayerAnimator _body;
	[BoxGroup("Parts"), Required, Tooltip("Disabled in the prefab; LiquidatorSystem enables it at the spawn point.")]
	[SerializeField] private NavMeshAgent _agent;
	[BoxGroup("Parts"), Required, Tooltip("The mob collider (bullets): shorter while crouched, so shots over a low cover miss.")]
	[SerializeField] private CapsuleCollider _collider;
	[BoxGroup("Parts"), Tooltip("Sniper only: the aiming laser, world space, two points.")]
	[SerializeField] private LineRenderer _laser;
	[BoxGroup("Visor"), Tooltip("The body mesh.")]
	[SerializeField] private Renderer _skin;
	[BoxGroup("Visor"), Tooltip("The same material with a brighter visor, for dark levels. Empty = no change.")]
	[SerializeField] private Material _nightMaterial;
	[BoxGroup("Visor"), Tooltip("Glow around the visor (the sniper: around the lens), dark levels only: a mesh on the head bone, Crowds/Visor Glow.")]
	[SerializeField] private Renderer _visorGlow;
	[BoxGroup("Animation"), MinValue(0.1f), Tooltip("Upper-body layer fade, weight per second.")]
	[SerializeField] private float _layerFade = 6f;

	private Animator _animator;
	private Material _dayMaterial;
	private Transform _spine, _neck;
	private float _duck; // 0..1, bent forward while crouched
	private int _upperLayer = -1;
	private float _upperWeight = 1f;
	private bool _hasCrouch, _hasLowReady, _hasSprint, _down, _sprinting;
	private float _peer, _peerYaw; // a scene: leans to the fence and turns the head

	public PlayerAnimator Body => _body;
	public NavMeshAgent Agent => _agent;

	/// <summary>Called once per spawn: gun in the hand, combat stance, standing.</summary>
	public void Setup(GunConfig gun)
	{
		_animator = _body.Animator;
		_upperLayer = _animator.GetLayerIndex(PlayerAnimator.UpperBodyLayer);
		_hasCrouch = HasParam(CrouchParam);
		_hasLowReady = HasParam(LowReadyParam);
		_hasSprint = HasParam(SprintParam);
		_body.SetDead(false);
		_body.SetWeapon(gun);
		if (_hasLowReady)
			_animator.SetBool(LowReady, false);
		if (_hasCrouch)
			_animator.SetBool(Crouch, false);
		SetSprint(false);
		_upperWeight = 1f;
		if (_upperLayer >= 0)
			_animator.SetLayerWeight(_upperLayer, 1f);
		SetColliderHeight(StandHeight);
		HideLaser();
		_down = false;
		_duck = 0f;
		_peer = 0f;
		_spine = _animator.GetBoneTransform(HumanBodyBones.Spine);
		_neck = _animator.GetBoneTransform(HumanBodyBones.Neck);
		LightVisor(NightLighting.Active);
		if (_collider != null)
			_collider.enabled = true;
	}

	private void LightVisor(bool on)
	{
		if (_skin != null && _nightMaterial != null)
		{
			if (_dayMaterial == null)
				_dayMaterial = _skin.sharedMaterial;
			_skin.sharedMaterial = on ? _nightMaterial : _dayMaterial;
		}
		if (_visorGlow != null)
			_visorGlow.enabled = on;
	}

	// After PlayerAnimator bent the spine. The crouch clip keeps the back straight and the head high: from above it reads as standing.
	private void LateUpdate()
	{
		if (_spine == null)
			return;
		if (_peer > 0f)
		{
			_spine.rotation = Quaternion.AngleAxis(PeerYaw * 0.35f * _peer * _peerYaw, Vector3.up) * Quaternion.AngleAxis(PeerLean * _peer, transform.right) * _spine.rotation;
			if (_neck != null)
				_neck.rotation = Quaternion.AngleAxis(PeerYaw * _peer * _peerYaw, Vector3.up) * _neck.rotation;
		}
		if (_duck <= 0f)
			return;
		_spine.rotation = Quaternion.AngleAxis(DuckBend * _duck, transform.right) * _spine.rotation;
		if (_neck != null)
			_neck.rotation = Quaternion.AngleAxis(-DuckBend * 0.6f * _duck, transform.right) * _neck.rotation;
	}

	/// <summary>
	/// Per-frame pose: strafe set while standing/moving; crouched behind cover = the kneeling clip with the upper-body
	/// layer faded out, unless reloading or throwing (the arms work over the kneeling legs).
	/// </summary>
	public void SetPose(Vector3 velocity, bool crouch, bool reloading, bool throwing, GunConfig gun)
	{
		velocity.y = 0f;
		float speed = velocity.magnitude;
		bool moving = speed > 0.4f;
		bool down = crouch; // on the spot or walking
		_duck = Mathf.MoveTowards(_duck, down ? 1f : 0f, _layerFade * Time.deltaTime);
		_down = down;
		Vector3 local = moving ? transform.InverseTransformDirection(velocity / speed) : Vector3.zero;
		// The blend tree is laid out in m/s (walk and run rings), a bigger body takes longer steps.
		float stride = moving ? speed / transform.lossyScale.y : 0f;
		_body.SetLocomotion(new Vector2(local.x, local.z) * stride, stride);
		_body.SetReloading(reloading, gun != null ? gun.ReloadTime : 2f);
		if (_hasCrouch)
			_animator.SetBool(Crouch, down);
		SetColliderHeight(down ? CrouchHeight : StandHeight);

		_upperWeight = Mathf.MoveTowards(_upperWeight, (down || _sprinting) && !reloading && !throwing ? 0f : 1f, _layerFade * Time.deltaTime);
		if (_upperLayer >= 0)
			_animator.SetLayerWeight(_upperLayer, _upperWeight);
	}

	/// <summary>In a scene: the gun lowered (LiquidatorSystem never asks for it).</summary>
	public void SetCalm(bool calm)
	{
		if (_hasLowReady)
			_animator.SetBool(LowReady, calm);
	}

	/// <summary>In a scene: runs for his life, arms and legs from one clip, the gun swings along. SetPose still gives the speed.</summary>
	public void SetSprint(bool sprint)
	{
		_sprinting = sprint && _hasSprint;
		if (_hasSprint)
			_animator.SetBool(Sprint, sprint);
	}

	/// <summary>In a scene: leans forward and looks for something far away. <paramref name="amount"/> 0..1, <paramref name="side"/> −1..1 = where the head is turned.</summary>
	public void Peer(float amount, float side)
	{
		_peer = amount;
		_peerYaw = side;
	}

	public void Throw() => _body.TriggerThrow();

	/// <summary>The aiming laser; thicker once the aim is locked and the shot is coming.</summary>
	public void ShowLaser(Vector3 from, Vector3 to, bool locked)
	{
		if (_laser == null)
			return;
		_laser.enabled = true;
		_laser.widthMultiplier = locked ? LaserLockedWidth : LaserWidth;
		_laser.SetPosition(0, from);
		_laser.SetPosition(1, to);
	}

	public void HideLaser()
	{
		if (_laser != null)
			_laser.enabled = false;
	}

	/// <summary>Falls away from <paramref name="shooter"/>: shot in the face, in the back, from the right, or while crouched.</summary>
	public void Die(Vector3 shooter)
	{
		Vector3 to = shooter - transform.position;
		to.y = 0f;
		float angle = Vector3.SignedAngle(transform.forward, to, Vector3.up);
		int variant = _down ? Crouched
			: Mathf.Abs(angle) > 120f ? (Random.value < 0.5f ? FromBack : HeadshotBack)
			: angle > 50f ? FromRight
			: Random.value < 0.5f ? FromFront : HeadshotFront;
		Die(variant);
	}

	private void Die(int variant)
	{
		HideLaser();
		_duck = 0f;
		LightVisor(false); // the visor goes out with him
		if (_hasCrouch)
			_animator.SetBool(Crouch, false);
		_animator.SetInteger(DeathVariant, variant);
		_body.SetDead(true);
		if (_collider != null)
			_collider.enabled = false;
		if (_agent != null)
			_agent.enabled = false;
	}

	public void SetPaused(bool paused)
	{
		_body.SetPaused(paused);
		if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			return;
		_agent.isStopped = paused;
		if (paused)
			_agent.velocity = Vector3.zero;
	}

	private void SetColliderHeight(float height)
	{
		if (_collider == null || Mathf.Approximately(_collider.height, height))
			return;
		_collider.height = height;
		_collider.center = new Vector3(0f, height * 0.5f, 0f);
	}

	private bool HasParam(string name)
	{
		foreach (var p in _animator.parameters)
			if (p.name == name)
				return true;
		return false;
	}
}
