using Scene.UI;
using UnityEngine;
using UnityEngine.AI;

public class Mob: MonoBehaviour
{
	[SerializeField] private MeshHealthBar _valueBar;
	[SerializeField] private Collider _collider;
	[SerializeField] private SimpleAnimator _animator;
	// Optional held weapon (ranged mobs): muzzle = bullet spawn + muzzle-flash anchor. Null → config offsets.
	[SerializeField] private WeaponModel _weapon;
	public Vector2 Position => transform.position;
	public IValueBar ValueBar => _valueBar;
	public Collider Collider => _collider;
	public SimpleAnimator Animator => _animator;
	public WeaponModel Weapon => _weapon;

	/// <summary>
	/// Swaps the held weapon for <paramref name="prefab"/> (RangedMobConfig.WeaponOverride), keeping the current
	/// weapon's parent bone and local pose — weapons share the convention root = grip, barrel along +Z.
	/// Called once per new instance (the mob pool is per config id, so pooled instances keep their weapon).
	/// </summary>
	public void ReplaceWeapon(WeaponModel prefab)
	{
		if (prefab == null || _weapon == null)
			return;

		var old = _weapon.transform;
		var weapon = Instantiate(prefab, old.parent);
		weapon.transform.SetLocalPositionAndRotation(old.localPosition, old.localRotation);
		weapon.transform.localScale = old.localScale;
		Destroy(old.gameObject);
		_weapon = weapon;
	}


	private NavMeshAgent _agent;
	private bool _agentLooked;

	/// <summary>
	/// Puts the mob at <paramref name="position"/>. An active NavMeshAgent is warped: a plain transform write makes the
	/// agent slide there along the navmesh from where it stands, and stop at the first closed gate / wall on the way
	/// (fresh instances come out of Instantiate at the origin, so they got stuck at the first platform's gate).
	/// </summary>
	public void Teleport(Vector3 position)
	{
		if (!_agentLooked)
		{
			_agentLooked = true;
			_agent = GetComponent<NavMeshAgent>();
		}
		if (_agent != null && _agent.enabled && _agent.gameObject.activeInHierarchy && _agent.Warp(position))
			return;
		transform.position = position;
	}

	private void Awake()
	{
		if (_collider == null)
		{
			_collider = GetComponent<Collider>();
			if (_collider == null)
			{
				Debug.LogError("Collider is not assigned and not found on the Mob GameObject.");
			}
		}
	}

	public string Id { get; private set; }
	public void SetId(string id)
	{
		Id = id;
	}
}