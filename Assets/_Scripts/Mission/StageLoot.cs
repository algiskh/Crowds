using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Loot that appears on the level when a difficulty stage starts (MissionSystem): each entry is spawned once,
/// spread around this transform, through the regular loot pipeline (RequestLootSpawn, Source = MapLoot → no
/// despawn timer). Use it for "supplies after the wave" or a weapon that "appears" later. Entry Chance is ignored.
/// See Docs/KeyLevelFeature.md.
/// </summary>
public sealed class StageLoot : MonoBehaviour
{
	[SerializeField] private DifficultyLevel _onStage = DifficultyLevel.level2;
	[SerializeField, MinValue(0f), Tooltip("Entries are placed on a circle of this radius around the point.")]
	private float _spread = 1.5f;
	[SerializeField] private PossibleLoot[] _loot = System.Array.Empty<PossibleLoot>();

	[SerializeField, Tooltip("A weapon that waits for the player through several stages: a respawn at a checkpoint of a later stage up to this " +
	                         "one puts it back, unless the player already holds it. Not after On Stage = never.")]
	private DifficultyLevel _waitsUntil = DifficultyLevel.tutorial;

	public DifficultyLevel OnStage => _onStage;

	/// <summary>The level was reloaded at a stage after the one this appears on, and the player hasn't got the weapon yet.</summary>
	public bool IsMissingAfter(CheckpointSnapshot restored, DifficultyLevel stage)
	{
		if (restored == null || stage <= _onStage || stage > _waitsUntil)
			return false;
		foreach (var entry in _loot)
			if (entry != null && entry.LootType == LootType.Weapon && restored.Gun != null && restored.Gun.Id == entry.Id)
				return false;
		return true;
	}

	public float Spread => _spread;
	public PossibleLoot[] Loot => _loot;

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.9f);
		Gizmos.DrawWireSphere(transform.position, Mathf.Max(0.3f, _spread));
	}
#endif
}
