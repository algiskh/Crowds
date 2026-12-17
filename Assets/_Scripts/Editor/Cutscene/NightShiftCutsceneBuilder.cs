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
	/// the beginning of every shot (T). Hale is a stand-in (Ray at home, taller) until his model is ready. Safe to re-run,
	/// hand-made changes in the scene are lost. Docs/CutsceneFeature.md.
	/// </summary>
	public static partial class NightShiftCutsceneBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Cutscene_NightShift.unity";
		private const string Log = "[NightShift]", Sounds = "Assets/_Sounds/Cutscene/", MeshPath = "Assets/_Prefabs/Props/Meshes/Cutscene_NightShift.asset";

		// Beginnings of the shots and moments inside them, s: filled by Script().
		private static class T
		{
			internal static float Enter, Talk, Hale, Bite, Plan, Dead, Dawn, Road, Go, Finish;
			internal static float Muzzle, Lower, Raise, Calm, Push, Dies, Wary, LookBack, Hug, Leave;
		}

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
			Set(level, outside);
			Landscape(outside);
			_room = new GameObject("Room").transform;
			_room.position = new Vector3(300f, 0f, 0f);
			BuildRoom();
			var cast = new GameObject("Characters").transform;
			var ray = Ray(cast);
			var hale = Hale(cast);
			Jody(cast, ray);
			Case(hale);
			Director(outside, ray.transform);

			EditorSceneManager.SaveScene(scene, ScenePath);
			if (!replace)
			{
				EditorSceneManager.SetActiveScene(open);
				EditorSceneManager.CloseScene(scene, true);
			}
			Attach();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built: {ScenePath}, {T.Finish:0.0} s. Shots at {T.Enter:0.0} {T.Talk:0.0} {T.Hale:0.0} {T.Bite:0.0} {T.Plan:0.0} {T.Dead:0.0} {T.Dawn:0.0} {T.Road:0.0} {T.Go:0.0}; " +
			          $"raise {T.Raise:0.0}, push {T.Push:0.0}, dies {T.Dies:0.0}, look back {T.LookBack:0.0}, hug {T.Hug:0.0}, leave {T.Leave:0.0}.");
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
			Say("J", "Линда. Из дневной смены. Я всегда знала.", "Linda. From the day shift. I always knew.");
			Pause(0.6f);

			T.Hale = _clock;
			Pause(1.1f);
			Say("H", "Она должна была обратиться ещё в три.", "She should have turned by three.");
			Say("J", "Это Хейл. У него была одна ампула. Он вколол её мне.", "That's Hale. He had one ampoule. He gave it to me.");
			Say("H", "Она даёт двое суток. Не больше.", "It buys her two days. No more.");
			Say("R", "Вы врач?", "Are you a doctor?");
			Say("H", "Я из тех, кто это вёз. Извините за диван.", "I'm one of those who shipped it. Sorry about the seat.");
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
			Say("H", "Но нужны материалы.", "But you need materials.");
			Say("R", "Где их взять?", "Where do we get them?");
			Say("H", "Груз шёл через инженерную часть Национальной гвардии. Там могло что-то остаться.", "It went through a National Guard engineer unit. Something could still be there.");
			Say("R", "Могло?", "Could?");
			Say("H", "Я учёный. Для меня это почти обещание.", "I'm a scientist. For me that's almost a promise.");
			Say("J", "Это же на другом конце города.", "That's on the other side of town.");
			Say("H", "Вам всё равно придётся пробиваться через город.", "You'll have to fight your way through town anyway.");
			Pause(0.35f);
			Say("H", "Извините, что я не...", "I'm sorry I didn't...");
			T.Dies = _clock - 0.35f;
			Pause(2.1f);

			T.Dead = _clock;
			T.Wary = _clock + 0.3f;
			Pause(4.2f);
			Say("R", "Его не кусали. Он просто умер.", "He wasn't bitten. He just died.");
			Say("J", "Впервые за ночь кто-то умер нормально.", "First one tonight to die like a normal person.");
			Pause(1.2f);

			T.Dawn = _clock;
			Pause(1.6f);
			Say("R", "Ты как?", "How are you?");
			Say("J", "Меня укусили, я не спала сутки, и смену мне не оплатят. А так шикарно.", "Bitten, up all day and night, not getting paid for the shift. Otherwise, gorgeous.");
			Say("R", "Джоди.", "Jody.");
			Say("J", "Живая. Спроси ещё раз через двое суток.", "Alive. Ask me again in two days.");
			Pause(0.5f);

			T.Road = _clock;
			Pause(0.7f);
			Say("J", "Где твой пикап?", "Where's your truck?");
			Say("R", "По ту сторону горы. Тоннель завалило.", "Other side of the mountain. The tunnel caved in.");
			Say("J", "Ну хоть раз ты припарковался там, где никому не мешаешь.", "For once you parked where you're in nobody's way.");
			Say("R", "Нам надо в парк. Там инструменты. И дом на колёсах Боба.", "We need to get to the park. My tools are there. And Bob's motorhome.");
			Say("J", "У горы очистные. Оттуда есть проход к парку, я знаю дорогу.", "There's a sewage plant by the mountain. It leads to the park, I know the way.");
			Say("R", "А если там люди?", "What if there are people?");
			Say("J", "Ночью? Кто вообще работает в ночную смену?", "At night? Who even works the night shift?");
			T.LookBack = _clock;
			Pause(2.2f);

			T.Go = _clock;
			T.Hug = _clock + 0.5f;
			Pause(2.2f);
			Say("J", "Давай в путь.", "Let's hit the road.");
			T.Leave = _clock + 0.35f;
			Pause(5.6f);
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
		private static Vector3 JodyOut => G(-15.15f, 0f, -4.35f);
		private static Vector3 HaleSeat => I(7.4f, -0.07f, 3.95f);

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

		private static void Steps(float from, float to, AnimationClip walk, List<float> landings, float volume)
		{
			int n = 0;
			for (float loop = from; loop < to; loop += walk.length)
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

		private static void Shotgun(GameObject owner)
		{
			var hand = CutsceneCharacters.Bone(owner, "RightHand");
			var gun = AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ShotgunConfig.asset");
			var model = (GameObject)PrefabUtility.InstantiatePrefab(gun.Model.gameObject, hand);
			float scale = hand.lossyScale.x; // the grip of the game (PlayerAnimator of SampleScene)
			model.transform.SetLocalPositionAndRotation(new Vector3(-0.0035f, 0.05f, -0.0025f) / scale, Quaternion.Euler(274.91122f, 234.86006f, 224.41472f));
			model.transform.localScale = Vector3.one / scale;
		}

		// Ray standing still: the calm end of his argument clip, there and back.
		private static CutsceneActor.Cue Stand(float time, float fade = 0f) => new() { Clip = CutsceneCharacters.Ray("Ray_Argue"), Time = time, Fade = fade, From = 18.8f, Span = 1.9f };

		private static CutsceneActor Ray(Transform cast)
		{
			var ray = Put(cast, CutsceneCharacters.RayPrefab, "Ray");
			var walk = CutsceneCharacters.RayWalk;
			var landings = new List<float>();
			float speed = _walkSpeed = CutsceneCharacters.Stride(ray.gameObject, walk, landings);
			Shotgun(ray.gameObject);
			var keys = new List<CutsceneMover.Key>();
			float atDoor = Walk(keys, 0f, G(13.1f + speed * 2.6f, 0f, 0.1f), G(13.1f, 0f, 0.1f), speed, false);
			float inside = T.Enter + 0.5f, entered = Walk(keys, inside, I(-2.5f, 0f, -2.2f), RayIn, speed, true);
			void Key(float time, Vector3 at, float yaw, bool cut = false) => keys.Add(K(time, at, new Vector3(0f, yaw, 0f), stop: true, cut: cut));
			Key(T.Bite, RayBooth, Toward(RayBooth, HaleSeat) - 8f, true);
			Key(T.Dead, RayDead, Toward(RayDead, HaleSeat), true);
			Key(T.Dawn, RayOut, -94f, true);
			Key(T.LookBack, RayOut, -94f);
			Key(T.LookBack + 0.9f, RayOut, -10f);
			Key(T.Go, RayOut, -92f, true);
			Key(T.Leave, RayOut, -92f);
			keys.Add(K(T.Leave + 0.5f, RayOut + Vector3.left * (speed * 0.25f), new Vector3(0f, -90f, 0f)));
			keys.Add(K(T.Finish, RayOut + Vector3.left * (speed * (T.Finish - T.Leave - 0.25f)), new Vector3(0f, -90f, 0f), go: true));
			Move(ray.gameObject, keys.ToArray());
			ray.Cues = new[]
			{
				new CutsceneActor.Cue { Clip = walk },
				Stand(atDoor - 0.4f, 0.5f),
				new CutsceneActor.Cue { Clip = walk, Time = inside },
				Stand(entered - 0.4f, 0.5f),
				new CutsceneActor.Cue { Clip = walk, Time = T.Leave, Fade = 0.45f },
			};
			Steps(0f, atDoor, walk, landings, 0.4f);
			Steps(inside, entered, walk, landings, 0.35f);
			Steps(T.Leave, T.Finish - 0.6f, walk, landings, 0.3f);
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);
			return ray;
		}

		// The turn of a left hand for "fingers along +Z, its back up", from the T-pose of the prefab (which faces +Z).
		private static Quaternion HandRest(string prefab)
		{
			var go = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
			return Quaternion.Inverse(Quaternion.LookRotation(Vector3.left, Vector3.up)) *
			       (Quaternion.Inverse(go.transform.rotation) * CutsceneCharacters.Bone(go, "LeftHand").rotation);
		}

		private static void Jody(Transform cast, CutsceneActor ray)
		{
			var jody = Put(cast, CutsceneCharacters.JodyPrefab, "Jody");
			var go = jody.gameObject;
			AnimationClip idle = CutsceneCharacters.Jody("Jody_Idle"), aim = CutsceneCharacters.Jody("Jody_Aim"), walk = CutsceneCharacters.Jody("Jody_Walk");
			var landings = new List<float>();
			float own = CutsceneCharacters.Stride(go, walk, landings);
			Shotgun(go);

			// Ray looks at −X: +Z is his right. She comes up from behind.
			Vector3 hug = RayOut + new Vector3(0.36f, 0f, 0.2f), near = hug + new Vector3(0.75f, 0f, 0.35f);
			float booth = Toward(JodyBite, HaleSeat) - 25f, way = _walkSpeed * (T.Finish - T.Leave - 0.25f);
			var keys = new List<CutsceneMover.Key>();
			void Key(float time, Vector3 at, float yaw, bool cut = false) => keys.Add(K(time, at, new Vector3(0f, yaw, 0f), stop: true, cut: cut));
			Key(0f, JodyIn, Toward(JodyIn, RayIn));
			Key(T.Bite, JodyBite, booth, true);
			Key(T.Raise, JodyBite, booth);
			Key(T.Raise + 0.55f, JodyBite, Toward(JodyBite, RayBooth));
			Key(T.Dead, JodyDead, Toward(JodyDead, HaleSeat), true);
			Key(T.Dawn, JodyOut, -100f, true);
			Key(T.LookBack + 0.15f, JodyOut, -100f);
			Key(T.LookBack + 1f, JodyOut, -215f);
			Key(T.Go, near, -98f, true);
			Key(T.Hug + 0.7f, hug, -95f);
			Key(T.Leave, hug, -95f);
			keys.Add(K(T.Leave + 0.5f, hug + new Vector3(-_walkSpeed * 0.2f, 0f, 0.1f), new Vector3(0f, -92f, 0f)));
			keys.Add(K(T.Leave + 2f, hug + new Vector3(-_walkSpeed * 1.9f, 0f, 0.42f), new Vector3(0f, -90f, 0f)));
			keys.Add(K(T.Finish, hug + new Vector3(-way - 0.35f, 0f, 0.5f), new Vector3(0f, -90f, 0f), go: true));
			Move(go, keys.ToArray());
			jody.Cues = new[]
			{
				new CutsceneActor.Cue { Clip = aim },
				new CutsceneActor.Cue { Clip = idle, Time = T.Lower, Fade = 0.7f },
				new CutsceneActor.Cue { Clip = aim, Time = T.Raise, Fade = 0.5f },
				new CutsceneActor.Cue { Clip = idle, Time = T.Calm, Fade = 0.8f },
				new CutsceneActor.Cue { Clip = aim, Time = T.Dead },
				new CutsceneActor.Cue { Clip = idle, Time = T.Dead + 6.6f, Fade = 0.9f },
				new CutsceneActor.Cue { Clip = idle, Time = T.Dawn, From = 2f },
				new CutsceneActor.Cue { Clip = walk, Time = T.Go },
				new CutsceneActor.Cue { Clip = idle, Time = T.Hug + 0.35f, Fade = 0.45f },
				new CutsceneActor.Cue { Clip = walk, Time = T.Leave, Fade = 0.45f, Rate = _walkSpeed / own },
			};
			Sound("Assets/_Sounds/shotgun_clock.mp3", T.Raise + 0.2f, 0.6f);
			Sound("Assets/_Sounds/shotgun_clock.mp3", T.Wary, 0.35f);

			// Her left arm round his shoulders from behind: the wrist goes to a point that moves with his back.
			Stand(0f).Clip.SampleAnimation(ray.gameObject, 18.8f);
			ray.transform.SetPositionAndRotation(RayOut, Quaternion.Euler(0f, -92f, 0f));
			var spot = Child(CutsceneCharacters.Bone(ray.gameObject, "Spine2"), "HugSpot");
			spot.SetPositionAndRotation(CutsceneCharacters.Bone(ray.gameObject, "LeftArm").position + new Vector3(0.015f, 0.085f, 0.07f),
				Quaternion.LookRotation(new Vector3(-0.35f, -0.55f, -0.75f), new Vector3(0f, 0.8f, -0.55f)) * HandRest(CutsceneCharacters.JodyPrefab));
			jody.Hold(spot, CutsceneCharacters.Bone(go, "LeftHand"), Vector3.zero, Quaternion.identity, T.Hug + 0.15f, 0.7f, T.Leave + 0.9f);

			// Bandage round the left shin, over the stocking.
			Transform shin = CutsceneCharacters.Bone(go, "LeftLeg"), foot = CutsceneCharacters.Bone(go, "LeftFoot");
			var bandage = Primitive(PrimitiveType.Cylinder, "Bandage", shin, Lit("Diner_Bandage", new Color(0.82f, 0.78f, 0.7f), 0.1f), Vector3.zero, Quaternion.identity, Vector3.one).transform;
			bandage.SetPositionAndRotation(Vector3.Lerp(shin.position, foot.position, 0.42f) - go.transform.forward * 0.012f, Quaternion.FromToRotation(Vector3.up, foot.position - shin.position));
			bandage.localScale = new Vector3(0.118f, 0.065f, 0.126f) / shin.lossyScale.x;
			PrefabUtility.RecordPrefabInstancePropertyModifications(jody);
		}

		private static CutsceneActor Hale(Transform cast)
		{
			var hale = Put(cast, CutsceneCharacters.RayHomePrefab, "Hale (stand-in)");
			var go = hale.gameObject;
			go.transform.localScale *= 1.86f / 1.72f;
			go.transform.SetPositionAndRotation(HaleSeat, Quaternion.Euler(0f, -90f, 0f));
			var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
			var standIn = Own("Hale_StandIn", skin.sharedMaterial.shader.name);
			standIn.CopyPropertiesFromMaterial(skin.sharedMaterial);
			standIn.SetColor("_BaseColor", new Color(1f, 0.72f, 0.5f)); // not to take him for Ray
			EditorUtility.SetDirty(standIn);
			skin.sharedMaterial = standIn;
			hale.Cues = new[] { new CutsceneActor.Cue { Clip = CutsceneCharacters.Jody("Jody_Sit") } }; // bent over himself
			hale.Slump(T.Dies, 20f);
			Move(go).Shown = new Vector2(T.Enter, T.Dawn);
			return hale;
		}

		// The orange cooler case on the table; Hale's left hand lies on it and pushes it to Ray.
		private static void Case(CutsceneActor hale)
		{
			var box = Child(_room, "Case");
			Material orange = Lit("Case_Orange", new Color(0.85f, 0.3f, 0.05f), 0.35f), dark = Lit("Diner_Dark", new Color(0.05f, 0.05f, 0.055f), 0.4f),
				white = Lit("Diner_Label", new Color(0.85f, 0.85f, 0.8f), 0.2f);
			Soft("Body", box, orange, new Vector3(0f, 0.08f, 0f), new Vector3(0.3f, 0.16f, 0.4f), 0.02f);
			Soft("Seam", box, dark, new Vector3(0f, 0.105f, 0f), new Vector3(0.304f, 0.008f, 0.404f), 0.002f);
			Soft("Handle", box, dark, new Vector3(0f, 0.1f, -0.215f), new Vector3(0.12f, 0.03f, 0.03f), 0.01f);
			Soft("Label", box, white, new Vector3(-0.02f, 0.161f, -0.04f), new Vector3(0.12f, 0.003f, 0.18f), 0.001f);
			Soft("LabelSide", box, white, new Vector3(-0.07f, 0.06f, -0.201f), new Vector3(0.1f, 0.05f, 0.003f), 0.001f);
			Vector3 from = new(6.86f, TableY, 3.62f), to = new(6.5f, TableY, 3.58f), turn = new(0f, 4f, 0f);
			Move(box.gameObject, K(0f, from, turn), K(T.Push, from, turn, stop: true), K(T.Push + 1.3f, to, new Vector3(0f, -3f, 0f), stop: true));

			box.SetLocalPositionAndRotation(from, Quaternion.Euler(turn));
			var spot = Child(box, "HandSpot");
			spot.SetPositionAndRotation(box.TransformPoint(new Vector3(0.12f, 0.19f, -0.06f)),
				Quaternion.LookRotation(new Vector3(-1f, -0.12f, 0.1f), Vector3.up) * HandRest(CutsceneCharacters.RayHomePrefab));
			hale.Hold(spot, CutsceneCharacters.Bone(hale.gameObject, "LeftHand"), Vector3.zero, Quaternion.identity, 0f);
			PrefabUtility.RecordPrefabInstancePropertyModifications(hale);
		}

		// ================================================================== camera, light, sound

		private static void Director(Transform outside, Transform ray)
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

			Shot("Closed", 0f, T.Enter, G(18.6f, 1.35f, 1.5f), G(11.5f, 1.45f, -0.1f), G(16f, 1.5f, 1.15f), G(11.4f, 1.3f, 0f), 40f, 37f, rayFocus, true);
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
			Shot("Plan", T.Plan, T.Dead, I(5.5f, 1.5f, 0.75f), table + Vector3.right * 0.1f, I(5.75f, 1.36f, 1.35f), table, 32f, 30f, Focus("Table", table), false, 0.15f);
			Vector3 still = I(0.55f, 1.66f, 0.65f), far = I(6.2f, 1f, 2.3f);
			Shot("Dead", T.Dead, T.Dawn, still, far, still, far, 28f, 28f, Focus("Far", far), false, 0.04f);

			// Outside everything is laid out from Ray: one step to the side moves the whole shot.
			Vector3 R(float x, float y, float z) => RayOut + new Vector3(x, y, z);
			Shot("Dawn", T.Dawn, T.Road, R(2.9f, 1.5f, -0.4f), R(-0.07f, 1.28f, 0.67f), R(2.65f, 1.48f, -0.2f), R(-0.07f, 1.3f, 0.67f), 33f, 31f, rayFocus, true);
			Shot("Road", T.Road, T.Go, R(3.4f, 1.75f, 0.7f), R(-25f, 3.6f, 1.4f), R(3.7f, 2.25f, 0.6f), R(-25f, 3.1f, 2f), 42f, 40f, Focus("Road", R(-1.5f, 1.2f, 0.6f)), true, 0.2f);
			Shot("Go", T.Go, T.Finish, R(3.2f, 1.5f, -0.6f), R(-0.2f, 1.2f, 0.3f), R(1.8f, 1.7f, -0.3f), R(-9f, 1.9f, 0.7f), 36f, 38f, rayFocus, true);

			so.FindProperty("_camera").objectReferenceValue = camera;
			Fill(so.FindProperty("_actors"), Actors);
			Fill(so.FindProperty("_movers"), Movers);
			so.FindProperty("_volume").objectReferenceValue = volume;
			so.FindProperty("_pipeline").objectReferenceValue = Pipeline();
			so.FindProperty("_outside").objectReferenceValue = outside.gameObject;
			so.FindProperty("_inside").objectReferenceValue = _room.gameObject;
			so.FindProperty("_moon").objectReferenceValue = sun;
			so.FindProperty("_outsideSky").colorValue = new Color(0.46f, 0.48f, 0.66f);
			so.FindProperty("_outsideEquator").colorValue = new Color(0.5f, 0.4f, 0.42f);
			so.FindProperty("_outsideGround").colorValue = new Color(0.2f, 0.18f, 0.18f);
			so.FindProperty("_insideAmbient").colorValue = new Color(0.085f, 0.08f, 0.095f);
			so.FindProperty("_titleTime").vector2Value = new Vector2(-2f, -1f); // no caption
			so.FindProperty("_fadeFrom").colorValue = Color.black;
			so.FindProperty("_hold").floatValue = 0.2f;
			so.FindProperty("_fadeIn").floatValue = 1f;
			so.FindProperty("_fadeOut").floatValue = 1.8f;
			so.FindProperty("_nightSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + "night_crickets.ogg");
			so.FindProperty("_nightVolume").floatValue = 0.35f;
			so.ApplyModifiedPropertiesWithoutUndo();

			// The fridges hum until Hale is dead.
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
