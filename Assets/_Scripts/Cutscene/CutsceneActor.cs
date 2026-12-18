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
		[Min(0f), Tooltip("Within the fade the feet step to the new place one after the other, lifted this high on bent knees, m. 0 = they slide.")]
		public float Step;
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
	[SerializeField, Tooltip("The turn of the thing in the axes of the hand.")] private Quaternion _gripTurn = Quaternion.identity;
	[SerializeField, Min(0f), Tooltip("The hand comes to the thing (and leaves it) in so many seconds. 0 = at once.")] private float _holdFade;
	[SerializeField, Tooltip("Lets go at this moment, s. 0 = never.")] private float _holdTo;
	[SerializeField, HideInInspector] private float _upright;
	[SerializeField, Tooltip("Dies sitting at this moment: the chest sinks, the head drops, no breath any more. 0 = lives.")] private float _slumpAt;
	[SerializeField, Tooltip("More hands on more things, like the one above.")] private Grip[] _grips = Array.Empty<Grip>();
	[SerializeField, Tooltip("Head and chest turn to it in the spans of Look Times (a speaker turns to the one he talks to).")] private Transform _lookAt;
	[SerializeField, Tooltip("Spans, s: from, to.")] private Vector2[] _lookTimes = Array.Empty<Vector2>();
	[SerializeField, Min(0.01f)] private float _lookFade = 0.7f;
	[SerializeField, Tooltip("At most so many degrees of turn to the side.")] private float _lookYaw = 55f;
	[SerializeField, Tooltip("While looking the chest and the head straighten up so many degrees.")] private float _lookRaise = 12f;
	[SerializeField, Range(0f, 1f), Tooltip("Share of the turn taken by the chest; the head does the rest.")] private float _lookChest = 0.35f;

	[Serializable]
	public struct Grip
	{
		public Transform Held, Hand;
		public Vector3 At;
		public Quaternion Turn;
		public float From, Fade, To;
	}

	/// <summary>A long gun in both hands: lowered it lies as in her idle clip, aimed it points at the target.</summary>
	[Serializable]
	public sealed class LongGun
	{
		public Transform Gun, Muzzle, Forend, Left;
		[Tooltip("The turn of the gun in the hand: aimed and lowered.")] public Quaternion Aimed, Lowered;
		[Tooltip("In the aiming clip, in the axes of the character: where the grip is and where the barrel points.")] public Vector3 At, Along;
		[Tooltip("Is in the hands until this moment, s.")] public float To;
		public Aim[] Aims = Array.Empty<Aim>();
		public Finger[] Fingers = Array.Empty<Finger>();
	}

	[Serializable]
	public struct Aim
	{
		public Transform Target;
		[Tooltip("Comes up from this moment for In seconds, goes down from To for Out seconds.")] public float From, In, To, Out;
	}

	/// <summary>A joint of a finger closed round the gun.</summary>
	[Serializable]
	public struct Finger
	{
		public Transform Bone;
		public Quaternion Turn;
	}

	[SerializeField] private LongGun _long = new();

	public void Carry(LongGun gun) => _long = gun;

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

		public void Only(int index, float time)
		{
			_clips[index].SetTime(ClipTime(_cues[index], time));
			for (int i = 0; i < _cues.Length; i++)
				Mixer.SetInputWeight(i, i == index ? 1f : 0f);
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

	// Where a foot stands before and after a cue with a step, in the axes of the character.
	private struct Foot
	{
		public Transform Bone;
		public Vector3 From, To;
		public Quaternion TurnFrom, TurnTo;
		public bool First;
	}

	private Foot[][] _steps;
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

	public void Hold(Transform held, Transform hand, Vector3 grip, Quaternion turn, float from, float fade = 0f, float to = 0f)
	{
		_holdFade = fade;
		_holdTo = to;
		_held = held;
		_holdingHand = hand;
		_grip = grip;
		_holdFrom = from;
		_gripTurn = turn;
	}

	/// <summary>One more hand on one more thing (see <see cref="Hold"/>).</summary>
	public void AddHold(Transform held, Transform hand, Vector3 grip, Quaternion turn, float from, float fade = 0f, float to = 0f)
	{
		Array.Resize(ref _grips, _grips.Length + 1);
		_grips[^1] = new Grip { Held = held, Hand = hand, At = grip, Turn = turn, From = from, Fade = fade, To = to };
	}

	public void LookAt(Transform target, Vector2[] times, float yaw = 55f, float raise = 12f, float chest = 0.35f, float fade = 0.7f)
	{
		_lookAt = target;
		_lookTimes = times;
		_lookYaw = yaw;
		_lookRaise = raise;
		_lookChest = chest;
		_lookFade = fade;
	}

	/// <param name="upright">Until then holds the chest and the head this much higher than the clip does, degrees.</param>
	public void Slump(float at, float upright = 0f)
	{
		_slumpAt = at;
		_upright = upright;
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
		float curl = 0f;
		for (int i = 1; i < _cues.Length; i++)
			if (_steps[i] != null && time > _cues[i].Time && time < _cues[i].Time + _cues[i].Fade)
				curl = Walk(_cues[i], _steps[i], (time - _cues[i].Time) / _cues[i].Fade);

		// On top of the pose, in the character's own axes: the bones of different rigs point anywhere.
		Vector3 right = transform.right, up = transform.up;
		float slump = _slumpAt > 0f ? Ease((time - _slumpAt) / 1.7f) : 0f, life = 1f - slump;
		if (_upright > 0f && life > 0f)
		{
			if (_chest != null)
				_chest.rotation = Quaternion.AngleAxis(-_upright * life, right) * _chest.rotation;
			if (_head != null)
				_head.rotation = Quaternion.AngleAxis(-_upright * life, right) * _head.rotation;
		}
		if (slump > 0f)
		{
			if (_chest != null)
				_chest.rotation = Quaternion.AngleAxis(13f * slump, right) * _chest.rotation;
			if (_head != null) // later than the chest, a bit to the side
				_head.rotation = Quaternion.AngleAxis(9f * slump, transform.forward) * Quaternion.AngleAxis(38f * Ease((time - _slumpAt - 0.35f) / 1.1f), right) * _head.rotation;
		}
		if (_lookAt != null && _head != null && life > 0f)
		{
			float look = 0f;
			foreach (var span in _lookTimes)
				look = Mathf.Max(look, Ease((time - span.x) / _lookFade) * (1f - Ease((time - span.y) / _lookFade)));
			look *= life;
			if (look > 0f)
			{
				var to = Quaternion.Inverse(transform.rotation) * (_lookAt.position - _head.position);
				float yaw = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -_lookYaw, _lookYaw) * look, raise = _lookRaise * look;
				if (_chest != null)
					_chest.rotation = Quaternion.AngleAxis(yaw * _lookChest, up) * Quaternion.AngleAxis(-raise * 0.5f, right) * _chest.rotation;
				_head.rotation = Quaternion.AngleAxis(yaw * (_chest != null ? 1f - _lookChest : 1f), up) * Quaternion.AngleAxis(-raise * 0.5f, right) * _head.rotation;
			}
		}
		if (_chest != null && _breath > 0f)
			_chest.rotation = Quaternion.AngleAxis(-_breath * life * (0.5f + 0.5f * Mathf.Sin(time * 1.65f)), right) * _chest.rotation;
		if (_chest != null && curl > 0f)
			_chest.rotation = Quaternion.AngleAxis(curl, right) * _chest.rotation;
		if (_head != null && _headSway > 0f)
			_head.rotation = Quaternion.AngleAxis((Mathf.PerlinNoise(time * 0.35f, 3.7f) - 0.5f) * 2f * _headSway * life, up) *
			                 Quaternion.AngleAxis((Mathf.PerlinNoise(8.1f, time * 0.4f) - 0.5f) * 2f * _headSway * life, right) * _head.rotation;
		if (_hand != null && press > 0f)
			_hand.rotation = Quaternion.AngleAxis(_press * press, right) * _hand.rotation;
		if (_long.Gun != null && time < _long.To)
			HandleGun(time);
		Grab(_held, _holdingHand, _grip, _gripTurn, _holdFrom, _holdFade, _holdTo, time);
		foreach (var g in _grips)
			Grab(g.Held, g.Hand, g.At, g.Turn, g.From, g.Fade, g.To, time);
	}

	private void HandleGun(float time)
	{
		var g = _long;
		float aim = 0f;
		Transform target = null;
		foreach (var a in g.Aims)
		{
			float w = (a.In > 0f ? Mathf.SmoothStep(0f, 1f, (time - a.From) / a.In) : time >= a.From ? 1f : 0f) * (1f - Mathf.SmoothStep(0f, 1f, (time - a.To) / a.Out));
			if (w > aim)
				(aim, target) = (w, a.Target);
		}
		// The chest brings the arms, the head and the gun onto the target together, so no joint of the arm bends for it.
		if (target != null && _chest != null)
		{
			Vector3 pivot = _chest.position, arm = transform.TransformPoint(g.At) - pivot, along = transform.TransformDirection(g.Along);
			var turn = Quaternion.identity;
			for (int i = 0; i < 3; i++)
				turn = Quaternion.FromToRotation(turn * along, target.position - pivot - turn * arm) * turn;
			_chest.rotation = Quaternion.Slerp(Quaternion.identity, turn, aim) * _chest.rotation;
		}
		g.Gun.localRotation = Quaternion.Slerp(g.Lowered, g.Aimed, aim);
		// Up: the rest (the clip sways, she breathes) by the barrel itself.
		float exact = Mathf.SmoothStep(0f, 1f, (aim - 0.8f) / 0.2f);
		for (int i = 0; i < 3 && exact > 0f && _chest != null; i++)
			_chest.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(g.Gun.forward, target.position - g.Muzzle.position), exact) * _chest.rotation;
		foreach (var f in g.Fingers)
			f.Bone.localRotation = f.Turn;
		Reach(g.Left, g.Forend.position);
	}

	private static void Grab(Transform held, Transform hand, Vector3 grip, Quaternion gripTurn, float from, float fade, float to, float time)
	{
		if (held == null || hand == null || time < from)
			return;
		float share = fade > 0f ? Ease((time - from) / fade) : 1f;
		if (to > 0f)
			share *= fade > 0f ? 1f - Ease((time - to) / fade) : time < to ? 1f : 0f;
		if (share <= 0f)
			return;
		var turn = held.rotation * Quaternion.Inverse(gripTurn);
		var at = held.position - turn * grip;
		var free = hand.position;
		hand.rotation = Quaternion.Slerp(hand.rotation, turn, share);
		Reach(hand, Vector3.Lerp(free, at, share));
	}

	// The body goes from pose to pose, each foot stays where it is until its turn. Returns how much the chest leans in, degrees.
	private float Walk(in Cue cue, Foot[] feet, float k)
	{
		foreach (var foot in feet)
		{
			float e = Ease(foot.First ? (k - 0.06f) / 0.56f : (k - 0.36f) / 0.56f), up = Mathf.Sin(Mathf.PI * e);
			var at = Vector3.Lerp(foot.From, foot.To, e) + new Vector3(0f, cue.Step * up, -cue.Step * 0.5f * up);
			var turn = Quaternion.AngleAxis(14f * up, Vector3.right) * Quaternion.Slerp(foot.TurnFrom, foot.TurnTo, e); // the toe hangs
			foot.Bone.rotation = transform.rotation * turn;
			Reach(foot.Bone, transform.TransformPoint(at));
		}
		return 7f * Mathf.Sin(Mathf.PI * Ease(k));
	}

	// Starts and ends softer than SmoothStep.
	private static float Ease(float k)
	{
		k = Mathf.Clamp01(k);
		return k * k * k * (k * (k * 6f - 15f) + 10f);
	}

	// Shoulder and elbow bring the wrist to the point (or hip and knee the ankle); the hand keeps its turn, the elbow its side.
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
		cue.Fade <= 0f ? (time >= cue.Time ? 1f : 0f) : cue.Step > 0f ? Ease((time - cue.Time) / cue.Fade)
		: Mathf.SmoothStep(0f, 1f, (time - cue.Time) / cue.Fade);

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
		MeasureSteps();
	}

	private void MeasureSteps()
	{
		_steps = new Foot[_cues.Length][];
		var animator = GetComponent<Animator>();
		for (int i = 1; i < _cues.Length; i++)
		{
			if (_cues[i].Step <= 0f || _cues[i].Fade <= 0f)
				continue;
			var feet = new Foot[2];
			for (int pose = 0; pose < 2; pose++)
			{
				_body.Only(i - 1 + pose, _cues[i].Time);
				_graph.Evaluate();
				for (int f = 0; f < 2; f++)
				{
					var bone = feet[f].Bone = animator.GetBoneTransform(f == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
					var at = transform.InverseTransformPoint(bone.position);
					var turn = Quaternion.Inverse(transform.rotation) * bone.rotation;
					if (pose == 0)
						(feet[f].From, feet[f].TurnFrom) = (at, turn);
					else
						(feet[f].To, feet[f].TurnTo) = (at, turn);
				}
			}
			// Crossed legs: the upper one leaves first and comes last.
			bool left = feet[0].From.y - feet[1].From.y > feet[0].To.y - feet[1].To.y;
			feet[0].First = left;
			feet[1].First = !left;
			_steps[i] = feet;
		}
	}

	private void OnDisable() => Release();

	private void Release()
	{
		if (_graph.IsValid())
			_graph.Destroy();
	}
}
