using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A companion to be covered (Jody on the Key level; prefab: Tools ▸ Crowds ▸ Content ▸ Build Jody Escort). She works at a
/// lock until <see cref="EnterStage"/>, walks into the room, says her piece and waits there; at <see cref="ExitStage"/> she
/// meets the player at the exit. Her death fails the level. Behaviour: ECS.EscortSystem. See Docs/KeyLevelFeature.md.
/// </summary>
public sealed class EscortNpc : MonoBehaviour
{
	public const string IdleState = "Idle", WorkState = "Work", WalkState = "Walk", DeathState = "Death";

	[SerializeField, BoxGroup("Parts"), Required] private Animator _animator;
	[SerializeField, BoxGroup("Parts"), Required, Tooltip("Disabled in the prefab; EscortSystem enables it on the baked navmesh.")]
	private NavMeshAgent _agent;
	[SerializeField, BoxGroup("Parts")] private AllyIndicator _indicator;

	[SerializeField, BoxGroup("Stats"), MinValue(1)] private float _maxHealth = 300f;
	[SerializeField, BoxGroup("Stats"), MinValue(0), Tooltip("Seconds without damage after a hit: a crowd doesn't kill at once.")]
	private float _hitInvulnerability = 0.5f;
	[SerializeField, BoxGroup("Stats"), MinValue(0.1f)] private float _walkSpeed = 1.8f;
	[SerializeField, BoxGroup("Stats"), MinValue(0.1f), Tooltip("Speed at which the feet of the walk clip don't slide.")]
	private float _walkClipSpeed = 1.5f;
	[SerializeField, BoxGroup("Stats"), Tooltip("Under the title of the fail window.")] private string _deathTitle = "ДЖОДИ ПОГИБЛА";

	[SerializeField, BoxGroup("Level"), Tooltip("Another system places and poses her (WheelStorySystem): she can be hurt from GuardStage until EnterStage " +
	         "and walks nowhere. No agent, no room, no briefing.")]
	private bool _placed;
	[SerializeField, BoxGroup("Level")] private DifficultyLevel _guardStage = DifficultyLevel.tutorial;
	[SerializeField, BoxGroup("Level")] private DifficultyLevel _enterStage = DifficultyLevel.level3;
	[SerializeField, BoxGroup("Level"), Tooltip("Where she waits, looking along +Z.")] private Transform _waitSpot;
	[SerializeField, BoxGroup("Level"), Tooltip("LevelZone of the room: she talks once the player is in it too.")] private string _roomZone;
	[SerializeField, BoxGroup("Level"), Tooltip("Said in the room; the stage goes on after it (EscortBriefedCondition).")] private DialogueConfig _briefing;
	[SerializeField, BoxGroup("Level")] private DifficultyLevel _exitStage = DifficultyLevel.level10;
	[SerializeField, BoxGroup("Level"), Tooltip("Where she meets the player at the end. Empty = stays in the room.")] private Transform _exitSpot;

	private string _state;

	public NavMeshAgent Agent => _agent;
	public AllyIndicator Indicator => _indicator;
	public float MaxHealth => _maxHealth;
	public float HitInvulnerability => _hitInvulnerability;
	public float WalkSpeed => _walkSpeed;
	public string DeathTitle => _deathTitle;
	public bool Placed => _placed;
	public DifficultyLevel GuardStage => _guardStage;
	public DifficultyLevel EnterStage => _enterStage;
	public Transform WaitSpot => _waitSpot;
	public string RoomZone => _roomZone;
	public DialogueConfig Briefing => _briefing;
	public DifficultyLevel ExitStage => _exitStage;
	public Transform ExitSpot => _exitSpot;

	/// <summary>Cross-fades to an animator state; the one already playing goes on.</summary>
	public void Play(string state, float fade = 0.25f)
	{
		if (state == _state)
			return;
		_state = state;
		_animator.CrossFadeInFixedTime(state, fade);
	}

	public void SetPaused(bool paused) => _animator.speed = paused ? 0f : 1f;

	/// <summary>The walk keeps pace with the feet.</summary>
	public void SetWalkRate(float speed) => _animator.SetFloat("WalkRate", speed / _walkClipSpeed);
}
