using System;
using UnityEngine;

/// <summary>
/// When the feet of a skinned mob touch the ground in each Animator state (shares of the clip, measured from its bones by the
/// builder). ECS.CrowdRunAudioSystem asks <see cref="Stepped"/> every frame and plays the step at that moment: a boss's
/// steps must match his legs, not the metres he covers. Docs/FootstepsFeature.md.
/// </summary>
public sealed class StepTrack : MonoBehaviour
{
	[Serializable]
	public struct State
	{
		public string Name;
		[Tooltip("Moments a foot lands, 0..1 of the clip.")] public float[] Contacts;
	}

	[SerializeField] private Animator _animator;
	[SerializeField] private State[] _states = Array.Empty<State>();

	private int[] _hashes;
	private int _state;
	private float _time;

	private void OnEnable() => _state = 0; // pool reuse

	/// <summary>True if a foot has landed since the last call. During a cross-fade the state being entered counts.</summary>
	public bool Stepped()
	{
		if (_animator == null || !_animator.isActiveAndEnabled)
			return false;
		var info = _animator.IsInTransition(0) ? _animator.GetNextAnimatorStateInfo(0) : _animator.GetCurrentAnimatorStateInfo(0);
		float now = info.loop ? info.normalizedTime : Mathf.Min(info.normalizedTime, 1f);
		bool same = info.shortNameHash == _state && now >= _time;
		float before = same ? _time : 0f; // a new state, or the same one restarted
		_state = info.shortNameHash;
		_time = now;

		var contacts = ContactsOf(_state);
		if (contacts == null)
			return false;
		foreach (float c in contacts)
			if (Mathf.Floor(now - c) > Mathf.Floor(before - c))
				return true;
		return false;
	}

	private float[] ContactsOf(int state)
	{
		if (_hashes == null)
		{
			_hashes = new int[_states.Length];
			for (int i = 0; i < _states.Length; i++)
				_hashes[i] = Animator.StringToHash(_states[i].Name);
		}
		int index = Array.IndexOf(_hashes, state);
		return index < 0 ? null : _states[index].Contacts;
	}
}
