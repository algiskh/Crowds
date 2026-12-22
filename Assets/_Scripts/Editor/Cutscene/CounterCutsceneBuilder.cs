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
	/// «Счётчик»: the two days of the first ampoule in four short cutscenes between the levels — Tools ▸ Crowds ▸ Cutscenes ▸ Build «Счётчик» →
	/// Assets/Scenes/Cutscene_Counter1..4.unity. The camera always looks through the windshield of the motorhome; on the glass Jody draws a
	/// stroke for every hour. 9th hour (before the convoy) → 19th (baseball) → 29th (mall) → 41st and the morning (ice arena). The lines make the
	/// timing. Safe to re-run, hand-made changes in the scenes are lost. Docs/CutsceneFeature.md.
	/// </summary>
	public static partial class CounterCutsceneBuilder
	{
		private const string Log = "[Counter]";

		private static readonly (string level, int strokes)[] Parts = { ("Level_Convoy", 9), ("Level_Baseball", 19), ("Level_Mall", 29), ("Level_Hockey", 41) };

		internal static string Scene(int part) => $"Assets/Scenes/Cutscene_Counter{part}.unity";

		private static readonly List<CutsceneActor> Actors = new();
		private static readonly List<CutsceneMover> Movers = new();
		private static readonly List<CutscenePlayer.Line> Lines = new();
		private static readonly List<CutscenePlayer.Noise> Noises = new();
		private static readonly List<Vector2> RayLooks = new(), JodyLooks = new();
		private static int _part;
		private static float _clock;

		// Moments, s: filled by Script(). Stroke = the marker touches the glass; Wide = the insert of the glass is over.
		private static class T
		{
			internal static float Stroke, Wide, Finish;
			internal static float Drop, Window; // parts 1, 2: she lets go of the marker; part 3: she turns to the window
			internal static float Off, Dawn, Wake, Turn, Inside, Wakes, Back, Draw, Arena; // only the 41st hour
		}

		[MenuItem("Tools/Crowds/Cutscenes/Build «Счётчик»")]
		public static void Build()
		{
			for (int part = 1; part <= Parts.Length; part++)
				if (!Build(part))
					return;
			AndroidBuild.ApplyScenes();
			AssetDatabase.SaveAssets();
		}

		[MenuItem("Tools/Crowds/Cutscenes/Build «Счётчик» 4 only")]
		public static void BuildLast()
		{
			if (Build(4))
				AssetDatabase.SaveAssets();
		}

		private static bool Build(int part)
		{
			_part = part;
			var open = EditorSceneManager.GetActiveScene();
			bool replace = open.path == Scene(part) || string.IsNullOrEmpty(open.path);
			if (replace && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
				return false;
			var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replace ? NewSceneMode.Single : NewSceneMode.Additive);
			EditorSceneManager.SetActiveScene(scene);
			Actors.Clear();
			Movers.Clear();
			Lines.Clear();
			Noises.Clear();
			RayLooks.Clear();
			JodyLooks.Clear();
			_soft = SoftMesh.Begin($"Assets/_Prefabs/Props/Meshes/Cutscene_Counter{part}.asset");
			Script();
			var outside = new GameObject("Outside").transform;
			Cab(Child(outside, "Cab"));
			World(Child(outside, "World"));
			Cast(new GameObject("Characters").transform);
			Director(outside);
			OrderSurfaces.FitMeshes(scene.GetRootGameObjects()); // UVs for the ordered textures
			EditorSceneManager.SaveScene(scene, Scene(part));
			if (!replace)
			{
				EditorSceneManager.SetActiveScene(open);
				EditorSceneManager.CloseScene(scene, true);
			}
			var next = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"Assets/_Data/Levels/Definitions/{Parts[part - 1].level}.asset");
			var so = new SerializedObject(next);
			so.FindProperty("_cutsceneBefore").stringValue = System.IO.Path.GetFileNameWithoutExtension(Scene(part));
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(next);
			Debug.Log($"{Log} Built: {Scene(part)}, {T.Finish:0.0} s. Wide {T.Wide:0.0}" +
			          (part == 4 ? $", off {T.Off:0.0}, dawn {T.Dawn:0.0}, turn {T.Turn:0.0}, inside {T.Inside:0.0}, back {T.Back:0.0}, draw {T.Draw:0.0}, arena {T.Arena:0.0}." : "."));
			return true;
		}

		// ================================================================== script

		private static void Pause(float seconds) => _clock += seconds;

		// A line as long as it takes to read it, then a breath. Returns when it is said.
		private static Vector2 Say(bool jody, string ru, string en)
		{
			float length = Mathf.Max(1.2f, 0.8f + Mathf.Max(ru.Length, en.Length) / 19f), from = _clock;
			Lines.Add(new CutscenePlayer.Line
			{
				Speaker = jody ? "ДЖОДИ" : "РЭЙ", SpeakerEn = jody ? "JODY" : "RAY", Color = jody ? new Color(1f, 0.45f, 0.5f) : new Color(0.45f, 0.85f, 1f),
				Text = ru, TextEn = en, From = from, To = from + length,
			});
			_clock += length + 0.22f;
			return new Vector2(from, from + length);
		}

		private static void Look(List<Vector2> who, float from, float to) => who.Add(new Vector2(from, to));

		private static void Script()
		{
			// The caption on black, the marker on the glass, the cab.
			T.Stroke = 2.9f;
			T.Wide = 4.6f;
			T.Drop = T.Wide + 1.05f;
			T.Window = T.Wide + 2.2f;
			_clock = T.Wide + 0.5f;
			switch (_part)
			{
				case 1: // she jokes without a stop
				{
					var glass = Say(false, "Ты мне всё стекло изрисовала.", "You drew all over my windshield.");
					Look(RayLooks, glass.x - 0.2f, glass.y);
					var bob = Say(true, "Это стекло Боба. Боб не против.", "It’s Bob’s windshield. Bob doesn’t mind.");
					Look(JodyLooks, bob.x, bob.y + 0.2f);
					Pause(0.4f);
					Say(true, "Чёрточка — час. Девять часов, и я никого не съела.", "One line, one hour. Nine hours and I haven’t eaten anyone.");
					var proud = Say(false, "Горжусь тобой.", "I’m proud of you.");
					Look(RayLooks, proud.x + 0.2f, proud.y + 4.4f);
					var cake = Say(true, "Дотяну до сорока восьми — с тебя торт.", "If I make it to forty-eight, you owe me a cake.");
					Look(JodyLooks, cake.x, cake.y + 2.4f);
					Pause(0.5f);
					Say(true, "На дорогу смотри.", "Eyes on the road.");
					Pause(1.6f);
					break;
				}
				case 2: // one joke, and it isn't one
				{
					Pause(1.4f);
					Say(true, "Девятнадцать.", "Nineteen.");
					var sleep = Say(false, "Поспи.", "Get some sleep.");
					Look(RayLooks, sleep.x, sleep.y);
					Pause(0.9f);
					var who = Say(true, "А вдруг проснусь не я?", "What if it’s not me who wakes up?");
					Look(RayLooks, who.y - 0.2f, who.y + 3.2f);
					Pause(1.2f);
					var joke = Say(true, "Шучу.", "Kidding.");
					Look(JodyLooks, joke.x - 0.3f, joke.y + 0.3f);
					Say(false, "Не смешно.", "Not funny.");
					Pause(0.5f);
					Say(true, "Сама знаю.", "I know.");
					Pause(2.2f);
					break;
				}
				case 3: // none
				{
					Pause(2.4f);
					Look(RayLooks, _clock - 1.6f, _clock + 0.2f);
					Pause(0.6f);
					Say(false, "Ты со вчера ничего не ела.", "You haven’t eaten since yesterday.");
					Pause(0.7f);
					Say(true, "Не хочется.", "Not hungry.");
					Pause(1.2f);
					Look(RayLooks, _clock - 0.4f, _clock + 1.2f);
					Pause(1.2f);
					Say(false, "Заедем в магазин.", "We’ll stop at a store.");
					Pause(3f);
					break;
				}
				default:
					Night();
					break;
			}
			T.Finish = _clock;
		}

		private static void Night()
		{
			T.Stroke = T.Wide = 0f;
			_clock = 4.4f;
			Say(true, "Ты не спишь.", "You’re awake.");
			Say(false, "Сплю.", "I’m asleep.");
			Pause(0.6f);
			Say(true, "Сорок один час. Я считаю.", "Forty-one hours. I’m counting.");
			Say(false, "Хейл сказал, двое суток.", "Hale said two days.");
			Say(true, "Он учёный. Они округляют.", "He’s a scientist. They round up.");
			Pause(1.3f);
			Say(true, "Если утром проснусь и не пошучу, не жди.", "If I wake up and don’t crack a joke, don’t wait.");
			Pause(0.5f);
			Say(false, "Ты по утрам никогда не шутишь.", "You never joke in the morning.");
			Pause(0.9f);
			T.Off = _clock;
			Pause(1.9f);
			// Morning. She has been at the glass again at night, now she lies with her head on the table.
			T.Dawn = _clock;
			T.Wake = T.Dawn + 1.5f;
			T.Turn = T.Wake + 2.4f;
			_clock = T.Turn + 2.6f;
			Look(RayLooks, T.Turn, T.Turn + 60f);
			Say(false, "Джоди.", "Jody.");
			T.Inside = _clock + 0.5f;
			_clock = T.Inside + 2.2f;
			Say(false, "Джоди!", "Jody!");
			Pause(1.1f);
			T.Wakes = _clock + 0.2f;
			Say(true, "Чего орёшь?", "Why are you yelling?");
			Pause(0.5f);
			Say(true, "Торт на двоих бери.", "Get a cake for two.");
			Pause(0.5f);
			// He turns back, breathes out and draws the stroke himself.
			T.Back = _clock;
			RayLooks[^1] = new Vector2(T.Turn, T.Back + 0.1f);
			T.Draw = T.Back + 2.7f;
			T.Arena = T.Draw + 2.1f;
			_clock = T.Arena + 1.4f;
			Say(false, "А я ночью и не разглядел, где мы встали.", "Never saw where I parked last night.");
			Pause(2.6f);
		}

		// ================================================================== cast

		private static Transform B(Component who, string bone) => CutsceneCharacters.Bone(who.gameObject, bone);

		private static CutsceneActor Put(Transform cast, string prefab, string name)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), cast);
			go.name = name;
			var actor = go.GetComponent<CutsceneActor>();
			Actors.Add(actor);
			return actor;
		}

		// All the poses of one person have the hips at the same place: the seat.
		private static AnimationClip Pose(string name, string prefab, float knee, float straight, float lean, float look, float turn, float fingers, ref Vector3? hips)
		{
			using var pose = new SitPoser(CutsceneCharacters.Hale("Hale_Sit"), name, prefab);
			pose.Back(straight, lean);
			pose.Legs(knee);
			pose.Head(look, turn);
			pose.Fingers(fingers);
			if (hips.HasValue)
				pose.HipsTo(hips.Value);
			else
				hips = pose.Hips;
			return pose.Save();
		}

		private static CutsceneActor.Cue Cue(AnimationClip clip, float time = 0f, float fade = 0f) => new() { Clip = clip, Time = time, Fade = fade };

		// A place for a hand: the fingers and the back of the hand point there.
		private static Transform Spot(Transform on, string name, Vector3 wrist, Vector3 fingers, Vector3 back, string whose, bool right)
		{
			var spot = Child(on, name);
			spot.SetPositionAndRotation(wrist, Quaternion.LookRotation(fingers, back) * NightShiftCutsceneBuilder.HandRest(whose, right));
			return spot;
		}

		private static void Cast(Transform cast)
		{
			const string rayIs = CutsceneCharacters.RayPrefab, jodyIs = CutsceneCharacters.JodyPrefab;
			Vector3? rayHips = null, jodyHips = null;
			AnimationClip drive = Pose("Ray_Drive", rayIs, 0.14f, 0.985f, 0.03f, -0.06f, 0f, -0.45f, ref rayHips),
				wheel = Pose("Ray_OnWheel", rayIs, 0.14f, 0.94f, 0.34f, -0.82f, 0f, -0.45f, ref rayHips);
			var ray = Put(cast, rayIs, "Ray");
			ray.Cues = new[] { Cue(drive) };
			RoofCutsceneBuilder.Seat(ray, RaySeat);
			if (_part == 4)
				ray.Cues = new[] { Cue(wheel), Cue(drive, T.Wake, 1.9f) };

			// His hands at ten and two, they go with the wheel.
			foreach (bool right in new[] { false, true }) // while he drives the elbows are out, away from the body
				HoldWheel(ray, right, right ? "Right grip" : "Left grip", _part < 4 ? 62f : 52f, _part < 4 ? new Vector3(right ? 1f : -1f, -ElbowsDown, 0f) : new Vector3(right ? 0.75f : -0.75f, -0.8f, -0.2f), _part == 4 ? T.Wake + 2f : 0f);

			var jody = Put(cast, jodyIs, "Jody");
			jody.transform.localScale *= 0.95f; // 1.6 m, as in K2
			CutsceneCharacters.TakeApronOff(jody.gameObject);
			NightShiftCutsceneBuilder.Matt(jody.gameObject, "Roof");
			if (_part < 4)
				Ride(jody);
			else
				AtTable(jody, jodyHips);

			// Tired in the second and the third: the heads turn slower and in two steps.
			float turning = _part switch { 1 => 0.8f, 4 => 1.1f, _ => 1.5f }, step = _part == 2 || _part == 3 ? 0.4f : 0f;
			ray.LookAt(B(jody, "Head"), RayLooks.ToArray(), _part == 4 ? 78f : 60f, 0f, _part == 4 ? 0.42f : 0.2f, turning, step);
			jody.LookAt(B(ray, "Head"), JodyLooks.ToArray(), 58f, 0f, 0.25f, turning, step);
			if (_part == 4)
			{
				OnWheel(ray);
				// Asleep the right hand has slid down the rim: held higher, its elbow sticks out to the side. Awake it goes back up.
				HoldWheel(ray, true, "Right grip asleep", 74f, new Vector3(0.2f, -1f, -0.25f), 1f, T.Wake, 1.9f);
				ray.Bow(new Vector3(T.Back + 0.4f, T.Draw - 0.9f, 11f), // the breath he has held
					new Vector3(T.Draw - 1.2f, T.Draw + 0.8f, 13f));
				var tip = Draw(ray, rayIs, true, StrokeAt(Parts[3].strokes + 5), T.Draw, T.Draw - 1.3f, 0.9f, T.Draw + 0.95f, T.Back);
				ray.Watch(Face(rayIs), new CutsceneActor.Gaze { Target = tip, From = T.Draw - 1.2f, To = T.Draw + 0.9f, Fade = 0.7f });
			}
			foreach (var actor in Actors)
				PrefabUtility.RecordPrefabInstancePropertyModifications(actor);
		}

		private const float ElbowsDown = 1.4f; // how far down against out

		// A fist round the rim, so many degrees from its top; to = lets go then within fade (0 = never).
		private static void HoldWheel(CutsceneActor ray, bool right, string name, float degrees, Vector3 elbow, float settleAt, float to = 0f, float fade = 0f)
		{
			const string who = CutsceneCharacters.RayPrefab;
			float x = right ? 1f : -1f, a = degrees * Mathf.Deg2Rad;
			Vector3 outward = Vector3.right * (x * Mathf.Sin(a)) + WheelUp * Mathf.Cos(a), rim = WheelAt + outward * WheelR;
			Vector3 tangent = (Vector3.right * (-x * Mathf.Cos(a)) + WheelUp * Mathf.Sin(a)).normalized; // up along the rim: where the thumb is
			Vector3 forward = (outward * 0.35f - WheelAxis).normalized;
			var hand = B(ray, right ? "RightHand" : "LeftHand");
			if (_part < 4)
			{
				// The hand goes on from the forearm of an elbow that is out: a wrist bent more would pull the elbow back to the body.
				Transform low = hand.parent, high = low.parent;
				Vector3 wrist = rim + WheelAxis * 0.08f, way = wrist - high.position;
				float upper = (low.position - high.position).magnitude, lower = (hand.position - low.position).magnitude, far = Mathf.Min(way.magnitude, upper + lower - 0.005f);
				float near = (upper * upper - lower * lower + far * far) / (2f * far);
				Vector3 at = high.position + way.normalized * near + Vector3.ProjectOnPlane(elbow, way).normalized * Mathf.Sqrt(Mathf.Max(0f, upper * upper - near * near));
				Vector3 arm = (rim - at).normalized;
				forward = (Vector3.ProjectOnPlane(arm, tangent).normalized + tangent * Mathf.Clamp(Vector3.Dot(arm, tangent), -0.5f, 0.5f)).normalized; // a bar lies across the palm at a slant
				Debug.Log($"{Log} {name}: the elbow is wanted {at - high.position:0.000} from the shoulder.");
				elbow = Vector3.ProjectOnPlane(elbow, way).normalized;
			}
			var grip = Spot(_wheel, name, rim, forward, Vector3.Cross(forward, tangent) * -x, who, right);
			using var fist = new HandPoser(who, right);
			if (_part < 4)
				fist.Curl(new Vector3(10f, 30f, 38f), new Vector3(30f, 84f, 48f), new Vector3(34f, 90f, 52f), new Vector3(40f, 92f, 54f)).Thumb(36f); // tight round the rim
			else
				fist.Curl(new Vector3(8f, 22f, 26f), new Vector3(46f, 66f, 34f), new Vector3(54f, 70f, 38f), new Vector3(60f, 72f, 40f)).Thumb(34f);
			// The fingers go over the rim from his side, the back of the hand is outward: the rim lies in them.
			float size = B(ray, "Hips").lossyScale.x / CutsceneCharacters.Bone(AssetDatabase.LoadAssetAtPath<GameObject>(who), "Hips").lossyScale.x;
			grip.position = rim - fist.FromHand(fist.Bar(), grip.rotation) * size;
			ray.AddHold(grip, hand, Vector3.zero, Quaternion.identity, 0f, fade, to, true, elbow,
				fist.For(ray), !right && _part < 4 ? new Vector2(T.Wide + 2.2f, T.Wide + 4.4f) : default);
			Settle(ray, settleAt, grip, hand, h => fist.FromHand(fist.Bar(), h) * size, rim);
			Debug.Log($"{Log} {name}: the elbow is {hand.parent.position - hand.parent.parent.position:0.000} from the shoulder.");
		}

		// A wrist can't do everything (CutsceneActor cuts it): the hand is moved so that what it holds is in its place with the turn the wrist got.
		private static void Settle(CutsceneActor who, float time, Transform spot, Transform hand, System.Func<Quaternion, Vector3> held, Vector3 place)
		{
			var cues = who.Cues;
			who.Cues = new[] { cues.Last(c => c.Time <= time) }; // outside of play mode only the first clip of a list is posed right
			for (int pass = 0; pass < 8; pass++)
			{
				who.Evaluate(time);
				float off = Quaternion.Angle(spot.rotation, hand.rotation);
				if (pass == 0 || pass == 7)
					Debug.Log($"{Log} {who.name}, {spot.name}: the wrist is off by {off:0} degrees, what it holds by {Vector3.Distance(hand.position + held(hand.rotation), place) * 1000f:0} mm.");
				spot.rotation = Quaternion.Slerp(spot.rotation, hand.rotation, 0.8f);
				spot.position = place - held(spot.rotation);
			}
			who.Cues = cues;
		}

		private static void Ride(CutsceneActor jody)
		{
			const string who = CutsceneCharacters.JodyPrefab;
			Vector3? hips = null;
			// The less time is left, the lower she sits.
			float lean = _part switch { 1 => 0.02f, 2 => 0f, _ => 0.07f }, look = _part switch { 1 => 0.02f, 2 => -0.08f, _ => -0.3f };
			jody.Cues = new[] { Cue(Pose($"Jody_Ride{_part}", who, 0.07f, 0.98f, lean, look, _part == 3 ? 0.25f : 0f, 0.1f, ref hips)) };
			RoofCutsceneBuilder.Seat(jody, JodySeat);
			// The later the hour, the farther from her the next stroke: she leans over to it and back.
			var sway = Child(jody.transform.parent, "Jody leans");
			sway.position = JodySeat;
			jody.transform.SetParent(sway, true);
			Vector3 at = sway.localPosition, over = new(0f, 0f, _part switch { 1 => 2f, 2 => 5f, _ => 8f });
			// … and gets up from the seat a little: her arm is short.
			Vector3 rise = at + _part switch { 1 => new Vector3(-0.05f, 0.02f, 0.06f), 2 => new Vector3(-0.1f, 0.03f, 0.11f), _ => new Vector3(-0.18f, 0.05f, 0.14f) };
			var back = new List<CutsceneMover.Key> { K(0f, rise, over, stop: true), K(T.Wide + 0.1f, rise, over, stop: true), K(T.Wide + 0.95f, Vector3.Lerp(at, rise, 0.55f), over * 0.55f), K(T.Wide + 2.1f, at, stop: true) };
			if (_part == 3) // then to the window
			{
				back.Add(K(T.Window, at, stop: true));
				back.Add(K(T.Window + 1f, at + LeanAt * 0.4f, LeanTurn * 0.4f));
				back.Add(K(T.Window + 2.4f, at + LeanAt, LeanTurn, stop: true));
			}
			Move(sway, back.ToArray());
			sway.SetLocalPositionAndRotation(rise, Quaternion.Euler(over));
			OnThighs(jody);
			// She leans to the glass with her whole back, the face to the stroke.
			Vector3 stroke = StrokeAt(Parts[_part - 1].strokes - 1), head = new(stroke.x + 0.2f, 1.1f, 2.13f);
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(who);
			var lean_ = Child(jody.transform.parent.parent, "Head at the glass");
			lean_.SetPositionAndRotation(head, Quaternion.Euler(0f, 0f, 7f) * Quaternion.LookRotation(stroke + Vector3.down * 0.02f - head - Vector3.up * 0.07f) * (Quaternion.Inverse(asset.transform.rotation) * CutsceneCharacters.Bone(asset, "Head").rotation));
			jody.LeanOn(new CutsceneActor.Rest { Head = lean_, From = -1f, To = T.Wide + 0.1f, Out = 1.8f });
			bool drops = _part < 3;
			var tip = Draw(jody, who, false, StrokeAt(Parts[_part - 1].strokes - 1), T.Stroke, 0f, 1.3f, drops ? T.Drop + 0.12f : T.Wide + 0.7f, 0f);
			// The hand doesn't go straight to the thigh: it leaves the glass, comes nearer, and only then goes down (or over the dashboard first).
			var path = tip.GetComponent<CutsceneMover>();
			Vector3 On(Vector3 world) => _glass.InverseTransformPoint(world);
			var near = StrokeAt(Parts[_part - 1].strokes - 1) + new Vector3(0.06f, -0.12f, -0.12f);
			var over_ = new Vector3(0.36f, DashY + 0.085f, 2.41f);
			path.Keys = path.Keys.Concat(drops
				? new[] { K(T.Wide, path.Keys[^1].Position, stop: true), K(T.Wide + 0.5f, On(near), new Vector3(22f, 0f, 0f)), K(T.Drop - 0.08f, On(over_), new Vector3(55f, 0f, 0f), stop: true),
					K(T.Drop + 0.3f, On(over_ + new Vector3(0.02f, 0.035f, -0.04f)), new Vector3(42f, 0f, 0f), stop: true) }
				: new[] { K(T.Wide, path.Keys[^1].Position, stop: true), K(T.Wide + 0.9f, On(near + new Vector3(0.05f, -0.08f, -0.06f)), new Vector3(25f, 0f, 0f), stop: true) }).ToArray();
			var eyes = new List<CutsceneActor.Gaze> { new() { Target = tip, From = -2f, To = drops ? T.Drop + 0.35f : T.Wide + 0.4f, Fade = 1.6f } }; // on what she draws, then on the hand
			if (drops)
				Drop(jody, sway, path);
			else
			{
				// The road ahead first, then the window at her side.
				var view = Child(jody.transform.parent.parent, "Jody looks out");
				Vector3 road = new(0.85f, 0.92f, 3.7f), window = new(1.62f, 0.98f, 3.1f);
				Move(view, K(0f, road, stop: true), K(T.Window - 0.1f, road, stop: true), K(T.Window + 0.9f, Vector3.Lerp(road, window, 0.4f)), K(T.Window + 2.2f, window, stop: true));
				eyes.Add(new CutsceneActor.Gaze { Target = view, From = T.Wide + 0.7f, To = T.Finish + 10f, Fade = 1.6f });
			}
			jody.Watch(Face(who), eyes.ToArray());
			if (_part == 3)
			{
				sway.SetLocalPositionAndRotation(at + LeanAt, Quaternion.Euler(LeanTurn));
				ElbowOnDoor(jody);
			}
			sway.SetLocalPositionAndRotation(at, Quaternion.identity);
		}

		// Part 3: her body when it leans to the window, from the seat.
		private static readonly Vector3 LeanAt = new(0.05f, 0f, 0f), LeanTurn = new(0f, 6f, -12f);
		private const float DashY = 0.735f, DoorY = 1f;

		// She lets go of the marker over the dashboard: it falls next to the mug, hops and lies still.
		private static void Drop(CutsceneActor jody, Transform sway, CutsceneMover path)
		{
			foreach (var mover in new[] { sway.GetComponent<CutsceneMover>(), path })
				mover.Evaluate(T.Drop);
			jody.Evaluate(T.Drop);
			var held = B(jody, "LeftHand").Find("Marker");
			var free = Object.Instantiate(held.gameObject, held.position, held.rotation, _glass.parent).transform;
			free.name = "Marker on the dashboard";
			free.localScale = Vector3.one;
			const float lies = DashY + HandPoser.PenRadius;
			Vector3 from = free.localPosition, last = free.localEulerAngles;
			Vector3 Lying(float yaw, float roll)
			{
				var along = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
				var e = (Quaternion.AngleAxis(roll, along) * Quaternion.LookRotation(Vector3.up, along)).eulerAngles;
				for (int i = 0; i < 3; i++) // the short way round
					e[i] = last[i] + Mathf.DeltaAngle(last[i], e[i]);
				return last = e;
			}
			float fall = Mathf.Sqrt(2f * Mathf.Max(0.01f, from.y - lies) / 9.81f), down = T.Drop + fall;
			Vector3 hit = new(from.x + 0.05f, lies, 2.45f), rest = new(0.455f, lies, 2.485f);
			var keys = new List<CutsceneMover.Key>
			{
				K(T.Drop, from, last, go: true), K(T.Drop + fall * 0.5f, Vector3.Lerp(from, hit, 0.5f) + Vector3.up * ((from.y - lies) * 0.25f), Vector3.Lerp(last, Lying(8f, 0f), 0.6f)),
				K(down, hit, Lying(8f, 0f)), K(down + 0.06f, Vector3.Lerp(hit, rest, 0.35f) + Vector3.up * 0.014f, Lying(14f, 0f)),
				K(down + 0.12f, Vector3.Lerp(hit, rest, 0.6f), Lying(17f, 0f)), K(down + 0.5f, rest, Lying(22f, 0f), stop: true),
			};
			Move(free, keys.ToArray()).Shown = new Vector2(T.Drop, T.Finish + 1f);
			Show(held.gameObject, -1f, T.Drop);
			foreach (var (time, volume) in new[] { (down, 0.3f), (down + 0.12f, 0.14f) })
				Noises.Add(new CutscenePlayer.Noise { Clip = Asset<AudioClip>("Assets/_Sounds/Cutscene/phone_click.ogg"), Time = time, Volume = volume });
			Debug.Log($"{Log} The marker falls from {from:0.000} at {T.Drop:0.00} s, lies at {rest:0.000}.");
		}

		// Her right elbow on the top of the door, the forearm along it. She is posed leaning already.
		private static void ElbowOnDoor(CutsceneActor jody)
		{
			float time = T.Finish - 0.5f;
			jody.Evaluate(time);
			Transform shoulder = B(jody, "RightArm"), elbow = B(jody, "RightForeArm"), hand = B(jody, "RightHand");
			float upper = Vector3.Distance(shoulder.position, elbow.position), lower = Vector3.Distance(elbow.position, hand.position);
			Vector3 s = shoulder.position, e = new(0.975f, DoorY + 0.04f, 0f);
			float free = upper * upper - (e.x - s.x) * (e.x - s.x) - (e.y - s.y) * (e.y - s.y);
			if (free < 0f)
				Debug.LogWarning($"{Log} Her elbow doesn't reach the door by {Mathf.Sqrt(-free) * 1000f:0} mm.");
			e.z = s.z + Mathf.Sqrt(Mathf.Max(0f, free));
			Vector3 along = new Vector3(-0.22f, 0.02f, 1f).normalized, wrist = e + along * lower;
			var path = Child(_glass.parent, "Right hand to the door");
			var spot = Spot(path, "On the door", wrist, new Vector3(-0.3f, -0.16f, 1f), new Vector3(0.1f, 1f, 0.16f), CutsceneCharacters.JodyPrefab, true);
			// Up from the thigh in an arc, clear of the door.
			Move(path, K(T.Window + 0.2f, new Vector3(-0.17f, 0.05f, -0.05f), stop: true), K(T.Window + 1.3f, new Vector3(-0.1f, 0.075f, -0.02f)), K(T.Window + 2.5f, Vector3.zero, stop: true));
			jody.AddHold(spot, hand, Vector3.zero, Quaternion.identity, T.Window + 0.2f, 2f, 0f, false, e - Vector3.Lerp(s, wrist, 0.5f), Relaxed(jody, CutsceneCharacters.JodyPrefab, true, 0.6f));
			Debug.Log($"{Log} Her shoulder {s:0.000}, elbow on the door {e:0.000}, wrist {wrist:0.000}, arm {upper:0.000} + {lower:0.000}.");
		}

		private static void OnThighs(CutsceneActor jody)
		{
			foreach (bool right in new[] { false, true })
			{
				string side = right ? "Right" : "Left";
				float x = right ? 1f : -1f;
				Vector3 thigh = Vector3.Lerp(B(jody, side + "UpLeg").position, B(jody, side + "Leg").position, right ? 0.5f : 0.6f);
				var spot = Spot(B(jody, side + "UpLeg"), "HandOnThigh", thigh + new Vector3(0.01f * x, 0.085f, 0f), new Vector3(-0.45f * x, -0.12f, 1f),
					new Vector3(0.15f * x, 1f, 0.1f), CutsceneCharacters.JodyPrefab, right);
				jody.AddHold(spot, B(jody, side + "Hand"), Vector3.zero, Quaternion.identity, 0f, 0f, 0f, true, new Vector3(0.7f * x, -0.6f, -0.6f), Relaxed(jody, CutsceneCharacters.JodyPrefab, right, 1f));
			}
		}

		// Fingers of a hand that lies on something; bend 1 = on a thigh, less = on a table.
		internal static CutsceneActor.Finger[] Relaxed(CutsceneActor who, string prefab, bool right, float bend)
		{
			using var hand = new HandPoser(prefab, right);
			return hand.Curl(new Vector3(6f, 10f, 10f), new Vector3(12f, 22f, 12f) * bend, new Vector3(16f, 26f, 14f) * bend, new Vector3(21f, 30f, 16f) * bend, 3f).For(who);
		}

		// Where the face looks, in the axes of the head bone.
		private static Vector3 Face(string prefab)
		{
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
			return Quaternion.Inverse(CutsceneCharacters.Bone(asset, "Head").rotation) * asset.transform.forward;
		}

		// The skin of the head (hair too, but not what hangs below the chin) round its bone, as it is in the T-pose: the face along +Z.
		private static Vector3[] Skull(string prefab, float size)
		{
			var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), Vector3.zero, Quaternion.identity);
			var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
			var mesh = new Mesh();
			skin.BakeMesh(mesh, true);
			var weights = skin.sharedMesh.boneWeights;
			var bone = CutsceneCharacters.Bone(go, "Head");
			var points = mesh.vertices.Where((_, i) => weights[i].weight0 > 0.6f && skin.bones[weights[i].boneIndex0].IsChildOf(bone)).Select(v => (skin.transform.TransformPoint(v) - bone.position) * size)
				.Where(p => p.y > -0.01f).ToArray();
			Object.DestroyImmediate(mesh);
			Object.DestroyImmediate(go);
			return points;
		}

		// Lays the head down: turned like that it comes from the point along the way until its skin touches (clear = distance of a point to the things, m).
		private static Transform LayHead(Transform on, string prefab, float size, Quaternion face, Vector3 from, Vector3 way, float soft, System.Func<Vector3, float> clear)
		{
			var skull = Skull(prefab, size).Select(p => face * p).ToArray();
			Vector3 at = from;
			for (int i = 0; i < 600 && skull.Min(p => clear(at + p)) > -soft; i++)
				at += way * 0.001f;
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
			var spot = Child(on, "Head lies here");
			spot.SetPositionAndRotation(at, face * (Quaternion.Inverse(asset.transform.rotation) * CutsceneCharacters.Bone(asset, "Head").rotation));
			Debug.Log($"{Log} The head of {asset.name} lies at {at:0.000}.");
			return spot;
		}

		// His forehead on the top of the wheel until he wakes.
		private static void OnWheel(CutsceneActor ray)
		{
			const string who = CutsceneCharacters.RayPrefab;
			var chin = (-WheelAxis * 0.8f - WheelUp * 0.62f).normalized; // where the face looks: through the wheel at his knees
			var face = Quaternion.AngleAxis(9f, WheelUp) * Quaternion.LookRotation(chin, WheelUp);
			var brow = new Vector3(0f, 0.17f, 0.09f);
			Vector3 from = WheelAt + WheelUp * (WheelR + 0.005f) + WheelAxis * 0.3f - face * brow;
			var spot = LayHead(_wheel.parent, who, 1f, face, from, -WheelAxis, 0.012f, p =>
			{
				var q = p - WheelAt;
				float high = Vector3.Dot(q, WheelAxis);
				float rim = new Vector2((q - WheelAxis * high).magnitude - WheelR, high).magnitude - HandPoser.BarRadius;
				bool hub = Mathf.Abs(q.x) < 0.08f && Mathf.Abs(Vector3.Dot(q, WheelUp) + 0.01f) < 0.055f;
				return hub ? Mathf.Min(rim, high - 0.008f) : rim;
			});
			ray.LeanOn(new CutsceneActor.Rest { Head = spot, From = -1f, To = T.Wake, Out = 1.9f });
		}

		// Her cheek on the forearms that lie on each other, the face to the aisle.
		private static void OnArms(CutsceneActor jody)
		{
			const string who = CutsceneCharacters.JodyPrefab;
			Vector3 crown = new Vector3(0.3f, 0.1f, 0.95f).normalized, out_ = Vector3.ProjectOnPlane(new Vector3(-0.9f, -0.12f, 0.42f), crown).normalized;
			var face = Quaternion.LookRotation(out_, crown);
			// One forearm lies on the table under the cheek; the shoulders go down with the head, the elbows come to the table.
			var spot = LayHead(_table, who, 0.95f, face, new Vector3(BenchSeat.x - 0.05f, TableY + 0.45f, BenchSeat.z + 0.36f), Vector3.down, 0.012f, p => p.y - TableY - 0.062f);
			jody.LeanOn(new CutsceneActor.Rest { Head = spot, From = T.Dawn, To = T.Wakes, Out = 1.5f });
		}

		private static void AtTable(CutsceneActor jody, Vector3? hips)
		{
			const string who = CutsceneCharacters.JodyPrefab;
			AnimationClip sits = Pose("Jody_AtTable", who, 0.07f, 0.96f, 0.16f, -0.22f, 0f, 0.1f, ref hips),
				sleeps = Pose("Jody_Asleep", who, 0.07f, 0.9f, 0.35f, -0.4f, -0.75f, 0.2f, ref hips),
				wakes = Pose("Jody_Wakes", who, 0.07f, 0.94f, 0.3f, 0.02f, 0f, 0.1f, ref hips);
			jody.Cues = new[] { Cue(sits) };
			RoofCutsceneBuilder.Seat(jody, BenchSeat);
			jody.Cues = new[] { Cue(sits), Cue(sleeps, T.Dawn), Cue(wakes, T.Wakes, 1.5f) };
			foreach (bool right in new[] { false, true })
			{
				float x = right ? 1f : -1f;
				var hand = B(jody, right ? "RightHand" : "LeftHand");
				var rest = Spot(_table, "Rest", new Vector3(BenchSeat.x + 0.1f * x, TableY + 0.035f, BenchSeat.z + 0.36f), new Vector3(-0.8f * x, 0f, 0.6f), Vector3.up, who, right);
				var fingers = Relaxed(jody, who, right, 0.45f);
				jody.AddHold(rest, hand, Vector3.zero, Quaternion.identity, 0f, 0f, 0f, true, new Vector3(1f * x, -0.3f, -0.1f), fingers);
				// Asleep: one forearm on the other, the head on them.
				var pillow = Spot(_table, "Pillow", new Vector3(BenchSeat.x - 0.06f * x, TableY + (right ? 0.035f : 0.07f), BenchSeat.z + (right ? 0.5f : 0.43f)), new Vector3(-1f * x, 0f, 0.05f), Vector3.up, who, right);
				jody.AddHold(pillow, hand, Vector3.zero, Quaternion.identity, T.Dawn, 0f, T.Finish + 1f, true, new Vector3(1f * x, -1.3f, 0.5f), Relaxed(jody, who, right, 0.2f));
			}
			OnArms(jody);
			OnTable(jody);
		}

		// Asleep: no part of a hand is in the table. The wrist comes up and the hand tilts until the lowest skin of the palm and of the fingers lies on it.
		private static void OnTable(CutsceneActor jody)
		{
			var cues = jody.Cues;
			jody.Cues = new[] { cues.Last(c => c.Time <= T.Dawn) };
			var mesh = new Mesh();
			foreach (bool right in new[] { false, true })
			{
				var hand = B(jody, right ? "RightHand" : "LeftHand");
				var spot = _table.GetComponentsInChildren<Transform>().Where(t => t.name == "Pillow").ElementAt(right ? 1 : 0);
				float palm = 0f, tips = 0f;
				for (int pass = 0; pass < 12; pass++)
				{
					jody.Evaluate(T.Dawn + 0.5f);
					palm = tips = float.MaxValue;
					foreach (var skin in jody.GetComponentsInChildren<SkinnedMeshRenderer>())
					{
						skin.BakeMesh(mesh, true);
						var weights = skin.sharedMesh.boneWeights;
						var points = mesh.vertices;
						for (int i = 0; i < points.Length; i++)
						{
							var bone = skin.bones[weights[i].boneIndex0];
							if (!bone.IsChildOf(hand))
								continue;
							float y = skin.transform.TransformPoint(points[i]).y - TableY;
							if (bone == hand)
								palm = Mathf.Min(palm, y);
							else
								tips = Mathf.Min(tips, y);
						}
					}
					if (pass == 0 || pass == 11)
						Debug.Log($"{Log} Asleep, the {(right ? "right" : "left")} hand: the palm {palm * 1000f:0} mm over the table, the fingers {tips * 1000f:0} mm.");
					if (!right && palm > 0.002f && tips > 0.002f)
						break; // it lies on the other forearm
					spot.position += Vector3.up * ((0.002f - palm) * 0.7f);
					var fingers = spot.rotation * Quaternion.Inverse(NightShiftCutsceneBuilder.HandRest(CutsceneCharacters.JodyPrefab, right)) * Vector3.forward;
					float tilt = Mathf.Clamp((palm - tips) / 0.13f * Mathf.Rad2Deg * 0.7f, -6f, 6f);
					spot.rotation = Quaternion.AngleAxis(-tilt, Vector3.Cross(Vector3.up, fingers).normalized) * spot.rotation;
				}
			}
			Object.DestroyImmediate(mesh);
			jody.Cues = cues;
		}

		// The hand draws a stroke on the inside of the glass and leaves. The marker is in it from the moment marker on (0 = always).
		// Returns the tip of the marker.
		private static Transform Draw(CutsceneActor who, string prefab, bool right, Vector3 stroke, float at, float from, float fade, float to, float marker)
		{
			const float length = 0.125f, time = 0.42f;
			float side = right ? -1f : 1f; // the wrist is a little on the side of its owner
			Vector3 start = stroke + GlassUp * (StrokeH * 0.5f) - GlassOut * 0.004f;
			var path = Child(_glass, "Marker path");
			path.position = start;
			Vector3 local = path.localPosition, down = Vector3.down * StrokeH, off = new(0f, 0f, -0.03f);
			var mover = path.gameObject.AddComponent<CutsceneMover>();
			mover.Keys = new[] { K(at - 0.6f, local + off, stop: true), K(at - 0.05f, local, stop: true), K(at + time, local + down, stop: true), K(at + time + 0.35f, local + down + off * 1.5f, stop: true) };
			if (_part == 3) // it doesn't obey at once
				mover.ShakeTime = new Vector2(at - 1.4f, at);
			Movers.Add(mover);
			// Held by the tips of three fingers; the hand stands so that the tip is at the stroke.
			using var fingers = new HandPoser(prefab, right);
			fingers.Pen(0.04f);
			var spot = Spot(path, "Hand with the marker", start, (GlassOut * 0.75f + GlassUp * 0.5f - Vector3.right * (side * 0.35f)).normalized, (GlassUp * 0.75f - GlassOut * 0.5f + Vector3.right * (side * 0.35f)).normalized, prefab, right);
			var hand = B(who, right ? "RightHand" : "LeftHand");
			float size = hand.lossyScale.x / CutsceneCharacters.Bone(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), right ? "RightHand" : "LeftHand").lossyScale.x;
			Vector3 along = fingers.FromHand(fingers.PenAlong, spot.rotation);
			// Not flatter to the glass than 40°.
			float flat = Vector3.Angle(along, GlassOut) - 40f;
			if (flat > 0f)
			{
				spot.rotation = Quaternion.AngleAxis(flat, Vector3.Cross(along, GlassOut)) * spot.rotation;
				along = fingers.FromHand(fingers.PenAlong, spot.rotation);
			}
			spot.position = start - fingers.FromHand(fingers.PenTip, spot.rotation) * size;
			who.AddHold(spot, hand, Vector3.zero, Quaternion.identity, from, fade, to, from <= 0f, new Vector3(0.6f * -side, -0.9f, -0.2f), fingers.For(who));
			Settle(who, at, spot, hand, h => fingers.FromHand(fingers.PenTip, h) * size, start);
			along = fingers.FromHand(fingers.PenAlong, spot.rotation);

			// In the axes of the hand, wherever it is.
			var pen = Child(spot, "Marker");
			pen.SetPositionAndRotation(start - along * (length * 0.5f), Quaternion.FromToRotation(Vector3.up, along));
			Primitive(PrimitiveType.Cylinder, "Body", pen, Own("Counter_MarkerBody", "Universal Render Pipeline/Lit"), new Vector3(0f, -length * 0.05f, 0f), Quaternion.identity, new Vector3(HandPoser.PenRadius * 2f, length * 0.9f, HandPoser.PenRadius * 2f));
			Primitive(PrimitiveType.Cylinder, "Tip", pen, _lipstick, new Vector3(0f, length * 0.45f, 0f), Quaternion.identity, new Vector3(0.006f, length * 0.1f, 0.006f));
			Vector3 p = spot.InverseTransformPoint(pen.position);
			Quaternion q = Quaternion.Inverse(spot.rotation) * pen.rotation;
			pen.SetParent(hand, false);
			float scale = hand.lossyScale.x;
			pen.localPosition = p / scale;
			pen.localRotation = q;
			pen.localScale = Vector3.one / scale;
			if (marker > 0f)
				Show(pen.gameObject, marker, T.Finish + 1f);

			// The stroke comes out from under the tip.
			const int pieces = 8;
			for (int i = 0; i < pieces; i++)
				Show(Stroke(stroke, i / (float)pieces, (i + 1) / (float)pieces, 99), at + time * i / pieces, T.Finish + 1f);
			Noises.Add(new CutscenePlayer.Noise { Clip = Asset<AudioClip>("Assets/_Sounds/Cutscene/marker.wav"), Time = at, Volume = 0.45f });
			return path;
		}

		// ================================================================== camera, light, sound

		private static void Director(Transform outside)
		{
			Light Sun(string name, Vector3 way, Color color, float intensity)
			{
				var light = new GameObject(name).AddComponent<Light>();
				light.type = LightType.Directional;
				light.transform.rotation = Quaternion.LookRotation(way);
				light.color = color;
				light.intensity = intensity;
				light.shadows = LightShadows.Soft;
				return light;
			}
			Material Sky(string name, float stars, Color horizon, Color zenith, Color fire)
			{
				var m = Own(name, "Crowds/Night Sky");
				m.SetColor("_Zenith", zenith);
				m.SetColor("_Horizon", horizon);
				m.SetColor("_Fire", fire);
				m.SetVector("_FireDir", new Vector4(0.3f, 0f, 1f, 0f));
				m.SetFloat("_FireSize", 0.8f);
				m.SetFloat("_Stars", stars);
				EditorUtility.SetDirty(m);
				return m;
			}
			Color C(float r, float g, float b) => new(r, g, b);
			var sun = _part switch
			{
				1 => Sun("Sun", new Vector3(-0.5f, -0.42f, -0.8f), C(1f, 0.9f, 0.72f), 2.1f),
				2 => Sun("Moon", new Vector3(0.5f, -0.6f, -0.7f), C(0.5f, 0.62f, 1f), 0.16f),
				3 => Sun("Clouds", new Vector3(0.2f, -0.8f, -0.75f), C(0.75f, 0.84f, 0.95f), 0.62f),
				_ => Sun("Dawn", new Vector3(0.4f, -0.2f, -1f), C(1f, 0.7f, 0.5f), 2.6f),
			};
			var sky = _part switch
			{
				1 => Sky("Counter_SkyDay", 0f, C(0.62f, 0.74f, 0.86f), C(0.16f, 0.36f, 0.72f), Color.black),
				3 => Sky("Counter_SkyRain", 0f, C(0.4f, 0.45f, 0.5f), C(0.24f, 0.28f, 0.33f), Color.black),
				4 => Sky("Counter_SkyDawn", 0f, C(0.62f, 0.42f, 0.4f), C(0.13f, 0.19f, 0.38f), C(0.5f, 0.2f, 0.06f)),
				_ => Sky("Counter_SkyNight", 0.8f, C(0.05f, 0.06f, 0.12f), C(0.012f, 0.018f, 0.045f), Color.black),
			};
			RenderSettings.skybox = sky;
			RenderSettings.sun = sun;
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.ExponentialSquared;
			RenderSettings.fogColor = _part switch { 1 => C(0.6f, 0.7f, 0.78f), 2 => C(0.035f, 0.042f, 0.08f), 3 => C(0.38f, 0.43f, 0.47f), _ => C(0.42f, 0.33f, 0.36f) };
			RenderSettings.fogDensity = _part switch { 1 => 0.006f, 2 => 0.014f, 3 => 0.018f, _ => 0.009f };
			var (up, side, down) = _part switch
			{
				1 => (C(0.66f, 0.7f, 0.76f), C(0.6f, 0.58f, 0.54f), C(0.32f, 0.29f, 0.25f)),
				2 => (C(0.085f, 0.11f, 0.21f), C(0.075f, 0.085f, 0.17f), C(0.03f, 0.034f, 0.065f)),
				3 => (C(0.48f, 0.54f, 0.6f), C(0.42f, 0.46f, 0.5f), C(0.2f, 0.21f, 0.22f)),
				_ => (C(0.56f, 0.56f, 0.68f), C(0.56f, 0.45f, 0.45f), C(0.26f, 0.21f, 0.21f)),
			};

			var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
			var camera = cameraObject.AddComponent<Camera>();
			cameraObject.AddComponent<AudioListener>();
			camera.nearClipPlane = 0.05f;
			camera.farClipPlane = 260f;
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
			void Shot(string name, float from, float to, Vector3 at0, Vector3 look0, Vector3 at1, Vector3 look1, float fov0, float fov1, Transform focus, float sway)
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
				s.FindPropertyRelative("Outside").boolValue = true;
				s.FindPropertyRelative("Sway").floatValue = sway;
				s.FindPropertyRelative("Hidden").objectReferenceValue = null;
			}
			Transform Focus(string name, Vector3 at) => Mark("Focus_" + name, at, at + Vector3.forward);
			Vector3 P(float x, float y, float z) => new(x, y, z);
			// The same place in all four.
			Vector3 eye = P(0f, 1.33f, 4.05f), aim = P(0f, 1.13f, 1.9f), nearer = P(0f, 1.32f, 3.9f);
			var people = Focus("People", P(0f, 1.1f, 2f));
			if (_part < 4)
			{
				Vector3 stroke = StrokeAt(Parts[_part - 1].strokes - 1);
				Vector3 close = stroke + GlassOut * 0.62f + Vector3.left * 0.16f;
				Shot("Stroke", 0f, T.Wide, close, stroke + P(0.03f, 0.01f, 0f), close + Vector3.right * 0.05f, stroke + P(0.03f, 0f, 0f), 32f, 30f, Focus("Glass", stroke), 0.3f);
				Shot("Cab", T.Wide, T.Finish, eye, aim, nearer, aim, 33f, 32f, people, 0.32f);
			}
			else
			{
				// From the strokes on the glass to her, behind them.
				Vector3 glass = P(0f, 1.2f, 2.45f), table = BenchSeat + P(0f, 0.6f, 0.1f);
				var pull = Focus("Pull", glass);
				Move(pull, K(1.9f, glass, stop: true), K(3.5f, table, stop: true), K(T.Off - 0.5f, table, stop: true), K(T.Off + 0.8f, P(-0.5f, 1.1f, 2.1f), stop: true));
				Vector3 night = P(-0.1f, 1.33f, 4.05f), nightAim = P(-0.05f, 1.1f, 1.9f);
				Shot("Night", 0f, T.Dawn, night, nightAim, P(-0.12f, 1.32f, 3.9f), P(-0.07f, 1.1f, 1.9f), 33f, 32f, pull, 0.08f);
				Shot("Dawn", T.Dawn, T.Inside, night, nightAim, night, nightAim, 33f, 33f, Focus("Ray", P(-0.5f, 1.1f, 2.05f)), 0.06f);
				Shot("Inside", T.Inside, T.Back, P(-0.02f, 1.2f, 1.75f), BenchSeat + P(0.02f, 0.5f, 0.25f), P(0f, 1.17f, 1.6f), BenchSeat + P(0.02f, 0.5f, 0.25f), 30f, 27f, Focus("Jody", BenchSeat + P(0f, 0.5f, 0.3f)), 0.15f);
				Shot("Own stroke", T.Back, T.Arena, night, nightAim, P(-0.12f, 1.32f, 3.8f), P(-0.12f, 1.1f, 1.9f), 33f, 31f, Focus("RayAgain", P(-0.5f, 1.1f, 2.1f)), 0.08f);
				Shot("Arena", T.Arena, T.Finish, P(0.12f, 1.32f, 0.75f), P(0.4f, 1.44f, 4f), P(0.16f, 1.33f, 1.2f), P(0.54f, 1.5f, 4f), 34f, 20f, Focus("Sign", SignAt), 0.12f);
			}

			so.FindProperty("_camera").objectReferenceValue = camera;
			Fill(so.FindProperty("_actors"), Actors);
			Fill(so.FindProperty("_movers"), Movers);
			so.FindProperty("_volume").objectReferenceValue = volume;
			so.FindProperty("_pipeline").objectReferenceValue = Pipeline();
			so.FindProperty("_outside").objectReferenceValue = outside.gameObject;
			so.FindProperty("_moon").objectReferenceValue = sun;
			so.FindProperty("_outsideSky").colorValue = up;
			so.FindProperty("_outsideEquator").colorValue = side;
			so.FindProperty("_outsideGround").colorValue = down;
			if (_part == 4)
			{
				var earlier = so.FindProperty("_earlier");
				earlier.FindPropertyRelative("Until").floatValue = T.Dawn;
				earlier.FindPropertyRelative("Sun").objectReferenceValue = Sun("Moon", new Vector3(0.5f, -0.75f, -0.8f), C(0.5f, 0.62f, 1f), 0.4f);
				earlier.FindPropertyRelative("Skybox").objectReferenceValue = Sky("Counter_SkyNight", 0.8f, C(0.05f, 0.06f, 0.12f), C(0.012f, 0.018f, 0.045f), Color.black);
				earlier.FindPropertyRelative("SkyboxAfter").objectReferenceValue = sky;
				earlier.FindPropertyRelative("Sky").colorValue = C(0.06f, 0.075f, 0.15f);
				earlier.FindPropertyRelative("Equator").colorValue = C(0.05f, 0.058f, 0.11f);
				earlier.FindPropertyRelative("Ground").colorValue = C(0.025f, 0.028f, 0.05f);
				earlier.FindPropertyRelative("Fog").colorValue = C(0.035f, 0.042f, 0.08f);
				earlier.FindPropertyRelative("FogAfter").colorValue = RenderSettings.fogColor;
				var dips = so.FindProperty("_dips");
				dips.arraySize = 1;
				dips.GetArrayElementAtIndex(0).floatValue = T.Dawn;
			}
			string[] hours = { "9-Й ЧАС", "19-Й ЧАС", "29-Й ЧАС", "41-Й ЧАС" }, hoursEn = { "HOUR 9", "HOUR 19", "HOUR 29", "HOUR 41" };
			so.FindProperty("_title").stringValue = hours[_part - 1];
			so.FindProperty("_titleEn").stringValue = hoursEn[_part - 1];
			so.FindProperty("_titleTime").vector2Value = new Vector2(0.1f, 1.7f);
			so.FindProperty("_titleOverVeil").boolValue = true;
			so.FindProperty("_fadeFrom").colorValue = Color.black;
			so.FindProperty("_hold").floatValue = 1.5f;
			so.FindProperty("_fadeIn").floatValue = 0.7f;
			so.FindProperty("_fadeOut").floatValue = 1.2f;
			so.FindProperty("_nightSound").objectReferenceValue = Asset<AudioClip>("Assets/_Sounds/Cutscene/" + (_part == 4 ? "night_crickets.ogg" : _part == 3 ? "rv_rain.ogg" : "rv_drive.ogg"));
			so.FindProperty("_nightVolume").floatValue = _part == 4 ? 0.3f : 0.4f;
			so.ApplyModifiedPropertiesWithoutUndo();
			player.Lines = Lines.ToArray();
			player.Noises = Noises.OrderBy(n => n.Time).ToArray();
			EditorUtility.SetDirty(player);
			Debug.Assert(Mathf.Abs(player.Duration - T.Finish) < 0.01f, $"{Log} The shots last {player.Duration} s, the script {T.Finish} s.");
		}
	}
}
