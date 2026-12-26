using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// The scene objects of the level "Пит-стоп": the motorhome that runs over the spikes and leaves at the end, the gate the
/// opening shows, Jody at the wheel. Placed by Tools ▸ Crowds ▸ Levels ▸ Build Liquidators
/// Level on the level root, played by ECS.WheelStorySystem. See Docs/LiquidatorLevelFeature.md.
/// </summary>
public sealed class WheelStory : MonoBehaviour
{
	[BoxGroup("Motorhome"), Required, Tooltip("Only a picture: what stops the player and the bullets is a fixed box at its place.")]
	[SerializeField] private Transform _van;
	[BoxGroup("Motorhome"), Required] [SerializeField] private Transform _vanBody;
	[BoxGroup("Motorhome")] [SerializeField] private Transform[] _axles = System.Array.Empty<Transform>();
	[BoxGroup("Motorhome")] [SerializeField] private float _wheelRadius = 0.4f;
	[BoxGroup("Motorhome")] [SerializeField] private GameObject _headlights;
	[BoxGroup("Motorhome"), Tooltip("Metres behind its place where it comes into the scene.")]
	[SerializeField] private float _driveIn = 34f;
	[BoxGroup("Motorhome"), Tooltip("Metres before its place where the tyre bursts.")]
	[SerializeField] private float _burstAt = 7.7f;
	[BoxGroup("Motorhome")] [SerializeField] private float _speed = 10f;
	[BoxGroup("Motorhome"), Tooltip("Angles of the body on the flat tyre.")]
	[SerializeField] private Vector3 _flatPose = new(-1.6f, 0f, -2.4f);
	[BoxGroup("Motorhome"), Tooltip("The wheel brought by the player, beside the motorhome while it is being put on.")]
	[SerializeField] private GameObject _spare;
	[BoxGroup("Wheel change"), Tooltip("The burst wheel on the rear axle: hidden while the motorhome is on the jack.")]
	[SerializeField] private GameObject _nearWheel;
	[BoxGroup("Wheel change"), Tooltip("The jack, the stand and the bare hub.")]
	[SerializeField] private GameObject _jack;
	[BoxGroup("Wheel change"), Tooltip("The same wheel taken off, lies beside the motorhome.")]
	[SerializeField] private GameObject _burstWheel;
	[BoxGroup("Wheel change"), Tooltip("Angles of the body on the jack.")]
	[SerializeField] private Vector3 _jackPose = new(0.9f, 0f, 2f);
	[BoxGroup("Wheel change"), Tooltip("How much higher the body stands on the jack, m.")]
	[SerializeField] private float _jackLift = 0.07f;

	[BoxGroup("Jody"), Required] [SerializeField] private Animator _jody;
	[BoxGroup("Jody")] [SerializeField] private Transform _standPlace, _workPlace;
	[BoxGroup("Jody"), Tooltip("The lug wrench, moved by the clip of her work. Shown only while she kneels at the wheel.")] [SerializeField] private GameObject _wrench;

	[BoxGroup("Gate"), Tooltip("What the camera looks at.")] [SerializeField] private Transform _focus;

	[BoxGroup("Gate"), Tooltip("Stands behind the gate looking at the motorhome, then runs off. Only in the opening; hidden in the prefab.")]
	[SerializeField] private Liquidator _lookout;
	[BoxGroup("Gate")] [SerializeField] private GunConfig _lookoutGun;
	[BoxGroup("Gate"), Tooltip("Where he runs, in a straight line. He is gone as soon as he is out of the picture.")]
	[SerializeField] private Transform _lookoutGoal;

	[BoxGroup("Sound")] [SerializeField] private AudioSource _engine, _noise;
	[BoxGroup("Sound"), Tooltip("Loop at the wheel while Jody works, silent without a clip.")] [SerializeField] private AudioSource _nuts;
	[BoxGroup("Sound")] [SerializeField] private AudioClip _burstClip;

	[BoxGroup("Lines")] [SerializeField] private DialogueConfig _flatLines, _gateLines, _planLines;

	[BoxGroup("Stages"), Tooltip("From here on the motorhome is on the jack without the wheel, all at once: the player must be out of sight.")]
	[SerializeField] private DifficultyLevel _jackStage = DifficultyLevel.level2;
	[BoxGroup("Stages"), Tooltip("The new wheel is there, Jody puts it on.")]
	[SerializeField] private DifficultyLevel _repairStage = DifficultyLevel.level7;
	[BoxGroup("Stages"), Tooltip("The wheel is on.")]
	[SerializeField] private DifficultyLevel _readyStage = DifficultyLevel.level9;
	[BoxGroup("Stages"), Tooltip("They drive off.")]
	[SerializeField] private DifficultyLevel _leaveStage = DifficultyLevel.level10;

	public Transform Van => _van;
	public Transform VanBody => _vanBody;
	public Transform[] Axles => _axles;
	public float WheelRadius => _wheelRadius;
	public GameObject Headlights => _headlights;
	public float DriveIn => _driveIn;
	public float BurstAt => _burstAt;
	public float Speed => _speed;
	public Vector3 FlatPose => _flatPose;
	public GameObject Spare => _spare;
	public GameObject NearWheel => _nearWheel;
	public GameObject Jack => _jack;
	public GameObject BurstWheel => _burstWheel;
	public Vector3 JackPose => _jackPose;
	public float JackLift => _jackLift;
	public Animator Jody => _jody;
	public Transform StandPlace => _standPlace;
	public Transform WorkPlace => _workPlace;
	public GameObject Wrench => _wrench;
	public Transform Focus => _focus;
	public Liquidator Lookout => _lookout;
	public GunConfig LookoutGun => _lookoutGun;
	public Transform LookoutGoal => _lookoutGoal;
	public AudioSource Engine => _engine;
	public AudioSource Noise => _noise;
	public AudioSource Nuts => _nuts;
	public AudioClip BurstClip => _burstClip;
	public DialogueConfig FlatLines => _flatLines;
	public DialogueConfig GateLines => _gateLines;
	public DialogueConfig PlanLines => _planLines;
	public DifficultyLevel JackStage => _jackStage;
	public DifficultyLevel RepairStage => _repairStage;
	public DifficultyLevel ReadyStage => _readyStage;
	public DifficultyLevel LeaveStage => _leaveStage;
}
