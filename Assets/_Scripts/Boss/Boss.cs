using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Marks an object with health as a boss (now: the tick nest, a <see cref="Breakable"/>). While the player is on the
/// boss's platform (<see cref="ZoneId"/>, or within <see cref="EngageRadius"/> without one) the top boss bar shows
/// <see cref="DisplayName"/> and its health, and its attacks (<see cref="Tentacles"/>) are active.
/// The ECS side (BossComponent + one BossTentacleComponent per tentacle) is attached by
/// <c>BossSystem.Register</c> from <c>BreakableSpawnSystem.RegisterBreakable</c>. See Docs/BossFeature.md.
/// </summary>
public sealed class Boss : MonoBehaviour
{
	[SerializeField, BoxGroup("Boss"), Tooltip("Name on the top boss bar.")]
	private string _displayName = "Босс";

	[SerializeField, BoxGroup("Engage"), Tooltip("LevelZone id of the boss's platform. Empty = engage by radius.")]
	private string _zoneId;
	[SerializeField, BoxGroup("Engage"), Min(0f), Tooltip("Engage distance (XZ, m) when no zone is set or found.")]
	private float _engageRadius = 17f;

	[SerializeField, BoxGroup("Attacks")]
	private BossTentacle[] _tentacles;

	public string DisplayName => _displayName;
	public string ZoneId => _zoneId;
	public float EngageRadius => _engageRadius;
	public BossTentacle[] Tentacles => _tentacles;

#if UNITY_EDITOR
	private void OnDrawGizmosSelected()
	{
		if (!string.IsNullOrEmpty(_zoneId))
			return;
		Gizmos.color = new Color(1f, 0.3f, 0.4f, 0.6f);
		Gizmos.DrawWireSphere(transform.position, _engageRadius);
	}
#endif
}
