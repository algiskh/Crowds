using System;
using UnityEngine;

/// <summary>
/// Moves a thing of a cutscene along a list of keys, as a pure function of the cutscene time (<see cref="Evaluate"/>, called
/// by CutscenePlayer): smooth through the keys, still at the first, the last and the <c>Stop</c> ones, unless <c>Go</c> (already on its way there,
/// or drives on out of the picture); <c>Cut</c> = jumps
/// there when its time comes (hide it behind a change of the shot). Can also show the thing only for a while, shake it
/// (a phone on a table) and roll its wheels. Docs/CutsceneFeature.md.
/// </summary>
public sealed class CutsceneMover : MonoBehaviour
{
	[Serializable]
	public struct Key
	{
		[Tooltip("Seconds from the start of the cutscene.")] public float Time;
		public Vector3 Position, Euler;
		[Tooltip("Stands still here for a moment.")] public bool Stop;
		[Tooltip("Jumps here instead of going.")] public bool Cut;
		[Tooltip("The first or the last key of a way: passes it at speed.")] public bool Go;
	}

	[SerializeField, Tooltip("Local position and rotation. Empty = isn't moved.")] private Key[] _keys = Array.Empty<Key>();
	[SerializeField, Tooltip("Exists only from x to y, s. Zero = always.")] private Vector2 _shown;
	[SerializeField, Tooltip("Shakes from x to y, s.")] private Vector2 _shakeTime;
	[SerializeField, Tooltip("A shake each x seconds, y seconds long.")] private Vector2 _shakeBeat = new(1.6f, 0.9f);
	[SerializeField, Tooltip("Degrees round its up axis.")] private float _shake = 2f;
	[SerializeField, Tooltip("Roll along the way, round their X axis.")] private Transform[] _wheels = Array.Empty<Transform>();
	[SerializeField, Min(0.01f)] private float _wheelRadius = 0.35f;

	public Key[] Keys { get => _keys; set => _keys = value; }
	public Vector2 Shown { get => _shown; set => _shown = value; }
	public Vector2 ShakeTime { get => _shakeTime; set => _shakeTime = value; }

	public void SetWheels(Transform[] wheels, float radius)
	{
		_wheels = wheels;
		_wheelRadius = radius;
	}

	public void Evaluate(float time)
	{
		if (_shown.y > 0f)
		{
			bool shown = time >= _shown.x && time < _shown.y;
			if (gameObject.activeSelf != shown)
				gameObject.SetActive(shown);
			if (!shown)
				return;
		}
		if (_keys.Length > 0)
		{
			Place(time, out var position, out var euler);
			transform.SetLocalPositionAndRotation(position, Quaternion.Euler(euler));
			if (_wheels.Length > 0)
			{
				var roll = Quaternion.Euler(Way(time) / _wheelRadius * Mathf.Rad2Deg, 0f, 0f);
				foreach (var wheel in _wheels)
					wheel.localRotation = roll;
			}
		}
		if (time >= _shakeTime.x && time < _shakeTime.y && Mathf.Repeat(time - _shakeTime.x, _shakeBeat.x) < _shakeBeat.y)
			transform.localRotation *= Quaternion.Euler(0f, _shake * Mathf.Sin(time * 61f), _shake * 0.2f * Mathf.Sin(time * 83f));
	}

	/// <summary>Where a point of the thing is at a moment (in the space of its parent).</summary>
	public Vector3 PointAt(float time, Vector3 local, out Quaternion rotation)
	{
		Place(time, out var position, out var euler);
		rotation = Quaternion.Euler(euler);
		return position + rotation * local;
	}

	/// <summary>The last moment up to <paramref name="time"/> when it jumped instead of going; minus infinity if it never did.</summary>
	public float LastCut(float time)
	{
		float last = float.NegativeInfinity;
		foreach (var key in _keys)
			if (key.Cut && key.Time <= time)
				last = key.Time;
		return last;
	}

	private void Place(float time, out Vector3 position, out Vector3 euler)
	{
		int i = 0;
		while (i + 1 < _keys.Length && time >= _keys[i + 1].Time)
			i++;
		position = _keys[i].Position;
		euler = _keys[i].Euler;
		if (i + 1 >= _keys.Length || _keys[i + 1].Cut || time <= _keys[i].Time)
			return;
		float span = _keys[i + 1].Time - _keys[i].Time, t = (time - _keys[i].Time) / span;
		Speed(i, out var va, out var wa);
		Speed(i + 1, out var vb, out var wb);
		position = Hermite(position, va * span, _keys[i + 1].Position, vb * span, t);
		euler = Hermite(euler, wa * span, _keys[i + 1].Euler, wb * span, t);
	}

	// Metres driven forward since the last jump: summed anew every time, so it doesn't depend on how the time got here.
	private float Way(float time)
	{
		const float step = 1f / 30f;
		float from = _keys[0].Time, way = 0f;
		foreach (var key in _keys)
			if (key.Cut && key.Time <= time)
				from = key.Time;
		if (time <= from)
			return 0f;
		Place(from, out var last, out _);
		for (float t = from + step; t < time + step; t += step)
		{
			Place(Mathf.Min(t, time), out var now, out var euler);
			way += Vector3.Dot(now - last, Quaternion.Euler(euler) * Vector3.forward);
			last = now;
		}
		return way;
	}

	private void Speed(int i, out Vector3 position, out Vector3 euler)
	{
		position = euler = Vector3.zero;
		bool first = i == 0 || _keys[i].Cut, last = i == _keys.Length - 1 || _keys[i + 1].Cut;
		if (_keys[i].Stop || first && last || (first || last) && !_keys[i].Go)
			return;
		Key a = _keys[first ? i : i - 1], b = _keys[last ? i : i + 1];
		float span = b.Time - a.Time;
		position = (b.Position - a.Position) / span;
		euler = (b.Euler - a.Euler) / span;
	}

	private static Vector3 Hermite(Vector3 a, Vector3 va, Vector3 b, Vector3 vb, float t)
	{
		float t2 = t * t, t3 = t2 * t;
		return a * (2f * t3 - 3f * t2 + 1f) + va * (t3 - 2f * t2 + t) + b * (3f * t2 - 2f * t3) + vb * (t3 - t2);
	}
}
