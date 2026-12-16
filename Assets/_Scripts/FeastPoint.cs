using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A zombie eating a body that lies on the level (the body is a plain mesh child). It is there from <see cref="_appearStage"/>
/// on, notices the player during the lines of <see cref="_wakeStage"/>, gets up and attacks; a hit or the player right next to it
/// wakes it before that. An ordinary mob: counts for MobsCleared. Moved by ECS.FeastSystem. Docs/TutorialLevelFeature.md ▸ Tunnel.
/// </summary>
public sealed class FeastPoint : MonoBehaviour
{
	[SerializeField, Required, Tooltip("Needs the eat and idle clips (Slow).")] private MobConfig _mob;
	[SerializeField, Required, Tooltip("Where it kneels, facing +Z of this object.")] private Transform _eater;
	[SerializeField, Required, Tooltip("What it eats: blood splashes here.")] private Transform _wound;
	[SerializeField] private DifficultyLevel _appearStage = DifficultyLevel.level2;
	[SerializeField] private DifficultyLevel _wakeStage = DifficultyLevel.level3;
	[SerializeField, MinValue(0), Tooltip("It gets up on this line of the stage's dialogue (from 0).")] private int _wakeLine = 1;
	[SerializeField, MinValue(0f), Tooltip("Without a dialogue: seconds from the start of the stage.")] private float _wakeDelay = 1.5f;
	[SerializeField, MinValue(0.1f), Tooltip("Seconds from its knees to the attack.")] private float _riseTime = 1.1f;
	[SerializeField, MinValue(0f), Tooltip("The player this close wakes it.")] private float _noticeDistance = 2.5f;

	private bool _used;

	public MobConfig Mob => _mob;
	public Transform Eater => _eater;
	public Transform Wound => _wound;
	public int WakeLine => _wakeLine;
	public float WakeDelay => _wakeDelay;
	public float RiseTime => _riseTime;
	public float NoticeDistance => _noticeDistance;

	/// <summary>The mob has to be created (FeastSystem clears it).</summary>
	public bool Wanted { get; set; }
	/// <summary>Still eating, has noticed nobody.</summary>
	public bool Eating { get; set; }
	public bool WakeStageOn { get; private set; }

	public void ApplyStage(DifficultyLevel stage)
	{
		WakeStageOn = stage >= _wakeStage;
		if (_used || stage < _appearStage || stage > _wakeStage)
			return;
		_used = Wanted = Eating = true;
	}

	/// <summary>The lines of this stage are about the meal, and it is over already.</summary>
	public bool Spoiled(DifficultyLevel stage) => stage == _wakeStage && _used && !Eating;

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		if (_eater == null)
			return;
		Gizmos.color = Color.red;
		Gizmos.DrawWireSphere(_eater.position, 0.4f);
		Gizmos.DrawRay(_eater.position, _eater.forward);
	}
#endif
}
