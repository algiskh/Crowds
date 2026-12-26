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
	/// Cutscene "Крыша", after the ice arena — Tools ▸ Crowds ▸ Cutscenes ▸ Build «Крыша» → Assets/Scenes/Cutscene_Roof.unity. Ray and
	/// Jody sit on the roof of the motorhome over a small town (RoofCutsceneBuilder.Town.cs) whose blocks go dark one after another.
	/// The lines make the timing (<see cref="Script"/>). Safe to re-run, hand-made changes in the scene are lost. Docs/CutsceneFeature.md.
	/// </summary>
	public static partial class RoofCutsceneBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Cutscene_Roof.unity";
		private const string Log = "[Roof]", MeshPath = "Assets/_Prefabs/Props/Meshes/Cutscene_Roof.asset";

		// Beginnings of the shots and moments inside them, s: filled by Script().
		private static class T
		{
			internal static float Faces, Fight, Killed, Flash, Dark, Out, Last, Guard, Lean, Hug, Finish; // Dark = the shot of the town, Out = the first lights go
			internal static Vector2 Movies, Thursdays;
		}

		private static readonly List<CutsceneActor> Actors = new();
		private static readonly List<CutsceneMover> Movers = new();
		private static readonly List<CutscenePlayer.Line> Lines = new();
		private static readonly List<CutscenePlayer.Noise> Noises = new();
		private static SoftMesh _soft;
		private static float _clock;

		// The roof of Motorhome_Cream, which stands with its side to the town: its height and its long edge.
		private const float RoofY = 3f, EdgeZ = 3.52f;
		private static readonly Vector3 RaySeat = new(-0.23f, RoofY, EdgeZ - 0.33f), JodySeat = new(0.22f, RoofY, EdgeZ - 0.31f);

		[MenuItem("Tools/Crowds/Cutscenes/Build «Крыша»")]
		public static void Build()
		{
			var open = EditorSceneManager.GetActiveScene();
			// Next to the open scene, which stays as it is; only this very scene, or an untitled one, is replaced.
			bool replace = open.path == ScenePath || string.IsNullOrEmpty(open.path);
			if (replace && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return;
			var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replace ? NewSceneMode.Single : NewSceneMode.Additive);
			EditorSceneManager.SetActiveScene(scene);
			Actors.Clear();
			Movers.Clear();
			Lines.Clear();
			Noises.Clear();
			_soft = SoftMesh.Begin(MeshPath);
			Script();

			var outside = new GameObject("Outside").transform;
			var home = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Vehicles/Motorhome_Cream.prefab"), outside);
			// They sit where the roof is bare; the air conditioner is to the left of them, the cab to the right.
			home.transform.SetPositionAndRotation(new Vector3(-1.15f, 0f, EdgeZ - 1.2f), Quaternion.Euler(0f, 90f, 0f));
			Hill(outside);
			Town(outside);
			Lantern(outside);
			Rifle(outside);
			Cast(new GameObject("Characters").transform);
			Director(outside);

			OrderSurfaces.FitMeshes(scene.GetRootGameObjects()); // UVs for the ordered textures
			EditorSceneManager.SaveScene(scene, ScenePath);
			if (!replace)
			{
				EditorSceneManager.SetActiveScene(open);
				EditorSceneManager.CloseScene(scene, true);
			}
			var next = AssetDatabase.LoadAssetAtPath<LevelDefinition>("Assets/_Data/Levels/Definitions/Level_CulDeSac.asset");
			var so = new SerializedObject(next);
			so.FindProperty("_cutsceneBefore").stringValue = System.IO.Path.GetFileNameWithoutExtension(ScenePath);
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(next);
			AndroidBuild.ApplyScenes();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built: {ScenePath}, {T.Finish:0.0} s. Faces {T.Faces:0.0}, flash {T.Flash:0.0}, dark {T.Out:0.0}–{T.Last:0.0}, hug {T.Hug:0.0}.");
		}

		// ================================================================== script

		private static void Pause(float seconds) => _clock += seconds;

		// A line as long as it takes to read it, then a breath. Returns when it is said.
		private static Vector2 Say(bool jody, string ru, string en)
		{
			float length = Mathf.Max(1.35f, 0.8f + Mathf.Max(ru.Length, en.Length) / 19f), from = _clock;
			Lines.Add(new CutscenePlayer.Line
			{
				Speaker = jody ? "ДЖОДИ" : "РЭЙ", SpeakerEn = jody ? "JODY" : "RAY", Color = jody ? new Color(1f, 0.45f, 0.5f) : new Color(0.45f, 0.85f, 1f),
				Text = ru, TextEn = en, From = from, To = from + length,
			});
			_clock += length + 0.22f;
			return new Vector2(from, from + length);
		}

		private static void Script()
		{
			_clock = 1.8f;
			Say(true, "Сколько она держит?", "How long does it last?");
			Say(false, "По записям — неделю.", "The notes say a week.");
			Pause(0.4f);
			Say(true, "То есть раз в неделю мне нужна твоя кровь.", "So I need your blood once a week.");
			Pause(0.3f);
			T.Faces = _clock;
			Pause(0.35f);
			T.Movies = Say(false, "Другие пары ходят в кино.", "Other couples go to the movies.");
			Pause(0.5f);
			T.Fight = _clock;
			Say(true, "А если поругаемся?", "What if we fight?");
			T.Thursdays = Say(false, "Ругайся. Доза всё равно по четвергам.", "Go ahead. Thursdays are still dose day.");
			Pause(1f);
			T.Killed = _clock;
			Say(true, "А если тебя убьют?", "What if you get killed?");
			Pause(0.5f);
			// He says nothing. Something behind the mountains answers, then the town.
			T.Flash = _clock;
			T.Dark = T.Flash + 1.35f;
			T.Out = T.Flash + 4.5f;
			// The town goes out slowly, quarter by quarter; meanwhile she says it, leans on him and he puts his arm round her. They see the last light together.
			_clock = T.Out + 3.2f;
			T.Guard = _clock;
			Say(true, "Ясно. Тогда теперь я тебя охраняю.", "Right. Then I’m guarding you from now on.");
			T.Lean = _clock - 0.5f;
			Pause(0.5f);
			T.Hug = _clock;
			Say(false, "Давно пора.", "About time.");
			T.Last = T.Out + 14.5f;
			_clock = T.Last + 3.6f;
			T.Finish = _clock;
		}

		// ================================================================== cast

		private static CutsceneActor Put(Transform cast, string prefab, string name)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), cast);
			go.name = name;
			var actor = go.GetComponent<CutsceneActor>();
			Actors.Add(actor);
			return actor;
		}

		private static Transform B(Component who, string bone) => CutsceneCharacters.Bone(who.gameObject, bone);

		private static void Cast(Transform cast)
		{
			var ray = Put(cast, CutsceneCharacters.RayPrefab, "Ray");
			var jody = Put(cast, CutsceneCharacters.JodyPrefab, "Jody");
			jody.transform.localScale *= 0.95f; // 1.6 m, as in K2
			CutsceneCharacters.TakeApronOff(jody.gameObject);
			NightShiftCutsceneBuilder.Matt(jody.gameObject, "Roof");
			ray.Cues = new[] { new CutsceneActor.Cue { Clip = SitOnEdge("Ray_SitEdge", CutsceneCharacters.RayPrefab, 0.13f, 0.2f, -0.12f) } };
			jody.Cues = new[] { new CutsceneActor.Cue { Clip = SitOnEdge("Jody_SitEdge", CutsceneCharacters.JodyPrefab, 0.065f, 0.12f, -0.1f) } };
			Seat(ray, RaySeat);
			Seat(jody, JodySeat);

			// Hands. Where nothing is said about an elbow it stays as in the clip.
			Transform Spot(Transform on, string name, Vector3 at, Vector3 fingers, Vector3 back, string whose, bool right)
			{
				var spot = Child(on, name);
				spot.SetPositionAndRotation(at, Quaternion.LookRotation(fingers, back) * NightShiftCutsceneBuilder.HandRest(whose, right));
				return spot;
			}
			Vector3 Thigh(Component who, string side, float share) => Vector3.Lerp(B(who, side + "UpLeg").position, B(who, side + "Leg").position, share);
			const string rayIs = CutsceneCharacters.RayPrefab, jodyIs = CutsceneCharacters.JodyPrefab;
			// His wrists over his knees, the fingers hang.
			var rayLeft = Spot(B(ray, "LeftUpLeg"), "HandOnKnee", Thigh(ray, "Left", 0.82f) + new Vector3(0.02f, 0.1f, 0f), new Vector3(0.35f, -0.55f, 1f), new Vector3(0f, 1f, 0.5f), rayIs, false);
			ray.AddHold(rayLeft, B(ray, "LeftHand"), Vector3.zero, Quaternion.identity, 0f, 0f, 0f, true, new Vector3(-1f, -0.6f, -0.2f), CounterCutsceneBuilder.Relaxed(ray, rayIs, false, 1.5f));
			var rayRight = Spot(B(ray, "RightUpLeg"), "HandOnKnee", Thigh(ray, "Right", 0.78f) + new Vector3(-0.02f, 0.1f, 0f), new Vector3(-0.35f, -0.55f, 1f), new Vector3(0f, 1f, 0.5f), rayIs, true);
			ray.AddHold(rayRight, B(ray, "RightHand"), Vector3.zero, Quaternion.identity, 0f, 0f, T.Dark, true, new Vector3(1f, -0.6f, -0.2f), CounterCutsceneBuilder.Relaxed(ray, rayIs, true, 1.5f));
			// While the town goes dark he leans on the roof behind her; from there the hand goes round her shoulders.
			const float round = 1.5f;
			var roof = Spot(cast, "HandOnRoof", new Vector3(0.035f, RoofY + 0.04f, RaySeat.z - 0.1f), new Vector3(0.45f, 0f, -1f), Vector3.up, rayIs, true);
			ray.AddHold(roof, B(ray, "RightHand"), Vector3.zero, Quaternion.identity, T.Dark, 0f, T.Hug + round + 0.1f, true, new Vector3(0.6f, 0.1f, -0.6f), CounterCutsceneBuilder.Relaxed(ray, rayIs, true, 0.35f));
			var arm = B(jody, "RightArm").position;
			var shoulder = Spot(B(jody, "Spine2"), "RayHand", arm + new Vector3(-0.06f, -0.085f, -0.08f), new Vector3(0.55f, -0.4f, 0.72f), new Vector3(0.78f, 0.35f, -0.4f), rayIs, true);
			ray.AddHold(shoulder, B(ray, "RightHand"), Vector3.zero, Quaternion.identity, T.Hug, round, 0f, false, new Vector3(0.3f, -0.5f, -1f), CounterCutsceneBuilder.Relaxed(ray, rayIs, true, 1.25f));
			// Hers on her thighs.
			foreach (bool right in new[] { false, true })
			{
				string side = right ? "Right" : "Left";
				float x = right ? 1f : -1f;
				var spot = Spot(B(jody, side + "UpLeg"), "HandOnThigh", Thigh(jody, side, right ? 0.5f : 0.58f) + new Vector3(0.01f * x, 0.085f, 0f), new Vector3(-0.45f * x, -0.12f, 1f),
					new Vector3(0.15f * x, 1f, 0.1f), jodyIs, right);
				jody.AddHold(spot, B(jody, side + "Hand"), Vector3.zero, Quaternion.identity, 0f, 0f, 0f, true, new Vector3(0.7f * x, -0.6f, -0.6f), CounterCutsceneBuilder.Relaxed(jody, jodyIs, right, 1f));
			}

			ray.LookAt(B(jody, "Head"), new[] { new Vector2(T.Movies.x - 0.3f, T.Movies.y + 0.4f), new Vector2(T.Thursdays.x + 0.5f, T.Thursdays.y + 0.3f) }, 52f, 4f, 0.2f, 0.6f);
			jody.LookAt(B(ray, "Head"), new[] { new Vector2(T.Fight - 0.3f, T.Fight + 1.7f), new Vector2(T.Killed - 0.5f, T.Flash + 0.25f), new Vector2(T.Guard - 0.4f, T.Lean) }, 58f, 4f, 0.25f, 0.6f);
			jody.LeanOn(new CutsceneActor.Rest { Head = Shoulder(ray.gameObject), From = T.Lean, In = 1.6f, To = T.Finish + 5f, Out = 1f });
			foreach (var actor in new[] { ray, jody })
				PrefabUtility.RecordPrefabInstancePropertyModifications(actor);
		}

		/// <summary>Hale's sitting clip for a seat without a floor: the knees together, the back straighter, the eyes a little down.</summary>
		/// <param name="knee">Half the distance between the knees, m.</param>
		/// <param name="lean">How far the head is ahead of the hips, m.</param>
		/// <param name="look">The sine of the angle of the face: below zero looks down.</param>
		private static AnimationClip SitOnEdge(string name, string prefab, float knee, float lean, float look)
		{
			using var pose = new SitPoser(CutsceneCharacters.Hale("Hale_Sit"), name, prefab);
			pose.Back(0.985f, lean);
			pose.Legs(knee);
			pose.Head(look);
			return pose.Save();
		}

		internal static Vector3[] Baked(GameObject who)
		{
			var skin = who.GetComponentInChildren<SkinnedMeshRenderer>();
			var mesh = new Mesh();
			skin.BakeMesh(mesh, true);
			var points = mesh.vertices.Select(v => skin.transform.TransformPoint(v)).ToArray();
			Object.DestroyImmediate(mesh);
			return points;
		}

		// The hips over the point, the seat of the trousers on the roof: the lowest of the skin under the hips, soft by a centimetre.
		internal static void Seat(CutsceneActor actor, Vector3 at)
		{
			var t = actor.transform;
			t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			actor.Cues[0].Clip.SampleAnimation(actor.gameObject, 0f);
			t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			Vector3 hips = B(actor, "Hips").position;
			float low = Baked(actor.gameObject).Where(p => Mathf.Abs(p.x - hips.x) < 0.13f && p.z > hips.z - 0.06f && p.z < hips.z + 0.14f).Min(p => p.y);
			t.position = new Vector3(at.x - hips.x, at.y - low - 0.012f, at.z - hips.z);
		}

		// Where Jody's head bone is when her left cheek lies on Ray's right shoulder (he sits posed). Rides on his back.
		internal static Transform Shoulder(GameObject ray)
		{
			Vector3 neck = CutsceneCharacters.Bone(ray, "Neck").position, arm = CutsceneCharacters.Bone(ray, "RightArm").position, at = Vector3.Lerp(neck, arm, 0.8f);
			at.y = Baked(ray).Where(p => new Vector2(p.x - at.x, p.z - at.z).sqrMagnitude < 0.04f * 0.04f && p.y < at.y + 0.15f).Select(p => p.y).DefaultIfEmpty(at.y).Max();
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.JodyPrefab);
			var bone = Quaternion.Inverse(prefab.transform.rotation) * CutsceneCharacters.Bone(prefab, "Head").rotation;
			var face = Quaternion.Euler(6f, -6f, 30f); // ahead at the town, the crown toward his head
			var spot = Child(CutsceneCharacters.Bone(ray, "Spine2"), "HeadOnShoulder");
			spot.SetPositionAndRotation(at - face * new Vector3(-0.075f, 0.05f, 0.03f) + new Vector3(0f, 0.045f, 0f), face * bone);
			return spot;
		}

		// ================================================================== camera, light, sound

		// The only light that is left in the end.
		private static void Lantern(Transform outside)
		{
			var root = Child(outside, "Lantern");
			root.position = new Vector3(-0.8f, RoofY, EdgeZ - 0.26f);
			Material dark = Plain("Roof_LanternBody", new Color(0.1f, 0.16f, 0.13f)), glow = Own("Roof_LanternGlow", "Universal Render Pipeline/Unlit");
			glow.SetColor("_BaseColor", new Color(3.2f, 1.75f, 0.75f));
			EditorUtility.SetDirty(glow);
			void Tube(Material m, float y, float width, float height) =>
				Primitive(PrimitiveType.Cylinder, "Part", root, m, new Vector3(0f, y, 0f), Quaternion.identity, new Vector3(width, height, width)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			Tube(dark, 0.03f, 0.15f, 0.06f);
			Tube(glow, 0.12f, 0.085f, 0.12f);
			Tube(dark, 0.2f, 0.13f, 0.04f);
			Tube(dark, 0.235f, 0.07f, 0.04f);
			for (int i = 0; i < 4; i++)
			{
				var way = Quaternion.Euler(0f, 45f + i * 90f, 0f) * Vector3.forward * 0.056f;
				Primitive(PrimitiveType.Cylinder, "Wire", root, dark, way + Vector3.up * 0.12f, Quaternion.identity, new Vector3(0.007f, 0.14f, 0.007f)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			}
			Lamp("LanternLight", root, LightType.Point, new Vector3(0f, 0.2f, 0f), new Color(1f, 0.62f, 0.3f), 1.1f, 4.5f, true);
		}

		// His rifle lies within reach next to the lantern, a spare magazine by it.
		private static void Rifle(Transform outside)
		{
			void Lay(GameObject thing, Vector3 at, Quaternion turn)
			{
				thing.transform.SetParent(outside, false);
				thing.transform.SetPositionAndRotation(Vector3.zero, turn);
				var box = thing.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
				thing.transform.position = new Vector3(at.x - box.center.x, at.y - box.min.y, at.z - box.center.z);
			}
			var prefab = CutsceneWeapons.Model(AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ARConfig.asset"));
			var rifle = (GameObject)PrefabUtility.InstantiatePrefab(prefab, outside);
			Lay(rifle, new Vector3(-1.2f, RoofY, EdgeZ - 0.56f), Quaternion.Euler(0f, -66f, 0f) * Quaternion.Euler(0f, 0f, 90f));
			var spare = Object.Instantiate(prefab.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == "Magazine").gameObject);
			spare.name = "Spare magazine";
			spare.SetActive(true);
			Lay(spare, new Vector3(-0.64f, RoofY, EdgeZ - 0.52f), Quaternion.Euler(0f, 130f, 0f) * Quaternion.Euler(0f, 0f, 90f));
		}

		private static void Director(Transform outside)
		{
			var moon = new GameObject("Moon").AddComponent<Light>();
			moon.type = LightType.Directional;
			moon.transform.rotation = Quaternion.LookRotation(new Vector3(-0.62f, -0.62f, -0.75f)); // from over the town: a rim on their heads, their faces in the front shot
			moon.color = new Color(0.55f, 0.68f, 1f);
			moon.intensity = 0.5f;
			moon.shadows = LightShadows.Soft;
			// From behind they would be black cut-outs; from the front the town lights their faces. Small lamps that reach only them.
			Show(Lamp("FillBack", outside, LightType.Point, new Vector3(1.7f, RoofY + 1.9f, 0.9f), new Color(0.5f, 0.62f, 1f), 3f, 3.6f).gameObject, 0f, T.Faces);
			Show(Lamp("FillFaces", outside, LightType.Point, new Vector3(0.9f, RoofY + 0.5f, EdgeZ + 1.9f), new Color(1f, 0.72f, 0.48f), 3.6f, 3.8f).gameObject, T.Faces, T.Dark);
			Show(Lamp("FillBackAgain", outside, LightType.Point, new Vector3(1.7f, RoofY + 1.9f, 0.9f), new Color(0.5f, 0.62f, 1f), 3f, 3.6f).gameObject, T.Dark, T.Finish + 1f);

			Material Sky(string name, float stars, Color fire, Color horizon, Color zenith)
			{
				var m = Own(name, "Crowds/Night Sky");
				m.SetColor("_Zenith", zenith);
				m.SetColor("_Horizon", horizon);
				m.SetColor("_Fire", fire);
				m.SetVector("_FireDir", new Vector4(0f, 0f, 1f, 0f));
				m.SetFloat("_FireSize", 0.6f);
				m.SetFloat("_Stars", stars);
				EditorUtility.SetDirty(m);
				return m;
			}
			// The lights of the town drown the stars; without them the sky is darker and fuller.
			Material lit = Sky("Roof_SkyTown", 0.6f, new Color(0.05f, 0.03f, 0.028f), new Color(0.085f, 0.085f, 0.15f), new Color(0.016f, 0.022f, 0.055f)),
				dark = Sky("Roof_SkyDark", 1.7f, Color.black, new Color(0.045f, 0.062f, 0.125f), new Color(0.01f, 0.016f, 0.045f));
			RenderSettings.skybox = lit;
			RenderSettings.sun = moon;
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.ExponentialSquared;
			RenderSettings.fogColor = new Color(0.06f, 0.066f, 0.125f);
			RenderSettings.fogDensity = 0.00068f;

			var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
			var camera = cameraObject.AddComponent<Camera>();
			cameraObject.AddComponent<AudioListener>();
			camera.nearClipPlane = 0.1f;
			camera.farClipPlane = 2600f;
			camera.backgroundColor = Color.black;
			var data = camera.GetUniversalAdditionalCameraData();
			data.renderPostProcessing = true;
			data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
			var volume = new GameObject("CutsceneVolume").AddComponent<Volume>();
			volume.isGlobal = true;
			volume.priority = 20f;
			volume.sharedProfile = Profile();

			var marks = new GameObject("Camera marks").transform;
			Transform Mark(string name, Vector3 position, Vector3 target)
			{
				var t = Child(marks, name);
				t.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
				return t;
			}
			var player = new GameObject("Cutscene").AddComponent<CutscenePlayer>();
			var so = new SerializedObject(player);
			var shots = so.FindProperty("_shots");
			shots.arraySize = 0;
			void Shot(string name, float from, float to, Vector3 at0, Vector3 look0, Vector3 at1, Vector3 look1, float fov0, float fov1, Vector3 focus, float sway)
			{
				int i = shots.arraySize++;
				var s = shots.GetArrayElementAtIndex(i);
				s.FindPropertyRelative("Name").stringValue = name;
				s.FindPropertyRelative("Duration").floatValue = to - from;
				s.FindPropertyRelative("From").objectReferenceValue = Mark($"{i + 1} {name} from", at0, look0);
				s.FindPropertyRelative("To").objectReferenceValue = Mark($"{i + 1} {name} to", at1, look1);
				s.FindPropertyRelative("FovFrom").floatValue = fov0;
				s.FindPropertyRelative("FovTo").floatValue = fov1;
				s.FindPropertyRelative("Focus").objectReferenceValue = Mark("Focus_" + name, focus, focus + Vector3.forward);
				s.FindPropertyRelative("Outside").boolValue = true;
				s.FindPropertyRelative("Sway").floatValue = sway;
				s.FindPropertyRelative("Hidden").objectReferenceValue = null;
			}
			Vector3 P(float x, float y, float z) => new(x, RoofY + y, z);
			Vector3 couple = P(0f, 0.47f, EdgeZ - 0.3f);
			// At the height of somebody who sits behind them: their heads against the town, not their crowns from above.
			Shot("Watch", 0f, T.Faces, P(0.62f, 0.98f, -0.1f), P(0.1f, 0.68f, 3.4f), P(0.42f, 0.88f, 0.75f), P(0.06f, 0.66f, 3.5f), 38f, 37f, P(0f, 0.5f, 9f), 0.2f);
			Shot("Faces", T.Faces, T.Dark, P(1.15f, 0.5f, 5.75f), couple, P(0.85f, 0.52f, 5.55f), couple, 25f, 22f, couple, 0.2f);
			Shot("Dark", T.Dark, T.Finish, P(0.3f, 0.9f, 0.75f), P(0f, 0.67f, 3.5f), P(0.2f, 0.96f, 0.15f), P(0f, 0.74f, 3.5f), 38f, 39f, P(0f, 0.5f, 10f), 0.15f);

			so.FindProperty("_flash").objectReferenceValue = Flash(outside);
			so.FindProperty("_camera").objectReferenceValue = camera;
			Fill(so.FindProperty("_actors"), Actors);
			Fill(so.FindProperty("_movers"), Movers);
			so.FindProperty("_volume").objectReferenceValue = volume;
			so.FindProperty("_pipeline").objectReferenceValue = Pipeline();
			so.FindProperty("_outside").objectReferenceValue = outside.gameObject;
			so.FindProperty("_moon").objectReferenceValue = moon;
			so.FindProperty("_outsideSky").colorValue = new Color(0.12f, 0.15f, 0.3f);
			so.FindProperty("_outsideEquator").colorValue = new Color(0.075f, 0.09f, 0.19f);
			so.FindProperty("_outsideGround").colorValue = new Color(0.03f, 0.035f, 0.07f);
			// Until the last block is out the town lights the sky and the haze.
			var earlier = so.FindProperty("_earlier");
			earlier.FindPropertyRelative("Until").floatValue = T.Last;
			var same = Object.Instantiate(moon);
			same.name = "MoonOverTown";
			same.intensity = 0.7f;
			earlier.FindPropertyRelative("Sun").objectReferenceValue = same;
			earlier.FindPropertyRelative("Skybox").objectReferenceValue = lit;
			earlier.FindPropertyRelative("SkyboxAfter").objectReferenceValue = dark;
			earlier.FindPropertyRelative("Sky").colorValue = new Color(0.13f, 0.155f, 0.3f);
			earlier.FindPropertyRelative("Equator").colorValue = new Color(0.12f, 0.11f, 0.19f);
			earlier.FindPropertyRelative("Ground").colorValue = new Color(0.06f, 0.05f, 0.07f);
			earlier.FindPropertyRelative("Fog").colorValue = RenderSettings.fogColor;
			earlier.FindPropertyRelative("FogAfter").colorValue = new Color(0.04f, 0.052f, 0.105f);
			so.FindProperty("_titleTime").vector2Value = new Vector2(-2f, -1f); // no caption
			so.FindProperty("_fadeFrom").colorValue = Color.black;
			so.FindProperty("_hold").floatValue = 0.2f;
			so.FindProperty("_fadeIn").floatValue = 1.2f;
			so.FindProperty("_fadeOut").floatValue = 1.8f;
			so.FindProperty("_nightSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/Cutscene/night_crickets.ogg");
			so.FindProperty("_nightVolume").floatValue = 0.4f;
			so.ApplyModifiedPropertiesWithoutUndo();
			player.Lines = Lines.ToArray();
			player.Noises = Noises.OrderBy(n => n.Time).ToArray();
			EditorUtility.SetDirty(player);
			Debug.Assert(Mathf.Abs(player.Duration - T.Finish) < 0.01f, $"{Log} The shots last {player.Duration} s, the script {T.Finish} s.");
		}

		internal static Material Plain(string name, Color color)
		{
			var m = Own(name, "Universal Render Pipeline/Lit");
			m.SetColor("_BaseColor", color);
			m.SetFloat("_Smoothness", 0.15f);
			m.SetFloat("_EnvironmentReflections", 0f);
			m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
			EditorUtility.SetDirty(m);
			return OrderSurfaces.Dress(m);
		}
	}
}
