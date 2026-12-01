using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Renders every heavy mob prefab (skinned triangles above <see cref="MinTriangles"/>) in its bind pose
	/// (T-pose for Mixamo rigs) from several orthographic angles, as reference shots for remodelling.
	/// Output: &lt;project&gt;/Screenshots/MobTPose/&lt;Prefab&gt;/*.png + report.txt (tris/verts/bones/materials).
	/// Menu: Tools ▸ Crowds ▸ Capture Heavy Mobs T-Pose. Batch: -executeMethod Crowds.EditorTools.MobTPoseCapture.RunBatch
	/// </summary>
	public static class MobTPoseCapture
	{
		private const string PrefabFolder = "Assets/_Prefabs/Mobs";
		private const int MinTriangles = 5000;
		private const int Resolution = 2048;

		private static readonly (string name, Vector3 dir)[] Views =
		{
			("front", Vector3.forward),
			("back", Vector3.back),
			("left", Vector3.left),
			("right", Vector3.right),
			("three_quarter", new Vector3(0.7f, 0.25f, 0.7f)),
			("top", Vector3.up),
		};

		[MenuItem("Tools/Crowds/Capture Heavy Mobs T-Pose")]
		public static void Run()
		{
			var outRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots", "MobTPose"));
			Directory.CreateDirectory(outRoot);
			var report = new StringBuilder();
			report.AppendLine($"Mob prefabs in {PrefabFolder}; captured if skinned triangles > {MinTriangles}");
			report.AppendLine();

			foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
			{
				var path = AssetDatabase.GUIDToAssetPath(guid);
				if (Path.GetDirectoryName(path)?.Replace('\\', '/') != PrefabFolder) continue; // skip RAW/ etc.
				CaptureOne(path, outRoot, report);
			}

			File.WriteAllText(Path.Combine(outRoot, "report.txt"), report.ToString());
			Debug.Log($"[MobTPoseCapture] done → {outRoot}\n{report}");
		}

		public static void RunBatch()
		{
			try { Run(); EditorApplication.Exit(0); }
			catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
		}

		private static void CaptureOne(string prefabPath, string outRoot, StringBuilder report)
		{
			var root = PrefabUtility.LoadPrefabContents(prefabPath);
			try
			{
				var name = Path.GetFileNameWithoutExtension(prefabPath);
				var smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.sharedMesh != null).ToArray();
				int tris = smrs.Sum(s => (int)Enumerable.Range(0, s.sharedMesh.subMeshCount).Sum(i => (long)s.sharedMesh.GetIndexCount(i)) / 3);
				int verts = smrs.Sum(s => s.sharedMesh.vertexCount);
				var bones = smrs.SelectMany(s => s.bones).Where(b => b != null).Distinct().Count();
				var meshes = string.Join(", ", smrs.Select(s => $"{s.sharedMesh.name} ({AssetDatabase.GetAssetPath(s.sharedMesh)})").Distinct());
				var mats = smrs.SelectMany(s => s.sharedMaterials).Where(m => m != null).Distinct().ToArray();

				bool heavy = tris > MinTriangles;
				report.AppendLine($"{name}: {(heavy ? "CAPTURED" : "skipped")} — tris {tris}, verts {verts}, bones {bones}, materials {mats.Length}");
				report.AppendLine($"    mesh: {meshes}");
				foreach (var m in mats)
				{
					var texs = m.GetTexturePropertyNames().Select(p => (p, t: m.GetTexture(p))).Where(x => x.t != null)
						.Select(x => $"{x.p}={x.t.name} {x.t.width}x{x.t.height}");
					report.AppendLine($"    material {m.name}: {string.Join(", ", texs)}");
				}
				if (!heavy || smrs.Length == 0) return;

				root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
				foreach (var smr in smrs) ApplyBindPose(smr);
				foreach (var r in root.GetComponentsInChildren<Renderer>(true))
					r.enabled = r is SkinnedMeshRenderer smrR && smrR.sharedMesh != null;
				foreach (var c in root.GetComponentsInChildren<Canvas>(true)) c.enabled = false;
				foreach (var s in smrs) { s.gameObject.SetActive(true); s.updateWhenOffscreen = true; }
				ForceTPose(root.transform);
				ClayUntextured(smrs);

				var bounds = BakedBounds(smrs);
				var dir = Path.Combine(outRoot, name);
				Directory.CreateDirectory(dir);
				foreach (var (viewName, viewDir) in Views)
					Render(root.scene, bounds, viewDir.normalized, Path.Combine(dir, viewName + ".png"));
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		/// <summary>Puts bones back to the pose the mesh was skinned in: bone.world = smr.world * bindpose⁻¹.</summary>
		private static void ApplyBindPose(SkinnedMeshRenderer smr)
		{
			var bones = smr.bones;
			var bind = smr.sharedMesh.bindposes;
			if (bones == null || bind == null || bind.Length != bones.Length) return;
			var rootMatrix = smr.transform.localToWorldMatrix;
			var order = Enumerable.Range(0, bones.Length).Where(i => bones[i] != null)
				.OrderBy(i => Depth(bones[i])).ToArray(); // parents first, so children aren't moved afterwards
			foreach (var i in order)
			{
				var m = rootMatrix * bind[i].inverse;
				bones[i].SetPositionAndRotation(m.GetPosition(), m.rotation);
			}
		}

		private static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky" };

		/// <summary>
		/// Bind poses of the Tripo-rigged mobs are their sculpted "zombie" pose (arms forward), not a T-pose.
		/// Turns the model to face +Z (from the Mixamo shoulder line) and swings the arm/finger chains out sideways.
		/// </summary>
		private static void ForceTPose(Transform root)
		{
			var map = new Dictionary<string, Transform>();
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
			{
				var n = t.name;
				var colon = n.LastIndexOf(':');
				if (colon >= 0) n = n.Substring(colon + 1);
				map.TryAdd(n, t);
			}

			if (!map.TryGetValue("LeftArm", out var lArm) || !map.TryGetValue("RightArm", out var rArm)) return;

			var right = rArm.position - lArm.position;
			right.y = 0f;
			if (right.sqrMagnitude < 1e-6f) return;
			var forward = Vector3.Cross(right.normalized, Vector3.up);
			var turn = Quaternion.FromToRotation(forward, Vector3.forward);
			root.SetPositionAndRotation(turn * root.position, turn * root.rotation);

			foreach (var (side, dir) in new[] { ("Left", Vector3.left), ("Right", Vector3.right) })
			{
				var chain = new List<string> { side + "Arm", side + "ForeArm", side + "Hand", side + "HandMiddle1" };
				for (int i = 0; i + 1 < chain.Count; i++) Aim(map, chain[i], chain[i + 1], dir);
				foreach (var f in Fingers)
					for (int k = 1; k < 4; k++)
						Aim(map, $"{side}Hand{f}{k}", $"{side}Hand{f}{k + 1}", dir);
			}
		}

		private static void Aim(Dictionary<string, Transform> map, string bone, string child, Vector3 dir)
		{
			if (!map.TryGetValue(bone, out var a) || !map.TryGetValue(child, out var b)) return;
			var cur = b.position - a.position;
			if (cur.sqrMagnitude < 1e-8f) return;
			a.rotation = Quaternion.FromToRotation(cur, dir) * a.rotation;
		}

		/// <summary>Untextured materials (e.g. the glowing clown) are shown as neutral clay so the form reads.</summary>
		private static void ClayUntextured(IEnumerable<SkinnedMeshRenderer> smrs)
		{
			foreach (var smr in smrs)
			{
				var mats = smr.sharedMaterials;
				for (int i = 0; i < mats.Length; i++)
				{
					var m = mats[i];
					if (m == null || m.GetTexturePropertyNames().Any(p => m.GetTexture(p) != null)) continue;
					var clay = new Material(m);
					clay.DisableKeyword("_EMISSION");
					if (clay.HasProperty("_EmissionColor")) clay.SetColor("_EmissionColor", Color.black);
					if (clay.HasProperty("_BaseColor")) clay.SetColor("_BaseColor", new Color(0.8f, 0.78f, 0.75f));
					mats[i] = clay;
				}
				smr.sharedMaterials = mats;
			}
		}

		private static int Depth(Transform t) { int d = 0; while (t.parent != null) { t = t.parent; d++; } return d; }

		private static Bounds BakedBounds(IEnumerable<SkinnedMeshRenderer> smrs)
		{
			Bounds? b = null;
			var baked = new Mesh();
			foreach (var smr in smrs)
			{
				smr.BakeMesh(baked, true);
				var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
				foreach (var v in baked.vertices)
				{
					var w = m.MultiplyPoint3x4(v);
					if (b == null) b = new Bounds(w, Vector3.zero);
					else { var bb = b.Value; bb.Encapsulate(w); b = bb; }
				}
			}
			Object.DestroyImmediate(baked);
			return b ?? new Bounds(Vector3.up, Vector3.one * 2f);
		}

		private static void Render(UnityEngine.SceneManagement.Scene scene, Bounds bounds, Vector3 viewDir, string file)
		{
			var temp = new List<GameObject>();
			GameObject Make(string n)
			{
				var go = new GameObject(n);
				SceneManager.MoveGameObjectToScene(go, scene);
				temp.Add(go);
				return go;
			}

			void AddLight(Vector3 euler, float intensity)
			{
				var l = Make("light").AddComponent<Light>();
				l.type = LightType.Directional;
				l.intensity = intensity;
				l.shadows = LightShadows.None;
				l.transform.rotation = Quaternion.Euler(euler);
			}

			var camGo = Make("capture-cam");
			var cam = camGo.AddComponent<Camera>();
			cam.scene = scene;
			cam.orthographic = true;
			cam.clearFlags = CameraClearFlags.SolidColor;
			cam.backgroundColor = new Color(0.55f, 0.55f, 0.57f, 1f);
			cam.nearClipPlane = 0.01f;
			cam.farClipPlane = 100f;
			cam.allowHDR = false;

			float radius = bounds.extents.magnitude;
			var up = Mathf.Abs(Vector3.Dot(viewDir, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up;
			cam.transform.position = bounds.center + viewDir * (radius + 5f);
			cam.transform.rotation = Quaternion.LookRotation(-viewDir, up);

			// fit the ortho size to the projected bounds
			float maxX = 0f, maxY = 0f;
			for (int i = 0; i < 8; i++)
			{
				var c = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
				var local = cam.transform.InverseTransformPoint(c);
				maxX = Mathf.Max(maxX, Mathf.Abs(local.x));
				maxY = Mathf.Max(maxY, Mathf.Abs(local.y));
			}
			cam.orthographicSize = Mathf.Max(maxX, maxY) * 1.06f;

			// key / fill / rim, relative to the camera so every view is evenly lit
			var camRot = cam.transform.rotation.eulerAngles;
			AddLight(camRot + new Vector3(25f, -35f, 0f), 1.1f);
			AddLight(camRot + new Vector3(10f, 40f, 0f), 0.55f);
			AddLight(camRot + new Vector3(-20f, 180f, 0f), 0.4f);

			var rt = new RenderTexture(Resolution, Resolution, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
			var prev = RenderTexture.active;
			try
			{
				cam.targetTexture = rt;
				cam.Render();
				RenderTexture.active = rt;
				var tex = new Texture2D(Resolution, Resolution, TextureFormat.RGB24, false);
				tex.ReadPixels(new Rect(0, 0, Resolution, Resolution), 0, 0);
				tex.Apply();
				File.WriteAllBytes(file, tex.EncodeToPNG());
				Object.DestroyImmediate(tex);
			}
			finally
			{
				RenderTexture.active = prev;
				cam.targetTexture = null;
				rt.Release();
				Object.DestroyImmediate(rt);
				foreach (var go in temp) Object.DestroyImmediate(go);
			}
		}
	}
}
