using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A mob boss that loses pieces with its health (the blob of "Запертая дверь"): every <see cref="HealthStep"/> of health
/// lost throws out <see cref="Count"/> × <see cref="Mob"/>, and once below <see cref="FinaleHealth"/> all at once
/// <see cref="FinaleCount"/> × <see cref="Finale"/>, together with <see cref="PipeMob"/> out of every <see cref="BossPipe"/> of the
/// platform and supplies for the player (<see cref="FinaleLoot"/>); after that nothing more. Next to <see cref="Boss"/> on the mob's prefab;
/// runs in BossSpillSystem. See Docs/BossFeature.md.
/// </summary>
public sealed class BossSpill : MonoBehaviour
{
	[SerializeField, BoxGroup("Spill"), Required] private MobConfig _mob;
	[SerializeField, BoxGroup("Spill"), Range(0.02f, 1f), Tooltip("Share of the full health between two spills.")]
	private float _healthStep = 0.1f;
	[SerializeField, BoxGroup("Spill"), Min(1)] private int _count = 2;
	[SerializeField, BoxGroup("Spill"), Min(1), Tooltip("No more of them while this many are alive.")] private int _maxAlive = 10;

	[SerializeField, BoxGroup("Finale")] private MobConfig _finale;
	[SerializeField, BoxGroup("Finale"), Range(0f, 1f), Tooltip("Share of health below which the finale comes, once.")]
	private float _finaleHealth = 0.25f;
	[SerializeField, BoxGroup("Finale"), Min(1)] private int _finaleCount = 10;

	[SerializeField, BoxGroup("Finale"), Tooltip("Pours out of the BossPipes of the level at the same time.")] private MobConfig _pipeMob;
	[SerializeField, BoxGroup("Finale"), Min(0), Tooltip("Out of every pipe.")] private int _pipeCount = 2;
	[SerializeField, BoxGroup("Finale"), Min(0f), Tooltip("Between two of them out of the same pipe, s.")] private float _pipeInterval = 0.6f;
	[SerializeField, BoxGroup("Finale"), Tooltip("Thrown out around the boss. Entry Chance is ignored.")]
	private PossibleLoot[] _finaleLoot = System.Array.Empty<PossibleLoot>();
	[SerializeField, BoxGroup("Finale"), Min(0f), Tooltip("From the boss's centre, m.")] private float _lootDistance = 4.5f;

	[SerializeField, BoxGroup("Flight"), Min(0f), Tooltip("From the boss's centre, m: where they come out.")] private float _radius = 1.6f;
	[SerializeField, BoxGroup("Flight"), Min(0f), Tooltip("How far they fly from there, m.")] private float _distance = 1.8f;
	[SerializeField, BoxGroup("Flight"), Tooltip("Splash at every one of them (EffectsHolder id).")] private string _effectId = "blob_dead_mold";

	public MobConfig Mob => _mob;
	public float HealthStep => _healthStep;
	public int Count => _count;
	public int MaxAlive => _maxAlive;
	public MobConfig Finale => _finale;
	public float FinaleHealth => _finaleHealth;
	public int FinaleCount => _finaleCount;
	public MobConfig PipeMob => _pipeMob;
	public int PipeCount => _pipeCount;
	public float PipeInterval => _pipeInterval;
	public PossibleLoot[] FinaleLoot => _finaleLoot;
	public float LootDistance => _lootDistance;
	public float Radius => _radius;
	public float Distance => _distance;
	public string EffectId => _effectId;
}
