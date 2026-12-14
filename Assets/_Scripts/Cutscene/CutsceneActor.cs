using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// A character of a cutscene: plays clips at the times of a cue list, with cross-fades, as a pure function of the cutscene
/// time (<see cref="Evaluate"/>), so the scene can be scrubbed, skipped and recorded. No animator controller. A second cue
/// list can drive only some parts of the body (talks on the phone while sitting). Still poses get life from the code:
/// breathing, a slightly moving head, a hand that presses the remote. Docs/CutsceneFeature.md.
/// </summary>
[RequireComponent(typeof(Animator))]
public sealed class CutsceneActor : MonoBehaviour
{
	[Serializable]
	public struct Cue
	{
		public AnimationClip Clip;
		[Tooltip("Seconds from the start of the cutscene.")] public float Time;
		[Tooltip("Cross-fade from the previous clip, s.")] public float Fade;
		[Tooltip("Plays the clip from this second of it.")] public float From;
		[Min(0f), Tooltip("Only this many seconds of the clip, there and back without a seam. 0 = the whole clip.")] public float Span;
		[Min(0f), Tooltip("Speed of the clip. 0 = 1.")] public float Rate;
	}

	[SerializeField] private Cue[] _cues = Array.Empty<Cue>();
	[SerializeField, Tooltip("Over the cues, only the parts of the body in the mask: from the first of them on.")] private Cue[] _layerCues = Array.Empty<Cue>();
	[SerializeField] private AvatarMask _layerMask;
	[SerializeField] private Transform _chest, _head, _hand;
	[SerializeField, Tooltip("Degrees. 0 for clips that breathe by themselves.")] private float _breath = 1.6f;
	[SerializeField, Tooltip("Slow wandering of the head, degrees.")] private float _headSway = 2.2f;
	[SerializeField, Tooltip("The hand dips on a press of the remote, degrees.")] private float _press = 9f;

	[SerializeField, Tooltip("A thing at his head that the hand has to hold (a phone).")] private Transform _held;
	[SerializeField] private Transform _holdingHand;
	[SerializeField, Tooltip("Where the thing is in the axes of the hand, m.")] private Vector3 _grip;
	[SerializeField] private float _holdFrom;

	// A cue list in the graph.
	private sealed class Track
	{
		public AnimationMixerPlayable Mixer;
		private readonly Cue[] _cues;
		private readonly AnimationClipPlayable[] _clips;
		private readonly float[] _weights;

		public Track(PlayableGraph graph, Cue[] cues)
		{
			_cues = cues;
			Mixer = AnimationMixerPlayable.Create(graph, cues.Length);
			_clips = new AnimationClipPlayable[cues.Length];
			_weights = new float[cues.Length];
			for (int i = 0; i < cues.Length; i++)
			{
				_clips[i] = AnimationClipPlayable.Create(graph, cues[i].Clip);
				_clips[i].SetApplyFootIK(false);
				graph.Connect(_clips[i], 0, Mixer, i);
			}
		}

		public void Set(float time)
		{
			for (int i = 0; i < _cues.Length; i++)
			{
				float w = i == 0 ? 1f : Share(_cues[i], time);
				for (int k = 0; k < i; k++)
					_weights[k] *= 1f - w;
				_weights[i] = w;
			}
			for (int i = 0; i < _cues.Length; i++)
			{
				_clips[i].SetTime(ClipTime(_cues[i], time));
				Mixer.SetInputWeight(i, _weights[i]);
			}
		}
	}

	private PlayableGraph _graph;
	private Track _body, _layer;
	private AnimationLayerMixerPlayable _layers;

	public Cue[] Cues { get => _cues; set { _cues = value; Release(); } }

	public void SetLayer(AvatarMask mask, params Cue[] cues)
	{
		_layerMask = mask;
		_layerCues = cues;
		Release();
	}

	public void Hold(Transform held, Transform hand, Vector3 grip, float from)
	{
		_held = held;
		_holdingHand = hand;
		_grip = grip;
		_holdFrom = from;
	}

	/// <param name="press">0..1: a button of the remote is being pressed.</param>
	public void Evaluate(float time, float press = 0f)
	{
		if (_cues.Length == 0)
			return;
		if (!_graph.IsValid())
			Build();
		_body.Set(time);
		if (_layer != null)
		{
			_layer.Set(time);
			_layers.SetInputWeight(1, Share(_layerCues[0], time));
		}
		_graph.Evaluate();

		// On top of the pose, in the character's own axes: the bones of different rigs point anywhere.
		Vector3 right = transform.right, up = transform.up;
		if (_chest != null && _breath > 0f)
			_chest.rotation = Quaternion.AngleAxis(-_breath * (0.5f + 0.5f * Mathf.Sin(time * 1.65f)), right) * _chest.rotation;
		if (_head != null && _headSway > 0f)
			_head.rotation = Quaternion.AngleAxis((Mathf.PerlinNoise(time * 0.35f, 3.7f) - 0.5f) * 2f * _headSway, up) *
			                 Quaternion.AngleAxis((Mathf.PerlinNoise(8.1f, time * 0.4f) - 0.5f) * 2f * _headSway, right) * _head.rotation;
		if (_hand != null && press > 0f)
			_hand.rotation = Quaternion.AngleAxis(_press * press, right) * _hand.rotation;
		if (_held != null && _holdingHand != null && time >= _holdFrom)
			Reach(_holdingHand, _held.position - _holdingHand.rotation * _grip);
	}

	// Shoulder and elbow bring the wrist to the point; the hand keeps its turn, the elbow its side.
	private static void Reach(Transform hand, Vector3 target)
	{
		Transform elbow = hand.parent, shoulder = elbow.parent;
		var turn = hand.rotation;
		float upper = (elbow.position - shoulder.position).magnitude, lower = (hand.position - elbow.position).magnitude;
		Vector3 to = target - shoulder.position;
		float d = Mathf.Clamp(to.magnitude, Mathf.Abs(upper - lower) + 0.01f, upper + lower - 0.001f);
		Vector3 line = to.normalized, side = Vector3.ProjectOnPlane(elbow.position - shoulder.position, line).normalized;
		float along = (upper * upper - lower * lower + d * d) / (2f * d);
		Vector3 bend = shoulder.position + line * along + side * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
		shoulder.rotation = Quaternion.FromToRotation(elbow.position - shoulder.position, bend - shoulder.position) * shoulder.rotation;
		elbow.rotation = Quaternion.FromToRotation(hand.position - elbow.position, shoulder.position + line * d - elbow.position) * elbow.rotation;
		hand.rotation = turn;
	}

	// How much of the cue has come in.
	private static float Share(in Cue cue, float time) =>
		cue.Fade <= 0f ? (time >= cue.Time ? 1f : 0f) : Mathf.SmoothStep(0f, 1f, (time - cue.Time) / cue.Fade);

	private static float ClipTime(in Cue cue, float time)
	{
		float t = Mathf.Max(0f, time - cue.Time) * (cue.Rate > 0f ? cue.Rate : 1f), length = cue.Clip.length;
		if (cue.Span > 0f)
			return cue.From + cue.Span * (0.5f - 0.5f * Mathf.Cos(Mathf.PI * t / cue.Span));
		t += cue.From;
		return cue.Clip.isLooping ? Mathf.Repeat(t, length) : Mathf.Min(t, length);
	}

	private void Build()
	{
		_graph = PlayableGraph.Create(name);
		_graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
		_body = new Track(_graph, _cues);
		_layer = null;
		var output = AnimationPlayableOutput.Create(_graph, "Animation", GetComponent<Animator>());
		if (_layerMask != null && _layerCues.Length > 0)
		{
			_layer = new Track(_graph, _layerCues);
			_layers = AnimationLayerMixerPlayable.Create(_graph, 2);
			_graph.Connect(_body.Mixer, 0, _layers, 0);
			_graph.Connect(_layer.Mixer, 0, _layers, 1);
			_layers.SetInputWeight(0, 1f);
			_layers.SetLayerMaskFromAvatarMask(1, _layerMask);
			output.SetSourcePlayable(_layers);
		}
		else
			output.SetSourcePlayable(_body.Mixer);
		_graph.Play();
	}

	private void OnDisable() => Release();

	private void Release()
	{
		if (_graph.IsValid())
			_graph.Destroy();
	}
}
