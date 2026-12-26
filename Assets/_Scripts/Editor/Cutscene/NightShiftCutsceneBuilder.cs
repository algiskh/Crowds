using System.Collections.Generic;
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
	/// Cutscene K2 "Ночная смена", after the level "Закусочная" — Tools ▸ Crowds ▸ Cutscenes ▸ Build «Ночная смена» →
	/// Assets/Scenes/Cutscene_NightShift.unity. Two sets: the level's own prefab at dawn and, 300 m away, the inside of the diner
	/// (NightShiftCutsceneBuilder.Room.cs). The lines make the timing: <see cref="Script"/> lays them out one after another and sets
	/// the beginning of every shot (T). Safe to re-run,
	/// hand-made changes in the scene are lost. Docs/CutsceneFeature.md.
	/// </summary>
	public static partial class NightShiftCutsceneBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Cutscene_NightShift.unity";
		private const string Log = "[NightShift]", Sounds = "Assets/_Sounds/Cutscene/", MeshPath = "Assets/_Prefabs/Props/Meshes/Cutscene_NightShift.asset";

		// Beginnings of the shots and moments inside them, s: filled by Script().
		private static class T
		{
			internal static float Enter, Talk, Hale, Bite, Plan, Dead, Dawn, Tiptoe, Road, Go, Finish;
			internal static float Known, Muzzle, Lower, Raise, Calm, Push, Dies, Wary, Scold, Ease, Part, Leave, Over, Back;
		}

		// Between the room and the street, s: time passes, and the whole level is switched on and drawn for the first time unseen.
		private const float Black = 1.8f;

		private static readonly List<CutsceneActor> Actors = new();
		private static readonly List<CutsceneMover> Movers = new();
		private static readonly List<CutscenePlayer.Line> Lines = new();
		private static readonly List<CutscenePlayer.Noise> Noises = new();
		private static SoftMesh _soft;
		private static Transform _room;
		private static float _clock, _walkSpeed;

		[MenuItem("Tools/Crowds/Cutscenes/Build «Ночная смена»")]
		public static void Build()
		{
			var level = AssetDatabase.LoadAssetAtPath<GameObject>(DineryLevelBuilder.StoryPath);
			if (level == null || CutsceneCharacters.RayWalk == null)
			{
				Debug.LogError($"{Log} Build the level (Levels ▸ Build Diner (Campaign)) and the cutscene characters first.");
				return;
			}
			if (AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.JodyPrefab) == null)
				CutsceneCharacters.BuildJody();
			CutsceneCharacters.ImportJodyClips();
			if (AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.HalePrefab) == null)
				CutsceneCharacters.BuildHale();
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
			DinerProps.Textures();
			_soft = SoftMesh.Begin(MeshPath);
			Script();

			var outside = new GameObject("Outside").transform;
			Set(level, outside);
			Landscape(outside);
			Bodies(outside);
			_room = new GameObject("Room").transform;
			_room.position = new Vector3(300f, 0f, 0f);
			BuildRoom();
			var cast = new GameObject("Characters").transform;
			var ray = Ray(cast);
			var hale = Hale(cast, ray.transform);
			var jody = Jody(cast, ray, hale);
			Case(hale);
			Shells(ray, jody);
			var drip = Drip();
			Director(outside, ray.transform, drip);

			OrderSurfaces.FitMeshes(scene.GetRootGameObjects()); // UVs for the ordered textures
			EditorSceneManager.SaveScene(scene, ScenePath);
			if (!replace)
			{
				EditorSceneManager.SetActiveScene(open);
				EditorSceneManager.CloseScene(scene, true);
			}
			Attach();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built: {ScenePath}, {T.Finish:0.0} s. Shots at {T.Enter:0.0} {T.Talk:0.0} {T.Hale:0.0} {T.Bite:0.0} {T.Plan:0.0} {T.Dead:0.0} {T.Dawn:0.0} {T.Tiptoe:0.0} {T.Road:0.0} {T.Go:0.0}; " +
			          $"raise {T.Raise:0.0}, push {T.Push:0.0}, dies {T.Dies:0.0}, part {T.Part:0.0}, leave {T.Leave:0.0}.");
		}

		// It plays before the level that follows the diner.
		private static void Attach()
		{
			var next = AssetDatabase.LoadAssetAtPath<LevelDefinition>("Assets/_Data/Levels/Definitions/Level_Key.asset");
			var so = new SerializedObject(next);
			so.FindProperty("_cutsceneBefore").stringValue = System.IO.Path.GetFileNameWithoutExtension(ScenePath);
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(next);
			AndroidBuild.ApplyScenes();
		}

		// ================================================================== script

		private static void Pause(float seconds) => _clock += seconds;

		// A line as long as it takes to read it, then a breath.
		private static void Say(string who, string ru, string en)
		{
			var (speaker, speakerEn, color) = who switch
			{
				"R" => ("РЭЙ", "RAY", new Color(0.45f, 0.85f, 1f)),
				"J" => ("ДЖОДИ", "JODY", new Color(1f, 0.45f, 0.5f)),
				_ => ("ХЕЙЛ", "HALE", new Color(1f, 0.78f, 0.45f)),
			};
			float length = Mathf.Max(1.35f, 0.8f + Mathf.Max(ru.Length, en.Length) / 19f);
			Lines.Add(new CutscenePlayer.Line { Speaker = speaker, SpeakerEn = speakerEn, Color = color, Text = ru, TextEn = en, From = _clock, To = _clock + length });
			_clock += length + 0.22f;
		}

		private static void Script()
		{
			_clock = 3.1f; // Ray walks up to the door
			T.Muzzle = _clock - 0.35f;
			Say("J", "Закрыто!", "We're closed!");
			Say("R", "А кухня?", "What about the kitchen?");
			Pause(0.5f);
			T.Known = _clock;
			Say("J", "...Рэй? Обойди сзади.", "...Ray? Go round the back.");
			Pause(0.35f);

			T.Enter = _clock;
			Pause(3f);
			Say("J", "Я звонила пять часов назад.", "I called five hours ago.");
			Say("R", "Были пробки.", "There was traffic.");
			Pause(0.5f);

			T.Talk = _clock;
			T.Lower = _clock + 0.25f;
			Pause(1.2f);
			Say("J", "Стой там. Меня укусили.", "Stay there. I've been bitten.");
			Say("R", "Кто?", "Who?");
			Say("J", "Линда. Из дневной смены.", "Linda. From the day shift.");
			Pause(0.6f);

			T.Hale = _clock;
			Pause(1.1f);
			Say("J", "Это Хейл. Он вколол мне ампулу.", "That's Hale. He gave me an ampoule.");
			Say("H", "Её хватит на двое суток.", "It buys her two days.");
			Say("R", "Вы врач?", "Are you a doctor?");
			Say("H", "Я из тех, кто это вёз.", "I'm one of those who shipped it.");
			Pause(0.3f);

			T.Bite = _clock;
			Pause(0.5f);
			Say("R", "Меня тоже кусали. В тоннеле. Часа четыре назад.", "I got bitten too. In the tunnel. Four hours ago.");
			T.Raise = _clock - 0.5f;
			Pause(1.3f);
			Say("H", "Опустите. Он бы уже обратился.", "Put it down. He would have turned by now.");
			T.Calm = _clock;
			Say("H", "Вас в армии кололи от гриппа?", "Did the army give you a flu shot?");
			Say("R", "Весь взвод.", "The whole platoon.");
			Say("H", "Это было не от гриппа.", "It wasn't for the flu.");
			Pause(0.9f);

			T.Plan = _clock;
			Pause(0.3f);
			Say("H", "Ваша кровь поможет ей продержаться. Как это сделать, записано в кейсе.", "Your blood will help her hold on. How to do it is in the case.");
			T.Push = _clock - 1.9f;
			T.Over = _clock - 0.1f; // Ray from behind Hale, while they talk
			Say("H", "Материалы ищите у инженеров Нацгвардии. Там могло что-то остаться.", "Look for materials with the National Guard engineers. Something could still be there.");
			Say("R", "Могло?", "Could?");
			Say("H", "Я учёный. Для меня это почти обещание.", "I'm a scientist. For me that's almost a promise.");
			T.Back = _clock - 0.1f;
			Pause(0.9f);
			Say("H", "И извините... за диван.", "And sorry... about the seat.");
			T.Dies = _clock - 0.35f;
			Pause(2.1f);

			T.Dead = _clock;
			T.Wary = _clock + 0.65f; // out of the black first (Director: _dips)
			Pause(2.2f);
			T.Scold = _clock;
			Say("R", "Ты третий раз за ночь дёргаешь затвор. Теперь на мертвеца.", "Third time tonight you rack that thing. Now at a dead man.");
			Pause(0.5f);
			Say("R", "Его не кусали. Он просто умер.", "He wasn't bitten. He just died.");
			T.Ease = _clock;
			Say("J", "Впервые за ночь кто-то умер нормально.", "First one tonight to die like a normal person.");
			Pause(0.7f);

			T.Dawn = _clock; // in the black (Director: _blackouts); her head is on his shoulder already
			Pause(Black + 1.3f);
			Say("R", "Ты как?", "How are you?");
			Say("J", "Укусили, и смену не оплатят. А так шикарно.", "Bitten and unpaid. Otherwise, gorgeous.");
			Pause(0.2f);

			T.Tiptoe = _clock; // both at full height: he just stands, she is up on her toes
			Pause(2.8f);

			T.Road = _clock;
			Pause(0.4f);
			Say("R", "Пикап за завалом. Заберём дом на колёсах у Боба.", "My truck's behind the cave-in. We'll take Bob's motorhome.");
			Say("J", "Туда через очистные. Кто вообще работает в ночную смену?", "Through the sewage plant, then. Who even works the night shift?");
			Pause(0.4f);

			T.Go = _clock;
			Pause(0.8f);
			Say("J", "Пошли.", "Let's go.");
			T.Part = _clock - 0.1f; // she lets go: seen from behind already
			T.Leave = T.Part + 1.5f;
			Pause(5.2f);
			T.Finish = _clock;
		}

		// ================================================================== characters

		private static Vector3 G(float x, float y, float z) => new(x, FloorY + y, z); // on the parking lot
		private static Vector3 I(float x, float y, float z) => _room.TransformPoint(new Vector3(x, y, z)); // in the diner
		private static float Toward(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

		// Where everybody stands.
		private static Vector3 RayIn => I(1.7f, 0f, -2.2f);
		private static Vector3 RayBooth => I(4.3f, 0f, 2f);
		private static Vector3 RayDead => I(4.6f, 0f, 1f);
		private static Vector3 RayOut => G(-15f, 0f, -5.5f);
		private static Vector3 JodyIn => I(4.5f, 0f, -1.9f);
		private static Vector3 JodyBite => I(6.9f, 0f, 1.1f);
		private static Vector3 JodyDead => I(6.1f, 0f, 1.95f);
		private const float JodyScale = 0.95f; // 1.6 m here: at her full 1.68 she would have to stoop to his shoulder, not to reach up
		private static Vector3 JodyLean => RayOut + new Vector3(0.26f, 0f, 0.555f); // her head on his right shoulder, clear of the AR (he looks at −X, +Z is his right)
		private static Vector3 JodyOut => RayOut + new Vector3(0.28f, 0f, 0.64f); // after it, before they go
		private static Vector3 HaleSeat => I(7.4f, 0.03f, 3.95f);

		private static CutsceneActor Put(Transform cast, string prefab, string name)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), cast);
			go.name = name;
			var actor = go.GetComponent<CutsceneActor>();
			Actors.Add(actor);
			return actor;
		}

		private static CutsceneMover Move(GameObject go, params CutsceneMover.Key[] keys)
		{
			var mover = go.AddComponent<CutsceneMover>();
			mover.Keys = keys;
			Movers.Add(mover);
			return mover;
		}

		// At one speed, then half a step to stand still. Returns the moment the walk ends.
		private static float Walk(List<CutsceneMover.Key> keys, float time, Vector3 from, Vector3 to, float speed, bool cut)
		{
			const float brake = 0.4f;
			var turn = new Vector3(0f, Toward(from, to), 0f);
			float way = (to - from).magnitude, cruise = way / speed - brake * 0.5f;
			keys.Add(K(time, from, turn, cut: cut, go: true));
			keys.Add(K(time + cruise - 0.2f, Vector3.Lerp(from, to, (cruise - 0.2f) * speed / way), turn));
			keys.Add(K(time + cruise, Vector3.Lerp(from, to, cruise * speed / way), turn));
			keys.Add(K(time + cruise + brake, to, turn, stop: true));
			return time + cruise + brake;
		}

		private static void Steps(float from, float to, AnimationClip walk, List<float> landings, float volume, float rate = 1f)
		{
			int n = 0;
			for (float loop = from; loop < to; loop += walk.length / rate)
				foreach (float landing in landings)
					if (loop + landing < to)
						Sound($"Assets/_Sounds/Footsteps/step_concrete_{n++ % 10 + 1:00}.wav", loop + landing, volume);
		}

		private static void Sound(string path, float time, float volume)
		{
			var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
			if (clip == null)
				Debug.LogError($"{Log} No sound {path}.");
			Noises.Add(new CutscenePlayer.Noise { Clip = clip, Time = time, Volume = volume });
		}

		private static GameObject Shotgun(GameObject owner)
		{
			var hand = CutsceneCharacters.Bone(owner, "RightHand");
			var gun = AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ShotgunConfig.asset");
			var model = (GameObject)PrefabUtility.InstantiatePrefab(CutsceneWeapons.Model(gun), hand);
			float scale = hand.lossyScale.x; // the grip of the game (PlayerAnimator of SampleScene)
			model.transform.SetLocalPositionAndRotation(new Vector3(-0.0035f, 0.05f, -0.0025f) / scale, Quaternion.Euler(274.91122f, 234.86006f, 224.41472f));
			model.transform.localScale = Vector3.one / scale;
			return model;
		}

		// Ray standing still, there and back.
		private static CutsceneActor.Cue Stand(float time, float fade = 0f) => new() { Clip = CutsceneCharacters.RayStand, Time = time, Fade = fade, From = CutsceneCharacters.StandFrom, Span = CutsceneCharacters.StandSpan };

		private static CutsceneActor Ray(Transform cast)
		{
			var ray = Put(cast, CutsceneCharacters.RayPrefab, "Ray");
			// The AR from the diner level, on his back all the time.
			CutsceneCharacters.SlingOnBack(ray.gameObject, AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ARConfig.asset"));
			var walk = CutsceneCharacters.RayWalk;
			var landings = new List<float>();
			float speed = _walkSpeed = CutsceneCharacters.Stride(ray.gameObject, walk, landings, CutsceneCharacters.CalmWalk);
			var keys = new List<CutsceneMover.Key>();
			// He stops a little right of the door's middle: the camera looks past his right side into the gap of the far leaf.
			float atDoor = Walk(keys, 0f, G(13.1f + speed * 2.6f, 0f, 0.3f), G(13.1f, 0f, 0.3f), speed, false);
			// The barrel comes out of the crack: he starts back, half a step.
			float starts = Mathf.Max(atDoor, T.Muzzle + 0.12f);
			Vector3 door = G(13.1f, 0f, 0.3f), away = door + Vector3.right * 0.2f;
			keys.Add(K(starts, door, new Vector3(0f, -90f, 0f), stop: true));
			keys.Add(K(starts + 0.5f, away, new Vector3(0f, -90f, 0f), stop: true));
			float inside = T.Enter + 0.5f, entered = Walk(keys, inside, I(-2.5f, 0f, -2.2f), RayIn, speed, true);
			void Key(float time, Vector3 at, float yaw, bool cut = false) => keys.Add(K(time, at, new Vector3(0f, yaw, 0f), stop: true, cut: cut));
			Key(T.Bite, RayBooth, Toward(RayBooth, HaleSeat) - 8f, true);
			Key(T.Dead, RayDead, Toward(RayDead, HaleSeat), true);
			Key(T.Dawn, RayOut, -92f, true);
			Key(T.Go, RayOut, -92f);
			Key(T.Leave, RayOut, -92f);
			keys.Add(K(T.Leave + 0.5f, RayOut + Vector3.left * (speed * 0.25f), new Vector3(0f, -90f, 0f)));
			keys.Add(K(T.Finish, RayOut + Vector3.left * (speed * (T.Finish - T.Leave - 0.25f)), new Vector3(0f, -90f, 0f), go: true));
			Move(ray.gameObject, keys.ToArray());
			// The feet are planted in the very pose he is in at that moment: the clip begun anew would jump.
			var still = Planted(starts, 0f, 0f);
			still.From += still.Span * (0.5f - 0.5f * Mathf.Cos(Mathf.PI * (starts - atDoor + 0.4f) / still.Span));
			still.Span = 0.001f;
			// In the diner he stands straight (RayStandEven); at the door and at dawn as before.
			var even = CutsceneCharacters.RayStandEven();
			CutsceneActor.Cue Even(float time, float fade)
			{
				var cue = Stand(time, fade);
				cue.Clip = even;
				return cue;
			}
			ray.Cues = new[]
			{
				new CutsceneActor.Cue { Clip = walk, Rate = CutsceneCharacters.CalmWalk },
				Stand(atDoor - 0.4f, 0.4f),
				still,
				Planted(starts + 0.02f, 0.6f, 0.05f),
				new CutsceneActor.Cue { Clip = walk, Time = inside, Rate = CutsceneCharacters.CalmWalk },
				Even(entered - 0.4f, 0.5f),
				Stand(T.Dawn),
				new CutsceneActor.Cue { Clip = walk, Time = T.Leave, Fade = 0.45f, Rate = CutsceneCharacters.CalmWalk },
			};
			CutsceneActor.Cue Planted(float time, float fade, float step)
			{
				var cue = Stand(time, fade);
				(cue.Planted, cue.Step) = (true, step);
				return cue;
			}
			ray.Startle(new Vector2(starts, 11f));
			// The hands come up, the palms to the door: easy. They go down when she knows him. The right one stays low: the barrel is seen past it.
			ray.transform.SetPositionAndRotation(away, Quaternion.Euler(0f, -90f, 0f));
			foreach (bool right in new[] { false, true })
			{
				float x = right ? 1f : -1f;
				Vector3 There(Vector3 v) => ray.transform.rotation * new Vector3(v.x * x, v.y, v.z);
				var spot = Child(ray.transform, right ? "Right hand up" : "Left hand up");
				spot.SetPositionAndRotation(away + There(right ? new Vector3(0.3f, 0.95f, 0.17f) : new Vector3(0.33f, 1.14f, 0.24f)),
					Quaternion.LookRotation(There(right ? new Vector3(0.15f, 0.25f, 0.95f) : new Vector3(0.12f, 0.8f, 0.58f)), There(right ? new Vector3(0.1f, 0.95f, -0.25f) : new Vector3(0.1f, 0.58f, -0.8f))) * HandRest(CutsceneCharacters.RayPrefab, right));
				ray.AddHold(spot, CutsceneCharacters.Bone(ray.gameObject, right ? "RightHand" : "LeftHand"), Vector3.zero, Quaternion.identity, starts + (right ? 0.08f : 0f), 0.6f, T.Known + 0.35f, false,
					There(new Vector3(0.7f, -1f, -0.5f)), CounterCutsceneBuilder.Relaxed(ray, CutsceneCharacters.RayPrefab, right, 0.5f));
			}
			Sound("Assets/_Sounds/Footsteps/step_concrete_03.wav", starts + 0.28f, 0.4f);
			Sound("Assets/_Sounds/Footsteps/step_concrete_07.wav", starts + 0.55f, 0.35f);
			Steps(0f, atDoor, walk, landings, 0.4f, CutsceneCharacters.CalmWalk);
			Steps(inside, entered, walk, landings, 0.35f, CutsceneCharacters.CalmWalk);
			Steps(T.Leave, T.Finish - 0.6f, walk, landings, 0.3f, CutsceneCharacters.CalmWalk);
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);
			return ray;
		}

		// The turn of a hand for "fingers along +Z, its back up", from the T-pose of the prefab (which faces +Z).
		internal static Quaternion HandRest(string prefab, bool right = false)
		{
			var go = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
			return Quaternion.Inverse(Quaternion.LookRotation(right ? Vector3.right : Vector3.left, Vector3.up)) *
			       (Quaternion.Inverse(go.transform.rotation) * CutsceneCharacters.Bone(go, right ? "RightHand" : "LeftHand").rotation);
		}

		private static CutsceneActor Jody(Transform cast, CutsceneActor ray, CutsceneActor hale)
		{
			var jody = Put(cast, CutsceneCharacters.JodyPrefab, "Jody");
			var go = jody.gameObject;
			go.transform.localScale *= JodyScale;
			AnimationClip idle = CutsceneCharacters.Jody("Jody_Idle"), aim = CutsceneCharacters.Jody("Jody_Aim"), walk = CutsceneCharacters.Jody("Jody_Walk"),
				armed = CutsceneCharacters.Jody("Jody_RifleIdle"), silent = CutsceneCharacters.Jody("Jody_Tablet");
			var landings = new List<float>();
			float own = CutsceneCharacters.Stride(go, walk, landings);
			Matt(go);
			var shotgun = Shotgun(go);
			Move(shotgun).Shown = new Vector2(0f, T.Dawn); // outside, at dawn, her hands are empty
			Transform rayChest = CutsceneCharacters.Bone(ray.gameObject, "Spine2"), haleHead = CutsceneCharacters.Bone(hale.gameObject, "Head");
			var held = CutsceneCharacters.LongGun(go, shotgun.GetComponent<WeaponModel>(), CutsceneCharacters.JodyHold, aim, armed, T.Dawn,
				new CutsceneActor.Aim { Target = rayChest, To = T.Lower, Out = 0.7f }, // the same times as her cues below
				new CutsceneActor.Aim { Target = rayChest, From = T.Raise, In = 0.5f, To = T.Calm, Out = 0.8f },
				new CutsceneActor.Aim { Target = haleHead, From = T.Dead, To = T.Ease, Out = 0.9f });
			held.Racks = Racks;
			if (held.Pump == null)
				Debug.LogError($"{Log} The shotgun has no Pump: run Content ▸ Build Cutscene Weapons.");
			jody.Carry(held);

			// At dawn she leans on him, half turned to him, from the first frame on; then she steps off.
			const float lean = -132f, turnAround = 0.8f, step = 0.06f, steps = 1.1f; // a step of her feet, how high and how long both take
			float booth = Toward(JodyBite, HaleSeat) - 25f, way = _walkSpeed * (T.Finish - T.Leave - 0.25f);
			var keys = new List<CutsceneMover.Key>();
			void Key(float time, Vector3 at, float yaw, bool cut = false) => keys.Add(K(time, at, new Vector3(0f, yaw, 0f), stop: true, cut: cut));
			Key(0f, JodyIn, Toward(JodyIn, RayIn));
			Key(T.Bite, JodyBite, booth, true);
			Key(T.Raise, JodyBite, booth);
			Key(T.Raise + turnAround, JodyBite, Toward(JodyBite, RayBooth));
			Key(T.Dead, JodyDead, Toward(JodyDead, HaleSeat), true);
			Key(T.Dawn, JodyLean, lean, true);
			Key(T.Part, JodyLean, lean);
			Key(T.Leave - 0.2f, JodyOut, lean + 12f);
			keys.Add(K(T.Leave + 0.8f, JodyOut + new Vector3(-_walkSpeed * 0.3f, 0f, 0.02f), new Vector3(0f, -100f, 0f)));
			keys.Add(K(T.Leave + 2f, JodyOut + new Vector3(-_walkSpeed * 1.9f, 0f, 0.15f), new Vector3(0f, -90f, 0f)));
			keys.Add(K(T.Finish, JodyOut + new Vector3(-way - 0.45f, 0f, 0.25f), new Vector3(0f, -90f, 0f), go: true));
			Move(go, keys.ToArray());
			// With the gun lowered she stands in one clip while she speaks and in another, livelier one while she is silent; the arms
			// (a layer) stay in the first one all along, so they and the gun don't notice the change. Her feet are planted: they step
			// when the gun goes up or down; between the two calm clips they stay and only her weight moves.
			const float straight = 0.8f, knees = 0.85f; // the clips stand on bent knees, wider apart than the feet
			List<CutsceneActor.Cue> body = new(), arms = new();
			void Both(CutsceneActor.Cue cue, float bodyFade = 0f)
			{
				if (cue.Clip == aim)
					cue.Straight = straight;
				arms.Add(cue);
				if (bodyFade > 0f)
					(cue.Fade, cue.Step) = (bodyFade, step);
				body.Add(cue);
			}
			void Calm(float from, float to, float fade)
			{
				const float change = 0.9f, shortest = 3f;
				arms.Add(new CutsceneActor.Cue { Clip = armed, Time = from, Fade = fade });
				float free = from; // silent since
				void Stand(AnimationClip clip, float time, float at) => body.Add(new CutsceneActor.Cue
					{ Clip = clip, Time = time, Fade = time > from ? change : steps, From = at, Planted = true, Step = time > from ? 0f : step, Spread = clip == armed ? 0.45f : 0.8f, Straight = straight, Knees = knees });
				void Speak(float time) => Stand(armed, time, time - from);
				void Silent(float time) => Stand(silent, time, time - T.Lower);
				foreach (var line in Lines)
				{
					if (line.Speaker != "ДЖОДИ" || line.From < from || line.From > to)
						continue;
					float start = line.From - change * 0.7f;
					if (start - free >= shortest)
					{
						Silent(free);
						Speak(start);
					}
					else if (free == from)
						Speak(from);
					free = line.To + 0.1f;
				}
				if (free == from || to - free >= shortest)
					Silent(free);
			}
			Both(new CutsceneActor.Cue { Clip = aim, Planted = true });
			Calm(T.Lower, T.Raise, 0.7f);
			Both(new CutsceneActor.Cue { Clip = aim, Time = T.Raise, Fade = 0.5f, Planted = true }, turnAround);
			Calm(T.Calm, T.Dead, 0.8f);
			Both(new CutsceneActor.Cue { Clip = aim, Time = T.Dead, Planted = true });
			Calm(T.Ease, T.Dawn, 0.9f);
			foreach (var cue in new[]
			{
				new CutsceneActor.Cue { Clip = idle, Time = T.Dawn, From = 2f, Planted = true },
				new CutsceneActor.Cue { Clip = walk, Time = T.Leave, Fade = 0.8f, Rate = _walkSpeed / own },
			})
				Both(cue);
			// Off her toes and half a step back from him.
			body.Insert(body.Count - 1, new CutsceneActor.Cue { Clip = idle, Time = T.Part + 0.3f, Fade = T.Leave - T.Part - 0.35f, From = 2.3f + T.Part - T.Dawn, Planted = true, Step = 0.04f });
			jody.Cues = body.ToArray();
			jody.SetLayer(ArmsMask(), arms.ToArray());
			Sound("Assets/_Sounds/shotgun_clock.mp3", Racks[0], 0.6f);
			Sound("Assets/_Sounds/shotgun_clock.mp3", Racks[1], 0.35f);

			// The right arm nearly straight, the hand on his chest; the left one behind him.
			// Points that move with his back.
			Stand(0f).Clip.SampleAnimation(ray.gameObject, 18.8f);
			ray.transform.SetPositionAndRotation(RayOut, Quaternion.Euler(0f, -92f, 0f));
			Vector3 shoulder = CutsceneCharacters.Bone(ray.gameObject, "RightArm").position;
			Transform Spot(string name, Vector3 from, Vector3 fingers, Vector3 back, bool right, string whose = CutsceneCharacters.JodyPrefab)
			{
				var spot = Child(CutsceneCharacters.Bone(ray.gameObject, "Spine2"), name);
				spot.SetPositionAndRotation(shoulder + from, Quaternion.LookRotation(fingers, back) * HandRest(whose, right));
				return spot;
			}
			// The left palm between his neck and his right shoulder blade, clear of the AR across his back, in line with the forearm; the elbow hangs.
			jody.AddHold(Spot("HugBack", new Vector3(0.168f, -0.02f, -0.155f), new Vector3(-0.15f, 0.8f, -0.55f), new Vector3(1f, 0.1f, 0f), false), CutsceneCharacters.Bone(go, "LeftHand"),
				Vector3.zero, Quaternion.identity, T.Dawn, 1.5f, T.Part + 0.1f, true, new Vector3(0.8f, -1f, 0.3f));
			jody.AddHold(Spot("HugChest", new Vector3(-0.17f, -0.14f, -0.07f), new Vector3(-0.2f, 0.15f, -1f), Vector3.left, true), CutsceneCharacters.Bone(go, "RightHand"),
				Vector3.zero, Quaternion.identity, T.Dawn, 1.5f, T.Part, true);
			// His right arm hangs, the hand in front of the thigh: straight down it would stand in her apron.
			var hangs = Spot("HandHangs", new Vector3(-0.17f, -0.5f, -0.06f), new Vector3(-0.22f, -1f, -0.1f), new Vector3(-0.75f, 0.15f, 0.65f), true, CutsceneCharacters.RayPrefab);
			ray.AddHold(hangs, CutsceneCharacters.Bone(ray.gameObject, "RightHand"), Vector3.zero, Quaternion.identity, T.Dawn, 1.3f, T.Part - 0.2f, true, new Vector3(0.8f, -0.4f, 0.25f),
				CounterCutsceneBuilder.Relaxed(ray, CutsceneCharacters.RayPrefab, true, 2.1f));
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);
			jody.LeanOn(new CutsceneActor.Rest { Head = Shoulder(ray.gameObject), From = T.Dawn, To = T.Part + 0.15f, Out = 1.5f, Heels = 36f, Lean = 14f });

			// He turns his head to her while he tells her off.
			ray.LookAt(CutsceneCharacters.Bone(go, "Head"), new[] { new Vector2(T.Scold - 0.2f, T.Scold + 3.6f) }, 60f, 0f, 0.3f, 0.6f);
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);

			// No bandage on the bitten leg yet: a cylinder over the stocking didn't sit on it (TODO in Docs/Story/ModelsNeeded.md).
			PrefabUtility.RecordPrefabInstancePropertyModifications(jody);
			return jody;
		}

		// The sky reflected in her hair made it grey, in the room and at dawn: copies of her materials without it, only for this scene.
		internal static void Matt(GameObject jody, string prefix = "K2")
		{
			foreach (var skin in jody.GetComponentsInChildren<SkinnedMeshRenderer>())
			{
				var materials = skin.sharedMaterials;
				for (int i = 0; i < materials.Length; i++)
				{
					var m = Own($"{prefix}_{skin.name}_{i}", materials[i].shader.name);
					m.shader = materials[i].shader;
					m.CopyPropertiesFromMaterial(materials[i]);
					m.SetFloat("_EnvironmentReflections", 0f);
					m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
					if (m.HasProperty("_Smoothness"))
						m.SetFloat("_Smoothness", Mathf.Min(0.2f, m.GetFloat("_Smoothness")));
					EditorUtility.SetDirty(m);
					materials[i] = m;
				}
				skin.sharedMaterials = materials;
				PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
			}
		}

		// She works the pump: when the gun comes up at Ray, and over the dead Hale.
		private static float[] Racks => new[] { T.Raise + 0.4f, T.Wary };

		// Each time a shell flies out of the port on the side of the camera (her left), falls, hops once and stays on the floor.
		private static void Shells(CutsceneActor ray, CutsceneActor jody)
		{
			BulletMarks.Ensure();
			var root = Child(_room, "Shells");
			var gun = jody.GetComponentInChildren<WeaponModel>(true).transform;
			for (int i = 0; i < Racks.Length; i++)
			{
				float time = Racks[i] + 0.09f; // the pump is back
				foreach (var actor in new[] { ray, jody })
				{
					actor.GetComponent<CutsceneMover>().Evaluate(time);
					actor.Evaluate(time);
				}
				Vector3 at = root.InverseTransformPoint(gun.TransformPoint(new Vector3(-0.03f, 0.035f, 0.085f))),
					speed = root.InverseTransformDirection(-gun.right * 1.2f + gun.forward * 0.55f) + Vector3.up * 1.45f;
				var turn = (Quaternion.Inverse(root.rotation) * gun.rotation).eulerAngles;
				const float step = 0.04f, ground = 0.003f;
				var spin = new Vector3(760f, 240f, 0f);
				var keys = new List<CutsceneMover.Key> { K(time, at, turn, go: true) };
				for (int hop = 0; hop < 3;)
				{
					time += step;
					at += speed * step + Vector3.down * (9.81f * step * step * 0.5f);
					speed += Vector3.down * (9.81f * step);
					turn += spin * step;
					if (at.y <= ground)
					{
						at.y = ground;
						hop++;
						speed = new Vector3(speed.x * 0.45f, -speed.y * 0.28f, speed.z * 0.45f);
						spin *= 0.4f;
						turn.x = Mathf.Round(turn.x / 360f) * 360f; // lies along the floor
						turn.z = 0f;
					}
					keys.Add(K(time, at, turn, stop: hop == 3));
				}
				var shell = DinerProps.Put(root, "Assets/_Prefabs/Props/BulletMarks/Casing_Shotgun.prefab", keys[0].Position, keys[0].Euler, "Shell");
				Move(shell, keys.ToArray()).Shown = new Vector2(keys[0].Time, T.Dawn);
			}
			jody.Cues = jody.Cues; // lets go of the graphs
			ray.Cues = ray.Cues;
		}

		// Where Jody's head bone is when her left cheek lies on Ray's right shoulder (he stands posed at RayOut). Rides on his back.
		private static Transform Shoulder(GameObject ray)
		{
			Vector3 neck = CutsceneCharacters.Bone(ray, "Neck").position, arm = CutsceneCharacters.Bone(ray, "RightArm").position, at = Vector3.Lerp(neck, arm, 0.72f);
			var skin = ray.GetComponentInChildren<SkinnedMeshRenderer>();
			var mesh = new Mesh();
			skin.BakeMesh(mesh, true);
			float top = at.y; // the jacket there
			foreach (var v in mesh.vertices)
			{
				var p = skin.transform.TransformPoint(v);
				if (new Vector2(p.x - at.x, p.z - at.z).sqrMagnitude < 0.04f * 0.04f && p.y < at.y + 0.15f)
					top = Mathf.Max(top, p.y);
			}
			Object.DestroyImmediate(mesh);
			at.y = top;
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.JodyPrefab);
			var bone = Quaternion.Inverse(prefab.transform.rotation) * CutsceneCharacters.Bone(prefab, "Head").rotation;
			var face = Quaternion.Euler(0f, -108f, 0f) * Quaternion.Euler(6f, 0f, 0f) * Quaternion.Euler(0f, 0f, 36f); // the crown toward his head
			var spot = Child(CutsceneCharacters.Bone(ray, "Spine2"), "HeadOnShoulder");
			spot.SetPositionAndRotation(at - face * new Vector3(-0.075f, 0.05f, 0.045f) + new Vector3(0f, 0.045f, 0f), face * bone);
			return spot;
		}

		private static AvatarMask ArmsMask()
		{
			const string path = "Assets/_Animations/Cutscene/Arms.mask";
			var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
			if (mask == null)
				AssetDatabase.CreateAsset(mask = new AvatarMask(), path);
			for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
				mask.SetHumanoidBodyPartActive(part, part is AvatarMaskBodyPart.LeftArm or AvatarMaskBodyPart.RightArm
					or AvatarMaskBodyPart.LeftFingers or AvatarMaskBodyPart.RightFingers);
			EditorUtility.SetDirty(mask);
			return mask;
		}

		private static CutsceneActor Hale(Transform cast, Transform ray)
		{
			var hale = Put(cast, CutsceneCharacters.HalePrefab, "Hale");
			var go = hale.gameObject;
			go.transform.SetPositionAndRotation(HaleSeat, Quaternion.Euler(0f, -90f, 0f));
			hale.Cues = new[] { new CutsceneActor.Cue { Clip = CutsceneCharacters.Hale("Hale_Sit") } }; // bent over himself
			// Right under the lamp: matt and a bit darker than his own material, so the light shows him and doesn't burn him out.
			const string textures = CutsceneCharacters.HaleFolder + "Textures/node_67771871-0057-4b62-b646-65c5a1de8718_";
			var cloth = Lit("Hale_UnderLamp", new Color(0.72f, 0.7f, 0.7f), 0.08f, 0f, textures + "BaseColor.png");
			cloth.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "Normal_Bake.png"));
			cloth.SetFloat("_BumpScale", 0.6f);
			cloth.EnableKeyword("_NORMALMAP");
			cloth.SetFloat("_SpecularHighlights", 0f);
			cloth.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
			foreach (var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>())
				skin.sharedMaterial = cloth;
			hale.Slump(T.Dies, 5f);
			// He lifts his head and turns to Ray while he speaks (spans of his lines, close ones joined).
			var face = Child(ray, "Face");
			face.localPosition = new Vector3(0f, 1.55f, 0f);
			var spans = new List<Vector2>();
			foreach (var line in Lines)
				if (line.Speaker == "ХЕЙЛ" && line.From < T.Dies)
				{
					Vector2 span = new(line.From - 0.35f, Mathf.Min(line.To + 0.5f, T.Dies - 0.2f));
					if (spans.Count > 0 && span.x - spans[^1].y < 1.2f)
						spans[^1] = new Vector2(spans[^1].x, span.y);
					else
						spans.Add(span);
				}
			// Only the head: a turn of the chest pulled the right hand up from the case.
			hale.LookAt(face, spans.ToArray(), 45f, 16f, 0f, 0.8f);
			// The left forearm on the table, by his mug.
			var rest = Child(_room, "HaleLeftHand");
			rest.SetPositionAndRotation(I(7.02f, TableY + 0.09f, 3.72f), Quaternion.LookRotation(new Vector3(-1f, -0.06f, 0.2f), Vector3.up) * HandRest(CutsceneCharacters.HalePrefab));
			hale.AddHold(rest, CutsceneCharacters.Bone(go, "LeftHand"), Vector3.zero, Quaternion.identity, 0f);
			Move(go).Shown = new Vector2(T.Enter, T.Dawn);
			return hale;
		}

		// The orange cooler case on the table at his right; Hale's right hand lies on it and pushes it to Ray.
		// What they take out of it (the notes and an ampoule) is only told later, in the game.
		private static void Case(CutsceneActor hale)
		{
			var box = Child(_room, "Case");
			Material orange = Lit("Case_Orange", new Color(0.85f, 0.3f, 0.05f), 0.35f), dark = Lit("Diner_Dark", new Color(0.05f, 0.05f, 0.055f), 0.4f),
				white = Lit("Diner_Label", new Color(0.85f, 0.85f, 0.8f), 0.2f);
			const float rim = 0.105f;
			Soft("Body", box, orange, new Vector3(0f, rim * 0.5f, 0f), new Vector3(0.3f, rim, 0.4f), 0.015f);
			Soft("Seam", box, dark, new Vector3(0f, rim - 0.002f, 0f), new Vector3(0.304f, 0.008f, 0.404f), 0.002f);
			var lid = Child(box, "Lid");
			lid.localPosition = new Vector3(0f, rim, 0.2f);
			Soft("Top", lid, orange, new Vector3(0f, 0.0285f, -0.2f), new Vector3(0.3f, 0.053f, 0.4f), 0.015f);
			Soft("Handle", box, dark, new Vector3(0f, 0.1f, -0.215f), new Vector3(0.12f, 0.03f, 0.03f), 0.01f);
			Soft("Label", lid, white, new Vector3(-0.02f, 0.056f, -0.24f), new Vector3(0.12f, 0.003f, 0.18f), 0.001f);
			Soft("LabelSide", box, white, new Vector3(-0.07f, 0.06f, -0.201f), new Vector3(0.1f, 0.05f, 0.003f), 0.001f);
			Vector3 from = new(6.78f, TableY, 4.25f), to = new(6.52f, TableY, 4.2f), turn = new(0f, 4f, 0f);
			Move(box.gameObject, K(0f, from, turn), K(T.Push, from, turn, stop: true), K(T.Push + 1.3f, to, new Vector3(0f, -3f, 0f), stop: true));

			box.SetLocalPositionAndRotation(from, Quaternion.Euler(turn));
			var spot = Child(box, "HandSpot");
			// The wrist just past the near edge, above the lid: the palm lies on it, the forearm stays out of the case.
			spot.SetPositionAndRotation(box.TransformPoint(new Vector3(0.2f, 0.25f, 0.05f)),
				Quaternion.LookRotation(new Vector3(-1f, -0.12f, -0.1f), Vector3.up) * HandRest(CutsceneCharacters.HalePrefab, true));
			hale.Hold(spot, CutsceneCharacters.Bone(hale.gameObject, "RightHand"), Vector3.zero, Quaternion.identity, 0f);
			PrefabUtility.RecordPrefabInstancePropertyModifications(hale);
		}

		// ================================================================== camera, light, sound

		private static void Director(Transform outside, Transform ray, CutsceneDrip drip)
		{
			// Dawn behind the mountain, both times we are outside.
			var sun = new GameObject("DawnSun").AddComponent<Light>();
			sun.type = LightType.Directional;
			sun.transform.rotation = Quaternion.LookRotation(new Vector3(1f, -0.3f, -0.55f));
			sun.color = new Color(1f, 0.6f, 0.36f);
			sun.intensity = 1.5f;
			sun.shadows = LightShadows.Soft;
			var sky = Own("Diner_DawnSky", "Crowds/Night Sky");
			sky.SetColor("_Zenith", new Color(0.14f, 0.2f, 0.38f));
			sky.SetColor("_Horizon", new Color(0.85f, 0.52f, 0.42f));
			sky.SetColor("_Fire", new Color(1.5f, 0.75f, 0.3f));
			sky.SetVector("_FireDir", new Vector4(-1f, 0f, 0.3f, 0f));
			sky.SetFloat("_FireSize", 1.3f);
			EditorUtility.SetDirty(sky);
			RenderSettings.skybox = sky;
			RenderSettings.sun = sun;
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.ExponentialSquared;
			RenderSettings.fogColor = new Color(0.58f, 0.42f, 0.42f);
			RenderSettings.fogDensity = 0.0048f;

			var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
			var camera = cameraObject.AddComponent<Camera>();
			cameraObject.AddComponent<AudioListener>();
			camera.nearClipPlane = 0.05f;
			camera.farClipPlane = 400f;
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
			Transform Focus(string name, Vector3 at) => Mark("Focus_" + name, at, at + Vector3.forward);
			var player = new GameObject("Cutscene").AddComponent<CutscenePlayer>();
			var so = new SerializedObject(player);
			var shots = so.FindProperty("_shots");
			shots.arraySize = 0;
			void Shot(string name, float from, float to, Vector3 at0, Vector3 look0, Vector3 at1, Vector3 look1, float fov0, float fov1, Transform focus, bool street, float sway = 0.25f,
				GameObject hidden = null)
			{
				int i = shots.arraySize++;
				var s = shots.GetArrayElementAtIndex(i);
				s.FindPropertyRelative("Name").stringValue = name;
				s.FindPropertyRelative("Duration").floatValue = to - from;
				s.FindPropertyRelative("From").objectReferenceValue = Mark($"{i + 1} {name} from", at0, look0);
				s.FindPropertyRelative("To").objectReferenceValue = Mark($"{i + 1} {name} to", at1, look1);
				s.FindPropertyRelative("FovFrom").floatValue = fov0;
				s.FindPropertyRelative("FovTo").floatValue = fov1;
				s.FindPropertyRelative("Focus").objectReferenceValue = focus;
				s.FindPropertyRelative("Outside").boolValue = street;
				s.FindPropertyRelative("Sway").floatValue = sway;
				s.FindPropertyRelative("Hidden").objectReferenceValue = hidden;
			}
			var rayFocus = Child(ray, "Focus");
			rayFocus.position = ray.position + Vector3.up * 1.2f;

			// From the right of the walk, so the barrel out of the door is seen from the side.
			Shot("Closed", 0f, T.Enter, G(18.5f, 1.35f, 3.1f), G(11.5f, 1.45f, -0.1f), G(15.7f, 1.45f, 2.75f), G(11.5f, 1.3f, 0.1f), 40f, 35f, rayFocus, true);
			// From the side, through the taken-out wall: both at full height.
			Vector3 side = I(2.9f, 1.3f, -7.6f), middle = I(3.1f, 1.1f, -2f);
			Shot("Enter", T.Enter, T.Talk, side, middle, side, middle, 31f, 31f, Focus("Enter", middle), false, 0.1f, _nearSide.gameObject);
			var jodyIn = JodyIn + Vector3.up * 1.15f;
			Shot("Talk", T.Talk, T.Hale, I(0.55f, 1.62f, -3f), jodyIn, I(0.95f, 1.58f, -2.9f), jodyIn, 32f, 30f, Focus("Jody", jodyIn), false);
			var hale = HaleSeat + new Vector3(-0.1f, 0.95f, 0f);
			Shot("Hale", T.Hale, T.Bite, I(2.5f, 1.5f, -0.6f), hale + new Vector3(-1.2f, 0.1f, 0.2f), I(4.9f, 1.35f, 0.9f), hale + new Vector3(-0.35f, -0.05f, 0f), 37f, 34f, Focus("Hale", hale), false);
			Vector3 all = I(5.9f, 1.05f, 2.2f);
			Shot("Bite", T.Bite, T.Plan, I(2.15f, 1.7f, -1.75f), all, I(2.4f, 1.66f, -1.45f), all, 33f, 32f, Focus("All", all), false, 0.2f);
			Vector3 table = I(6.75f, 0.95f, 3.65f);
			Vector3 planFrom = I(5.5f, 1.5f, 0.75f), planTo = I(5.75f, 1.36f, 1.35f);
			Vector3 PlanAt(float time) => Vector3.Lerp(planFrom, planTo, Mathf.InverseLerp(T.Plan, T.Dead, time));
			Shot("Plan", T.Plan, T.Over, planFrom, table + Vector3.right * 0.1f, PlanAt(T.Over), table, 32f, 31f, Focus("Table", table), false, 0.15f);
			// Once, Ray from behind Hale: from above the back of his seat, with his back on the left and the case on the right.
			Vector3 rayFace = RayBooth + Vector3.up * 1.5f, behind = I(8.3f, 1.95f, 4.82f), across = I(6.2f, 1.1f, 3.35f);
			Shot("Over", T.Over, T.Back, behind, across, behind + new Vector3(-0.06f, -0.02f, -0.03f), across, 46f, 45f, Focus("Ray", rayFace), false, 0.1f);
			// Ray stands in the dark between the lamps: a warm fill from the side of Hale's table, only in this shot.
			var fill = Lamp("OverFill", _room, LightType.Point, new Vector3(5.7f, 1.9f, 2.9f), new Color(1f, 0.75f, 0.5f), 2.2f, 3.2f);
			Move(fill.gameObject).Shown = new Vector2(T.Over, T.Back);
			Shot("Plan", T.Back, T.Dead, PlanAt(T.Back), table, planTo, table, 31f, 30f, Focus("Table2", table), false, 0.15f);
			Vector3 still = I(0.55f, 1.66f, 0.65f), far = I(6.2f, 1f, 2.3f);
			Shot("Dead", T.Dead, T.Dawn, still, far, still, far, 28f, 28f, Focus("Far", far), false, 0.04f);

			Marks(outside);
			// Outside everything is laid out from Ray: one step to the side moves the whole shot.
			Vector3 R(float x, float y, float z) => RayOut + new Vector3(x, y, z);
			Shot("Dawn", T.Dawn, T.Tiptoe, R(2.9f, 1.5f, -0.4f), R(-0.07f, 1.28f, 0.67f), R(2.65f, 1.48f, -0.2f), R(-0.07f, 1.3f, 0.67f), 33f, 31f, rayFocus, true);
			Vector3 faces = R(0.12f, 1.48f, 0.25f), whole = R(0.1f, 0.85f, 0.3f);
			Shot("Tiptoe", T.Tiptoe, T.Road, R(-2.75f, 0.75f, 2.75f), whole, R(-2.6f, 0.75f, 2.6f), whole, 29f, 28f, Focus("Whole", whole), true, 0.1f);
			var lamps = DawnLamps(outside, (R(2.9f, 1.5f, -0.4f), R(-0.07f, 1.28f, 0.67f), 33f), (R(-2.75f, 0.75f, 2.75f), whole, 29f));
			// Low and to the side: they stand high in the frame, over the subtitle, at its left; the plant stays clear of them.
			Shot("Road", T.Road, T.Go, R(3.5f, 1.1f, 1.45f), R(-25f, 4.4f, -0.7f), R(3.7f, 1.2f, 1.5f), R(-25f, 4.3f, -0.5f), 42f, 40f, Focus("Road", R(-1.5f, 1.2f, 0.6f)), true, 0.2f);
			// From the front, off to Jody's side (the diner stays out of the frame): both faces; then from behind, as they go.
			float front = T.Part + 0.1f;
			Shot("Hug", T.Go, front, R(-2.6f, 1.45f, 2.0f), faces, R(-2.3f, 1.5f, 1.75f), faces, 30f, 27f, Focus("Faces", faces), true, 0.15f);
			Shot("Go", front, T.Finish, R(2.4f, 1.6f, -0.5f), R(-3f, 1.4f, 0.4f), R(1.8f, 1.7f, -0.3f), R(-9f, 1.9f, 0.7f), 36f, 38f, rayFocus, true);

			so.FindProperty("_camera").objectReferenceValue = camera;
			Fill(so.FindProperty("_actors"), Actors);
			Fill(so.FindProperty("_movers"), Movers);
			so.FindProperty("_volume").objectReferenceValue = volume;
			so.FindProperty("_pipeline").objectReferenceValue = Pipeline();
			so.FindProperty("_outside").objectReferenceValue = outside.gameObject;
			so.FindProperty("_inside").objectReferenceValue = _room.gameObject;
			so.FindProperty("_moon").objectReferenceValue = sun;
			so.FindProperty("_lamps").objectReferenceValue = lamps;
			so.FindProperty("_drip").objectReferenceValue = drip;
			so.FindProperty("_outsideSky").colorValue = new Color(0.46f, 0.48f, 0.66f);
			so.FindProperty("_outsideEquator").colorValue = new Color(0.5f, 0.4f, 0.42f);
			so.FindProperty("_outsideGround").colorValue = new Color(0.2f, 0.18f, 0.18f);
			so.FindProperty("_insideAmbient").colorValue = new Color(0.085f, 0.08f, 0.095f);
			// Night at the door, dawn only after Hale's death, through half a second of black.
			var dips = so.FindProperty("_dips");
			dips.arraySize = 1;
			dips.GetArrayElementAtIndex(0).floatValue = T.Dead;
			var black = so.FindProperty("_blackouts");
			black.arraySize = 1;
			black.GetArrayElementAtIndex(0).vector2Value = new Vector2(T.Dawn, T.Dawn + Black);
			var look = TunnelLevelBuilder.StreetNight;
			var moon = new GameObject("NightMoon").AddComponent<Light>();
			moon.type = LightType.Directional;
			moon.transform.rotation = Quaternion.Euler(38f, -140f, 0f);
			moon.color = look.Sun;
			moon.intensity = 0.55f;
			moon.shadows = LightShadows.Soft;
			var earlier = so.FindProperty("_earlier");
			earlier.FindPropertyRelative("Until").floatValue = T.Enter;
			earlier.FindPropertyRelative("Sun").objectReferenceValue = moon;
			earlier.FindPropertyRelative("Skybox").objectReferenceValue = Own("Park_NightSky", "Crowds/Night Sky");
			earlier.FindPropertyRelative("SkyboxAfter").objectReferenceValue = sky;
			earlier.FindPropertyRelative("Sky").colorValue = look.Sky;
			earlier.FindPropertyRelative("Equator").colorValue = look.Equator;
			earlier.FindPropertyRelative("Ground").colorValue = look.Ground;
			earlier.FindPropertyRelative("Fog").colorValue = new Color(0.04f, 0.048f, 0.085f);
			earlier.FindPropertyRelative("FogAfter").colorValue = RenderSettings.fogColor;
			so.FindProperty("_titleTime").vector2Value = new Vector2(-2f, -1f); // no caption
			so.FindProperty("_fadeFrom").colorValue = Color.black;
			so.FindProperty("_hold").floatValue = 0.2f;
			so.FindProperty("_fadeIn").floatValue = 1f;
			so.FindProperty("_fadeOut").floatValue = 1.8f;
			so.FindProperty("_nightSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + "night_crickets.ogg");
			so.FindProperty("_nightVolume").floatValue = 0.35f;
			so.ApplyModifiedPropertiesWithoutUndo();

			// The fridges hum until Hale is dead.
			Sound("Assets/_Sounds/Level/c130_pass.wav", 97.5f, 0.22f);
			var hum = AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + "room_hum.ogg");
			for (float t = T.Enter; hum != null && t + hum.length < T.Dead + 0.5f; t += hum.length)
				Sound(Sounds + "room_hum.ogg", t, 0.35f);
			player.Lines = Lines.ToArray();
			player.Noises = Noises.ToArray();
			EditorUtility.SetDirty(player);
			Debug.Assert(Mathf.Abs(player.Duration - T.Finish) < 0.01f, $"{Log} The shots last {player.Duration} s, the script {T.Finish} s.");
		}
	}
}
