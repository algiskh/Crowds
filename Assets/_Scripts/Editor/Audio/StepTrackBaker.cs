using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Fills a <see cref="StepTrack"/>: plays every clip of a controller on the model (Mixamo bones) and notes when a foot that was
	/// clearly off the ground comes down. Standing and falling clips give nothing or are left out.
	/// </summary>
	internal static class StepTrackBaker
	{
		private const float Fps = 60f;
		private const float Lift = 0.05f, Land = 0.02f, Slack = 0.01f; // off the ground / on it, shares of the hips' height
		private const float Stance = 0.2f; // s on the ground; a foot passing low under the body in mid-swing goes up again sooner

		internal static void Bake(GameObject root, Animator animator, AnimatorController controller)
		{
			var model = animator.gameObject;
			float hips = model.GetComponentsInChildren<Transform>(true).First(t => t.name.EndsWith("Hips")).position.y - root.transform.position.y;

			var track = root.TryGetComponent<StepTrack>(out var t) ? t : root.AddComponent<StepTrack>();
			var so = new SerializedObject(track);
			so.FindProperty("_animator").objectReferenceValue = animator;
			var states = so.FindProperty("_states");
			states.arraySize = 0;
			var log = new StringBuilder();
			var copy = Object.Instantiate(model); // the pose of the sampled clips must not get into the prefab
			try
			{
				copy.transform.SetPositionAndRotation(model.transform.position, model.transform.rotation);
				copy.transform.localScale = model.transform.lossyScale;
				var skin = copy.GetComponentInChildren<SkinnedMeshRenderer>(true);
				var soles = new[] { Sole(skin, "Left"), Sole(skin, "Right") };
				foreach (var child in controller.layers[0].stateMachine.states)
				{
					if (child.state.motion is not AnimationClip clip || child.state.name == "die")
						continue;
					var contacts = soles.SelectMany(f => Contacts(copy, clip, skin, f, hips)).OrderBy(c => c).ToList();
					if (contacts.Count == 0)
						continue;
					var entry = states.GetArrayElementAtIndex(states.arraySize++);
					entry.FindPropertyRelative("Name").stringValue = child.state.name;
					var list = entry.FindPropertyRelative("Contacts");
					list.arraySize = contacts.Count;
					for (int i = 0; i < contacts.Count; i++)
						list.GetArrayElementAtIndex(i).floatValue = contacts[i];
					log.Append($"\n{child.state.name} ({clip.length:0.00} s): {string.Join(", ", contacts.Select(c => (c * clip.length).ToString("0.00")))} s");
				}
			}
			finally
			{
				Object.DestroyImmediate(copy);
			}
			so.ApplyModifiedPropertiesWithoutUndo();
			Debug.Log($"[StepTrack] {controller.name}:{log}");
		}

		// The sole = the lowest vertex of the foot: a heel strike lands with the toes still up, so the bones don't tell.
		private static IEnumerable<float> Contacts(GameObject model, AnimationClip clip, SkinnedMeshRenderer skin, int[] sole, float hips)
		{
			int count = Mathf.Max(2, Mathf.RoundToInt(clip.length * Fps));
			var height = new float[count];
			var mesh = new Mesh();
			var vertices = new List<Vector3>();
			for (int i = 0; i < count; i++)
			{
				clip.SampleAnimation(model, clip.length * i / count);
				skin.BakeMesh(mesh, true);
				mesh.GetVertices(vertices);
				var matrix = skin.transform.localToWorldMatrix;
				height[i] = sole.Min(v => matrix.MultiplyPoint3x4(vertices[v]).y) / hips;
			}
			Object.DestroyImmediate(mesh);
			float low = height.Min();

			float Height(int i) => height[clip.isLooping ? (i + count) % count : Mathf.Clamp(i, 0, count - 1)] - low;
			bool Stays(int i) => Enumerable.Range(i, Mathf.RoundToInt(Stance * Fps)).All(k => Height(k) < Land + Slack);
			bool up = false;
			for (int i = clip.isLooping ? -count : 0; i < count; i++) // a loop: the state at its start comes from its end
			{
				if (Height(i) > Lift)
					up = true;
				else if (up && Height(i) < Land && Stays(i))
				{
					up = false;
					if (i >= 0)
						yield return i / (float)count;
				}
			}
		}

		// Vertices that follow the foot or its toes.
		private static int[] Sole(SkinnedMeshRenderer skin, string side)
		{
			var bones = skin.bones.Select(b => b != null && (b.name.Contains(side + "Foot") || b.name.Contains(side + "Toe"))).ToArray();
			var weights = skin.sharedMesh.boneWeights;
			return Enumerable.Range(0, weights.Length).Where(i => bones[weights[i].boneIndex0]).ToArray();
		}
	}
}
