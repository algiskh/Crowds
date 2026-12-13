using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A destructible environment prop (crate, barrel, wall). Its footprint carves the baked NavMesh via a
/// carving <see cref="NavMeshObstacle"/> so mobs path around it (no bake/rebuild — see Docs/BreakableFeature.md).
/// Health, damage-source gating, destruction VFX and loot live in <see cref="BreakableConfig"/>; this
/// MonoBehaviour just holds the scene references and applies the visual/navmesh outcome on destruction.
/// The ECS side (BreakableComponent/HealthComponent/ColliderComponent) is created in EntryPoint and driven
/// by BreakableSystem.
/// </summary>
public class Breakable : MonoBehaviour
{
	[SerializeField, Required] private BreakableConfig _config;
	[Tooltip("Solid collider used for bullet/explosion/melee hit detection. Should be on the breakable layer.")]
	[SerializeField] private Collider _collider;
	[Tooltip("Carving obstacle that punches the mob's NavMesh. Carving should be enabled.")]
	[SerializeField] private NavMeshObstacle _obstacle;
	[SerializeField, BoxGroup("Visuals")] private GameObject _intactVisual;
	[SerializeField, BoxGroup("Visuals")] private GameObject _debrisVisual;
	[Tooltip("Points on the mesh where destruction effects spawn (referenced by index from the config).")]
	[SerializeField] private Transform[] _effectPoints;

	[Tooltip("Cargo in a vehicle's bed: out of reach itself, so shots and strikes go for its nearest side and the loot lands on the " +
	         "floor beside the vehicle, on the player's side.")]
	[SerializeField] private bool _onVehicle;

	[Tooltip("Use this instance's loot instead of the config's (e.g. a crate that always holds a specific bonus).")]
	[SerializeField, BoxGroup("Loot override")] private bool _overrideLoot;
	[SerializeField, BoxGroup("Loot override"), ShowIf(nameof(_overrideLoot))] private PossibleLoot[] _lootTable;
	[SerializeField, BoxGroup("Loot override"), ShowIf(nameof(_overrideLoot)), MinValue(0)] private int _lootCount = 1;

	// Hit wobble (driven by BreakableSystem): squash/stretch + a tilt away from the hit, damped.
	private const float HitSquash = 0.06f;
	private const float HitTiltDegrees = 5f;
	private Vector3 _baseScale;
	private Quaternion _baseRotation;
	private bool _poseCached;

	public BreakableConfig Config => _config;
	public Collider Collider => _collider;
	public bool OnVehicle => _onVehicle;

	/// <summary>True when this instance replaces the config's drop table (<see cref="LootTable"/>/<see cref="LootCount"/>).</summary>
	public bool OverridesLoot => _overrideLoot;
	public PossibleLoot[] LootTable => _lootTable;
	public int LootCount => _lootCount;

	/// <summary>Destroyed (debris shown or vanished); cleared by <see cref="ResetForSpawn"/>.</summary>
	public bool IsBroken { get; private set; }
	/// <summary>Runtime instance from the breakable pool (false = placed in the level, BreakableSpawnSystem.RegisterBreakable).</summary>
	public bool Pooled { get; set; }

	private void Awake()
	{
		if (_collider == null)
			_collider = GetComponent<Collider>();
		if (_obstacle == null)
			_obstacle = GetComponent<NavMeshObstacle>();
		// Carving is what makes the object affect the NavMesh without a rebuild.
		if (_obstacle != null)
			_obstacle.carving = true;
		if (_debrisVisual != null)
			_debrisVisual.SetActive(false);
	}

	/// <summary>
	/// Restores the intact state for a fresh spawn or a reuse from the pool: intact visual on, debris off,
	/// collider + carving obstacle on, object active. (Health is reset on the ECS side by BreakableSpawnSystem.)
	/// </summary>
	public void ResetForSpawn()
	{
		IsBroken = false;
		ResetHitPose();
		if (_intactVisual != null)
			_intactVisual.SetActive(true);
		if (_debrisVisual != null)
			_debrisVisual.SetActive(false);
		if (_collider != null)
			_collider.enabled = true;
		if (_obstacle != null)
		{
			_obstacle.enabled = true;
			_obstacle.carving = true;
		}
		gameObject.SetActive(true);
	}

	/// <summary>World position of the effect point at <paramref name="index"/>; falls back to the object center.</summary>
	public Vector3 GetEffectPoint(int index)
	{
		if (_effectPoints != null && index >= 0 && index < _effectPoints.Length && _effectPoints[index] != null)
			return _effectPoints[index].position;
		return transform.position;
	}

	/// <summary>Debris outcome: swap to the debris visual, stop taking hits, optionally keep carving the NavMesh.</summary>
	public void ShowDebris(bool keepObstacle)
	{
		IsBroken = true;
		ResetHitPose();
		if (_intactVisual != null)
			_intactVisual.SetActive(false);
		if (_debrisVisual != null)
			_debrisVisual.SetActive(true);
		if (_collider != null)
			_collider.enabled = false;
		if (_obstacle != null)
			_obstacle.enabled = keepObstacle;
	}

	/// <summary>Vanish outcome: remove the obstacle (frees the NavMesh) and deactivate the whole object.</summary>
	public void Vanish()
	{
		IsBroken = true;
		ResetHitPose();
		if (_obstacle != null)
			_obstacle.enabled = false;
		if (_collider != null)
			_collider.enabled = false;
		gameObject.SetActive(false);
	}

	/// <summary>
	/// Hit reaction pose at <paramref name="t"/> (0 = the hit, 1 = settled) on the intact visual: an instant punch that
	/// rings down (squash/stretch + a tilt away along <paramref name="worldDirection"/>; zero = squash only).
	/// </summary>
	public void ApplyHitPose(float t, Vector3 worldDirection)
	{
		if (_intactVisual == null)
			return;
		var tr = _intactVisual.transform;
		if (!_poseCached)
		{
			_baseScale = tr.localScale;
			_baseRotation = tr.localRotation;
			_poseCached = true;
		}
		float k = (1f - t) * (1f - t) * Mathf.Cos(t * Mathf.PI * 3f);
		tr.localScale = Vector3.Scale(_baseScale, new Vector3(1f + HitSquash * k, 1f - HitSquash * k, 1f + HitSquash * k));
		worldDirection.y = 0f;
		if (worldDirection.sqrMagnitude > 1e-4f)
		{
			// Tilt in world space (away from the shooter), expressed in the parent's frame.
			var tilt = Quaternion.AngleAxis(HitTiltDegrees * k, Vector3.Cross(Vector3.up, worldDirection.normalized));
			var parent = tr.parent != null ? tr.parent.rotation : Quaternion.identity;
			tr.localRotation = Quaternion.Inverse(parent) * tilt * parent * _baseRotation;
		}
		else
		{
			tr.localRotation = _baseRotation;
		}
	}

	/// <summary>Back to the rest pose (end of the wobble, destruction, pool reuse).</summary>
	public void ResetHitPose()
	{
		if (!_poseCached || _intactVisual == null)
			return;
		_intactVisual.transform.localScale = _baseScale;
		_intactVisual.transform.localRotation = _baseRotation;
	}
}
