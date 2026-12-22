using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Hands of the cutscene people: the fingers bent joint by joint from the T-pose of the prefab (palms down, arms along X), and where in the hand
	/// the thing lies that they hold: a round bar in the fist, a pen between the tips of three fingers (found by a search, so that they touch it).
	/// Places and directions are in the axes of an upright hand: X to the thumb, Y out of the back of the hand, Z along the fingers; metres from
	/// the wrist of the prefab. Docs/CutsceneFeature.md.
	/// </summary>
	internal sealed class HandPoser : IDisposable
	{
		private static readonly string[] Names = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

		internal const float BarRadius = 0.0145f, PenRadius = 0.0065f;

		private readonly GameObject _rest, _go;
		private readonly bool _right;
		private readonly Transform _hand;
		private readonly Transform[] _bones = new Transform[15], _flat = new Transform[15];
		private readonly Vector3[] _bend = new Vector3[15]; // x = to the palm, y = to the thumb, z = round itself; degrees
		private readonly Quaternion _upright; // the upright hand in the axes of the bone
		// The thumb's own axes in the rest pose (world): it bends toward the base of the little finger on the palm side, "under" = toward the palm.
		private readonly Vector3 _thumbFlex, _thumbUnder, _thumbAlong;

		internal Vector3 PenTip { get; private set; }
		internal Vector3 PenAlong { get; private set; }

		internal HandPoser(string prefab, bool right)
		{
			_rest = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
			_go = Object.Instantiate(_rest, Vector3.zero, Quaternion.identity);
			_right = right;
			string side = right ? "Right" : "Left";
			_hand = CutsceneCharacters.Bone(_go, side + "Hand");
			for (int i = 0; i < 15; i++)
			{
				string name = $"{side}Hand{Names[i / 3]}{i % 3 + 1}";
				_bones[i] = Finger(_go, name);
				_flat[i] = Finger(_rest, name);
				if (_bones[i] == null)
					Debug.LogError($"[HandPoser] {prefab} has no {name}.");
			}
			_upright = Quaternion.Inverse(_hand.rotation) * Quaternion.LookRotation(right ? Vector3.right : Vector3.left, Vector3.up);
			// From the geometry, not from the character's axes: thumbs rest differently on each model (the cutscene Ray's lies along the
			// fingers, a little under the palm, and a turn about the vertical pulled its base out of the wrist).
			Transform hand = CutsceneCharacters.Bone(_rest, side + "Hand");
			if (_flat[0] != null && _flat[2] != null && _flat[3] != null && _flat[12] != null)
			{
				Vector3 palm = Vector3.Cross(_flat[3].position - hand.position, _flat[12].position - hand.position).normalized;
				if (Vector3.Dot(palm, -_rest.transform.up) < 0f)
					palm = -palm;
				_thumbAlong = (_flat[2].position - _flat[0].position).normalized;
				var toward = Vector3.ProjectOnPlane(_flat[12].position + palm * 0.02f - _flat[0].position, _thumbAlong).normalized;
				_thumbFlex = Vector3.Cross(_thumbAlong, toward).normalized;
				_thumbUnder = Vector3.Cross(_thumbAlong, Vector3.ProjectOnPlane(palm, _thumbAlong).normalized).normalized;
			}
		}

		public void Dispose() => Object.DestroyImmediate(_go);

		private static Transform Finger(GameObject go, string name) => CutsceneCharacters.Bone(go, name);

		// In the T-pose the thumbs point forward: +X of the upright hand is world +Z, for the left one mirrored.
		private Vector3 ToHand(Vector3 world)
		{
			var v = Quaternion.Inverse(_hand.rotation * _upright) * (world - _hand.position);
			return _right ? new Vector3(-v.x, v.y, v.z) : v;
		}

		/// <summary>A direction or an offset of the upright hand in the world, for a hand turned like that (see Spot).</summary>
		internal Vector3 FromHand(Vector3 v, Quaternion handRotation) => handRotation * _upright * (_right ? new Vector3(-v.x, v.y, v.z) : v);

		private Quaternion Turn(int index, Vector3 bend)
		{
			var root = _rest.transform;
			float s = _right ? -1f : 1f;
			Vector3 toPalm = root.forward * s, toThumb = root.up * s, along = root.right * -s;
			if (index < 3) // the thumb: toward the little finger on the palm side, "under" toward the palm
				(toPalm, toThumb, along) = (_thumbFlex, _thumbUnder, _thumbAlong);
			return Quaternion.AngleAxis(bend.z, along) * Quaternion.AngleAxis(bend.y, toThumb) * Quaternion.AngleAxis(bend.x, toPalm);
		}

		private void Apply()
		{
			for (int i = 0; i < 15; i++)
				if (_bones[i] != null)
					_bones[i].localRotation = Local(i);
		}

		private Quaternion Local(int i) => Quaternion.Inverse(_flat[i].parent.rotation) * (Turn(i, _bend[i]) * _flat[i].rotation);

		/// <summary>Bends of the three joints to the palm: the thumb, the index finger, the middle one, the other two.</summary>
		internal HandPoser Curl(Vector3 thumb, Vector3 index, Vector3 middle, Vector3 others, float spread = 0f)
		{
			var all = new[] { thumb, index, middle, others, others };
			for (int i = 0; i < 15; i++)
				_bend[i] = new Vector3(all[i / 3][i % 3], i % 3 == 0 && i >= 3 ? (2 - i / 3) * spread : 0f, 0f);
			Apply();
			return this;
		}

		internal HandPoser Thumb(float under)
		{
			_bend[0].y = under;
			Apply();
			return this;
		}

		/// <summary>The fingers for the hand of an actor (the same rig).</summary>
		internal CutsceneActor.Finger[] For(Component owner)
		{
			var fingers = new List<CutsceneActor.Finger>();
			string side = _right ? "Right" : "Left";
			for (int i = 0; i < 15; i++)
			{
				var axis = i < 3 ? _thumbFlex : _rest.transform.forward * (_right ? -1f : 1f);
				fingers.Add(new CutsceneActor.Finger
				{
					Bone = Finger(owner.gameObject, $"{side}Hand{Names[i / 3]}{i % 3 + 1}"), Turn = Local(i),
					Axis = Quaternion.Inverse(_flat[i].rotation) * axis,
				});
			}
			return fingers.ToArray();
		}

		// The pad of a finger: from the last joint as far as that bone is long (a bit less than the one before it).
		private Vector3 Tip(int finger)
		{
			Vector3 a = ToHand(_bones[finger * 3 + 1].position), b = ToHand(_bones[finger * 3 + 2].position);
			var end = _bones[finger * 3 + 2].childCount > 0 ? ToHand(_bones[finger * 3 + 2].GetChild(0).position) : b + (b - a) * 0.8f;
			return Vector3.Lerp(b, end, 0.72f);
		}

		internal Vector3 Knuckle(int finger) => ToHand(_bones[finger * 3].position);

		/// <summary>The middle of a bar that lies in the bent fingers, across the palm.</summary>
		internal Vector3 Bar()
		{
			Vector3 k = (Knuckle(1) + Knuckle(2) + Knuckle(3)) / 3f;
			return k + new Vector3(0f, -BarRadius - 0.011f, 0.012f);
		}

		/// <summary>Three fingers round a pen that lies on the side of the hand, between the thumb and the index finger.</summary>
		/// <param name="ahead">From the pads of the fingers to the tip of the pen, m.</param>
		internal HandPoser Pen(float ahead)
		{
			Curl(new Vector3(18f, 18f, 18f), new Vector3(40f, 34f, 14f), new Vector3(48f, 46f, 22f), new Vector3(58f, 66f, 38f));
			Thumb(28f);
			var start = (Vector3[])_bend.Clone();
			// What may move: the thumb in all its ways, two joints of the index and of the middle finger and where the pen is.
			var x = new float[] { _bend[0].x, _bend[0].y, _bend[1].x, _bend[2].x, _bend[3].x, _bend[4].x, _bend[6].x, _bend[7].x };
			var x0 = (float[])x.Clone();
			float[] low = { -15f, -10f, 0f, 0f, 15f, 10f, 20f, 15f }, high = { 55f, 70f, 45f, 55f, 75f, 70f, 80f, 80f };
			Vector3 at = Vector3.zero, along = Vector3.forward;
			float Off()
			{
				_bend[0] = new Vector3(x[0], x[1], 0f);
				_bend[1].x = x[2];
				_bend[2].x = x[3];
				_bend[3].x = x[4];
				_bend[4].x = x[5];
				_bend[5].x = x[5] * 0.45f;
				_bend[6].x = x[6];
				_bend[7].x = x[7];
				_bend[8].x = x[7] * 0.5f;
				Apply();
				Vector3 t = Tip(0), i = Tip(1), m = Tip(2);
				// It rests over the base of the index finger and goes between the pads.
				Vector3 web = Vector3.Lerp(Knuckle(1), ToHand(_bones[4].position), 0.15f) + new Vector3(0.011f, 0.011f, 0f);
				at = (t + i + m) / 3f;
				along = (at - web).normalized;
				float off = 0f;
				const float finger = 0.0075f;
				Vector3 sum = Vector3.zero;
				foreach (var p in new[] { t, i, m })
				{
					var side = Vector3.ProjectOnPlane(p - at, along);
					float d = side.magnitude - PenRadius - finger, shift = Vector3.Dot(p - at, along);
					off += d * d * 4e6f + shift * shift * 0.25e6f;
					sum += side.normalized;
				}
				off += sum.sqrMagnitude * 18f + Mathf.Max(0f, Vector3.Angle(along, new Vector3(-0.1f, -0.72f, 0.7f)) - 12f) * 0.6f;
				for (int k = 0; k < x.Length; k++)
					off += (x[k] - x0[k]) * (x[k] - x0[k]) * 0.004f;
				return off;
			}
			float best = Off();
			for (float step = 12f; step > 0.4f; step *= 0.72f)
				for (int pass = 0; pass < 6; pass++)
					for (int k = 0; k < x.Length; k++)
						foreach (float way in new[] { -step, step })
						{
							float was = x[k];
							x[k] = Mathf.Clamp(was + way, low[k], high[k]);
							float off = Off();
							if (off < best)
								best = off;
							else
								x[k] = was;
						}
			Off();
			PenAlong = along;
			PenTip = at + along * ahead;
			Debug.Log($"[HandPoser] Pen in the {(_right ? "right" : "left")} hand of {_rest.name}: off by {best:0.0}, along {along:0.00}, bends {string.Join(" ", Array.ConvertAll(x, v => v.ToString("0")))}.");
			return this;
		}
	}
}
