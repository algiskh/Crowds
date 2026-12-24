using System;
using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Story scenes played on the level itself between the fights: the camera goes over to a place, people talk, somebody may be shot, the
/// camera comes back. Each one belongs to a difficulty stage and starts with it; that stage ends with SceneOverCondition. Lives on the
/// level root, played by ECS.LevelSceneSystem. First used in "Перекличка". See Docs/RollCallLevelFeature.md.
/// </summary>
public sealed class LevelScenes : MonoBehaviour
{
	[Serializable]
	public sealed class Scene
	{
		[Tooltip("Starts with this stage. The stage has to wait for it: SceneOverCondition.")]
		public DifficultyLevel Stage;
		[Tooltip("What the camera looks at. Empty = it stays with the player.")]
		public Transform Focus;
		[Range(0.3f, 1f), Tooltip("Distance of the camera there, a share of the usual one.")]
		public float Zoom = 0.6f;
		[Tooltip("The player turns to the focus (when it is near him).")]
		public bool FaceFocus;

		[Tooltip("Lines at the focus.")] public DialogueConfig Lines;
		[Tooltip("Those who are shot after the lines; hidden until the scene. Controller states: idle, fall.")]
		public Animator[] Victims = Array.Empty<Animator>();
		[Tooltip("One per victim shoots, the rest watch. Hidden until the scene and gone with its stage: LiquidatorPosts of the next stage take their places.")]
		public Liquidator[] Shooters = Array.Empty<Liquidator>();
		[Tooltip("Shown from the shots on (blood on the ground).")] public GameObject[] Traces = Array.Empty<GameObject>();
		[Tooltip("Lines after the shots.")] public DialogueConfig AfterShots;
		[Tooltip("Lines once the camera is back with the player.")] public DialogueConfig Back;
	}

	[SerializeField] private Scene[] _scenes = Array.Empty<Scene>();
	[SerializeField, BoxGroup("Shots")] private GunConfig _gun;
	[SerializeField, BoxGroup("Shots"), Tooltip("A lamp at the muzzle.")] private GameObject _flash;
	[SerializeField, BoxGroup("Shots")] private AudioSource _noise;
	[SerializeField, BoxGroup("Shots")] private AudioClip _shotClip;

	public Scene[] Scenes => _scenes;
	public GunConfig Gun => _gun;
	public GameObject Flash => _flash;
	public AudioSource Noise => _noise;
	public AudioClip ShotClip => _shotClip;
}
