using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Debug ▸ Render Prefab Previews — agent/dev check of props and level prefabs without a scene or Play mode.
	/// Reads <c>Temp/AgentBridge/preview.txt</c>, one job per line:
	/// <list type="bullet">
	/// <item><c>prop|Assets/…/X.prefab</c> — six views (3/4 front/back, side, front, top, game camera) → Temp/Previews/X.png.</item>
	/// <item><c>mob|Assets/…/MobConfig.asset</c> — the same for a mob in its bind pose with its Headwear on.</item>
	/// <item><c>anim|Assets/…/Mob.prefab|state</c> — twelve poses of an Animator state, seen from the side.</item>
	/// <item><c>fx|Assets/…/Effect.prefab[|scale]</c> — a particle effect at eight moments (0.05–1.6 s), 8 m apart.</item>
	/// <item><c>level|Assets/…/Level.prefab|x,z;x,z;…</c> — an orthographic top view of the whole level plus a game-camera
	/// view (pitch 47°, yaw −123°, like the scene camera, 14 m back) at each listed point → Temp/Previews/Level_*.png.</item>
	/// </list>
	/// <item><c>scene|Assets/…/X.unity|x,y,z,pitch,yaw,fov;…</c> — the scene's Main Camera as it stands (edit mode, only
	/// that scene drawn), plus one shot per listed pose → Temp/Previews/Scene_X_*.png.</item>
	/// Breakables can be shown destroyed with a <c>!debris</c> suffix on a prop line. Uses PreviewRenderUtility (no scene changes).
	/// </summary>
	public static class PrefabPreviewRenderer
	{
		private const string JobFile = "Temp/AgentBridge/preview.txt";
		private const string OutDir = "Temp/Previews";
		private const int TileW = 640, TileH = 420;

		private static readonly (float yaw, float pitch, bool ortho)[] PropViews =
		{
			(145f, 22f, false), (-35f, 22f, false), (90f, 0f, true), (180f, 0f, true), (180f, 89f, true), (-123f + 180f, 47f, false),
		};

		[MenuItem("Tools/Crowds/Debug/Render Prefab Previews")]
		public static void Run()
		{
			if (!File.Exists(JobFile))
			{
				Debug.LogWarning($"[PrefabPreview] {JobFile} not found.");
				return;
			}
			Directory.CreateDirectory(OutDir);
			foreach (var raw in File.ReadAllLines(JobFile))
			{
				var line = raw.Trim();
				if (line.Length == 0 || line.StartsWith("#"))
					continue;
				var parts = line.Split('|');
				bool debris = parts.Length > 1 && parts[1].EndsWith("!debris");
				string path = parts.Length > 1 ? parts[1].Replace("!debris", "") : "";
				if (parts[0] == "scene")
				{
					RenderScene(path, parts.Length > 2 ? parts[2] : "");
					continue;
				}
				if (parts[0] == "mob")
				{
					var mob = AssetDatabase.LoadAssetAtPath<MobConfig>(path);
					if (mob != null)
						RenderProp(mob.Prefab.gameObject, false, mob.Headwear);
					continue;
				}
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				if (prefab == null)
				{
					Debug.LogWarning($"[PrefabPreview] {path} not found.");
					continue;
				}
				if (parts[0] == "anim")
					RenderAnimation(prefab, parts[2]);
				else if (parts[0] == "fx")
					RenderEffect(prefab, parts.Length > 2 ? float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 1f);
				else if (parts[0] == "prop")
					RenderProp(prefab, debris);
				else if (parts[0] == "level")
					RenderLevel(prefab, parts.Length > 2 ? parts[2] : "");
			}
			Debug.Log($"[PrefabPreview] Written to {Path.GetFullPath(OutDir)}");
		}

		internal static PreviewRenderUtility NewUtility(float far)
		{
			var pru = new PreviewRenderUtility();
			var cam = pru.camera;
			cam.clearFlags = CameraClearFlags.SolidColor;
			cam.backgroundColor = new Color(0.32f, 0.34f, 0.37f);
			cam.nearClipPlane = 0.1f;
			cam.farClipPlane = far;
			pru.lights[0].intensity = 1.2f;
			pru.lights[0].transform.rotation = Quaternion.Euler(50f, -150f, 0f);
			pru.lights[1].intensity = 0.5f;
			pru.lights[1].transform.rotation = Quaternion.Euler(30f, 40f, 0f);
			pru.ambientColor = new Color(0.45f, 0.46f, 0.5f);
			return pru;
		}

		private static void RenderProp(GameObject prefab, bool debris, Headwear headwear = null)
		{
			var pru = NewUtility(200f);
			try
			{
				var go = pru.InstantiatePrefabInScene(prefab);
				if (debris)
				{
					foreach (Transform c in go.transform)
						if (c.name == "Intact") c.gameObject.SetActive(false);
						else if (c.name == "Debris") c.gameObject.SetActive(true);
				}
				if (headwear != null)
					pru.InstantiatePrefabInScene(headwear.gameObject).GetComponent<Headwear>().Fit(go.transform);
				var bounds = Bounds(go);
				float size = bounds.extents.magnitude;
				var sheet = new Texture2D(TileW * 3, TileH * 2, TextureFormat.RGBA32, false);
				for (int i = 0; i < PropViews.Length; i++)
				{
					var (yaw, pitch, ortho) = PropViews[i];
					var rot = Quaternion.Euler(pitch, yaw, 0f);
					var cam = pru.camera;
					cam.orthographic = ortho;
					cam.orthographicSize = size * 0.72f;
					cam.fieldOfView = 30f;
					float dist = ortho ? size * 4f : size / Mathf.Tan(15f * Mathf.Deg2Rad) * 1.05f;
					cam.transform.SetPositionAndRotation(bounds.center - rot * Vector3.forward * dist, rot);
					Blit(pru, sheet, (i % 3) * TileW, (1 - i / 3) * TileH, TileW, TileH);
				}
				Save(sheet, prefab.name + (debris ? "_debris" : ""));
			}
			finally
			{
				pru.Cleanup();
			}
		}

		private static void RenderAnimation(GameObject prefab, string state)
		{
			var pru = NewUtility(200f);
			try
			{
				var go = pru.InstantiatePrefabInScene(prefab);
				Animator animator = null;
				foreach (var a in go.GetComponentsInChildren<Animator>(true))
					if (a.runtimeAnimatorController != null)
						animator = a;
				AnimationClip clip = null;
				if (animator != null)
					foreach (var layer in ((UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController).layers)
						foreach (var s in layer.stateMachine.states)
							if (s.state.name == state)
								clip = s.state.motion as AnimationClip;
				if (clip == null)
				{
					Debug.LogWarning($"[PrefabPreview] {prefab.name}: no state '{state}'.");
					return;
				}
				const int cols = 6, rows = 2, w = 320, h = 420;
				var sheet = new Texture2D(w * cols, h * rows, TextureFormat.RGBA32, false);
				var rot = Quaternion.Euler(12f, 115f, 0f);
				var cam = pru.camera;
				cam.orthographic = true;
				cam.orthographicSize = 1.5f;
				cam.transform.SetPositionAndRotation(go.transform.position + Vector3.up * 1.1f - rot * Vector3.forward * 12f, rot);
				var skin = animator.GetComponentInChildren<SkinnedMeshRenderer>(true);
				var baked = new Mesh();
				var view = new GameObject("Baked", typeof(MeshFilter), typeof(MeshRenderer));
				view.GetComponent<MeshFilter>().sharedMesh = baked;
				view.GetComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
				pru.AddSingleGO(view);
				skin.enabled = false;
				for (int i = 0; i < cols * rows; i++)
				{
					// The preview doesn't re-skin between two renders of one frame: draw a baked mesh instead.
					clip.SampleAnimation(animator.gameObject, clip.length * i / (cols * rows));
					skin.BakeMesh(baked, true);
					view.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
					Blit(pru, sheet, i % cols * w, (rows - 1 - i / cols) * h, w, h);
				}
				Save(sheet, prefab.name + "_" + state);
			}
			finally
			{
				pru.Cleanup();
			}
		}

		// One copy per moment, all in one shot: particles don't update between two renders of one frame.
		private static void RenderEffect(GameObject prefab, float scale)
		{
			const float pitch = 8f;
			float[] times = { 0.05f, 0.15f, 0.3f, 0.45f, 0.65f, 0.9f, 1.2f, 1.6f };
			var pru = NewUtility(200f);
			try
			{
				for (int i = 0; i < times.Length; i++)
				{
					var go = pru.InstantiatePrefabInScene(prefab);
					go.transform.localScale *= scale;
					go.transform.position = new Vector3((i % 4 - 1.5f) * pitch, 0f, (0.5f - i / 4) * pitch * 1.3f);
					foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
					{
						var main = ps.main;
						main.scalingMode = ParticleSystemScalingMode.Hierarchy;
						ps.useAutoRandomSeed = false;
						ps.Simulate(times[i], false, true);
					}
				}
				var cam = pru.camera;
				cam.orthographic = true;
				cam.orthographicSize = pitch * 1.35f;
				var rot = Quaternion.Euler(50f, 0f, 0f);
				cam.transform.SetPositionAndRotation(-(rot * Vector3.forward) * 60f, rot);
				var sheet = new Texture2D(1600, 1080, TextureFormat.RGBA32, false);
				Blit(pru, sheet, 0, 0, 1600, 1080);
				Save(sheet, "fx_" + prefab.name);
			}
			finally
			{
				pru.Cleanup();
			}
		}

		private static void RenderLevel(GameObject prefab, string points)
		{
			var pru = NewUtility(600f);
			try
			{
				var go = pru.InstantiatePrefabInScene(prefab);
				var bounds = Bounds(go);
				var cam = pru.camera;
				// Top view (screen up = −X like the game): ortho, fits the level.
				cam.orthographic = true;
				const int topW = 1600, topH = 1200;
				cam.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.z * topH / topW) * 1.02f;
				var top = Quaternion.Euler(90f, -90f, 0f);
				cam.transform.SetPositionAndRotation(bounds.center + Vector3.up * 200f, top);
				var tex = new Texture2D(topW, topH, TextureFormat.RGBA32, false);
				Blit(pru, tex, 0, 0, topW, topH);
				Save(tex, prefab.name + "_top");

				var list = new List<Vector3>();
				foreach (var p in points.Split(';'))
				{
					var xz = p.Split(',');
					if (xz.Length == 2 && float.TryParse(xz[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) &&
					    float.TryParse(xz[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
						list.Add(new Vector3(x, -0.5f, z));
				}
				if (list.Count == 0)
					return;
				int cols = Mathf.Min(3, list.Count), rows = (list.Count + cols - 1) / cols;
				var sheet = new Texture2D(TileW * cols, TileH * rows, TextureFormat.RGBA32, false);
				var rot = Quaternion.Euler(46.9f, -123.075f, 0f);
				cam.orthographic = false;
				cam.fieldOfView = 60f;
				for (int i = 0; i < list.Count; i++)
				{
					cam.transform.SetPositionAndRotation(list[i] - rot * Vector3.forward * 16.5f, rot);
					Blit(pru, sheet, (i % cols) * TileW, (rows - 1 - i / cols) * TileH, TileW, TileH);
				}
				Save(sheet, prefab.name + "_game");
			}
			finally
			{
				pru.Cleanup();
			}
		}

		private static Bounds Bounds(GameObject go)
		{
			var bounds = new Bounds(go.transform.position, Vector3.zero);
			foreach (var r in go.GetComponentsInChildren<Renderer>())
				bounds.Encapsulate(r.bounds);
			return bounds;
		}

		internal static void Blit(PreviewRenderUtility pru, Texture2D sheet, int x, int y, int w, int h)
		{
			pru.BeginStaticPreview(new Rect(0, 0, w, h));
			pru.Render(true);
			var tex = pru.EndStaticPreview();
			Color[] px;
			if (tex.width == w && tex.height == h)
				px = tex.GetPixels();
			else
			{
				px = new Color[w * h];
				for (int j = 0; j < h; j++)
					for (int i = 0; i < w; i++)
						px[j * w + i] = tex.GetPixelBilinear((i + 0.5f) / w, (j + 0.5f) / h);
			}
			sheet.SetPixels(x, y, w, h, px);
			Object.DestroyImmediate(tex);
		}

		private static void RenderScene(string path, string poses)
		{
			var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
			bool wasOpen = scene.IsValid() && scene.isLoaded;
			if (!wasOpen)
				scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
			try
			{
				Camera camera = null;
				foreach (var root in scene.GetRootGameObjects())
					if (root.name == "Main Camera")
						camera = root.GetComponent<Camera>();
				if (camera == null)
				{
					Debug.LogWarning($"[PrefabPreview] {path}: no Main Camera.");
					return;
				}
				var t = camera.transform;
				var (pos, rot, fov, oldScene) = (t.position, t.rotation, camera.fieldOfView, camera.scene);
				string name = Path.GetFileNameWithoutExtension(path);
				var shots = new List<(Vector3 pos, Quaternion rot, float fov)> { (pos, rot, fov) };
				foreach (var pose in poses.Split(';'))
				{
					var v = pose.Split(',');
					if (v.Length < 6)
						continue;
					float F(int i) => float.Parse(v[i], System.Globalization.CultureInfo.InvariantCulture);
					shots.Add((new Vector3(F(0), F(1), F(2)), Quaternion.Euler(F(3), F(4), 0f), F(5)));
				}
				var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
				try
				{
					camera.scene = scene;
					camera.targetTexture = rt;
					for (int i = 0; i < shots.Count; i++)
					{
						t.SetPositionAndRotation(shots[i].pos, shots[i].rot);
						camera.fieldOfView = shots[i].fov;
						camera.Render();
						RenderTexture.active = rt;
						var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
						tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
						RenderTexture.active = null;
						Save(tex, $"Scene_{name}_{i}");
					}
				}
				finally
				{
					camera.targetTexture = null;
					camera.scene = oldScene;
					t.SetPositionAndRotation(pos, rot);
					camera.fieldOfView = fov;
					Object.DestroyImmediate(rt);
				}
			}
			finally
			{
				if (!wasOpen)
					UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, removeScene: true);
			}
		}

		internal static void Save(Texture2D tex, string name)
		{
			tex.Apply();
			File.WriteAllBytes($"{OutDir}/{name}.png", tex.EncodeToPNG());
			Object.DestroyImmediate(tex);
		}
	}
}
