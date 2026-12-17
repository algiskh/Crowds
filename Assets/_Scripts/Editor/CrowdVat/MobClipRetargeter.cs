using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Moves a clip from one Mixamo rig to another with the same bone names: both models stand in the T-pose, so every bone gets
	/// the world-space turn the source bone made from its rest pose; the hips' path is scaled by the hips' height. Arms and
	/// legs first take the source's rest direction (auto-rigged T-poses differ: drooping arms would end up in the belly);
	/// fingers the source lacks follow its index finger. The whole body is then lifted by its lowest vertex in each frame,
	/// so a fat belly lies on the floor, not in it. For a mob that lacks clips of its own (the fat boss).
	/// </summary>
	public static class MobClipRetargeter
	{
		private const float Fps = 30f;

		/// <param name="sourceModel">FBX with the source rig in its T-pose.</param>
		/// <param name="sourceClipFbx">FBX whose first clip is moved.</param>
		/// <param name="targetModel">FBX with the target rig and its skin.</param>
		/// <param name="clipPath">The .anim to write (overwritten in place).</param>
		public static AnimationClip Retarget(string sourceModel, string sourceClipFbx, string targetModel, string clipPath)
		{
			var motion = AssetDatabase.LoadAllAssetsAtPath(sourceClipFbx).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__"));
			return Retarget(sourceModel, motion, targetModel, clipPath, false);
		}

		/// <param name="keepAir">true = the lowest point follows the source's (a run keeps its airborne phase);
		/// false = the body touches the floor in every frame (a fall).</param>
		public static AnimationClip Retarget(string sourceModel, AnimationClip motion, string targetModel, string clipPath, bool keepAir)
		{
			var sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>(sourceModel);
			var targetAsset = AssetDatabase.LoadAssetAtPath<GameObject>(targetModel);
			if (sourceAsset == null || targetAsset == null || motion == null)
			{
				Debug.LogError($"[Retarget] Missing: {sourceModel}, the clip or {targetModel} ({clipPath}).");
				return null;
			}

			var source = Object.Instantiate(sourceAsset);
			var target = Object.Instantiate(targetAsset);
			var baked = new Mesh();
			try
			{
				source.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				target.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				var sourceBones = new Dictionary<string, Transform>();
				foreach (var t in source.GetComponentsInChildren<Transform>())
					sourceBones[t.name] = t;
				// Parents come before children in this order.
				var pairs = target.GetComponentsInChildren<Transform>()
					.Where(t => t != target.transform && t.name.StartsWith("mixamorig") && FindSource(t.name, sourceBones) != null)
					.Select(t => (from: FindSource(t.name, sourceBones), to: t))
					.Select(p => (p.from, p.to, fromRest: p.from.rotation, toRest: RestAlign(p.to, sourceBones) * p.to.rotation,
						path: AnimationUtility.CalculateTransformPath(p.to, target.transform))).ToList();
				var hips = pairs.First(p => p.to.name.EndsWith("Hips"));
				Vector3 fromHips = hips.from.position, toHips = hips.to.position;
				float ratio = toHips.y / fromHips.y;
				var skins = target.GetComponentsInChildren<SkinnedMeshRenderer>();
				var sourceSkins = source.GetComponentsInChildren<SkinnedMeshRenderer>();

				int frames = Mathf.CeilToInt(motion.length * Fps) + 1;
				var rotations = pairs.Select(_ => new Quaternion[frames]).ToArray();
				var positions = new Vector3[frames]; // world
				var lift = new float[frames];
				for (int f = 0; f < frames; f++)
				{
					motion.SampleAnimation(source, Mathf.Min(f / Fps, motion.length));
					for (int i = 0; i < pairs.Count; i++)
					{
						var p = pairs[i];
						p.to.rotation = p.from.rotation * Quaternion.Inverse(p.fromRest) * p.toRest;
						var local = p.to.localRotation;
						if (f > 0 && Quaternion.Dot(local, rotations[i][f - 1]) < 0f)
							local = new Quaternion(-local.x, -local.y, -local.z, -local.w);
						rotations[i][f] = local;
					}
					hips.to.position = positions[f] = toHips + (hips.from.position - fromHips) * ratio;
					lift[f] = (keepAir ? Lowest(sourceSkins, baked) * ratio : 0f) - Lowest(skins, baked);
				}

				var clip = new AnimationClip { frameRate = Fps };
				var keys = new AnimationCurve[3];
				for (int a = 0; a < 3; a++)
					keys[a] = new AnimationCurve();
				for (int f = 0; f < frames; f++)
				{
					float sum = 0f;
					int n = 0;
					for (int k = Mathf.Max(0, f - 1); k <= Mathf.Min(frames - 1, f + 1); k++, n++)
						sum += lift[k];
					var local = hips.to.parent.InverseTransformPoint(positions[f] + Vector3.up * (sum / n));
					for (int a = 0; a < 3; a++)
						keys[a].AddKey(new Keyframe(Mathf.Min(f / Fps, motion.length), local[a]));
				}
				string[] axes = { "x", "y", "z", "w" };
				for (int a = 0; a < 3; a++)
					clip.SetCurve(hips.path, typeof(Transform), "localPosition." + axes[a], keys[a]);
				for (int i = 0; i < pairs.Count; i++)
					for (int a = 0; a < 4; a++)
					{
						var curve = new AnimationCurve();
						for (int f = 0; f < frames; f++)
							curve.AddKey(new Keyframe(Mathf.Min(f / Fps, motion.length), rotations[i][f][a]));
						clip.SetCurve(pairs[i].path, typeof(Transform), "localRotation." + axes[a], curve);
					}
				clip.EnsureQuaternionContinuity();
				var settings = AnimationUtility.GetAnimationClipSettings(clip);
				settings.loopTime = AnimationUtility.GetAnimationClipSettings(motion).loopTime;
				AnimationUtility.SetAnimationClipSettings(clip, settings);

				var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
				clip.name = Path.GetFileNameWithoutExtension(clipPath);
				if (existing == null)
				{
					AssetDatabase.CreateAsset(clip, clipPath);
					existing = clip;
				}
				else
				{
					EditorUtility.CopySerialized(clip, existing);
					EditorUtility.SetDirty(existing);
					Object.DestroyImmediate(clip);
				}
				Debug.Log($"[Retarget] {clipPath}: {pairs.Count} bones, {frames} frames, {existing.length:0.00} s, hips ×{ratio:0.00}, " +
				          $"lift {lift.Min():0.00}..{lift.Max():0.00} m, at the end {lift[frames - 1]:0.00}");
				return existing;
			}
			finally
			{
				Object.DestroyImmediate(source);
				Object.DestroyImmediate(target);
				Object.DestroyImmediate(baked);
			}
		}

		// The same bone, or the index finger's one for the fingers a simpler hand rig doesn't have.
		private static Transform FindSource(string bone, Dictionary<string, Transform> bones)
		{
			if (bones.TryGetValue(bone, out var found))
				return found;
			foreach (var finger in new[] { "Middle", "Ring", "Pinky" })
				if (bone.Contains("Hand" + finger))
					return bones.TryGetValue(bone.Replace("Hand" + finger, "HandIndex"), out found) ? found : null;
			return null;
		}

		// The turn that brings a limb's rest direction to the source's; hands and fingers go with the forearm, the rest stays.
		private static Quaternion RestAlign(Transform bone, Dictionary<string, Transform> bones)
		{
			for (var t = bone; t != null; t = t.parent)
			{
				string side = t.name.Contains("Left") ? "Left" : t.name.Contains("Right") ? "Right" : null;
				if (side == null || t.name.EndsWith("Foot") || t.name.Contains("Toe") || t.name.EndsWith("Shoulder"))
					return Quaternion.identity;
				string part = t.name.Substring(t.name.IndexOf(side) + side.Length);
				string child = part == "Arm" ? "ForeArm" : part == "ForeArm" ? "Hand" : part == "UpLeg" ? "Leg" : part == "Leg" ? "Foot" : null;
				if (child == null)
					continue; // hand, fingers
				string prefix = t.name.Substring(0, t.name.Length - part.Length);
				var tip = t.Find(prefix + child);
				if (tip == null || !bones.TryGetValue(t.name, out var from) || !bones.TryGetValue(prefix + child, out var fromTip))
					return Quaternion.identity;
				return Quaternion.FromToRotation(tip.position - t.position, fromTip.position - from.position);
			}
			return Quaternion.identity;
		}

		private static float Lowest(SkinnedMeshRenderer[] skins, Mesh baked)
		{
			float lowest = float.MaxValue;
			foreach (var skin in skins)
			{
				skin.BakeMesh(baked, true);
				var matrix = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
				foreach (var v in baked.vertices)
					lowest = Mathf.Min(lowest, matrix.MultiplyPoint3x4(v).y);
			}
			return lowest;
		}
	}
}
