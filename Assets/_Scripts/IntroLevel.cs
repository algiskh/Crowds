using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// The story intro (the winter level): settings and scene references, on the level root. Without this component on the
/// level ECS.IntroSystem does nothing. The very first launch of the game goes here instead of the menu
/// (<see cref="Seen"/>, MainMenuController). See Docs/WinterLevelFeature.md.
/// </summary>
public sealed class IntroLevel : MonoBehaviour
{
	private const string SeenKey = "intro.v1.seen";

	[BoxGroup("Scene"), Required] [SerializeField] private AllySquad _squad;
	[BoxGroup("Scene"), Tooltip("The soldier who looks around (idle 2) after the dialogue.")]
	[SerializeField] private AllySoldier _lookout;
	[BoxGroup("Scene")] [SerializeField] private Blizzard _blizzard;
	[BoxGroup("Scene")] [SerializeField] private StormAudio _stormAudio;
	[BoxGroup("Scene"), Required, Tooltip("Handed to the player after the cutscene; its ammo reserve is infinite.")]
	[SerializeField] private GunConfig _gun;

	[BoxGroup("Camera"), MinValue(0.1f)] [SerializeField] private float _flyInTime = 6f;
	[BoxGroup("Camera"), MinValue(0f), Tooltip("The fly-in starts this much higher than the game camera, m.")]
	[SerializeField] private float _flyInHeight = 45f;
	[BoxGroup("Camera"), MinValue(0.1f), Tooltip("On the player's death the camera first comes closer, s.")]
	[SerializeField] private float _pushInTime = 2.4f;
	[BoxGroup("Camera"), Range(0f, 0.8f), Tooltip("...by this share of its distance.")]
	[SerializeField] private float _pushIn = 0.3f;
	[BoxGroup("Camera"), MinValue(0.1f)] [SerializeField] private float _flyOutTime = 8f;
	[BoxGroup("Camera"), MinValue(0f)] [SerializeField] private float _flyOutHeight = 60f;
	[BoxGroup("Camera"), MinValue(0f), Tooltip("Seconds on the fallen player before the camera leaves.")]
	[SerializeField] private float _flyOutDelay = 2.6f;

	[BoxGroup("Cutscene"), MinValue(0.1f)] [SerializeField] private float _walkSpeed = 1.6f;
	[BoxGroup("Cutscene"), MinValue(0f), Tooltip("The player's footprints before the start: he has come this far from below the screen, m.")]
	[SerializeField] private float _trailLength = 30f;
	[BoxGroup("Cutscene"), MinValue(0.5f), Tooltip("The cutscene starts this close to a soldier, m.")]
	[SerializeField] private float _talkRadius = 3f;
	[BoxGroup("Cutscene"), Tooltip("The talk with the soldiers.")]
	[SerializeField] private DialogueConfig _dialogue;
	[BoxGroup("Cutscene"), MinValue(0f), Tooltip("Pause before the dialogue: everybody turns to each other.")]
	[SerializeField] private float _dialogueDelay = 0.7f;
	[BoxGroup("Cutscene"), MinValue(0f), Tooltip("After the dialogue something roars in the storm; this much later the lookout turns round, s.")]
	[SerializeField] private float _roarLead = 1.3f;
	[BoxGroup("Cutscene"), MinValue(0f), Tooltip("The lookout looks around; then the fight starts.")]
	[SerializeField] private float _lookoutTime = 3f;

	[BoxGroup("Fight"), MinValue(1f), Tooltip("Seconds of the fight until the blizzard is at its worst.")]
	[SerializeField] private float _stormTime = 40f;
	[BoxGroup("Fight"), Tooltip("Seconds of the fight when a gust howls (one more when the camera leaves).")]
	[SerializeField] private float[] _gustTimes = { 8f, 20f };
	[BoxGroup("Fight"), MinValue(0f), Tooltip("From here on the player freezes: slower and slower.")]
	[SerializeField] private float _freezeStart = 22f;
	[BoxGroup("Fight"), MinValue(1f)] [SerializeField] private float _freezeTime = 16f;
	[BoxGroup("Fight"), Range(0.1f, 1f), Tooltip("Speed of a frozen player.")]
	[SerializeField] private float _frozenSpeed = 0.5f;
	[BoxGroup("Fight"), MinValue(0f), Tooltip("Once frozen, HP lost per second: nobody outlives the intro.")]
	[SerializeField] private float _frozenDamage = 8f;

	[BoxGroup("Fight"), MinValue(0.1f), Tooltip("After the player's death the soldiers still alive lose all their health in this time, one a bit later than the other, s. Shorter than the ending (fly-out delay + time).")]
	[SerializeField] private float _allyDeathTime = 3f;

	public AllySquad Squad => _squad;
	public AllySoldier Lookout => _lookout;
	public Blizzard Blizzard => _blizzard;
	public StormAudio StormAudio => _stormAudio;
	public GunConfig Gun => _gun;
	public float FlyInTime => _flyInTime;
	public float FlyInHeight => _flyInHeight;
	public float PushInTime => _pushInTime;
	public float PushIn => _pushIn;
	public float FlyOutTime => _flyOutTime;
	public float FlyOutHeight => _flyOutHeight;
	public float FlyOutDelay => _flyOutDelay;
	public float WalkSpeed => _walkSpeed;
	public float TrailLength => _trailLength;
	public float TalkRadius => _talkRadius;
	public DialogueConfig Dialogue => _dialogue;
	public float DialogueDelay => _dialogueDelay;
	public float RoarLead => _roarLead;
	public float LookoutTime => _lookoutTime;
	public float StormTime => _stormTime;
	public float[] GustTimes => _gustTimes;
	public float FreezeStart => _freezeStart;
	public float FreezeTime => _freezeTime;
	public float FrozenSpeed => _frozenSpeed;
	public float FrozenDamage => _frozenDamage;
	public float AllyDeathTime => _allyDeathTime;

	/// <summary>The intro has been started on this device: the game opens in the menu from now on.</summary>
	public static bool Seen
	{
		get => PlayerPrefs.GetInt(SeenKey, 0) != 0;
		set
		{
			PlayerPrefs.SetInt(SeenKey, value ? 1 : 0);
			PlayerPrefs.Save();
		}
	}
}
