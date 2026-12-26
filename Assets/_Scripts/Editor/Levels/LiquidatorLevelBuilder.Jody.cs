using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	// Jody at the wheel: her kneeling clip with the arms on a lug wrench, baked here (no IK in the game). See Docs/LiquidatorLevelFeature.md.
	public static partial class LiquidatorLevelBuilder
	{
		private const string WorkClipPath = "Assets/_Animations/Npc/WheelJody_Work.anim";
		private const float WrenchTop = 68f, WrenchBottom = 14f; // the handle over the horizontal, degrees: she pushes it down to her right
		private const float StrokeTime = 1.3f, StrokeShare = 0.55f; // s one stroke with the way back, share of the stroke itself
		private const float RightGrip = 0.33f, LeftGrip = 0.2f;    // m along the handle, before the scale of the character
		private const float LeanBack = 14f, LeanIn = 27f; // degrees of the back at the top and at the bottom of a stroke

		// The pivot is on the nut: the handle along +X, the socket along +Z (forward for her).
		private static Transform Wrench(Transform her, Vector3 nut)
		{
			var wrench = Child(her, "Wrench");
			wrench.position = nut;
			wrench.localRotation = Quaternion.Euler(0f, 0f, WrenchTop);
			Material steel = Surface("Tunnel_Guardrail"), red = Mat("PitStop_JackRed", new Color(0.85f, 0.05f, 0.03f), 0.1f, 0.5f, new Color(0.22f, 0.012f, 0.008f));
			void Part(string name, Material mat, Vector3 at, Quaternion turn, Vector3 size)
			{
				var part = Primitive(PrimitiveType.Cylinder, name, wrench, mat, Vector3.zero, Quaternion.identity, size);
				part.transform.SetLocalPositionAndRotation(at, turn);
				part.transform.localScale = size;
			}
			Part("Handle", steel, new Vector3(0.21f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.034f, 0.225f, 0.034f));
			Part("Grip", red, new Vector3(0.36f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.046f, 0.09f, 0.046f));
			Part("Socket", steel, new Vector3(0f, 0f, 0.07f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.06f, 0.09f, 0.06f));
			return wrench;
		}

		private static float WrenchAngle(float phase) => phase < StrokeShare
			? Mathf.Lerp(WrenchTop, WrenchBottom, Mathf.SmoothStep(0f, 1f, phase / StrokeShare))
			: Mathf.Lerp(WrenchBottom, WrenchTop, Mathf.SmoothStep(0f, 1f, (phase - StrokeShare) / (1f - StrokeShare)));

		// The kneeling clip, the back leaning into every stroke, both fists on the handle. The wrench turns by curves of the same clip.
		private static AnimationClip WorkClip(Animator jody, Transform wrench)
		{
			var source = CutsceneCharacters.Jody("Jody_Kneel");
			var go = Object.Instantiate(jody.gameObject, Vector3.zero, Quaternion.identity);
			go.transform.localScale = Vector3.one;
			var handler = new HumanPoseHandler(jody.avatar, go.transform);
			try
			{
				Transform B(string name) => CutsceneCharacters.Bone(go, name);
				var tool = go.transform.Find("Wrench");
				int strokes = Mathf.Max(1, Mathf.RoundToInt(source.length / StrokeTime)), count = Mathf.CeilToInt(source.length * 30f);
				var names = HumanTrait.MuscleName;
				var used = Enumerable.Range(0, names.Length).Where(i => (names[i].Contains("Arm") || names[i].Contains("Forearm") || names[i].Contains("Hand ") ||
					names[i].StartsWith("Spine")) && !names[i].Contains("Shoulder")).ToArray();
				var muscles = used.Select(_ => new Keyframe[count + 1]).ToArray();
				var turns = new[] { new Keyframe[count + 1], new Keyframe[count + 1], new Keyframe[count + 1], new Keyframe[count + 1] };
				var shift = new Vector3[count + 1];
				var tilt = new Quaternion[count + 1];
				HumanPose pose = new(), before = new();
				float miss = 0f;
				for (int i = 0; i <= count; i++)
				{
					float time = source.length * i / count, phase = Mathf.Repeat(strokes * (i / (float)count), 1f), angle = WrenchAngle(phase);
					source.SampleAnimation(go, time);
					handler.GetHumanPose(ref before);
					float push = Mathf.InverseLerp(WrenchTop, WrenchBottom, angle);
					B("Spine").rotation = Quaternion.AngleAxis(Mathf.Lerp(LeanBack, LeanIn, push), Vector3.right) * B("Spine").rotation;
					tool.localRotation = Quaternion.Euler(0f, 0f, angle);
					foreach (bool right in new[] { true, false })
						miss = Mathf.Max(miss, Grip(go, tool, right));
					handler.GetHumanPose(ref pose);
					for (int m = 0; m < used.Length; m++)
						muscles[m][i] = new Keyframe(time, pose.muscles[used[m]]);
					for (int k = 0; k < 4; k++)
						turns[k][i] = new Keyframe(time, tool.localRotation[k]);
					shift[i] = pose.bodyPosition - before.bodyPosition;
					tilt[i] = pose.bodyRotation * Quaternion.Inverse(before.bodyRotation);
				}

				var clip = new AnimationClip { name = "WheelJody_Work", frameRate = 30f };
				void Curve(EditorCurveBinding binding, Keyframe[] keys)
				{
					var curve = new AnimationCurve(keys);
					for (int i = 0; i < keys.Length; i++)
						curve.SmoothTangents(i, 0f);
					AnimationUtility.SetEditorCurve(clip, binding, curve);
				}
				var bindings = AnimationUtility.GetCurveBindings(source);
				var old = bindings.Where(b => b.path == "").ToDictionary(b => b.propertyName, b => AnimationUtility.GetEditorCurve(source, b));
				var replaced = new HashSet<string>(used.Select(m => names[m]));
				foreach (var binding in bindings.Where(b => b.path == ""))
				{
					string name = binding.propertyName;
					if (replaced.Contains(name) || name.StartsWith("LeftHandT") || name.StartsWith("RightHandT") || name.StartsWith("LeftHandQ") || name.StartsWith("RightHandQ"))
						continue;
					if (name.StartsWith("RootT.") || name.StartsWith("RootQ."))
					{
						int axis = "xyzw".IndexOf(name[^1]);
						Curve(binding, Enumerable.Range(0, count + 1).Select(i =>
						{
							float time = source.length * i / count;
							if (name[4] == 'T')
								return new Keyframe(time, old[name].Evaluate(time) + shift[i][axis]);
							var was = new Quaternion(old["RootQ.x"].Evaluate(time), old["RootQ.y"].Evaluate(time), old["RootQ.z"].Evaluate(time), old["RootQ.w"].Evaluate(time));
							return new Keyframe(time, (tilt[i] * was)[axis]);
						}).ToArray());
					}
					else if (name.Contains("Hand.") && name.EndsWith("Stretched")) // fists
						AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, source.length, name.Contains("Thumb") ? -0.3f : -0.75f));
					else
						AnimationUtility.SetEditorCurve(clip, binding, old[name]);
				}
				for (int m = 0; m < used.Length; m++)
					Curve(EditorCurveBinding.FloatCurve("", typeof(Animator), names[used[m]]), muscles[m]);
				for (int k = 0; k < 4; k++)
					Curve(EditorCurveBinding.FloatCurve("Wrench", typeof(Transform), "m_LocalRotation." + "xyzw"[k]), turns[k]);
				var settings = AnimationUtility.GetAnimationClipSettings(source);
				settings.startTime = 0f;
				settings.stopTime = source.length;
				settings.loopTime = true;
				AnimationUtility.SetAnimationClipSettings(clip, settings);

				// What the muscles made of it: the fists must still be on the handle, the feet where they were.
				float off = 0f, feet = 0f;
				for (int i = 0; i <= count; i += 3)
				{
					float time = source.length * i / count;
					source.SampleAnimation(go, time);
					Vector3 foot = B("LeftFoot").position, other = B("RightFoot").position;
					clip.SampleAnimation(go, time);
					feet = Mathf.Max(feet, (B("LeftFoot").position - foot).magnitude, (B("RightFoot").position - other).magnitude);
					foreach (bool right in new[] { true, false })
						off = Mathf.Max(off, (Palm(go, right) - Handle(tool, right)).magnitude);
				}
				Debug.Log($"{Log} Jody's work: {source.length:0.00} s, {strokes} strokes, out of reach by {miss:0.000} m, fists off the handle by {off:0.000} m, feet moved {feet:0.000} m; " +
				          $"shoulder {B("RightArm").position:F2}, nut {tool.localPosition:F2}");

				var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(WorkClipPath);
				if (existing == null)
				{
					AssetDatabase.CreateAsset(clip, WorkClipPath);
					return clip;
				}
				EditorUtility.CopySerialized(clip, existing);
				EditorUtility.SetDirty(existing);
				return existing;
			}
			finally
			{
				handler.Dispose();
				Object.DestroyImmediate(go);
			}
		}

		private static Vector3 Handle(Transform tool, bool right) => tool.TransformPoint(new Vector3(right ? RightGrip : LeftGrip, 0f, 0f));

		// The middle of the fist: from the wrist to the knuckles and a little into the palm.
		private static Vector3 Palm(GameObject go, bool right)
		{
			var (along, thumb, length) = Hand(go, right);
			return CutsceneCharacters.Bone(go, (right ? "Right" : "Left") + "Hand").position + along * (length * 0.95f) + PalmOf(along, thumb, right) * 0.03f;
		}

		private static Vector3 PalmOf(Vector3 along, Vector3 thumb, bool right) => right ? Vector3.Cross(along, thumb) : Vector3.Cross(thumb, along);

		private static (Vector3 along, Vector3 thumb, float length) Hand(GameObject go, bool right)
		{
			string side = right ? "Right" : "Left";
			Vector3 wrist = CutsceneCharacters.Bone(go, side + "Hand").position, knuckle = CutsceneCharacters.Bone(go, side + "HandMiddle1").position;
			var along = (knuckle - wrist).normalized;
			var thumb = Vector3.ProjectOnPlane(CutsceneCharacters.Bone(go, side + "HandIndex1").position - CutsceneCharacters.Bone(go, side + "HandPinky1").position, along).normalized;
			return (along, thumb, (knuckle - wrist).magnitude);
		}

		// Two bones to the handle, the back of the hand up, the elbow out and down. Returns how far the arm is too short.
		private static float Grip(GameObject go, Transform tool, bool right)
		{
			string side = right ? "Right" : "Left";
			Transform upper = CutsceneCharacters.Bone(go, side + "Arm"), lower = CutsceneCharacters.Bone(go, side + "ForeArm"), hand = CutsceneCharacters.Bone(go, side + "Hand");
			var bar = tool.right;
			Vector3 thumb = right ? -bar : bar, along = Vector3.ProjectOnPlane(new Vector3(right ? -0.1f : 0.25f, -0.25f, 1f), bar).normalized;
			var (nowAlong, nowThumb, length) = Hand(go, right);
			var turn = Quaternion.LookRotation(along, thumb) * Quaternion.Inverse(Quaternion.LookRotation(nowAlong, nowThumb)) * hand.rotation;
			Vector3 wrist = Handle(tool, right) - along * (length * 0.95f) - PalmOf(along, thumb, right) * 0.03f;

			Vector3 from = upper.position, way = wrist - from;
			float a = (lower.position - from).magnitude, b = (hand.position - lower.position).magnitude, d = Mathf.Min(way.magnitude, (a + b) * 0.995f);
			way.Normalize();
			var pole = Vector3.ProjectOnPlane(new Vector3(right ? 1f : -1f, -0.8f, 0f), way).normalized;
			float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
			Vector3 elbow = from + way * (a * cos) + pole * (a * Mathf.Sqrt(1f - cos * cos)), end = from + way * d;
			upper.rotation = Quaternion.FromToRotation(lower.position - from, elbow - from) * upper.rotation;
			lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, end - lower.position) * lower.rotation;
			hand.rotation = turn;
			return (wrist - end).magnitude;
		}

		/// <summary>Jody at the wheel in the built level, eight moments from near → Temp/Previews/PitStop_Repair.png (above the bare hub, below the new wheel).</summary>
		[MenuItem("Tools/Crowds/Debug/Render Pit Stop Repair")]
		public static void RenderRepair()
		{
			var view = PrefabPreviewRenderer.NewUtility(60f);
			try
			{
				var story = view.InstantiatePrefabInScene(Get<GameObject>(LevelPath)).GetComponent<WheelStory>();
				var clip = Get<AnimationClip>(WorkClipPath);
				story.Jody.transform.parent.SetPositionAndRotation(story.WorkPlace.position, story.WorkPlace.rotation);
				story.Wrench.SetActive(true);
				story.Jack.SetActive(true);
				story.VanBody.localPosition += Vector3.up * story.JackLift;
				story.VanBody.localRotation *= Quaternion.Euler(story.JackPose);
				foreach (var skin in story.Jody.GetComponentsInChildren<SkinnedMeshRenderer>())
					skin.forceMatrixRecalculationPerRender = true; // several poses in one frame
				const int w = 560, h = 520;
				var sheet = new Texture2D(w * 4, h * 2, TextureFormat.RGBA32, false);
				for (int i = 0; i < 8; i++)
				{
					story.NearWheel.SetActive(i >= 4);
					clip.SampleAnimation(story.Jody.gameObject, clip.length / Mathf.RoundToInt(clip.length / StrokeTime) * new[] { 0f, 0.2f, 0.35f, 0.55f }[i % 4]);
					// Her right, her left, from behind over the shoulder, about the game's camera.
					var from = i switch { 0 or 7 => new Vector3(2.3f, 1.3f, 0.5f), 1 or 6 => new Vector3(-2f, 1.4f, -0.9f), 2 or 5 => new Vector3(0.3f, 2.4f, -2f), _ => new Vector3(-2.6f, 4.4f, -2.8f) };
					var camera = view.camera.transform;
					camera.position = story.WorkPlace.TransformPoint(from);
					camera.LookAt(story.WorkPlace.position + Vector3.up * 0.75f);
					view.camera.fieldOfView = 36f;
					PrefabPreviewRenderer.Blit(view, sheet, i % 4 * w, (1 - i / 4) * h, w, h);
				}
				System.IO.Directory.CreateDirectory("Temp/Previews");
				PrefabPreviewRenderer.Save(sheet, "PitStop_Repair");
			}
			finally
			{
				view.Cleanup();
			}
		}
	}
}
