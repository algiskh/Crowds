using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// The intro of the level "Закусочная" — Tools ▸ Crowds ▸ Cutscenes ▸ Build «Закусочная» → Assets/Scenes/Cutscene_Diner.unity.
	/// Ray walks up to the diner with a shotgun in his hand, a crowd beats at its door, one zombie with its head. The set is the prefab of the level itself
	/// (an instance: it follows the level), the crowd is the one the level starts with (DineryLevelBuilder.StoryCrowd). All the
	/// times are in T. Safe to re-run, hand-made changes in the scene are lost. Docs/CutsceneFeature.md.
	/// </summary>
	public static class DinerCutsceneBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Cutscene_Diner.unity";
		private const string Log = "[DinerCutscene]", Sounds = "Assets/_Sounds/Cutscene/";

		// Seconds from the start. A shot lasts until the next one.
		private static class T
		{
			internal const float Crowd = 7.8f, Line = 11.4f, Turn = 15.6f, Notice = Turn + 1.1f, Raise = Turn + 1.7f, Finish = 20.6f;
		}

		private const float FirstX = 35f, LineX = 31f, TurnX = 25.2f; // where Ray is when a shot with him begins / where he stops

		[MenuItem("Tools/Crowds/Cutscenes/Build «Закусочная»")]
		public static void Build()
		{
			var level = AssetDatabase.LoadAssetAtPath<GameObject>(DineryLevelBuilder.StoryPath);
			if (level == null || CutsceneCharacters.RayWalk == null)
			{
				Debug.LogError($"{Log} Build the level (Levels ▸ Build Diner (Campaign)) and the cutscene characters first.");
				return;
			}
			var open = EditorSceneManager.GetActiveScene();
			// Next to the open scene, which stays as it is; only this very scene, or an untitled one, is replaced.
			bool replace = open.path == ScenePath || string.IsNullOrEmpty(open.path);
			if (replace && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return;
			var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replace ? NewSceneMode.Single : NewSceneMode.Additive);
			EditorSceneManager.SetActiveScene(scene);
			var outside = new GameObject("Outside").transform;
			Set(level, outside);
			var actors = new List<CutsceneActor>();
			var movers = new List<CutsceneMover>();
			var noises = new List<CutscenePlayer.Noise>();
			Crowd(outside, actors, movers);
			Ray(outside, actors, movers, noises, out float pace);
			Director(outside, actors, movers, noises, pace);
			OrderSurfaces.FitMeshes(scene.GetRootGameObjects()); // UVs for the ordered textures
			EditorSceneManager.SaveScene(scene, ScenePath);
			if (!replace)
			{
				EditorSceneManager.SetActiveScene(open);
				EditorSceneManager.CloseScene(scene, true);
			}
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built: {ScenePath}");
		}

		private static Vector3 P(float x, float y, float z) => new(x, FloorY + y, z);

		// The level without the game in it.
		private static void Set(GameObject level, Transform outside)
		{
			var set = (GameObject)PrefabUtility.InstantiatePrefab(level, outside);
			set.GetComponent<NightLighting>().enabled = false; // the light is the cutscene's
			foreach (string group in new[] { "Mission", "SpawnPoints", "StageLoot", "AmmoFallbackPoints" })
				set.transform.Find(group).gameObject.SetActive(false);
		}

		// ------------------------------------------------------------------ zombies

		private static void Crowd(Transform outside, List<CutsceneActor> actors, List<CutsceneMover> movers)
		{
			var root = Child(outside, "Crowd");
			var crowd = DineryLevelBuilder.StoryCrowd;
			_inTheWay = Child(root, "In the way");
			for (int i = 0; i < crowd.Length; i++)
			{
				var (id, x, z, yaw) = crowd[i];
				var config = AssetDatabase.LoadAssetAtPath<MobConfig>($"Assets/_Data/Mobs/{id}.asset");
				// Those between the camera and the door are out of the second shot, the rest there beat or push.
				var actor = Zombie(i is 0 or 6 or 9 or 11 or 12 or 13 ? _inTheWay : root, config, $"{id}_{i}", out var clips);
				actor.transform.SetPositionAndRotation(P(x, 0f, z), Quaternion.Euler(0f, yaw, 0f));
				var cues = new List<CutsceneActor.Cue> { new() { Clip = clips["idle"], From = i * 0.73f % clips["idle"].length } };
				if ((i < DineryLevelBuilder.StoryBeating || i is 7 or 8 or 10) && clips.TryGetValue("attack", out var attack))
				{
					// Blow after blow, each at its own pace.
					float at = 0.25f * i;
					for (int n = 0; at < T.Finish; n++)
					{
						cues.Add(new CutsceneActor.Cue { Clip = attack, Time = at, Fade = 0.18f });
						at += attack.length - 0.1f;
						cues.Add(new CutsceneActor.Cue { Clip = clips["idle"], Time = at, Fade = 0.2f, From = n * 0.4f });
						at += 0.25f + 0.17f * ((i * 3 + n * 5) % 4);
					}
				}
				else if (i == crowd.Length - 1)
				{
					// The last one hears Ray and turns around.
					var mover = actor.gameObject.AddComponent<CutsceneMover>();
					Vector3 place = actor.transform.localPosition;
					mover.Keys = new[] { K(0f, place, new Vector3(0f, yaw, 0f)), K(T.Notice, place, new Vector3(0f, yaw, 0f)), K(T.Notice + 1.15f, place + new Vector3(0.12f, 0f, -0.05f), new Vector3(0f, yaw + 183f, 0f)) };
					movers.Add(mover);
				}
				actor.Cues = cues.ToArray();
				actors.Add(actor);
			}

			// One more, right at the glass of the door, beats his head against it (only here: the level's crowd stays as it is).
			var slow = AssetDatabase.LoadAssetAtPath<MobConfig>("Assets/_Data/Mobs/Slow.asset");
			var butt = Zombie(root, slow, "Slow_Headbutt", out _);
			butt.transform.SetPositionAndRotation(P(HeadbuttAt.x, 0f, HeadbuttAt.y), Quaternion.Euler(0f, -90f, 0f));
			var headbutt = Headbutt();
			butt.Cues = new[] { new CutsceneActor.Cue { Clip = headbutt, From = 0.4f } };
			actors.Add(butt);
			// Its arms reach further than its head: back off until nothing of it goes through the door in the whole clip.
			float reach = float.MaxValue;
			var baked = new Mesh();
			for (int i = 0; i < 16; i++)
			{
				headbutt.SampleAnimation(butt.gameObject, headbutt.length * i / 16f);
				foreach (var skin in butt.GetComponentsInChildren<SkinnedMeshRenderer>())
				{
					skin.BakeMesh(baked, true);
					foreach (var v in baked.vertices)
						reach = Mathf.Min(reach, (skin.transform.position + skin.transform.rotation * v).x);
				}
			}
			Object.DestroyImmediate(baked);
			if (reach < DoorFace)
				butt.transform.position += Vector3.right * (DoorFace - reach);

			// More of them on the way: runners across the lot that join the crowd at the door.
			var fast = AssetDatabase.LoadAssetAtPath<MobConfig>("Assets/_Data/Mobs/Fast.asset");
			int runners = 0;
			foreach (var (from, to, start) in new[]
			         {
				         (new Vector2(21f, 11f), new Vector2(15.6f, 4.4f), 1.6f), (new Vector2(21.5f, -11f), new Vector2(16.8f, -2.8f), 3.6f),
				         (new Vector2(21f, 13f), new Vector2(13.6f, 2.9f), 8f),
			         })
			{
				var runner = Zombie(root, fast, $"Fast_Runner_{runners++}", out var clips);
				const float speed = 4.3f;
				float way = (to - from).magnitude, end = start + way / speed;
				var turn = new Vector3(0f, Mathf.Atan2(to.x - from.x, to.y - from.y) * Mathf.Rad2Deg, 0f);
				var body = runner.transform.parent == root ? runner.transform : runner.transform.parent; // keys are in the crowd's space
				var mover = body.gameObject.AddComponent<CutsceneMover>();
				mover.Keys = new[]
				{
					K(0f, P(from.x, 0f, from.y), turn), K(start, P(from.x, 0f, from.y), turn), K(end, P(to.x, 0f, to.y), turn, go: true),
					K(end + 0.5f, P(to.x, 0f, to.y), new Vector3(0f, -90f, 0f), stop: true),
				};
				mover.Shown = new Vector2(start, 1000f);
				movers.Add(mover);
				var after = clips.TryGetValue("attack", out var attack) ? attack : clips["idle"];
				runner.Cues = new[]
				{
					new CutsceneActor.Cue { Clip = clips["run"], From = runners * 0.31f },
					new CutsceneActor.Cue { Clip = after, Time = end, Fade = 0.35f },
					new CutsceneActor.Cue { Clip = clips["idle"], Time = end + after.length - 0.1f, Fade = 0.3f },
				};
				actors.Add(runner);
			}
		}

		private static Transform _inTheWay;

		private const float DoorFace = 11.27f; // the outer face of the door leaves

		/// <summary>Where the head-butting zombie stands, x and z: in front of the door (its glass is at x = 11.21).</summary>
		private static readonly Vector2 HeadbuttAt = new(11.62f, -0.3f);

		private const string SlowModel = "Assets/Model/SlowZombie/SlowZombie.fbx", HeadbuttFbx = "Assets/Model/SlowZombie/SlowZombie@Zombie Headbutt.fbx";

		// The Mixamo take, imported like the other clips of the Slow model (Generic, its scale), looped.
		private static AnimationClip Headbutt()
		{
			var clip = CutsceneCharacters.Clip(HeadbuttFbx, "SlowZombie_headbutt");
			if (clip == null || !clip.isLooping)
				clip = MobModelPipeline.SetupClip(HeadbuttFbx, "SlowZombie_headbutt", true, false, SlowModel);
			return clip;
		}

		// Only the skinned body of the mob's prefab: no agent, no health bar. Also the dead of "Ночная смена".
		internal static CutsceneActor Zombie(Transform root, MobConfig config, string name, out Dictionary<string, AnimationClip> clips)
		{
			var go = Object.Instantiate(config.Prefab.gameObject);
			var animator = go.GetComponentsInChildren<Animator>(true).First(a => a.runtimeAnimatorController != null);
			var body = new GameObject(name).transform;
			body.SetParent(root, false);
			var skin = animator.transform;
			clips = ((AnimatorController)animator.runtimeAnimatorController).layers[0].stateMachine.states
				.Where(s => s.state.motion is AnimationClip).ToDictionary(s => s.state.name, s => (AnimationClip)s.state.motion);
			CutsceneActor actor;
			if (skin == go.transform)
			{
				// The animator sits on the mob itself: keep the object, drop its components.
				Object.DestroyImmediate(body.gameObject);
				go.name = name;
				go.transform.SetParent(root, false);
				foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c != null).Reverse())
					Object.DestroyImmediate(c);
				foreach (var c in go.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true))
					Object.DestroyImmediate(c);
				actor = go.AddComponent<CutsceneActor>();
				body = go.transform;
			}
			else
			{
				skin.SetParent(body, true); // where it stands in the mob: at its feet
				Object.DestroyImmediate(go);
				actor = skin.gameObject.AddComponent<CutsceneActor>();
			}
			body.localScale = Vector3.one * config.Scale;
			animator.runtimeAnimatorController = null;
			animator.enabled = true;
			animator.applyRootMotion = false;
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
			foreach (var canvas in body.GetComponentsInChildren<Canvas>(true))
				Object.DestroyImmediate(canvas.gameObject);
			foreach (var r in body.GetComponentsInChildren<Renderer>(true))
			{
				r.enabled = r is SkinnedMeshRenderer || r.enabled;
				r.shadowCastingMode = ShadowCastingMode.On;
				if (r is SkinnedMeshRenderer s)
					s.updateWhenOffscreen = true;
			}
			var so = new SerializedObject(actor);
			so.FindProperty("_breath").floatValue = so.FindProperty("_headSway").floatValue = 0f; // the clips live by themselves
			so.ApplyModifiedPropertiesWithoutUndo();
			return actor;
		}

		// ------------------------------------------------------------------ Ray

		private static void Ray(Transform outside, List<CutsceneActor> actors, List<CutsceneMover> movers, List<CutscenePlayer.Noise> noises, out float pace)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.RayPrefab), outside);
			go.name = "Ray";
			var ray = go.GetComponent<CutsceneActor>();
			// Like the soldiers of the winter intro: the legs walk, the upper body holds the gun lowered in both hands.
			var walk = CutsceneCharacters.RayWalk;
			var (low, upperBody) = AllySoldierBuilder.LowReady();
			var landings = new List<float>();
			pace = CutsceneCharacters.Stride(go, walk, landings, CutsceneCharacters.CalmWalk);
			var aim = AssetDatabase.LoadAllAssetsAtPath("Assets/Model/Survivor/Rifle/Rifle Aiming Idle.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));

			var hand = CutsceneCharacters.Bone(go, "RightHand");
			var gun = AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ShotgunConfig.asset");
			// In the grip of the game (PlayerAnimator of SampleScene).
			var model = (GameObject)PrefabUtility.InstantiatePrefab(CutsceneWeapons.Model(gun), hand);
			float scale = hand.lossyScale.x;
			model.transform.SetLocalPositionAndRotation(new Vector3(-0.0035f, 0.05f, -0.0025f) / scale, Quaternion.Euler(274.91122f, 234.86006f, 224.41472f));
			model.transform.localScale = Vector3.one / scale;
			// Raised at the one that turns round to him (the last of the crowd).
			var (_, atX, atZ, _) = DineryLevelBuilder.StoryCrowd[^1];
			var target = Child(outside, "AimAt");
			target.position = P(atX, 1.35f, atZ);
			var held = CutsceneCharacters.LongGun(go, model.GetComponent<WeaponModel>(), CutsceneCharacters.RayHold, aim, low, 1000f,
				new CutsceneActor.Aim { Target = target, From = T.Raise, In = 0.5f, To = 1000f, Out = 1f });
			ray.Carry(held);
			// The soldier's clip looks down to the left; he looks at the diner.
			var ahead = Child(go.transform, "Ahead");
			ahead.localPosition = Quaternion.Euler(0f, 27f, 0f) * new Vector3(0f, 1.5f, 10f);
			ray.LookAt(ahead, new[] { new Vector2(-5f, T.Raise - 0.1f) }, 40f, 16f, 0f, 0.6f);

			var facing = new Vector3(0f, -90f, 0f);
			float speed = pace;
			CutsceneMover.Key At(float time, float from, float since, bool cut = false) =>
				K(time, P(from - speed * (time - since), 0f, 0f), facing, cut: cut, go: true);
			var mover = go.AddComponent<CutsceneMover>();
			float stop = T.Raise + 0.35f, slow = T.Raise - 0.15f, last = TurnX + speed * (slow - T.Turn + (stop - slow) * 0.5f);
			mover.Keys = new[]
			{
				At(0f, FirstX, 0f), At(T.Crowd, FirstX, 0f),
				At(T.Line, LineX, T.Line, true), At(T.Turn - 0.01f, LineX, T.Line),
				At(T.Turn, last, T.Turn, true), At(slow - 0.2f, last, T.Turn), At(slow, last, T.Turn), K(stop, P(TurnX, 0f, 0f), facing),
			};
			movers.Add(mover);
			ray.Cues = new[]
			{
				new CutsceneActor.Cue { Clip = walk, Rate = CutsceneCharacters.CalmWalk },
				new CutsceneActor.Cue { Clip = aim, Time = T.Raise, Fade = 0.5f },
			};
			ray.SetLayer(upperBody, new CutsceneActor.Cue { Clip = low }, new CutsceneActor.Cue { Clip = aim, Time = T.Raise, Fade = 0.5f });
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);
			actors.Add(ray);

			int n = 0;
			for (float loop = 0f; loop < stop; loop += walk.length / CutsceneCharacters.CalmWalk)
				foreach (float landing in landings)
					if (loop + landing < stop)
						noises.Add(Noise($"Assets/_Sounds/Footsteps/step_concrete_{n++ % 10 + 1:00}.wav", loop + landing,
							loop + landing is > T.Crowd and < T.Line ? 0.12f : 0.4f));
			Debug.Log($"{Log} Ray walks {pace:0.00} m/s.");
		}

		private static CutscenePlayer.Noise Noise(string path, float time, float volume)
		{
			var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
			if (clip == null)
				Debug.LogError($"{Log} No sound {path}.");
			return new CutscenePlayer.Noise { Clip = clip, Time = time, Volume = volume };
		}

		// ------------------------------------------------------------------ camera, light, sound

		private static void Director(Transform outside, List<CutsceneActor> actors, List<CutsceneMover> movers, List<CutscenePlayer.Noise> noises, float pace)
		{
			var look = TunnelLevelBuilder.StreetNight;
			var moon = new GameObject("Moon").AddComponent<Light>();
			moon.type = LightType.Directional;
			moon.transform.rotation = Quaternion.Euler(38f, -140f, 0f);
			moon.color = look.Sun;
			moon.intensity = 0.55f;
			moon.shadows = LightShadows.Soft;
			RenderSettings.skybox = Own("Park_NightSky", "Crowds/Night Sky");
			RenderSettings.sun = moon;
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.ExponentialSquared;
			RenderSettings.fogColor = new Color(0.04f, 0.048f, 0.085f);
			RenderSettings.fogDensity = 0.012f;

			var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
			var camera = cameraObject.AddComponent<Camera>();
			cameraObject.AddComponent<AudioListener>();
			camera.nearClipPlane = 0.05f;
			camera.farClipPlane = 300f;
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
				var t = new GameObject(name).transform;
				t.SetParent(marks, false);
				t.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
				return t;
			}
			var player = new GameObject("Cutscene").AddComponent<CutscenePlayer>();
			var so = new SerializedObject(player);
			var shots = so.FindProperty("_shots");
			shots.arraySize = 0;
			void Shot(string name, float duration, Vector3 at0, Vector3 look0, Vector3 at1, Vector3 look1, float fov0, float fov1, Transform focus, float sway = 0.3f, GameObject hidden = null)
			{
				int i = shots.arraySize++;
				var s = shots.GetArrayElementAtIndex(i);
				s.FindPropertyRelative("Name").stringValue = name;
				s.FindPropertyRelative("Duration").floatValue = duration;
				s.FindPropertyRelative("From").objectReferenceValue = Mark($"{i + 1} {name} from", at0, look0);
				s.FindPropertyRelative("To").objectReferenceValue = Mark($"{i + 1} {name} to", at1, look1);
				s.FindPropertyRelative("FovFrom").floatValue = fov0;
				s.FindPropertyRelative("FovTo").floatValue = fov1;
				s.FindPropertyRelative("Focus").objectReferenceValue = focus;
				s.FindPropertyRelative("Outside").boolValue = true;
				s.FindPropertyRelative("Sway").floatValue = sway;
				s.FindPropertyRelative("Hidden").objectReferenceValue = hidden;
			}
			var door = Mark("Focus_Door", P(13.5f, 1.2f, 0f), Vector3.zero);
			var rayFocus = new GameObject("Focus").transform;
			rayFocus.SetParent(outside.Find("Ray"), false);
			rayFocus.position = outside.Find("Ray").position + Vector3.up;

			// Behind Ray at the height of his hands, the camera looks up a little and comes nearer than he walks.
			float end = FirstX - pace * T.Crowd;
			Shot("Approach", T.Crowd, P(FirstX + 4.4f, 0.8f, 1.35f), P(FirstX - 8f, 2.05f, -0.1f), P(end + 2.1f, 0.88f, 1f), P(end - 9f, 1.95f, -0.15f), 46f, 43f, rayFocus);
			Shot("Crowd", T.Line - T.Crowd, P(14.2f, 1.3f, -3.4f), P(11.75f, 1.4f, 0f), P(13.7f, 1.35f, -2.8f), P(11.7f, 1.42f, 0f), 44f, 42f, door, 0.3f, _inTheWay.gameObject);
			float line = LineX - pace * (T.Turn - T.Line);
			// From his left: he walks to the left here, to the diner, as in the shots around.
			Shot("Line", T.Turn - T.Line, P(LineX - 2.6f, 1.25f, -2.5f), P(LineX - 0.2f, 1.2f, 0f), P(line - 2.4f, 1.25f, -2.3f), P(line - 0.2f, 1.22f, 0f), 38f, 37f, rayFocus, 0.35f);
			Shot("Turn", T.Finish - T.Turn, P(TurnX + 4.3f, 1.35f, -1.5f), P(17f, 1.25f, 0.5f), P(TurnX + 2.9f, 1.4f, -1.25f), P(17f, 1.25f, 0.7f), 38f, 36f, rayFocus);

			so.FindProperty("_camera").objectReferenceValue = camera;
			Fill(so.FindProperty("_actors"), actors);
			Fill(so.FindProperty("_movers"), movers);
			so.FindProperty("_volume").objectReferenceValue = volume;
			so.FindProperty("_pipeline").objectReferenceValue = Pipeline();
			so.FindProperty("_moon").objectReferenceValue = moon;
			so.FindProperty("_outsideSky").colorValue = look.Sky;
			so.FindProperty("_outsideEquator").colorValue = look.Equator;
			so.FindProperty("_outsideGround").colorValue = look.Ground;
			so.FindProperty("_titleTime").vector2Value = new Vector2(-2f, -1f); // no caption
			so.FindProperty("_fadeFrom").colorValue = Color.black;
			so.FindProperty("_hold").floatValue = 0.3f;
			so.FindProperty("_fadeIn").floatValue = 1.4f;
			so.FindProperty("_fadeOut").floatValue = 0.45f; // nearly a cut: the game takes over
			so.FindProperty("_nightSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + "night_crickets.ogg");
			so.ApplyModifiedPropertiesWithoutUndo();

			Color ray = new(0.45f, 0.85f, 1f);
			CutscenePlayer.Line Say(float from, float to, string text, string english) =>
				new() { Speaker = "РЭЙ", SpeakerEn = "RAY", Color = ray, From = from, To = to, Text = text, TextEn = english };
			player.Lines = new[]
			{
				Say(T.Line + 0.6f, T.Line + 3.4f, "Джоди, детка, я иду.", "Jody, baby, I'm coming."),
				Say(T.Raise + 0.7f, T.Finish - 0.5f, "Ребята, кухня закрыта.", "Guys, the kitchen is closed."),
			};
			noises.Add(Noise(Sounds + "diner_crowd.ogg", 0f, 0.28f)); // moans and blows at the boards; loudest in the second shot
			noises.Add(Noise(Sounds + "diner_boards.ogg", T.Crowd, 0.6f));
			noises.Add(Noise(Sounds + "diner_thriller.ogg", T.Notice + 0.35f - 2.4f, 0.75f)); // its peak, 2.4 s in, on the turn of the zombie
			noises.Add(Noise("Assets/_Sounds/shotgun_clock.mp3", T.Raise + 0.3f, 0.7f));
			// The crowd is bigger than what is seen: moans here and there, runners' feet, a far shriek.
			foreach (var (path, time, loud) in new[]
			         {
				         ("Assets/_Sounds/Deaths/zombie_dead_2.wav", 1.6f, 0.3f), ("Assets/_Sounds/Winter/inhuman_roar.ogg", 2.7f, 0.16f),
				         ("Assets/_Sounds/Deaths/zombie_dead_4.wav", 4.4f, 0.26f), ("Assets/_Sounds/zombie_dead.mp3", 6.6f, 0.22f),
				         ("Assets/_Sounds/Deaths/zombie_dead_3.wav", 8.6f, 0.4f), ("Assets/_Sounds/Deaths/zombie_dead_2.wav", 10.4f, 0.32f),
				         ("Assets/_Sounds/Deaths/zombie_dead_4.wav", 12.9f, 0.24f), ("Assets/_Sounds/Deaths/zombie_dead_3.wav", 14.8f, 0.3f),
				         ("Assets/_Sounds/Crowd/zombie_run_loop.wav", 0.8f, 0.18f), ("Assets/_Sounds/Crowd/zombie_run_loop.wav", 8.1f, 0.22f),
			         })
				noises.Add(Noise(path, time, loud));
			player.Noises = noises.ToArray();
			EditorUtility.SetDirty(player);
			Debug.Assert(Mathf.Abs(player.Duration - T.Finish) < 0.01f, $"{Log} The shots last {player.Duration} s, the script {T.Finish} s.");
		}
	}
}
