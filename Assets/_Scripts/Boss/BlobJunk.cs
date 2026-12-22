using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Hard things stuck in a blob (helmets, bins, waste bags of the blob boss): they ride on the rolling ball, but aren't squashed with
/// it, which a child of the ball would be. While the blob rises out of its puddle they grow with it. Built by
/// MoldBlobBuilder.BuildBoss; the ball is moved by MoldBlobSystem. See Docs/MoldBlobFeature.md.
/// </summary>
public sealed class BlobJunk : MonoBehaviour
{
	[SerializeField, Required, Tooltip("Squashed, not turned.")] private Transform _body;
	[SerializeField, Required, Tooltip("Turned, child of the body.")] private Transform _ball;
	[SerializeField, Tooltip("Children of this object, placed on the unsquashed ball.")] private Transform[] _pieces = System.Array.Empty<Transform>();
	[SerializeField, Min(0.01f), Tooltip("Height / width of the body when it is all out.")] private float _bodyRatio = 1f;

	private Vector3[] _positions, _scales;
	private Quaternion[] _rotations;

	private void Awake()
	{
		_positions = new Vector3[_pieces.Length];
		_scales = new Vector3[_pieces.Length];
		_rotations = new Quaternion[_pieces.Length];
		for (int i = 0; i < _pieces.Length; i++)
		{
			_positions[i] = _pieces[i].localPosition;
			_rotations[i] = _pieces[i].localRotation;
			_scales[i] = _pieces[i].localScale;
		}
	}

	private void LateUpdate()
	{
		var size = _body.localScale;
		float grown = Mathf.Clamp01(size.y / Mathf.Max(0.001f, size.x) / (_bodyRatio * 0.6f)); // the usual wobble doesn't reach it
		var turn = _ball.rotation;
		for (int i = 0; i < _pieces.Length; i++)
		{
			_pieces[i].SetPositionAndRotation(_ball.TransformPoint(_positions[i]), turn * _rotations[i]);
			_pieces[i].localScale = _scales[i] * grown;
		}
	}
}
