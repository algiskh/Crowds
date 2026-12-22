using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Makes a still pose out of a humanoid clip by turning its muscles until a measure on the posed body is right (the knee at a height, the
	/// face level). Used for people who sit (<see cref="RoofCutsceneBuilder"/>, <see cref="CounterCutsceneBuilder"/>). Docs/CutsceneFeature.md.
	/// </summary>
	internal sealed class SitPoser : IDisposable
	{
		private const string Folder = "Assets/_Animations/Cutscene/";
		private readonly AnimationClip _clip;
		private readonly GameObject _go;
		private readonly Vector3 _face;

		internal SitPoser(AnimationClip from, string name, string prefab)
		{
			_clip = Object.Instantiate(from);
			_clip.name = name;
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
			_go = Object.Instantiate(asset, Vector3.zero, Quaternion.identity);
			_face = Quaternion.Inverse(CutsceneCharacters.Bone(asset, "Head").rotation) * asset.transform.rotation * Vector3.forward;
			Sample();
		}

		public void Dispose() => Object.DestroyImmediate(_go);

		internal Transform Of(string bone) => CutsceneCharacters.Bone(_go, bone);
		internal Vector3 Face => Of("Head").rotation * _face;
		internal Vector3 Hips => _go.transform.InverseTransformPoint(Of("Hips").position);

		private void Sample() => _clip.SampleAnimation(_go, 0f);

		private EditorCurveBinding[] Root(string name, string axes) =>
			axes.Select(c => AnimationUtility.GetCurveBindings(_clip).First(b => b.propertyName == name + "." + c)).ToArray();

		private float At(EditorCurveBinding b) => AnimationUtility.GetEditorCurve(_clip, b).Evaluate(0f);

		/// <summary>The body as a whole leans by its root: straightening the spine alone would turn the hips and drop the legs.</summary>
		internal void Lean(Func<float> off)
		{
			var curves = Root("RootQ", "xyzw");
			var from = new Quaternion(At(curves[0]), At(curves[1]), At(curves[2]), At(curves[3]));
			Best(-70f, 70f, 1f, off, angle =>
			{
				var q = Quaternion.AngleAxis(angle, Vector3.right) * from;
				for (int i = 0; i < 4; i++)
					AnimationUtility.SetEditorCurve(_clip, curves[i], AnimationCurve.Constant(0f, _clip.length, q[i]));
			});
		}

		/// <summary>Shifts the muscles together until the measure is zero, or as near as it gets.</summary>
		internal void Fit(Func<float> off, params string[] muscles)
		{
			var curves = AnimationUtility.GetCurveBindings(_clip).Where(b => muscles.Contains(b.propertyName)).Select(b => (b, keys: AnimationUtility.GetEditorCurve(_clip, b).keys)).ToArray();
			if (curves.Length != muscles.Length)
				Debug.LogError($"[SitPoser] {_clip.name}: {curves.Length} of {muscles.Length} curves: {string.Join(", ", muscles)}.");
			Best(-1.5f, 1.5f, 0.05f, off, shift =>
			{
				foreach (var (b, keys) in curves)
					AnimationUtility.SetEditorCurve(_clip, b, new AnimationCurve(keys.Select(k => { k.value += shift; return k; }).ToArray()));
			});
		}

		private void Best(float from, float to, float step, Func<float> off, Action<float> set)
		{
			float best = 0f, least = float.MaxValue;
			for (float x = from; x <= to; x += step)
			{
				set(x);
				Sample();
				float error = Mathf.Abs(off());
				if (error < least)
					(least, best) = (error, x);
			}
			set(best);
			Sample();
		}

		/// <summary>Every joint of the fingers of both hands: 1 = straight, −1 = a fist.</summary>
		internal void Fingers(float stretched)
		{
			foreach (var b in AnimationUtility.GetCurveBindings(_clip))
				if (b.propertyName.Contains("Hand.") && b.propertyName.EndsWith("Stretched") && !b.propertyName.Contains("Thumb"))
					AnimationUtility.SetEditorCurve(_clip, b, AnimationCurve.Constant(0f, _clip.length, stretched));
			Sample();
		}

		/// <summary>Moves the body so that the hips are at a point of the character's own space: two poses on one seat.</summary>
		internal void HipsTo(Vector3 at)
		{
			var curves = Root("RootT", "xyz");
			float scale = _go.GetComponent<Animator>().humanScale;
			for (int pass = 0; pass < 3; pass++)
			{
				Vector3 off = (at - Hips) / scale;
				for (int i = 0; i < 3; i++)
					AnimationUtility.SetEditorCurve(_clip, curves[i], AnimationCurve.Constant(0f, _clip.length, At(curves[i]) + off[i]));
				Sample();
			}
		}

		/// <summary>The thighs level, the shins down.</summary>
		/// <param name="knee">Half the distance between the knees, m.</param>
		internal void Legs(float knee)
		{
			foreach (string side in new[] { "Left", "Right" })
			{
				Fit(() => Of(side + "Leg").position.y - Of(side + "UpLeg").position.y + 0.05f, side + " Upper Leg Front-Back");
				float x = side == "Left" ? -1f : 1f;
				Fit(() => Of(side + "Leg").position.x - Of("Hips").position.x - knee * x, side + " Upper Leg In-Out");
				Fit(() => Of(side + "Foot").position.x - Of("Hips").position.x - knee * 0.95f * x, side + " Upper Leg Twist In-Out");
				Fit(() => Of(side + "Foot").position.z - Of(side + "Leg").position.z - (side == "Left" ? 0.03f : -0.03f), side + " Lower Leg Stretch");
			}
		}

		/// <param name="straight">The cosine between the lower back and the whole back: 1 = a straight one.</param>
		/// <param name="lean">How far the head is ahead of the hips, m.</param>
		internal void Back(float straight, float lean)
		{
			Fit(() => Vector3.Dot((Of("Spine1").position - Of("Hips").position).normalized, (Of("Neck").position - Of("Hips").position).normalized) - straight, "Spine Front-Back", "Chest Front-Back");
			Lean(() => Of("Head").position.z - Of("Hips").position.z - lean);
		}

		/// <param name="look">The sine of the angle of the face: below zero looks down.</param>
		/// <param name="turn">The sine of its turn to the right.</param>
		internal void Head(float look, float turn = 0f)
		{
			Fit(() => Face.y - look, "Neck Nod Down-Up", "Head Nod Down-Up");
			Fit(() => Face.x - turn, "Neck Turn Left-Right", "Head Turn Left-Right");
		}

		internal AnimationClip Save()
		{
			string path = Folder + _clip.name + ".anim";
			var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
			if (existing == null)
			{
				AssetDatabase.CreateAsset(_clip, path);
				return _clip;
			}
			EditorUtility.CopySerialized(_clip, existing);
			return existing;
		}
	}
}
