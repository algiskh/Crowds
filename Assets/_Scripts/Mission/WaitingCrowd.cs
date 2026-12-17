using UnityEngine;

/// <summary>
/// Zombies already on the level when a stage starts, with their backs to the player: they stand around or beat at a door until
/// the stage's dialogue is over, then attack. Every child is a place (its forward = where the zombie looks), named after the
/// mob's id; the first <see cref="Beating"/> children beat at what is in front of them. WaitingCrowdSystem. One per level.
/// See Docs/DinerLevelFeature.md.
/// </summary>
public sealed class WaitingCrowd : MonoBehaviour
{
	[SerializeField] private DifficultyLevel _onStage = DifficultyLevel.tutorial;
	[SerializeField, Min(0)] private int _beating;
	[SerializeField, Min(0f), Tooltip("They turn around anyway when the player is this close, m.")]
	private float _noticeDistance = 5f;
	[SerializeField, Tooltip("Effect of a blow (EffectsHolder id): splinters and the sound of it.")]
	private string _blowEffectId = "box_hit";

	public int Beating => _beating;
	public float NoticeDistance => _noticeDistance;
	public string BlowEffectId => _blowEffectId;

	/// <summary>Set by MissionSystem when the stage comes, cleared by WaitingCrowdSystem.</summary>
	public bool Wanted { get; set; }

	public void ApplyStage(DifficultyLevel stage) => Wanted = stage == _onStage;

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(0.6f, 0.9f, 0.3f, 0.9f);
		foreach (Transform place in transform)
		{
			Gizmos.DrawWireSphere(place.position, 0.35f);
			Gizmos.DrawRay(place.position, place.forward);
		}
	}
#endif
}
