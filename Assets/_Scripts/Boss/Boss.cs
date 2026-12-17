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

	[SerializeField, BoxGroup("Rage"), Range(0f, 1f), Tooltip("Share of health left at which the second phase starts (0 = never).")]
	private float _rageHealth = 0.5f;
	[SerializeField, BoxGroup("Rage"), Min(1f), Tooltip("How much more often the tentacles strike in the second phase (full attack cycle; the dodge window stays).")]
	private float _rageAttackRate = 1.33f;
	[SerializeField, BoxGroup("Rage"), Tooltip("Blob spawned in the second phase. Null = none.")]
	private MoldBlobConfig _brood;
	[SerializeField, BoxGroup("Rage"), Min(0), Tooltip("Blobs thrown out at once when the second phase starts.")]
	private int _broodBurst = 2;
	[SerializeField, BoxGroup("Rage"), Min(0.5f), Tooltip("Pause between blobs after that (s).")]
	private float _broodInterval = 8f;
	[SerializeField, BoxGroup("Rage"), Min(1), Tooltip("No new blob while this many (with the split pieces) are alive.")]
	private int _broodMaxAlive = 4;
	[SerializeField, BoxGroup("Rage"), Min(0f), Tooltip("Distance from the boss's centre where the blobs come out (m, outside its footprint).")]
	private float _broodRadius = 2.6f;
	[SerializeField, BoxGroup("Rage"), Tooltip("Blobs come out only after a charge that hit no obstacle (BossCharge), BroodBurst at a time, not by the timer.")]
	private bool _broodAfterCharge;

	public string DisplayName => _displayName;
	public string ZoneId => _zoneId;
	public float EngageRadius => _engageRadius;
	public BossTentacle[] Tentacles => _tentacles;
	public float RageHealth => _rageHealth;
	public float RageAttackRate => Mathf.Max(1f, _rageAttackRate);
	public MoldBlobConfig Brood => _brood;
	public int BroodBurst => _broodBurst;
	public float BroodInterval => _broodInterval;
	public int BroodMaxAlive => _broodMaxAlive;
	public float BroodRadius => _broodRadius;
	public bool BroodAfterCharge => _broodAfterCharge;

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
