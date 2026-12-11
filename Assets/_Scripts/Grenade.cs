using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// View of a thrown grenade projectile. Moves along an arc driven by GrenadeProjectileSystem
/// and is pooled via GrenadePoolComponent. The prefab is assigned in MainHolder._grenadePrefab.
/// Enemy grenades (thrown by mobs) get a longer, wider, glowing red trail so the player sees them coming;
/// the player's own grenades keep the prefab's trail. Set per launch by <see cref="SetTeam"/>.
/// </summary>
public class Grenade : MonoBehaviour
{
	[BoxGroup("Enemy trail"), SerializeField, Tooltip("Additive material that takes the gradient colour (Tracer_Trail)")]
	private Material _enemyTrailMaterial;
	[BoxGroup("Enemy trail"), SerializeField, ColorUsage(false)]
	private Color _enemyHeadColor = new(1f, 0.25f, 0.12f, 1f);
	[BoxGroup("Enemy trail"), SerializeField, ColorUsage(false)]
	private Color _enemyTailColor = new(0.9f, 0f, 0f, 1f);
	[BoxGroup("Enemy trail"), SerializeField, Min(0.01f), Tooltip("Trail length in seconds (the prefab's own is 0.2)")]
	private float _enemyTrailTime = 0.5f;
	[BoxGroup("Enemy trail"), SerializeField, Min(0.1f), Tooltip("Trail width × the prefab's own")]
	private float _enemyWidthScale = 1.8f;

	private TrailRenderer _trail;
	private Material _defaultMaterial;
	private Gradient _defaultGradient;
	private Gradient _enemyGradient;
	private float _defaultTime;
	private bool _isEnemy;

	private void Awake()
	{
		_trail = GetComponent<TrailRenderer>();
		if (_trail == null)
			return;
		_defaultMaterial = _trail.sharedMaterial;
		_defaultGradient = _trail.colorGradient;
		_defaultTime = _trail.time;

		_enemyGradient = new Gradient();
		_enemyGradient.SetKeys(
			new[] { new GradientColorKey(_enemyHeadColor, 0f), new GradientColorKey(_enemyTailColor, 1f) },
			new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
	}

	/// <summary>Called on launch (after positioning): enemy → red trail, player → the prefab's trail.</summary>
	public void SetTeam(BulletTeam team)
	{
		if (_trail == null)
			return;

		bool enemy = team == BulletTeam.Enemy;
		if (enemy != _isEnemy)
		{
			_isEnemy = enemy;
			_trail.sharedMaterial = enemy && _enemyTrailMaterial != null ? _enemyTrailMaterial : _defaultMaterial;
			_trail.colorGradient = enemy ? _enemyGradient : _defaultGradient;
			_trail.time = enemy ? _enemyTrailTime : _defaultTime;
			_trail.widthMultiplier = enemy ? _enemyWidthScale : 1f;
		}
		_trail.Clear(); // a pooled grenade must not draw a line from where it last exploded
	}
}
