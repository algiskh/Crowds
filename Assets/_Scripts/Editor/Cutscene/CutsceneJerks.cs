using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Debug ▸ Measure Cutscene Jerks: walks through a cutscene in edit mode, 60 steps a second, and writes how fast the
	/// main bones of its characters go and where they jump → Temp/Previews/jerks.txt. The job is in <c>Temp/AgentBridge/jerks.txt</c>:
	/// <c>scene path|from|to</c>. The open scenes stay as they are. Docs/CutsceneFeature.md.
	/// </summary>
	public static class CutsceneJerks
	{
		private static readonly string[] Bones = { "Hips", "Spine2", "Head", "LeftForeArm", "RightForeArm", "LeftHand", "RightHand", "LeftFoot", "RightFoot" };

		[MenuItem("Tools/Crowds/Debug/Measure Cutscene Jerks")]
		private static void Run()
		{
			var job = File.ReadAllText("Temp/AgentBridge/jerks.txt").Trim().Split('|');
			float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
			float from = F(job[1]), to = F(job[2]);
			const float dt = 1f / 60f;
			var before = EditorSceneManager.GetActiveScene();
			bool open = before.path == job[0];
			var scene = open ? before : EditorSceneManager.OpenScene(job[0], OpenSceneMode.Additive);
			UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene); // the light of the cutscene goes into its own settings
			var text = new StringBuilder();
			try
			{
				var player = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<CutscenePlayer>(true)).First(p => p != null);
				var actors = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<CutsceneActor>(true)).Where(a => CutsceneCharacters.Bone(a.gameObject, "Head")).ToArray();
				var track = new Dictionary<(CutsceneActor, string), List<Vector3>>();
				for (float t = from; t <= to; t += dt)
				{
					player.Evaluate(t);
					foreach (var a in actors)
						foreach (string b in Bones)
						{
							if (!track.TryGetValue((a, b), out var list))
								track[(a, b)] = list = new List<Vector3>();
							list.Add(a.isActiveAndEnabled ? CutsceneCharacters.Bone(a.gameObject, b).position : Vector3.zero);
						}
				}
				foreach (var ((actor, bone), at) in track)
				{
					if (at.All(p => p == at[0]))
						continue;
					var speed = Enumerable.Range(1, at.Count - 1).Select(i => (at[i] - at[i - 1]).magnitude / dt).ToArray();
					text.Append($"{actor.name} {bone}: fastest {speed.Max():0.00} m/s at {from + speed.ToList().IndexOf(speed.Max()) * dt:0.00}; each 0.2 s:");
					for (int i = 0; i < speed.Length; i += 12)
						text.Append($" {speed.Skip(i).Take(12).Max():0.00}");
					// A jump: much faster than right before and right after.
					var jumps = Enumerable.Range(1, speed.Length - 2).Where(i => speed[i] > 0.25f && speed[i] > 2.5f * Mathf.Max(speed[i - 1], speed[i + 1])).ToArray();
					text.AppendLine(jumps.Length > 0 ? " | JUMPS " + string.Join(" ", jumps.Select(i => $"{from + i * dt:0.00}")) : "");
				}
			}
			finally
			{
				if (!open)
				{
					UnityEngine.SceneManagement.SceneManager.SetActiveScene(before);
					EditorSceneManager.CloseScene(scene, true);
				}
			}
			Directory.CreateDirectory("Temp/Previews");
			File.WriteAllText("Temp/Previews/jerks.txt", text.ToString());
			Debug.Log($"[CutsceneJerks] {job[0]} {from}–{to} s written.");
		}
	}
}
