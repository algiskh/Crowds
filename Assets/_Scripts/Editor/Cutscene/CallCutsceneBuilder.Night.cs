using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	// The second part: Jody calls, Bob waits at the pickup on his lawn, Ray leaves over the sign, the tick comes. All the times
	// of it are here (T), the shots are in CallCutsceneBuilder.cs. Russian and English lines.
	public static partial class CallCutsceneBuilder
	{
		// Seconds from the start. A shot lasts until the next one.
		private static class T
		{
			// Clock: the video recorder is in focus (shot "Room") and no channel changes near it.
			internal const float Clock = 10.1f, End = 20f, Ring = 22.9f, Phone = 24.6f, Call = 27.6f, CallSide = 34f, CallBack = 39.3f, HangUp = 43.1f,
				Bob = 48f,
				Lawn = Bob + 4.6f, OneAm = Bob + 8.8f, Threat = Bob + 11f, Crunch = Bob + 17.2f, Hit = Bob + 19f, Leave = Bob + 20.8f, Tick = Bob + 25.8f, Dark = 0.3f, Finish = Bob + 32.6f;
		}

		private static readonly List<CutsceneActor> _actors = new();
		private static readonly List<CutsceneMover> _movers = new();
		private static CutsceneExhaust _exhaust;
		private static readonly List<Vector2> _windowShares = new(); // CutsceneTv, in the order of the windows
		private static Transform _rayFocus;                        // goes with Ray on the lawn
		private static readonly List<CutscenePlayer.Line> _lines = new();
		private static readonly List<CutscenePlayer.Noise> _noises = new();

		internal static CutsceneMover.Key K(float time, Vector3 position, Vector3 euler = default, bool stop = false, bool cut = false, bool go = false) =>
			new() { Time = time, Position = position, Euler = euler, Stop = stop, Cut = cut, Go = go };

		private static CutsceneMover Mover(Component thing, params CutsceneMover.Key[] keys)
		{
			var mover = thing.gameObject.AddComponent<CutsceneMover>();
			mover.Keys = keys;
			_movers.Add(mover);
			return mover;
		}

		private static void Only(Component thing, float from, float to) => Mover(thing).Shown = new Vector2(from, to);

		private static void Play(CutsceneActor actor, params (AnimationClip clip, float time, float fade)[] cues)
		{
			actor.Cues = System.Array.ConvertAll(cues, c => new CutsceneActor.Cue { Clip = c.clip, Time = c.time, Fade = c.fade });
			PrefabUtility.RecordPrefabInstancePropertyModifications(actor);
		}

		// ------------------------------------------------------------------ what they say

		private static void Script()
		{
			Color ray = new(0.45f, 0.85f, 1f), jody = new(1f, 0.55f, 0.75f), bob = new(1f, 0.78f, 0.35f);
			void Say(string who, string whoEn, Color color, float from, float to, string text, string english) => _lines.Add(new CutscenePlayer.Line
			{
				Speaker = who, SpeakerEn = whoEn, Color = color, From = from, To = to, Text = text, TextEn = english,
			});
			void Ray(float from, float to, string text, string english) => Say("РЭЙ", "RAY", ray, from, to, text, english);
			void Jody(float from, float to, string text, string english) => Say("ДЖОДИ", "JODY", jody, from, to, text, english);
			void Bob(float from, float to, string text, string english) => Say("БОБ", "BOB", bob, from, to, text, english);
			Ray(27.9f, 31.3f, "Если ты про пиццу, я оставил тебе кусок. Почти целый.", "If it's about the pizza, I saved you a slice. Almost a whole one.");
			Jody(31.5f, 33.9f, "Рэй, приезжай. Прямо сейчас.", "Ray, come here. Right now.");
			Ray(34.2f, 35.8f, "Что случилось?", "What happened?");
			Jody(36f, 39.2f, "Тут происходит что-то странное. И это говорю я.", "Something weird is going on here. And that's me saying it.");
			Jody(39.4f, 43f, "Мужик за четвёртым столиком не дышит. И он только что встал.", "The guy at table four isn't breathing. And he just stood up.");
			Ray(43.7f, 45.1f, "Джоди?", "Jody?");
			Ray(T.HangUp + 3f, T.HangUp + 4.6f, "Какого хрена?..", "What the hell?..");

			Bob(T.Bob + 0.7f, T.Bob + 2.6f, "Рэй! Это что?", "Ray! What is this?");
			Ray(T.Bob + 3f, T.Bob + 4.3f, "Пикап.", "A pickup.");
			Bob(T.Bob + 4.8f, T.Bob + 8.5f, "Это газон. А это твой пикап. Найди лишнее.", "This is a lawn. That is your pickup. Spot the odd one out.");
			Ray(T.Bob + 9.1f, T.Bob + 10.7f, "Боб, час ночи.", "Bob, it's one in the morning.");
			Bob(T.Bob + 11.2f, T.Bob + 15.2f, "А газон, по-твоему, ночью не газон? Ещё раз увижу — эвакуирую!", "So it's not a lawn at night? Next time I'm having it towed!");
			Ray(T.Bob + 15.5f, T.Bob + 17f, "Уже уезжаю.", "I'm leaving.");
			Bob(T.Hit + 0.8f, T.Leave + 1f, "РЭЙ!", "RAY!");
			Bob(T.Tick + 2.6f, T.Tick + 4.9f, "Ну и придурок!", "What a dumb ass!");

			void Sound(string path, float time, float volume) => _noises.Add(new CutscenePlayer.Noise
			{
				Clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path), Time = time, Volume = volume,
			});
			Sound(Sounds + "phone_buzz.ogg", T.Ring, 0.55f);
			Sound(Sounds + "phone_click.ogg", T.Call, 0.5f);
			Sound(Sounds + "phone_mess.ogg", T.Call, 0.32f); // what Jody is in, from the earpiece; cut off with the call
			Sound(Sounds + "phone_scream.ogg", T.HangUp - 2.6f, 0.5f); // behind her, cut off with the call (SCREAM in the media script)
			Sound(Sounds + "phone_beeps.ogg", T.HangUp, 0.16f);
			Sound(Sounds + "thriller.ogg", T.Bob - 2.6f, 0.7f); // its peak (2.45 s in) right before the cut to the street
			Sound(Sounds + "room_hum.ogg", T.Phone, 0.5f); // the station is off the air
			Sound(Sounds + "pickup_start.ogg", T.Crunch - 0.5f, 0.4f);
			Sound(Sounds + "sign_crunch.ogg", T.Hit, 0.9f);
			Sound(Sounds + "pickup_leave.ogg", T.Leave - 0.2f, 0.42f);
			Sound("Assets/_Sounds/Tick/tick_walk.wav", T.Tick + 0.6f, 0.45f);
			Sound("Assets/_Sounds/Tick/tick_idle.wav", T.Tick + 2.4f, 0.4f);
		}

		// ------------------------------------------------------------------ the call

		// The phone on the table crawls when it buzzes; then Ray sits with it at his ear.
		private static void BuildCall(CutsceneActor ray)
		{
			var phone = _room.Find("SideTable").Find("Phone");
			Vector3 at = phone.localPosition;
			float yaw = phone.localEulerAngles.y;
			var crawl = Mover(phone, K(T.Ring, at, P(0f, yaw, 0f)), K(T.Call, at + P(0.03f, 0f, 0.08f), P(0f, yaw - 24f, 0f)));
			crawl.ShakeTime = new Vector2(T.Ring, T.Call);
			crawl.Shown = new Vector2(-1f, T.Call);
			var lit = Child(phone, "Ringing");
			var screen = Led("Phone_Jody", new Color(1.5f, 1.6f, 1.4f));
			screen.SetTexture("_BaseMap", Picture("phone_jody"));
			Plate("Name", lit, screen, P(0f, PhoneTop, PhoneScreenZ), P(90f, 0f, 0f), PhoneScreen, PhoneScreen);
			Lamp("Glow", lit, LightType.Point, P(0f, 0.09f, 0.02f), new Color(0.7f, 1f, 0.6f), 0.007f, 0.6f);
			Only(lit, T.Ring, T.Call);

			AnimationClip upright = CutsceneCharacters.Ray("Ray_SitFacepalm"), back = CutsceneCharacters.Ray("Ray_Sit");
			ray.Cues = new[]
			{
				new CutsceneActor.Cue { Clip = upright },
				new CutsceneActor.Cue { Clip = back, Time = 13.4f, Fade = 1.8f, Step = 0.13f },
				new CutsceneActor.Cue { Clip = upright, Time = T.End + 0.3f, Fade = 1.9f, Step = 0.13f },
				new CutsceneActor.Cue { Clip = back, Time = T.Call },
				new CutsceneActor.Cue { Clip = upright, Time = T.CallSide - 0.15f, Fade = 1.6f, Step = 0.13f },
			};
			// Sits with his legs and back, talks with his head and arms: the middle of the phone clip, where one hand is at the ear.
			// Once it gets serious his free hand lies still on the sofa.
			var talk = CutsceneCharacters.Ray("Ray_Phone");
			ray.SetLayer(PhoneMask(), new CutsceneActor.Cue { Clip = talk, Time = T.Call, From = 23.2f, Span = 3.4f, Rate = 0.3f }, // at full speed his free hand jerks twice
				new CutsceneActor.Cue { Clip = talk, Time = T.CallSide, From = 7.5f, Span = 0.6f, Rate = 0.15f });
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);
			Vector3 seat = ray.transform.localPosition;
			Only(CutsceneCharacters.Bone(ray.gameObject, "RightHand").Find("Remote"), -1f, T.Call);
			ReachForPhone(ray, phone);
			_actors.Add(ray);

			// Into the hand that is at the head in the clip.
			CutsceneCharacters.Ray("Ray_Phone").SampleAnimation(ray.gameObject, 24.5f);
			var head = CutsceneCharacters.Bone(ray.gameObject, "Head");
			Transform left = CutsceneCharacters.Bone(ray.gameObject, "LeftHand"), right = CutsceneCharacters.Bone(ray.gameObject, "RightHand");
			var hand = (left.position - head.position).sqrMagnitude < (right.position - head.position).sqrMagnitude ? left : right;
			var held = Child(_room, "PhoneAtEar");
			Put("Body", held, PhoneSkin, _soft.Phone(), P(0f, SoftMesh.PhoneThickness * 0.5f, 0f), P(0f, 0f, 180f)); // the same one, its face to his cheek
			Plate("Screen", held, Led("Phone_Screen", new Color(0.5f, 0.8f, 0.42f)), P(0f, SoftMesh.PhoneThickness * 0.5f - PhoneTop, PhoneScreenZ), P(-90f, 0f, 0f), PhoneScreen, PhoneScreen);
			Vector3 outward = Vector3.ProjectOnPlane(hand.position - head.position, Vector3.up).normalized;
			// Stays at the ear, its lower end toward the mouth; the arm comes to it.
			// Found by a search over the fingers of Ray_Phone and the box of the phone: its back lies on the palm and the fingers, they
			// close round its edges, nothing goes deeper than 1 mm. Measure it again if the clip, the model or the size changes.
			Vector3 grip = P(0.0232f, 0.0543f, 0.0318f);
			var gripTurn = Quaternion.LookRotation(P(-0.7021f, 0.6698f, -0.2417f), P(-0.1137f, -0.4406f, -0.8905f));
			Vector3 side = head.right * Mathf.Sign(Vector3.Dot(outward, head.right));
			held.SetPositionAndRotation(head.position + side * 0.09f + head.up * 0.01f + head.forward * 0.035f,
				Quaternion.LookRotation(head.up * 0.85f - head.forward * 0.5f, side) * Quaternion.AngleAxis(-20f, Vector3.up)); // the turn that lets the elbow hang half-way to the body
			held.SetParent(head, true);
			ray.Hold(held, hand, grip, gripTurn, T.Call, elbow: P(hand == right ? 0.5f : -0.5f, -1f, 1f)); // in the clip it sticks out level
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);
			// The line is dead: he takes it from his ear and looks at it.
			Vector3 ear = held.localPosition, earTurn = held.localEulerAngles;
			held.SetPositionAndRotation(head.position + head.forward * 0.3f - head.up * 0.1f + side * 0.05f,
				Quaternion.LookRotation(head.up * 0.8f + head.forward * 0.5f, head.forward * 0.8f - head.up * 0.5f));
			Vector3 seen = held.localPosition, seenTurn = held.localEulerAngles;
			for (int i = 0; i < 3; i++)
				seenTurn[i] = earTurn[i] + Mathf.DeltaAngle(earTurn[i], seenTurn[i]);
			held.SetLocalPositionAndRotation(ear, Quaternion.Euler(earTurn));
			Debug.Log($"{Log} Head axes: up {head.up}, forward {head.forward}, right {head.right}.");
			Mover(held, K(T.Call, ear, earTurn), K(T.HangUp + 2f, ear, earTurn, true), K(T.HangUp + 2.8f, seen, seenTurn, true)).Shown = new Vector2(T.Call, 1000f);
			Debug.Log($"{Log} Phone in the {hand.name}, {(hand.position - head.position).magnitude:0.00} m from the head.");
			CutsceneCharacters.Ray("Ray_SitFacepalm").SampleAnimation(ray.gameObject, 0f);
			ray.transform.SetLocalPositionAndRotation(seat, Quaternion.identity);
		}

		// Half a second after the first buzz he looks round at the phone, his chest turns to it and his left arm unfolds that way. The cut to
		// the close view of the phone comes in the middle of the movement: the phone lies alone there.
		private static void ReachForPhone(CutsceneActor ray, Transform phone)
		{
			const float notice = T.Ring + 0.5f, whole = 2f; // s, the whole movement; T.Phone − notice of it are seen
			ray.LookAt(phone, new[] { new Vector2(notice, T.Phone) }, 75f, -8f, 0.55f, 1.1f);
			var hand = CutsceneCharacters.Bone(ray.gameObject, "LeftHand");
			var palmDown = NightShiftCutsceneBuilder.HandRest(CutsceneCharacters.RayHomePrefab);
			var over = Child(_room, "HandToPhone"); // beside him, not behind: the arm opens outward
			over.SetPositionAndRotation(_room.TransformPoint(P(-0.72f, 0.78f, RayZ + 0.16f)), Quaternion.LookRotation(P(-1f, -0.25f, 0.1f), Vector3.up) * palmDown);
			ray.AddHold(over, hand, Vector3.zero, Quaternion.identity, notice, whole, T.Phone, elbow: P(-0.4f, -1f, -0.3f), dropAtOnce: true);
		}

		internal static AvatarMask PhoneMask()
		{
			const string path = "Assets/_Animations/Cutscene/Ray_PhoneMask.mask";
			var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
			if (mask == null)
			{
				EnsureFolder("Assets/_Animations/Cutscene");
				AssetDatabase.CreateAsset(mask = new AvatarMask(), path);
			}
			for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
				mask.SetHumanoidBodyPartActive(part, part is AvatarMaskBodyPart.Head or AvatarMaskBodyPart.LeftArm or AvatarMaskBodyPart.RightArm
					or AvatarMaskBodyPart.LeftFingers or AvatarMaskBodyPart.RightFingers);
			EditorUtility.SetDirty(mask);
			return mask;
		}

		// ------------------------------------------------------------------ Bob's lawn

		private const float G = -0.5f; // the ground of the park
		private const float PickupYaw = -80f, BobTrailerYaw = 38f;
		private static readonly Vector3 PickupAt = new(-3.1f, G, 15.4f), SignAt = new(0.35f, G, 15.05f), RayAt = new(0.1f, G, 9.6f),
			BobAt = new(-2f, G, 12.5f), BobTrailerAt = new(-9.4f, G, 14f);

		// The wall of Bob's trailer with the door: its middle on the ground, the way out of it and along it.
		private static Vector3 WallOut => Quaternion.Euler(0f, BobTrailerYaw, 0f) * Vector3.right;
		private static Vector3 WallAlong => Quaternion.Euler(0f, BobTrailerYaw, 0f) * Vector3.forward;
		private static Vector3 WallAt => BobTrailerAt + WallOut * 1.15f;

		// Bob in the last shot: right by the sign, turned to the road after the pickup, the ticks behind his back.
		private static Vector3 MendWay => WallOut * 0.85f + WallAlong * 0.53f;
		private static Vector3 MendAt => WallAt + WallOut * 2.85f - WallAlong * 1.64f;

		private static float Yaw(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

		private static void BuildLawn(Transform root, Transform pickup, Transform bobTrailer)
		{
			// A low white fence round the part of the lawn that Ray didn't drive over.
			var white = Lit("Park_WhitePaint", new Color(0.8f, 0.8f, 0.76f), 0.15f);
			var fence = Child(root, "Bob's fence");
			void Pickets(Vector2 a, Vector2 b)
			{
				var row = Child(fence, "Row");
				row.SetPositionAndRotation(P(a.x, G, a.y), Quaternion.Euler(0f, Mathf.Atan2(b.x - a.x, b.y - a.y) * Mathf.Rad2Deg, 0f));
				float length = (b - a).magnitude;
				foreach (float y in new[] { 0.2f, 0.46f })
					Soft("Rail", row, white, P(0f, y, length * 0.5f), P(0.03f, 0.05f, length), 0.006f);
				for (int i = 0, n = Mathf.RoundToInt(length / 0.22f); i <= n; i++)
					Soft("Picket", row, white, P(0.025f, 0.31f, length * i / n), P(0.025f, 0.62f, 0.09f), 0.006f);
			}
			Pickets(new Vector2(-6.6f, 18.5f), new Vector2(-2.2f, 18.5f));

			// "No parking": a board on a post, toward the drive. Falls under the wheel; in the last shot it stands again, crooked.
			var sign = Child(root, "Sign");
			sign.localPosition = SignAt;
			Soft("Post", sign, Lit("Park_Post", new Color(0.36f, 0.27f, 0.18f), 0.05f), P(0f, 0.6f, 0f), P(0.07f, 1.2f, 0.07f), 0.01f);
			var board = Child(sign, "Board");
			board.localPosition = P(0.05f, 1.02f, 0f);
			Soft("Wood", board, white, Vector3.zero, P(0.025f, 0.46f, 0.74f), 0.006f);
			Plate("Print", board, Lit("Park_NoParking", Color.white, 0.1f, 0f, "Sign_NoParking"), P(0.0135f, 0f, 0f), P(0f, -90f, 0f), 0.73f, 0.45f);
			Vector3 mended = WallAt + WallOut * 3.2f - WallAlong * 1.05f;
			Vector3 Lean(float forth, float side) => P(forth, BobTrailerYaw + 25f, side);
			Mover(sign, K(0f, SignAt), K(T.Hit, SignAt), K(T.Hit + 0.42f, SignAt + P(0.12f, 0.05f, 0f), P(0f, 6f, -86f)),
				K(T.Tick, mended, Lean(9f, 13f), cut: true), K(T.Tick + 0.7f, mended, Lean(9f, 13f), true),
				// Bob rocks it from side to side and leans on it: deeper with every push.
				K(T.Tick + 1.25f, mended + P(0f, -0.02f, 0f), Lean(-3f, 10f), true), K(T.Tick + 1.95f, mended + P(0f, -0.04f, 0f), Lean(15f, 14f), true),
				K(T.Tick + 2.6f, mended + P(0f, -0.065f, 0f), Lean(-3f, 9f), true), K(T.Tick + 3.35f, mended + P(0f, -0.085f, 0f), Lean(12f, 12f), true),
				K(T.Tick + 4.1f, mended + P(0f, -0.11f, 0f), Lean(-1f, 9f), true), K(T.Tick + 5f, mended + P(0f, -0.115f, 0f), Lean(4f, 10f)));
			Mover(board, K(0f, board.localPosition), K(T.Hit + 0.2f, board.localPosition), K(T.Hit + 0.6f, board.localPosition + P(0f, -0.04f, 0.03f), P(24f, 0f, 0f)));

			// The pickup: backs out over the sign, then up the drive. Keys are the middle of the car.
			Vector3 pivot = P(0f, 0f, -0.68f); // VehicleBuilder: the box of the car against its origin
			CutsceneMover.Key Car(float time, float x, float z, float yaw, bool cut = false, bool go = false) =>
				K(time, P(x, G, z) - Quaternion.Euler(0f, yaw, 0f) * pivot, P(0f, yaw, 0f), false, cut, go);
			var drive = Mover(pickup, Car(0f, PickupAt.x, PickupAt.z, PickupYaw), Car(T.Hit - 0.9f, PickupAt.x, PickupAt.z, PickupYaw),
				Car(T.Hit + 0.5f, -1.4f, 15.1f, PickupYaw + 2f), Car(T.Leave, 1.5f, 14.6f, PickupYaw + 14f),
				Car(T.Leave + 0.01f, 3f, 15.2f, -42f, true), Car(T.Leave + 1.6f, 1.5f, 19.2f, -32f), Car(T.Leave + 3.2f, -2.6f, 27.4f, -28f),
				Car(T.Tick, -10f, 41f, -25f, go: true), Car(T.Tick + 0.01f, -40f, 120f, -25f, true));
			drive.SetWheels(Wheels(pickup, out float radius), radius);
			var lights = Child(pickup, "Lights");
			var beam = Own("Park_Headlight", "Crowds/Light Beam");
			beam.SetFloat("_Strength", 0.1f);
			var cone = WinterLevelBuilder.BeamMesh();
			var rear = Led("Park_TailLight", new Color(2.6f, 0.12f, 0.06f));
			var bulb = Led("Park_HeadlightGlass", new Color(2.4f, 2.1f, 1.5f));
			foreach (float s in new[] { -1f, 1f })
			{
				Plate("Headlight", lights, bulb, P(s * 0.57f, 0.853f, 1.612f), P(0f, 180f, 0f), 0.175f, 0.17f);
				Put("Beam", lights, beam, cone, P(s * 0.57f, 0.85f, 1.64f), P(3f, 0f, 0f)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			}
			Put("TailLights", lights, rear, _soft.Keep(VehicleBuilder.CompactTailGlow()), Vector3.zero).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			var smoke = Own("Park_Exhaust", "Universal Render Pipeline/Particles/Unlit");
			smoke.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Epic Toon FX/Textures/cloud_2x2_soft.png"));
			smoke.SetFloat("_Surface", 1f);
			smoke.SetFloat("_Blend", 0f);
			BaseShaderGUI.SetupMaterialBlendMode(smoke);
			EditorUtility.SetDirty(smoke);
			var puffs = new GameObject("Exhaust smoke", typeof(MeshFilter), typeof(MeshRenderer));
			puffs.transform.SetParent(root, false);
			var puffsRenderer = puffs.GetComponent<MeshRenderer>();
			puffsRenderer.sharedMaterial = smoke;
			puffsRenderer.shadowCastingMode = ShadowCastingMode.Off;
			_exhaust = puffs.AddComponent<CutsceneExhaust>();
			_exhaust.Set(drive, VehicleBuilder.CompactExhaust, new Vector2(T.Crunch + 0.1f, T.Tick));
			var front = Lamp("Front", lights, LightType.Spot, P(0f, 0.9f, 1.8f), new Color(1f, 0.88f, 0.66f), 60f, 22f);
			front.spotAngle = 62f;
			front.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
			Lamp("Back", lights, LightType.Point, P(0f, 0.7f, -3.5f), new Color(1f, 0.12f, 0.06f), 2.2f, 4f);
			Only(lights, T.Crunch + 0.2f, T.Tick);

			// Ray in his jacket. In the car he isn't seen.
			var ray = Person(root, CutsceneCharacters.RayPrefab, "Ray outside");
			// Walks up from his door while Bob is already shouting, at the pace of the clip.
			var walk = CutsceneCharacters.RayWalk;
			var landings = new List<float>();
			float pace = CutsceneCharacters.Stride(ray.gameObject, walk, landings);
			const float slow = T.Bob + 2.7f, stop = T.Bob + 3.15f;
			Vector3 way = P(0.02f, 0f, 1f), halt = RayAt - way * (pace * (stop - slow) * 0.5f), turn = P(0f, Yaw(Vector3.zero, way), 0f);
			CutsceneMover.Key Step(float time) => K(time, halt - way * (pace * (slow - time)), turn);
			Vector3 toBob = P(0f, Yaw(RayAt, BobAt), 0f);
			var entry = Mover(ray.transform, Step(T.Bob - 2f), Step(T.Bob - 1f), Step(slow), K(stop, RayAt, toBob));
			_rayFocus = new GameObject("Focus").transform;
			_rayFocus.SetParent(ray.transform, false);
			_rayFocus.position = ray.transform.position + Vector3.up;
			entry.Shown = new Vector2(T.Bob, T.Crunch);
			int sound = 0;
			for (float loop = T.Bob; loop < stop; loop += walk.length)
				foreach (float landing in landings)
					if (loop + landing < stop)
						_noises.Add(new CutscenePlayer.Noise
						{
							Clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/_Sounds/Footsteps/step_grass_0{sound++ % 8 + 1}.wav"), Time = loop + landing, Volume = 0.35f,
						});
			Debug.Log($"{Log} Ray walks {pace:0.00} m/s.");
			// Then stands on both feet (the legs of the talking clip: in the end of the arguing one he is on his toes) and once spreads his hands.
			AnimationClip argue = CutsceneCharacters.Ray("Ray_Argue"), talk = CutsceneCharacters.Ray("Ray_Talk");
			ray.Cues = new[]
			{
				new CutsceneActor.Cue { Clip = walk, Time = T.Bob },
				new CutsceneActor.Cue { Clip = talk, Time = slow, Fade = 0.5f, From = 0.1f, Span = 0.5f, Rate = 0.25f, Planted = true, Step = 0.05f, Straight = 0.8f, Knees = 0.8f },
			};
			// Head and arms: hanging, then the gesture.
			ray.SetLayer(PhoneMask(), new CutsceneActor.Cue { Clip = argue, Time = slow, Fade = 0.5f, From = 18.8f, Span = 1.9f },
				new CutsceneActor.Cue { Clip = talk, Time = T.OneAm + 0.05f, Fade = 0.35f, From = 0.15f },
				new CutsceneActor.Cue { Clip = argue, Time = T.Threat, From = 18.8f, Span = 1.9f });
			PrefabUtility.RecordPrefabInstancePropertyModifications(ray);
			_actors.Add(ray);

			// Bob: at Ray, after the pickup, over the sign.
			var bob = Person(root, CutsceneCharacters.BobPrefab, "Bob");
			Vector3 shout = P(-2.5f, G, 12.3f), after = P(-0.5f, G, 13.2f), mend = MendAt;
			Vector3 inspect = P(-0.35f, G, 13.25f); // in the first view of the park he kneels at the rear wheel of the pickup
			Mover(bob.transform, K(0f, inspect, P(0f, Yaw(inspect, P(-1.1f, G, 15f)), 0f)), K(T.End, BobAt, P(0f, Yaw(BobAt, RayAt), 0f), cut: true), K(T.Crunch, shout, P(0f, Yaw(shout, SignAt), 0f), cut: true),
				K(T.Leave, after, P(0f, 5f, 0f), cut: true), K(T.Leave + 3f, after, P(0f, -12f, 0f)),
				K(T.Tick, mend, P(0f, Yaw(Vector3.zero, MendWay), 0f), cut: true));
			AnimationClip Bob(string clip) => CutsceneCharacters.Bob(clip);
			Play(bob, (Bob("Bob_Inspecting"), 0f, 0f), (Bob("Bob_Idle"), T.End, 0f), (Bob("Bob_Pointing"), T.Bob + 0.5f, 0.3f), (Bob("Bob_Idle"), T.Bob + 2.8f, 0.5f), (Bob("Bob_Talking"), T.Bob + 4.6f, 0.4f),
				(Bob("Bob_Idle"), T.Bob + 8.8f, 0.5f), (Bob("Bob_Talking"), T.Bob + 11.1f, 0.4f), (Bob("Bob_AngryPoint"), T.Bob + 13.1f, 0.4f), (Bob("Bob_Idle"), T.Bob + 15.2f, 0.5f), (Bob("Bob_Idle"), T.Crunch, 0f),
				(Bob("Bob_Pointing"), T.Leave - 0.7f, 0f), (Bob("Bob_AngryPoint"), T.Leave + 2.6f, 0.4f), (Bob("Bob_Idle"), T.Tick, 0f));
			// His left hand on the upper edge of the board, at its higher corner.
			var bobRest = AssetDatabase.LoadAssetAtPath<GameObject>(CutsceneCharacters.BobPrefab);
			var palm = Quaternion.Inverse(Quaternion.LookRotation(Vector3.left, Vector3.up)) *
			           (Quaternion.Inverse(bobRest.transform.rotation) * CutsceneCharacters.Bone(bobRest, "LeftHand").rotation);
			var signTurn = Quaternion.Euler(9f, BobTrailerYaw + 25f, 13f);
			var edge = Child(root, "BobHand");
			Vector3 signAt = sign.localPosition;
			edge.SetPositionAndRotation(root.TransformPoint(mended + signTurn * (P(0.05f, 0.98f, 0.03f) + Quaternion.Euler(24f, 0f, 0f) * P(0f, 0.23f, -0.24f))) - MendWay * 0.1f + Vector3.up * 0.06f,
				Quaternion.LookRotation(MendWay + Vector3.down * 0.35f, Vector3.up) * palm);
			// Goes with the sign.
			sign.SetLocalPositionAndRotation(mended, signTurn);
			edge.SetParent(sign, true);
			sign.SetLocalPositionAndRotation(signAt, Quaternion.identity);
			bob.Bow(P(T.Tick + 0.75f, T.Tick + 1.35f, 9f), P(T.Tick + 2.1f, T.Tick + 2.7f, 11f), P(T.Tick + 3.6f, T.Tick + 4.2f, 9f));
			bob.AddHold(edge, CutsceneCharacters.Bone(bob.gameObject, "LeftHand"), Vector3.zero, Quaternion.identity, T.Tick, 0f, 0f, true);
			PrefabUtility.RecordPrefabInstancePropertyModifications(bob);
			_actors.Add(bob);

			// The lamp on the post alone leaves their faces black.
			Lamp("FaceLight", root, LightType.Point, P(0.4f, 2f, 12.6f), new Color(1f, 0.8f, 0.58f), 3.2f, 7f);
			// The same warm light from the side of the camera in the two close views of the argument.
			var near = Child(root, "Argument");
			Lamp("OnRay", near, LightType.Point, RayAt + P(-1.9f, 2f, 1.3f), new Color(1f, 0.8f, 0.58f), 2.6f, 4f);
			Lamp("OnBob", near, LightType.Point, BobAt + P(-0.9f, 2.1f, -1.9f), new Color(1f, 0.8f, 0.58f), 1.8f, 3.5f);
			Only(near, T.OneAm, T.Crunch);
			var last = Child(root, "Bob at the sign");
			Lamp("Light", last, LightType.Point, MendAt + WallOut * 1.7f + WallAlong * 0.9f + Vector3.up * 1.9f, new Color(1f, 0.8f, 0.58f), 3f, 5f);
			Only(last, T.Tick, 1000f);

			// Two ticks on the wall of his trailer, between the window and the door: one after the other, their ways never cross.
			Tick(bobTrailer, 0.4f, T.Tick - 0.6f, P(1.16f, 1.15f, -0.4f), P(1.16f, 1.6f, -0.2f), P(1.16f, 2.2f, 0.1f));
			Tick(bobTrailer, 0.3f, T.Tick - 0.3f, P(1.16f, 0.55f, 0.35f), P(1.16f, 0.85f, 0.2f), P(1.16f, 1.25f, 0.25f));
		}

		// Crawls through three points of the wall at one pace: on its way before the shot begins and after the film ends.
		private static void Tick(Transform trailer, float size, float start, Vector3 p0, Vector3 p1, Vector3 p2)
		{
			const string model = "Assets/Model/Tick/Tick.fbx";
			var tick = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model), trailer);
			tick.name = "Tick";
			var skin = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Mobs/Tick.prefab").GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterial;
			foreach (var r in tick.GetComponentsInChildren<Renderer>())
				r.sharedMaterial = skin;
			tick.transform.localScale *= size;
			if (tick.GetComponent<Animator>() == null)
				tick.AddComponent<Animator>();
			var crawler = tick.AddComponent<CutsceneActor>();
			var so = new SerializedObject(crawler);
			so.FindProperty("_breath").floatValue = so.FindProperty("_headSway").floatValue = 0f;
			so.ApplyModifiedPropertiesWithoutUndo();
			Play(crawler, (CutsceneCharacters.Clip(model, "move"), start - 1f, 0f));
			Vector3 OnWall(Vector3 way) => Quaternion.LookRotation(way, Vector3.right).eulerAngles;
			Vector3 e0 = OnWall(p1 - p0), e2 = OnWall(p2 - p1);
			e2 = e0 + P(Mathf.DeltaAngle(e0.x, e2.x), Mathf.DeltaAngle(e0.y, e2.y), Mathf.DeltaAngle(e0.z, e2.z));
			float middle = Mathf.Lerp(start, T.Finish + 1f, Vector3.Distance(p0, p1) / (Vector3.Distance(p0, p1) + Vector3.Distance(p1, p2)));
			Mover(tick.transform, K(start, p0, e0, go: true), K(middle, p1, (e0 + e2) * 0.5f), K(T.Finish + 1f, p2, e2, go: true)).Shown = new Vector2(T.Tick, 1000f);
			_actors.Add(crawler);
		}

		// The wheels of a baked car as objects of their own; the car keeps the body.
		internal static Transform[] Wheels(Transform car, out float radius, SoftMesh soft = null)
		{
			soft ??= _soft;
			string name = car.name;
			var filter = car.GetComponentInChildren<MeshFilter>();
			var mesh = filter.sharedMesh;
			var wheelOf = VehicleDebrisBuilder.Wheels(mesh);
			var triangles = mesh.triangles;
			Vector3[] vertices = mesh.vertices, normals = mesh.normals;
			var uv = mesh.uv;
			Mesh Part(int wheel, out Bounds box)
			{
				var v = new List<Vector3>();
				var n = new List<Vector3>();
				var u = new List<Vector2>();
				var index = new List<int>();
				for (int t = 0; t < triangles.Length; t++)
				{
					if (wheelOf[t / 3] != wheel)
						continue;
					index.Add(v.Count);
					v.Add(vertices[triangles[t]]);
					n.Add(normals[triangles[t]]);
					u.Add(uv[triangles[t]]);
				}
				box = new Bounds(v[0], Vector3.zero);
				foreach (var p in v)
					box.Encapsulate(p);
				if (wheel >= 0)
					for (int i = 0; i < v.Count; i++)
						v[i] -= box.center;
				var part = new Mesh { name = wheel < 0 ? name + "_Body" : $"{name}_Wheel_{wheel}" };
				part.SetVertices(v);
				part.SetNormals(n);
				part.SetUVs(0, u);
				part.SetTriangles(index, 0);
				return soft.Keep(part);
			}
			var material = filter.GetComponent<MeshRenderer>().sharedMaterial;
			var wheels = new Transform[Mathf.Max(wheelOf) + 1];
			radius = 0.35f;
			for (int i = 0; i < wheels.Length; i++)
			{
				var part = Part(i, out var box);
				wheels[i] = Put("Wheel", filter.transform, material, part, box.center).transform;
				radius = box.extents.y;
			}
			filter.sharedMesh = Part(-1, out _);
			PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
			Debug.Log($"{Log} {wheels.Length} wheels, radius {radius:0.00} m.");
			return wheels;
		}

		private static CutsceneActor Person(Transform root, string prefab, string name)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), root);
			go.name = name;
			return go.GetComponent<CutsceneActor>();
		}
	}
}
