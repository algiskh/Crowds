using System;
using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A heavy thing the player carries by hand: the wheel of the level "Пит-стоп". From <see cref="AppearStage"/> on it lies at
/// <see cref="Place"/>, from <see cref="TakeStage"/> on it can be picked up (the first time adds <see cref="TakenKey"/> to the collected
/// keys), in <see cref="DeliverStage"/> it must be brought to <see cref="Goal"/>, which adds <see cref="DeliveredKey"/>. Zombies come out
/// once it is inside <see cref="AmbushArea"/> and that stage has come. Placed by LiquidatorLevelBuilder, driven by ECS.CarrySystem.
/// See Docs/LiquidatorLevelFeature.md.
/// </summary>
public sealed class CarryLoad : MonoBehaviour
{
	/// <summary>Mobs that come out once the load has been carried this far from where the danger began.</summary>
	[Serializable]
	public sealed class Ambush
	{
		public float Metres;
		public MobConfig Mob;
		public Transform[] Points;
	}

	[BoxGroup("Load"), Required, Tooltip("The model, pivot in its middle, the axis of the wheel along X. Hidden in the prefab.")]
	[SerializeField] private Transform _model;
	[BoxGroup("Load")] [SerializeField] private float _radius = 0.41f, _halfWidth = 0.26f;
	[BoxGroup("Load"), Tooltip("Shown while it waits on the ground (glow, arrow) / where to bring it while it is carried.")]
	[SerializeField] private GameObject _groundMark, _goalMark;
	[BoxGroup("Way"), Tooltip("Where it lies at first / after a checkpoint respawn in the deliver stage.")]
	[SerializeField] private Transform _place, _checkpointPlace;
	[BoxGroup("Way")] [SerializeField] private Transform _goal;
	[BoxGroup("Way")] [SerializeField] private float _goalRadius = 2.6f;
	[BoxGroup("Way")] [SerializeField] private string _takenKey = "wheel", _deliveredKey = "wheel_home";
	[BoxGroup("Stages")] [SerializeField] private DifficultyLevel _appearStage = DifficultyLevel.level2, _takeStage = DifficultyLevel.level4,
		_deliverStage = DifficultyLevel.level6;
	[BoxGroup("Hints"), Tooltip("Lines in the message log: the first time it is taken / dropped.")]
	[SerializeField] private string _takenMessage, _droppedMessage;
	[BoxGroup("Carrying"), Range(0.2f, 1f), Tooltip("Share of the player's speed.")]
	[SerializeField] private float _speed = 0.42f;
	[BoxGroup("Carrying")] [SerializeField] private float _pickupRadius = 1.3f;
	[BoxGroup("Carrying"), Tooltip("World XZ. No zombies until the load has been in here and the deliver stage has come.")]
	[SerializeField] private Rect _ambushArea;
	[BoxGroup("Carrying")] [SerializeField] private Ambush[] _ambushes = Array.Empty<Ambush>();

	public Transform Model => _model;
	public float Radius => _radius;
	public float HalfWidth => _halfWidth;
	public GameObject GroundMark => _groundMark;
	public GameObject GoalMark => _goalMark;
	public Transform Place => _place;
	public Transform CheckpointPlace => _checkpointPlace;
	public Transform Goal => _goal;
	public float GoalRadius => _goalRadius;
	public string TakenKey => _takenKey;
	public string DeliveredKey => _deliveredKey;
	public string TakenMessage => _takenMessage;
	public string DroppedMessage => _droppedMessage;
	public DifficultyLevel AppearStage => _appearStage;
	public DifficultyLevel TakeStage => _takeStage;
	public DifficultyLevel DeliverStage => _deliverStage;
	public float Speed => _speed;
	public float PickupRadius => _pickupRadius;
	public Rect AmbushArea => _ambushArea;
	public Ambush[] Ambushes => _ambushes;
}
