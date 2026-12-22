using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// A security camera on a wall: asleep until <see cref="WakeStage"/>, then its lamp lights up and the head turns after the player
/// while they are near ("Запертая дверь": Jody watches from the control room). Turned by CctvSystem, visual only.
/// </summary>
public sealed class CctvCamera : MonoBehaviour
{
	private static readonly List<CctvCamera> ActiveList = new();
	public static List<CctvCamera> Active => ActiveList;

	[SerializeField, Required, Tooltip("Turns; +Z = the lens.")] private Transform _head;
	[SerializeField, Tooltip("On while the camera watches.")] private GameObject _lamp;
	[SerializeField, Tooltip("Watches from this stage on.")] private DifficultyLevel _wakeStage = DifficultyLevel.level1;
	[SerializeField, Min(1f)] private float _range = 28f;
	[SerializeField, Min(1f), Tooltip("°/s")] private float _turnSpeed = 70f;

	public DifficultyLevel WakeStage => _wakeStage;

	private void OnEnable() => ActiveList.Add(this);
	private void OnDisable() => ActiveList.Remove(this);

	public void Tick(bool awake, Vector3 target, float dt)
	{
		if (_lamp != null && _lamp.activeSelf != awake)
			_lamp.SetActive(awake);
		Vector3 to = target - _head.position;
		if (!awake || to.sqrMagnitude > _range * _range || to.sqrMagnitude < 0.01f)
			return;
		_head.rotation = Quaternion.RotateTowards(_head.rotation, Quaternion.LookRotation(to), _turnSpeed * dt);
	}
}
