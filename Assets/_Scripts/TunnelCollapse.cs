using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// The way into the road tunnel caving in behind the player (Docs/TutorialLevelFeature.md ▸ Tunnel): the rubble lies out of sight
/// until <see cref="_stage"/> starts, then falls slab by slab; the obstacle that closes the way appears with it. After a
/// checkpoint respawn it has already fallen. Driven by MissionSystem, which adds the dust, the sound and the camera shake when
/// <see cref="Tick"/> reports a slab down.
/// </summary>
public sealed class TunnelCollapse : MonoBehaviour
{
	[SerializeField] private DifficultyLevel _stage = DifficultyLevel.level2;
	[SerializeField, Required, Tooltip("Rubble, in the order it comes down.")] private Transform[] _slabs = System.Array.Empty<Transform>();
	[SerializeField, Required, Tooltip("NavMeshObstacle + BulletBlocker over the rubble; inactive until it falls.")] private GameObject _block;
	[SerializeField, MinValue(0.1f)] private float _height = 7f;
	[SerializeField, MinValue(0.05f), Tooltip("Seconds of the fall.")] private float _fallTime = 0.5f;
	[SerializeField, MinValue(0f), Tooltip("Seconds between two slabs.")] private float _stagger = 0.16f;

	private float _time = -1f; // < 0: not falling
	private int _landed;
	private Vector3[] _rest;

	private void Awake()
	{
		_rest = new Vector3[_slabs.Length];
		for (int i = 0; i < _slabs.Length; i++)
		{
			_rest[i] = _slabs[i].localPosition;
			_slabs[i].gameObject.SetActive(false);
		}
		_block.SetActive(false);
	}

	/// <param name="atOnce">No fall: the run was restored after it.</param>
	public void ApplyStage(DifficultyLevel stage, bool atOnce)
	{
		if (stage < _stage || _block.activeSelf)
			return;
		_block.SetActive(true);
		if (!atOnce)
		{
			_time = 0f;
			return;
		}
		_landed = _slabs.Length;
		foreach (var slab in _slabs)
			slab.gameObject.SetActive(true);
	}

	/// <summary>Every unpaused frame. True when a slab has just hit the ground, with its place and whether it was the first.</summary>
	public bool Tick(float dt, out Vector3 at, out bool first)
	{
		at = default;
		first = false;
		if (_time < 0f)
			return false;
		_time += dt;
		for (int i = _landed; i < _slabs.Length; i++)
		{
			float t = (_time - i * _stagger) / _fallTime;
			if (t < 0f)
				break;
			_slabs[i].gameObject.SetActive(true);
			_slabs[i].localPosition = _rest[i] + Vector3.up * (_height * (1f - Mathf.Min(1f, t * t)));
			if (t < 1f || i != _landed)
				continue;
			first = _landed++ == 0;
			at = _slabs[i].position;
			if (_landed == _slabs.Length)
				_time = -1f;
			return true;
		}
		return false;
	}
}
