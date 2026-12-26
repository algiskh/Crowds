using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A door between level areas. Closed: a carving NavMeshObstacle cuts the opening out of the navmesh, so neither
/// the player (kept on the navmesh by its NavMeshAgent) nor mobs (pathfinding) can pass, and a door panel fills it.
/// Opening: the panel sinks into the floor over <see cref="_openTime"/>, then the obstacle is switched off and the
/// navmesh reconnects (carving updates asynchronously, no rebake).
///
/// Opened by MissionSystem either at the start of a difficulty stage (<see cref="OpenOnStage"/>) or when the player
/// comes within <see cref="_keyOpenRadius"/> holding the key <see cref="RequiredKey"/>. GateOpenedCondition watches it.
/// The prefab root should carry a NavMeshModifier "Ignore From Build" (the closed panel must not block the bake).
/// Optionally it shuts again for good once the player is deep enough in the next area
/// (<see cref="CloseWhenPlayerInZone"/>), so the way back is closed.
/// Instead of sinking the panel may swing (<see cref="_swingAngles"/>, boom barrier) or fold into the walls
/// (<see cref="_foldLeaves"/>, chain-link fence) or roll away (<see cref="_rollPath"/>, the burning car of the highway).
/// Optional open / close sounds play from the gate (own AudioSource, paused with the world via <see cref="SetPaused"/>).
/// See Docs/KeyLevelFeature.md.
/// </summary>
public sealed class LevelGate : MonoBehaviour
{
	public enum OpenMode { OnStage, WithKey, Manual }

	[SerializeField, BoxGroup("Gate")] private string _id = "gate";
	[SerializeField, BoxGroup("Gate")] private OpenMode _openMode = OpenMode.OnStage;
	[SerializeField, BoxGroup("Gate"), ShowIf(nameof(_openMode), OpenMode.OnStage)]
	private DifficultyLevel _openOnStage = DifficultyLevel.level2;
	[SerializeField, BoxGroup("Gate"), ShowIf(nameof(_openMode), OpenMode.WithKey)]
	private string _requiredKey = "key";
	[SerializeField, BoxGroup("Gate"), ShowIf(nameof(_openMode), OpenMode.WithKey), MinValue(0.5f),
	 Tooltip("Player distance (XZ, from the gate centre) at which a carried key opens the gate.")]
	private float _keyOpenRadius = 3.5f;
	[SerializeField, BoxGroup("Gate"), Tooltip("Shown in the UI log when the gate opens. Empty = silent.")]
	private string _openMessage = "Проход открыт";
	[SerializeField, BoxGroup("Gate"),
	 Tooltip("Once open, the gate shuts again for good when the player is inside this LevelZone (and at least " +
	         "CloseMinDistance away from the gate) — 'the way back is closed'. Empty = stays open.")]
	private string _closeWhenPlayerInZone = string.Empty;
	[SerializeField, BoxGroup("Gate"), MinValue(0f), HideIf("@string.IsNullOrEmpty(_closeWhenPlayerInZone)")]
	private float _closeMinDistance = 4f;
	[SerializeField, BoxGroup("Gate"), HideIf("@string.IsNullOrEmpty(_closeWhenPlayerInZone)")]
	private string _closeMessage = string.Empty;

	[SerializeField, BoxGroup("View"), Required] private Transform _panel;
	[SerializeField, BoxGroup("View")] private ParticleSystem _openEffect;
	[SerializeField, BoxGroup("View")] private NavMeshObstacle _obstacle;
	[SerializeField, BoxGroup("View"), MinValue(0.05f)] private float _openTime = 1f;
	[SerializeField, BoxGroup("View"), Tooltip("How far the panel sinks when open.")] private float _sinkDepth = 3f;
	[SerializeField, BoxGroup("View"), Tooltip("A boom barrier: the panel turns by these angles instead of sinking and " +
	         "stays visible. Zero = sinks.")]
	private Vector3 _swingAngles = Vector3.zero;
	[SerializeField, BoxGroup("View"), Tooltip("A folding fence: these leaves (under the panel) close up along their local X " +
	         "toward their pivots, which stand at the walls, instead of the panel sinking.")]
	private Transform[] _foldLeaves = System.Array.Empty<Transform>();
	[SerializeField, BoxGroup("View"), Tooltip("Something heavy that rolls away downhill: the panel goes through these poses, slowly at first, " +
	         "then faster, and bumps to a stop at the last one. The passage opens once it is out of the way.")]
	private Transform[] _rollPath = System.Array.Empty<Transform>();
	[SerializeField, BoxGroup("View"), Tooltip("Switched on when the gate opens and stays on (a fire that flares up).")]
	private GameObject _flare;
	[SerializeField, BoxGroup("View"), Tooltip("Optional light/marker shown while the gate waits for its key.")]
	private GameObject _lockedIndicator;

	[SerializeField, BoxGroup("Sound")] private AudioClip _openSound;
	[SerializeField, BoxGroup("Sound")] private AudioClip _closeSound;
	[SerializeField, BoxGroup("Sound"), Range(0f, 1f)] private float _volume = 0.8f;
	[SerializeField, BoxGroup("Sound"), MinValue(1f),
	 Tooltip("Full volume up to this distance from the listener (the camera, ~15–20 m above the player).")]
	private float _soundMinDistance = 22f;
	[SerializeField, BoxGroup("Sound"), MinValue(1f), Tooltip("Silent beyond this distance (linear rolloff).")]
	private float _soundMaxDistance = 70f;

	private AudioSource _audio;
	private bool _audioPaused;

	private Vector3 _panelClosedPos;
	private Quaternion _panelClosedRot;
	private float _openProgress = -1f; // <0 = closed, 0..1 = opening, 1 = open
	private bool _closing;             // re-closing: _openProgress runs back 1 → 0, then the gate is shut for good
	private bool _sealed;

	public string Id => _id;
	public OpenMode Mode => _openMode;
	public DifficultyLevel OpenOnStage => _openOnStage;
	public string RequiredKey => _requiredKey;
	public float KeyOpenRadius => _keyOpenRadius;
	public string OpenMessage => _openMessage;
	public string CloseWhenPlayerInZone => _closeWhenPlayerInZone;
	public float CloseMinDistance => _closeMinDistance;
	public string CloseMessage => _closeMessage;
	/// <summary>Open or opening (a re-closing / re-closed gate is not open).</summary>
	public bool IsOpen => _openProgress >= 0f && !_closing && !_sealed;
	/// <summary>Was opened and has been (or is being) closed again — never reopens.</summary>
	public bool IsSealed => _closing || _sealed;

	private void Awake()
	{
		if (_panel != null)
		{
			_panelClosedPos = _panel.localPosition;
			_panelClosedRot = _panel.localRotation;
		}
		if (_obstacle != null)
		{
			_obstacle.carving = true;
			_obstacle.carveOnlyStationary = false;
			_obstacle.enabled = true;
		}
		if (_openSound != null || _closeSound != null)
		{
			_audio = gameObject.AddComponent<AudioSource>();
			_audio.playOnAwake = false;
			_audio.spatialBlend = 0.75f; // panned and fading with distance, but never lost behind the far camera
			_audio.rolloffMode = AudioRolloffMode.Linear;
			_audio.minDistance = _soundMinDistance;
			_audio.maxDistance = _soundMaxDistance;
			_audio.dopplerLevel = 0f;
			_audio.volume = _volume;
		}
	}

	private void PlaySound(AudioClip clip)
	{
		if (_audio == null || clip == null)
			return;
		_audio.clip = clip;
		_audio.Play();
		if (_audioPaused)
			_audio.Pause();
	}

	/// <summary>Pauses / resumes the gate sound with the world (MissionSystem, pause menu / perk cards).</summary>
	public void SetPaused(bool paused)
	{
		if (_audio == null || paused == _audioPaused)
			return;
		_audioPaused = paused;
		if (paused)
			_audio.Pause();
		else
			_audio.UnPause();
	}

	/// <summary>Starts opening (idempotent). The obstacle goes away right away so mobs can path through.</summary>
	public void Open()
	{
		if (IsOpen || IsSealed)
			return;
		_openProgress = 0f;
		if (_obstacle != null && _rollPath.Length == 0)
			_obstacle.enabled = false;
		if (_flare != null)
			_flare.SetActive(true);
		if (_lockedIndicator != null)
			_lockedIndicator.SetActive(false);
		PlaySound(_openSound);
		if (_openEffect != null) _openEffect.Play(true);
	}

	/// <summary>Fully open at once, silently (checkpoint restore: the gate was open when the checkpoint was taken).</summary>
	public void OpenInstant()
	{
		if (IsOpen || IsSealed)
			return;
		_openProgress = 1f;
		if (_obstacle != null)
			_obstacle.enabled = false;
		if (_flare != null)
			_flare.SetActive(true);
		if (_lockedIndicator != null)
			_lockedIndicator.SetActive(false);
		if (_panel != null)
		{
			PosePanel(1f);
		}
	}

	/// <summary>
	/// Shuts an open gate for good (idempotent): the obstacle comes back at once (mobs path away, the player can't
	/// step in), the panel rises over OpenTime.
	/// </summary>
	public void Close()
	{
		if (!IsOpen)
			return;
		_closing = true;
		if (_obstacle != null)
			_obstacle.enabled = true;
		if (_panel != null)
			_panel.gameObject.SetActive(true);
		PlaySound(_closeSound);
	}

	/// <summary>Animates the panel (call every unpaused frame).</summary>
	public void Tick(float dt)
	{
		if (_panel == null || _openProgress < 0f)
			return;
		if (_closing)
		{
			_openProgress = Mathf.Max(0f, _openProgress - dt / _openTime);
			if (_openProgress <= 0f)
			{
				_closing = false;
				_sealed = true;
			}
		}
		else
		{
			if (_sealed || _openProgress >= 1f)
				return;
			_openProgress = Mathf.Min(1f, _openProgress + dt / _openTime);
			if (_rollPath.Length > 0 && _obstacle != null && Rolled(_openProgress) >= RollClear)
				_obstacle.enabled = false;
		}
		PosePanel(_openProgress);
	}

	private const float RollClear = 0.45f; // this much of the way frees the passage
	private const float RollStop = 0.9f;   // of the time: it hits the stop, then rocks back a little

	private static float Rolled(float progress) => progress < RollStop
		? progress * progress / (RollStop * RollStop)
		: 1f - 0.012f * Mathf.Sin(Mathf.PI * (progress - RollStop) / (1f - RollStop));

	// Panel at the progress 0 (closed) … 1 (open).
	private void PosePanel(float progress)
	{
		if (_rollPath.Length > 0)
		{
			float at = Rolled(progress) * (_rollPath.Length - 1);
			int i = Mathf.Min((int)at, _rollPath.Length - 2);
			_panel.SetPositionAndRotation(Vector3.Lerp(_rollPath[i].position, _rollPath[i + 1].position, at - i),
				Quaternion.Slerp(_rollPath[i].rotation, _rollPath[i + 1].rotation, at - i));
			return;
		}
		float t = Mathf.SmoothStep(0f, 1f, progress);
		if (_swingAngles != Vector3.zero)
		{
			_panel.localRotation = _panelClosedRot * Quaternion.Euler(_swingAngles * t);
			return;
		}
		if (_foldLeaves.Length > 0)
		{
			foreach (var leaf in _foldLeaves)
				leaf.localScale = new Vector3(Mathf.Lerp(1f, 0.02f, t), 1f, 1f);
			if (progress >= 1f && !_closing)
				_panel.gameObject.SetActive(false);
			return;
		}
		_panel.localPosition = _panelClosedPos + Vector3.down * (_sinkDepth * t);
		if (progress >= 1f && !_closing)
			_panel.gameObject.SetActive(false);
	}

	public void SetLockedIndicator(bool visible)
	{
		if (_lockedIndicator != null)
			_lockedIndicator.SetActive(visible && !IsOpen);
	}

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		Gizmos.color = IsOpen ? Color.green : new Color(1f, 0.5f, 0f);
		Gizmos.DrawWireCube(transform.position + Vector3.up, new Vector3(1f, 2f, 1f));
		if (_openMode == OpenMode.WithKey)
		{
			UnityEditor.Handles.color = new Color(1f, 0.85f, 0.2f, 0.6f);
			UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, _keyOpenRadius);
		}
	}
#endif
}
