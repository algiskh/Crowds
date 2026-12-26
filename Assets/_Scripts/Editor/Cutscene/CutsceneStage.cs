using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// What every builder of a story cutscene does the same way: a scene next to the open one, lines that make the timing, people who
	/// are put somewhere at a moment, camera shots, the player. Used by <see cref="KeysCutsceneBuilder"/> and
	/// <see cref="DoseCutsceneBuilder"/>. Docs/CutsceneFeature.md.
	/// </summary>
	internal sealed class CutsceneStage
	{
		internal readonly List<CutsceneActor> Actors = new();
		internal readonly List<CutsceneMover> Movers = new();
		internal readonly List<CutscenePlayer.Line> Lines = new();
		internal readonly List<CutscenePlayer.Noise> Noises = new();
		internal readonly SoftMesh Soft;
		internal readonly Transform Outside;
		internal readonly CutscenePlayer Player;
		internal readonly SerializedObject Data;
		internal float Clock;

		private readonly string _path, _log;
		private readonly UnityEngine.SceneManagement.Scene _open, _scene;
		private readonly bool _replace;
		private readonly SerializedProperty _shots;
		private readonly Transform _marks;
		private float _shown; // where the last shot ended

		private CutsceneStage(string path, string log, string meshes, UnityEngine.SceneManagement.Scene open, bool replace)
		{
			(_path, _log, _open, _replace) = (path, log, open, replace);
			_scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replace ? NewSceneMode.Single : NewSceneMode.Additive);
			EditorSceneManager.SetActiveScene(_scene);
			Soft = SoftMesh.Begin(meshes);
			Outside = new GameObject("Outside").transform;
			_marks = new GameObject("Camera marks").transform;
			Player = new GameObject("Cutscene").AddComponent<CutscenePlayer>();
			Data = new SerializedObject(Player);
			_shots = Data.FindProperty("_shots");
			_shots.arraySize = 0;
		}

		/// <summary>Next to the open scene, which stays as it is; only this very scene, or an untitled one, is replaced. Null = the user said no.</summary>
		internal static CutsceneStage Begin(string path, string log, string meshes)
		{
			// What a build that failed half way has left next to the open scene.
			for (int i = EditorSceneManager.sceneCount - 1; i >= 0 && EditorSceneManager.sceneCount > 1; i--)
			{
				var left = EditorSceneManager.GetSceneAt(i);
				if (string.IsNullOrEmpty(left.path) && left.GetRootGameObjects().Any(o => o.name == "Camera marks"))
					EditorSceneManager.CloseScene(left, true);
			}
			var open = EditorSceneManager.GetActiveScene();
			bool replace = open.path == path || string.IsNullOrEmpty(open.path);
			if (replace && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return null;
			return new CutsceneStage(path, log, meshes, open, replace);
		}

		// ------------------------------------------------------------------ script

		internal void Pause(float seconds) => Clock += seconds;

		/// <summary>A line as long as it takes to read it, then a breath. Returns when it is said.</summary>
		internal Vector2 Say(bool jody, string ru, string en)
		{
			float length = Mathf.Max(1.35f, 0.8f + Mathf.Max(ru.Length, en.Length) / 19f), from = Clock;
			Lines.Add(new CutscenePlayer.Line
			{
				Speaker = jody ? "ДЖОДИ" : "РЭЙ", SpeakerEn = jody ? "JODY" : "RAY", Color = jody ? new Color(1f, 0.45f, 0.5f) : new Color(0.45f, 0.85f, 1f),
				Text = ru, TextEn = en, From = from, To = from + length,
			});
			Clock += length + 0.25f;
			return new Vector2(from, from + length);
		}

		internal void Sound(string file, float time, float volume)
		{
			string path = file.StartsWith("Assets/") ? file : "Assets/_Sounds/Cutscene/" + file;
			var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
			if (clip == null)
				Debug.LogError($"{_log} No sound {path}.");
			Noises.Add(new CutscenePlayer.Noise { Clip = clip, Time = time, Volume = volume });
		}

		// ------------------------------------------------------------------ people

		internal sealed class Person
		{
			internal CutsceneActor Actor;
			internal string Prefab;
			internal readonly List<CutsceneMover.Key> Keys = new();
			internal readonly List<CutsceneActor.Cue> Cues = new();

			internal Transform Bone(string name) => CutsceneCharacters.Bone(Actor.gameObject, name);

			/// <summary>Is there from this moment on, behind a change of the shot, doing this.</summary>
			internal void Put(float time, Vector3 at, float yaw, CutsceneActor.Cue cue)
			{
				Keys.Add(K(time, at, new Vector3(0f, yaw, 0f), cut: Keys.Count > 0));
				cue.Time = time;
				Cues.Add(cue);
			}

			/// <summary>The body as it is at the beginning of a cue: to measure where its hands and thighs are.</summary>
			internal void Sample(Vector3 at, float yaw, CutsceneActor.Cue cue)
			{
				var t = Actor.transform;
				cue.Clip.SampleAnimation(Actor.gameObject, cue.From);
				t.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
			}
		}

		internal Person Cast(Transform parent, string prefab, string name, float scale = 1f)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), parent);
			go.name = name;
			go.transform.localScale *= scale;
			var actor = go.GetComponent<CutsceneActor>();
			Actors.Add(actor);
			return new Person { Actor = actor, Prefab = prefab };
		}

		/// <summary>Writes the keys and the cues down.</summary>
		internal CutsceneMover Done(Person who, Vector2 shown = default)
		{
			who.Actor.Cues = who.Cues.ToArray();
			var mover = Move(who.Actor.transform, who.Keys.ToArray());
			mover.Shown = shown;
			who.Actor.transform.SetLocalPositionAndRotation(who.Keys[0].Position, Quaternion.Euler(who.Keys[0].Euler));
			PrefabUtility.RecordPrefabInstancePropertyModifications(who.Actor);
			return mover;
		}

		internal CutsceneMover Move(Component thing, params CutsceneMover.Key[] keys)
		{
			var mover = thing.gameObject.AddComponent<CutsceneMover>();
			mover.Keys = keys;
			Movers.Add(mover);
			return mover;
		}

		internal void Show(Component thing, float from, float to) => Move(thing).Shown = new Vector2(from, to);

		/// <summary>Comes walking into its place at the pace of the clip, seen from a moment on; then stands there.</summary>
		internal void Walk(Person who, float seen, float stop, Vector3 place, Vector3 way, float yaw, AnimationClip walk, float rate, CutsceneActor.Cue stand, string steps, int variants, float volume)
		{
			var landings = new List<float>();
			float pace = CutsceneCharacters.Stride(who.Actor.gameObject, walk, landings, rate);
			const float brake = 0.45f;
			way = way.normalized;
			Vector3 halt = place - way * (pace * brake * 0.5f), turn = new(0f, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 0f);
			CutsceneMover.Key Step(float time) => K(time, halt - way * (pace * (stop - brake - time)), turn, go: true);
			var first = Step(seen);
			first.Cut = who.Keys.Count > 0;
			who.Keys.Add(first);
			who.Keys.Add(Step(Mathf.Lerp(seen, stop - brake, 0.5f)));
			who.Keys.Add(Step(stop - brake));
			who.Keys.Add(K(stop, place, turn));
			who.Keys.Add(K(stop + 0.7f, place, new Vector3(0f, turn.y + Mathf.DeltaAngle(turn.y, yaw), 0f), true));
			who.Cues.Add(new CutsceneActor.Cue { Clip = walk, Time = seen, Rate = rate });
			stand.Time = stop - brake;
			stand.Fade = 0.55f;
			who.Cues.Add(stand);
			int n = 0;
			for (float loop = seen; loop < stop; loop += walk.length / rate)
				foreach (float landing in landings)
					if (loop + landing < stop)
						Sound($"Assets/_Sounds/Footsteps/{steps}_{n++ % variants + 1:00}.wav", loop + landing, volume);
		}

		/// <summary>A place for a wrist: where it is, where the fingers point, where the back of the hand looks (all in the axes of <paramref name="frame"/>).</summary>
		internal static Transform Spot(Transform parent, string name, Transform frame, Vector3 at, Vector3 fingers, Vector3 back, string whose, bool right)
		{
			var spot = Child(parent, name);
			spot.SetPositionAndRotation(frame.TransformPoint(at), frame.rotation * Quaternion.LookRotation(fingers, back) * NightShiftCutsceneBuilder.HandRest(whose, right));
			return spot;
		}

		/// <param name="bend">How far the fingers are closed: 0.35 = nearly flat, 1.5 = half a fist.</param>
		internal static void Hand(Person who, Transform spot, bool right, float from, float fade, float to, float bend, Vector3 elbow = default, bool atOnce = false, bool lean = false, bool drop = false) =>
			who.Actor.AddHold(spot, who.Bone(right ? "RightHand" : "LeftHand"), Vector3.zero, Quaternion.identity, from, fade, to, atOnce, elbow,
				CounterCutsceneBuilder.Relaxed(who.Actor, who.Prefab, right, bend), default, lean, drop);

		/// <summary>A clip stopped at a moment: a pose that <see cref="SitPoser"/> can work on.</summary>
		internal static AnimationClip Freeze(AnimationClip clip, float time)
		{
			var still = Object.Instantiate(clip);
			foreach (var b in AnimationUtility.GetCurveBindings(clip))
				AnimationUtility.SetEditorCurve(still, b, AnimationCurve.Constant(0f, clip.length, AnimationUtility.GetEditorCurve(clip, b).Evaluate(time)));
			return still;
		}

		// ------------------------------------------------------------------ things

		internal GameObject Box(string name, Transform parent, Material m, Vector3 at, Vector3 size, float radius, Vector3 euler = default)
		{
			var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
			go.transform.SetParent(parent, false);
			go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(euler));
			go.GetComponent<MeshFilter>().sharedMesh = Soft.RoundedBox(size, radius);
			go.GetComponent<MeshRenderer>().sharedMaterial = m;
			return go;
		}

		internal static GameObject Rod(string name, Transform parent, Material m, Vector3 a, Vector3 b, float thickness) =>
			Primitive(PrimitiveType.Cylinder, name, parent, m, (a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a), new Vector3(thickness, (b - a).magnitude, thickness));

		internal static GameObject Plate(string name, Transform parent, Material m, Vector3 at, Quaternion turn, float w, float h)
		{
			var go = Primitive(PrimitiveType.Quad, name, parent, m, at, turn, new Vector3(w, h, 1f));
			go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			return go;
		}

		internal static Material Glow(string name, Color color)
		{
			var m = Own(name, "Universal Render Pipeline/Unlit");
			m.SetColor("_BaseColor", color);
			EditorUtility.SetDirty(m);
			return m;
		}

		/// <summary>The level as a set, without the game in it.</summary>
		internal Transform Level(string path, params string[] without)
		{
			var set = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), Outside);
			if (set.TryGetComponent<NightLighting>(out var night))
				night.enabled = false; // the light is the cutscene's
			foreach (string group in new[] { "Mission", "SpawnPoints", "StageLoot", "AmmoFallbackPoints" }.Concat(without))
			{
				var t = set.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == group);
				if (t != null)
					t.gameObject.SetActive(false);
			}
			return set.transform;
		}

		// ------------------------------------------------------------------ light, camera

		internal static Light Sun(string name, Quaternion turn, Color color, float intensity)
		{
			var light = new GameObject(name).AddComponent<Light>();
			light.type = LightType.Directional;
			light.transform.rotation = turn;
			light.color = color;
			light.intensity = intensity;
			light.shadows = LightShadows.Soft;
			return light;
		}

		internal static Material Sky(string name, Color horizon, Color zenith)
		{
			var m = Own(name, "Crowds/Night Sky");
			m.SetColor("_Zenith", zenith);
			m.SetColor("_Horizon", horizon);
			m.SetColor("_Fire", Color.black);
			m.SetVector("_FireDir", new Vector4(0.3f, 0f, 1f, 0f));
			m.SetFloat("_FireSize", 0.8f);
			m.SetFloat("_Stars", 0f);
			EditorUtility.SetDirty(m);
			return m;
		}

		internal Transform Mark(string name, Vector3 position, Vector3 target)
		{
			var t = Child(_marks, name);
			t.SetPositionAndRotation(position, target == position ? Quaternion.identity : Quaternion.LookRotation(target - position));
			return t;
		}

		/// <summary>From the end of the shot before to <paramref name="to"/>; the points are world ones.</summary>
		internal void Shot(string name, float to, Vector3 at0, Vector3 look0, Vector3 at1, Vector3 look1, float fov0, float fov1, Vector3 focus, float sway = 0.2f)
		{
			int i = _shots.arraySize++;
			var s = _shots.GetArrayElementAtIndex(i);
			s.FindPropertyRelative("Name").stringValue = name;
			s.FindPropertyRelative("Duration").floatValue = to - _shown;
			s.FindPropertyRelative("From").objectReferenceValue = Mark($"{i + 1} {name} from", at0, look0);
			s.FindPropertyRelative("To").objectReferenceValue = Mark($"{i + 1} {name} to", at1, look1);
			s.FindPropertyRelative("FovFrom").floatValue = fov0;
			s.FindPropertyRelative("FovTo").floatValue = fov1;
			s.FindPropertyRelative("Focus").objectReferenceValue = Mark("Focus_" + name, focus, focus);
			s.FindPropertyRelative("Outside").boolValue = true;
			s.FindPropertyRelative("Sway").floatValue = sway;
			s.FindPropertyRelative("Hidden").objectReferenceValue = null;
			Debug.Assert(to > _shown, $"{_log} Shot {name} ends before it begins.");
			_shown = to;
		}

		/// <summary>Through black: time passes.</summary>
		internal void Dip(float time)
		{
			var dips = Data.FindProperty("_dips");
			dips.GetArrayElementAtIndex(dips.arraySize++).floatValue = time;
		}

		internal void Ambient(Color sky, Color equator, Color ground, Color fog, float density)
		{
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.ExponentialSquared;
			RenderSettings.fogColor = fog;
			RenderSettings.fogDensity = density;
			Data.FindProperty("_outsideSky").colorValue = sky;
			Data.FindProperty("_outsideEquator").colorValue = equator;
			Data.FindProperty("_outsideGround").colorValue = ground;
		}

		/// <summary>Camera, picture, everything collected on the way; saves the scene and goes back to the one that was open.</summary>
		internal void Finish(Light sun, Material sky, float far, float finish, string background, float loudness)
		{
			RenderSettings.skybox = sky;
			RenderSettings.sun = sun;
			var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
			var camera = cameraObject.AddComponent<Camera>();
			cameraObject.AddComponent<AudioListener>();
			camera.nearClipPlane = 0.05f;
			camera.farClipPlane = far;
			camera.backgroundColor = Color.black;
			var data = camera.GetUniversalAdditionalCameraData();
			data.renderPostProcessing = true;
			data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
			var volume = new GameObject("CutsceneVolume").AddComponent<Volume>();
			volume.isGlobal = true;
			volume.priority = 20f;
			volume.sharedProfile = Profile();

			Data.FindProperty("_camera").objectReferenceValue = camera;
			Fill(Data.FindProperty("_actors"), Actors);
			Fill(Data.FindProperty("_movers"), Movers);
			Data.FindProperty("_volume").objectReferenceValue = volume;
			Data.FindProperty("_pipeline").objectReferenceValue = Pipeline();
			Data.FindProperty("_outside").objectReferenceValue = Outside.gameObject;
			Data.FindProperty("_moon").objectReferenceValue = sun;
			Data.FindProperty("_fadeFrom").colorValue = Color.black;
			Data.FindProperty("_hold").floatValue = 0.2f;
			Data.FindProperty("_fadeIn").floatValue = 1.2f;
			Data.FindProperty("_fadeOut").floatValue = 1.8f;
			Data.FindProperty("_nightSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/Cutscene/" + background);
			Data.FindProperty("_nightVolume").floatValue = loudness;
			Data.ApplyModifiedPropertiesWithoutUndo();
			Player.Lines = Lines.ToArray();
			Player.Noises = Noises.OrderBy(n => n.Time).ToArray();
			EditorUtility.SetDirty(Player);
			Debug.Assert(Mathf.Abs(Player.Duration - finish) < 0.01f, $"{_log} The shots last {Player.Duration} s, the script {finish} s.");

			OrderSurfaces.FitMeshes(_scene.GetRootGameObjects()); // UVs for the ordered textures
			EditorSceneManager.SaveScene(_scene, _path);
			if (!_replace)
			{
				EditorSceneManager.SetActiveScene(_open);
				EditorSceneManager.CloseScene(_scene, true);
			}
			AndroidBuild.ApplyScenes();
			AssetDatabase.SaveAssets();
		}
	}
}
