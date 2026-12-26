using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Cutscene "Ключи Боба", right after the trailer park — Tools ▸ Crowds ▸ Cutscenes ▸ Build «Ключи Боба» → Assets/Scenes/Cutscene_Keys.unity.
	/// Morning on the parking lot of the level: Ray takes the keys of the motorhome off Bob's belt;
	/// by the motorhome they count the hours, choose the road and drive off.
	/// The lines make the timing (<see cref="Script"/>). Safe to re-run, hand-made changes in the scene are lost. Docs/CutsceneFeature.md.
	/// </summary>
	public static class KeysCutsceneBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Cutscene_Keys.unity";
		private const string Log = "[Keys]", MeshPath = "Assets/_Prefabs/Props/Meshes/Cutscene_Keys.asset";
		private const string Park = "Assets/_Prefabs/Levels/Level_01b_TrailerPark.prefab";

		private static class T
		{
			internal const float Stop = 3.7f; // Jody comes up
			internal static float Faces, Big, Beef, Belt, Lift, Tag, Van, Her, Him, HerAgain, HimAgain, Both, Tank, Start, Drive, Gate, Leaves, Finish;
		}

		private static CutsceneStage _s;
		private static Vector3 _hips; // of Bob, on the ground
		private static Vector3 _tag, _tagAhead; // in front of his eyes; its back
		private static float _side;   // z of his southern side at the hips
		private static Vector3[] _skin;

		private const float Sink = 0.34f; // his belly is soft: the clip lets him lie on it as on a ball

		private static Vector3 P(float x, float y, float z) => new(x, FloorY + y, z);

		[MenuItem("Tools/Crowds/Cutscenes/Build «Ключи Боба»")]
		public static void Build()
		{
			_s = CutsceneStage.Begin(ScenePath, Log, MeshPath);
			if (_s == null)
				return;
			Script();
			var level = _s.Level(Park);
			foreach (var gate in level.GetComponentsInChildren<LevelGate>(true))
				gate.GetComponentsInChildren<Transform>(true).First(t => t.name == "Panel").localRotation = Quaternion.Euler(0f, 0f, 82f); // the barrier is up
			Bob();
			var van = Van(level, out var drive);
			People(van);
			Director(van, drive);
			CutsceneListing.SetEarlier("Level_Convoy", ScenePath);
			Debug.Log($"{Log} Built: {ScenePath}, {T.Finish:0.0} s. Big {T.Big:0.0}, beef {T.Beef:0.0}, belt {T.Belt:0.0}, tag {T.Tag:0.0}, van {T.Van:0.0}, her {T.Her:0.0}, " +
			          $"him {T.Him:0.0}, both {T.Both:0.0}, start {T.Start:0.0}, drive {T.Drive:0.0}, gate {T.Gate:0.0}, leaves {T.Leaves:0.0}.");
			_s = null;
		}

		// ================================================================== script

		private static void Script()
		{
			const bool ray = false, jody = true;
			_s.Clock = T.Stop + 0.3f;
			_s.Say(jody, "Он точно всё?", "Is he really done?");
			_s.Pause(0.2f);
			T.Faces = _s.Clock;
			_s.Say(ray, "Я стою на его парковке, а он молчит. Значит, всё.", "I’m standing in his parking lot and he’s not yelling. He’s done.");
			_s.Pause(0.3f);
			T.Big = _s.Clock;
			_s.Pause(0.4f);
			_s.Say(jody, "Вчера он был вдвое меньше.", "He was half this size yesterday.");
			_s.Say(ray, "Раздуло. Как тех толстяков в парке.", "He swelled up. Like those big guys in the park.");
			T.Beef = _s.Clock;
			_s.Say(jody, "Это местная говядина. Она всегда была с душком.", "It’s the local beef. It always smelled a little off.");
			_s.Say(ray, "И с добавками. Никто не знал, с какими.", "And full of additives. Nobody ever knew what kind.");
			_s.Say(jody, "Теперь знаем. Для роста.", "Now we know. Growth.");
			_s.Pause(0.7f);

			T.Belt = _s.Clock;
			T.Lift = T.Belt + 1.1f;
			_s.Pause(1.7f);
			_s.Say(ray, "Ключи от дома на колёсах. С биркой.", "Keys to the motorhome. With a tag.");
			_s.Say(jody, "И что на ней?", "What does it say?");
			T.Tag = _s.Clock;
			_s.Pause(0.9f);
			_s.Say(ray, "«Рэю не давать».", "“Not for Ray.”");
			_s.Say(jody, "Он тебя знал.", "He knew you well.");
			_s.Pause(0.5f);

			T.Van = _s.Clock;
			_s.Pause(0.9f);
			_s.Say(jody, "Восемь часов прошло. Осталось сорок.", "Eight hours gone. Forty left.");
			_s.Say(ray, "Что нам нужно по записям Хейла?", "What do Hale’s notes say we need?");
			T.Her = _s.Clock;
			_s.Say(jody, "Твоя кровь, центрифуга и холод. Кровь уже есть.", "Your blood, a centrifuge and something cold. We’ve got the blood.");
			T.Him = _s.Clock;
			_s.Say(ray, "Остальное у инженеров Нацгвардии. Другой конец города.", "The Guard engineers have the rest. Other end of town.");
			T.HerAgain = _s.Clock;
			_s.Say(jody, "Через город, с укусом? Меня пристрелят. И будут правы.", "Through town, with a bite? They’ll shoot me. And they’ll be right.");
			_s.Pause(0.4f);
			T.HimAgain = _s.Clock;
			_s.Say(ray, "Поэтому в объезд, по шоссе. И укус никому не показывай.", "So we go around, by the highway. And you show that bite to nobody.");
			_s.Pause(0.3f);
			T.Both = _s.Clock;
			_s.Pause(0.5f);
			_s.Say(jody, "А если не успеем?", "What if we don’t make it?");
			_s.Pause(0.7f);
			_s.Say(ray, "Успеем. У нас сорок часов и полный бак.", "We will. We’ve got forty hours and a full tank.");
			T.Tank = _s.Clock;
			_s.Say(jody, "Ты бак проверял?", "Did you check the tank?");
			_s.Pause(1f);
			_s.Say(ray, "Сейчас проверю.", "I’m about to.");
			_s.Pause(0.4f);

			T.Start = _s.Clock;
			_s.Pause(2.2f);
			_s.Say(ray, "Половина.", "Half.");
			_s.Say(jody, "Значит, успеем наполовину. Поехали.", "Then we’ll half make it. Drive.");
			T.Drive = _s.Clock - 0.3f;
			T.Gate = T.Drive + 4.3f;
			T.Leaves = T.Gate + 4.2f;
			T.Finish = T.Leaves + 7.2f;
			_s.Clock = T.Finish;

			_s.Sound("keys.wav", T.Lift - 0.35f, 0.6f);
			_s.Sound("keys.wav", T.Tag + 0.1f, 0.25f);
			_s.Sound("keys.wav", T.Start - 0.2f, 0.3f);
			_s.Sound("pickup_start.ogg", T.Start + 0.3f, 0.5f);
			_s.Sound("rv_drive.ogg", T.Drive - 0.4f, 0.4f);
			_s.Sound("camper_horn.wav", T.Leaves + 1f, 0.4f);
		}

		// ================================================================== Bob

		// Face down where he fell, his head to the west.
		private static void Bob()
		{
			var root = Child(_s.Outside, "Bob");
			var actor = DinerCutsceneBuilder.Zombie(root, AssetDatabase.LoadAssetAtPath<MobConfig>("Assets/_Data/Mobs/FatmanBoss.asset"), "Big Bob", out var clips);
			var body = actor.transform.parent == root ? actor.transform : actor.transform.parent;
			var die = clips["die"];
			_s.Actors.Add(actor);
			body.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, -90f, 0f));
			die.SampleAnimation(actor.gameObject, die.length - 0.02f);
			Vector3 hips = CutsceneCharacters.Bone(actor.gameObject, "Hips").position;
			float low = Skin(body).Min(p => p.At.y);
			body.position += new Vector3(-79.8f - hips.x, FloorY + 0.045f - low - Sink, 3.4f - hips.z);
			actor.Cues = new[] { new CutsceneActor.Cue { Clip = Lying(actor, body, die) } };
			_skin = Skin(body).Select(p => p.At).ToArray();
			_hips = CutsceneCharacters.Bone(actor.gameObject, "Hips").position;
			_side = _skin.Where(p => Mathf.Abs(p.x - _hips.x) < 0.3f).Min(p => p.z);
			Debug.Log($"{Log} Bob: hips {_hips}, side {_side:0.00}, x {_skin.Min(p => p.x):0.00}…{_skin.Max(p => p.x):0.00}, z {_skin.Min(p => p.z):0.00}…{_skin.Max(p => p.z):0.00}, top {_skin.Max(p => p.y):0.00}.");
		}

		// The posed skin, each point with the bone that moves it most.
		private static (Vector3 At, Transform Bone)[] Skin(Transform body)
		{
			var points = new List<(Vector3, Transform)>();
			foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
			{
				var baked = new Mesh();
				skin.BakeMesh(baked, true);
				var weights = skin.sharedMesh.boneWeights;
				var bones = skin.bones;
				points.AddRange(baked.vertices.Select((v, i) => (skin.transform.TransformPoint(v), bones[weights[i].boneIndex0])));
				Object.DestroyImmediate(baked);
			}
			return points.ToArray();
		}

		// The fall ends on the round belly, with the head and the limbs in the air. They are let down joint by joint until the skin lies on the asphalt.
		private static AnimationClip Lying(CutsceneActor actor, Transform body, AnimationClip die)
		{
			const float ground = FloorY + 0.04f;
			var clip = CutsceneStage.Freeze(die, die.length - 0.02f);
			clip.name = "Bob_Lies";
			Transform Bone(string name) => CutsceneCharacters.Bone(actor.gameObject, name);
			// Turns a bone in its upright plane until the skin round the next joint (or all that hangs on it) touches the ground.
			void Lay(string name, string next, bool all = false)
			{
				Transform bone = Bone(name), end = Bone(next);
				Vector3 along = end.position - bone.position, axis = Vector3.Cross(Vector3.up, along).normalized;
				var skin = Skin(body);
				var touching = Enumerable.Range(0, skin.Length).Where(i => all ? skin[i].Bone.IsChildOf(end) : skin[i].Bone.IsChildOf(bone) && (skin[i].At - end.position).magnitude < along.magnitude * 0.45f).ToArray();
				if (touching.Length == 0)
				{
					Debug.LogError($"{Log} Bob: no skin at {next}.");
					return;
				}
				var start = bone.rotation;
				float Height(float down)
				{
					bone.rotation = Quaternion.AngleAxis(down, axis) * start;
					var posed = Skin(body);
					return touching.Min(i => posed[i].At.y) - ground;
				}
				float was = Height(0f), up = -110f, low = 110f;
				for (int i = 0; i < 13; i++)
				{
					float middle = (up + low) * 0.5f;
					if (Height(middle) > 0f)
						up = middle;
					else
						low = middle;
				}
				float left = Height((up + low) * 0.5f);
				Debug.Log($"{Log} Bob: {name} {(up + low) * 0.5f:0} degrees down, {next} was {was:0.000} over the ground, now {left:0.000}.");
				string path = AnimationUtility.CalculateTransformPath(bone, actor.transform);
				var q = bone.localRotation;
				foreach (var (axisName, value) in new[] { ("x", q.x), ("y", q.y), ("z", q.z), ("w", q.w) })
					AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + axisName), AnimationCurve.Constant(0f, die.length, value));
			}
			Lay("Neck", "Head", true);
			foreach (string side in new[] { "Left", "Right" })
			{
				Lay(side + "Arm", side + "ForeArm");
				Lay(side + "ForeArm", side + "Hand");
				Lay(side + "Hand", side + "HandMiddle1", true);
				Lay(side + "UpLeg", side + "Leg");
				Lay(side + "Leg", side + "Foot");
				Lay(side + "Foot", side + "ToeBase");
			}
			const string file = "Assets/_Animations/Cutscene/Bob_Lies.anim";
			var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(file);
			if (existing == null)
			{
				AssetDatabase.CreateAsset(clip, file);
				return clip;
			}
			EditorUtility.CopySerialized(clip, existing);
			return existing;
		}

		// ================================================================== things

		private const float RingRadius = 0.022f;

		// The ring is put on the index finger of the posed hand, the keys and the tag hang from it.
		private static Transform Keys(Transform joint, Transform next)
		{
			var root = Child(joint, "Keys");
			root.localScale = new Vector3(1f / root.lossyScale.x, 1f / root.lossyScale.y, 1f / root.lossyScale.z);
			root.SetPositionAndRotation(Vector3.Lerp(joint.position, next.position, 0.55f) + Vector3.down * (RingRadius - 0.012f),
				Quaternion.LookRotation(Vector3.ProjectOnPlane(next.position - joint.position, Vector3.up)));
			Material steel = Own("Keys_Steel", "Universal Render Pipeline/Lit"), brass = Own("Keys_Brass", "Universal Render Pipeline/Lit");
			steel.SetColor("_BaseColor", new Color(0.6f, 0.62f, 0.65f));
			brass.SetColor("_BaseColor", new Color(0.75f, 0.58f, 0.25f));
			foreach (var m in new[] { steel, brass })
			{
				m.SetFloat("_Metallic", 0.6f);
				m.SetFloat("_Smoothness", 0.5f);
				EditorUtility.SetDirty(m);
			}
			const int n = 18;
			var hang = Child(root, "Hanging"); // the finger points across, what hangs is turned to his eyes
			hang.rotation = Quaternion.LookRotation(new Vector3(-0.08f, 0f, 1f));
			for (int i = 0; i < n; i++)
			{
				Vector3 Ring(int k) => new(Mathf.Cos(k * Mathf.PI * 2f / n) * RingRadius, Mathf.Sin(k * Mathf.PI * 2f / n) * RingRadius, 0f);
				CutsceneStage.Rod("Ring", root, steel, Ring(i), Ring(i + 1), 0.0028f);
			}
			int key = 0;
			foreach (float a in new[] { -32f, -14f, 20f })
			{
				var one = Child(hang, "Key");
				one.SetLocalPositionAndRotation(new Vector3(0f, -0.02f, 0.004f * (key + 1)), Quaternion.Euler(0f, 0f, a));
				var m = key++ == 1 ? brass : steel;
				_s.Box("Bow", one, m, new Vector3(0f, -0.012f, 0f), new Vector3(0.022f, 0.022f, 0.0025f), 0.001f);
				_s.Box("Blade", one, m, new Vector3(0f, -0.038f, 0f), new Vector3(0.008f, 0.034f, 0.002f), 0.0008f);
			}
			var tag = Child(hang, "Tag");
			tag.SetLocalPositionAndRotation(new Vector3(0.004f, -0.022f, -0.006f), Quaternion.Euler(0f, 0f, 3f));
			var paper = Own("Keys_Tag", "Universal Render Pipeline/Lit");
			paper.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Cutscene/key_tag.jpg"));
			paper.SetFloat("_Smoothness", 0.1f);
			EditorUtility.SetDirty(paper);
			CutsceneStage.Rod("String", tag, brass, Vector3.zero, new Vector3(0f, -0.022f, 0f), 0.0018f);
			_s.Box("Card", tag, RoofCutsceneBuilder.Plain("Keys_Card", new Color(0.62f, 0.55f, 0.4f)), new Vector3(0f, -0.047f, 0.0012f), new Vector3(0.082f, 0.052f, 0.0016f), 0.0006f);
			CutsceneStage.Plate("Print", tag, paper, new Vector3(0f, -0.047f, 0f), Quaternion.identity, 0.08f, 0.05f);
			(_tag, _tagAhead) = (tag.TransformPoint(new Vector3(0f, -0.02f, 0f)), hang.forward);
			return root;
		}

		// ================================================================== the motorhome

		private const float FrontAxle = 2.85f, RearAxle = -1.9f;

		// The one that stands at the far end of the park gets wheels that turn, and a way: out to the drive, through the barrier, over the lot.
		private static Transform Van(Transform level, out CutsceneMover drive)
		{
			var old = level.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Motorhome_Cream")).OrderBy(t => t.position.x).First();
			Vector3 at = old.position;
			float yaw = Mathf.DeltaAngle(0f, old.eulerAngles.y);
			old.gameObject.SetActive(false);
			var van = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Vehicles/Motorhome_Cream.prefab"), _s.Outside);
			van.name = "Bob's motorhome";
			van.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
			Debug.Log($"{Log} Motorhome at {at}, yaw {yaw:0}.");

			Vector2 ahead = new(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)), origin = new(at.x, at.z);
			Vector2 front = origin + ahead * FrontAxle, rear = origin + ahead * RearAxle;
			var way = new List<Vector2>
			{
				front, front + ahead * 2.4f, new(-56.7f, -3.6f), new(-59.1f, -1.2f), new(-63f, -0.5f), new(-70f, -1.2f), new(-84f, -1.9f), new(-96f, -1f), new(-106f, -0.1f),
				new(-114f, -1f), new(-126f, -4f), new(-150f, -3.6f),
			};
			var line = new List<Vector2>();
			for (int i = 0; i + 1 < way.Count; i++)
			{
				Vector2 a = way[Mathf.Max(0, i - 1)], b = way[i], c = way[i + 1], d = way[Mathf.Min(way.Count - 1, i + 2)];
				int n = Mathf.CeilToInt((c - b).magnitude / 0.05f);
				for (int k = 0; k < n; k++)
				{
					float t = k / (float)n;
					line.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t));
				}
			}
			// The rear axle is pulled after the front one, so nothing slides sideways.
			var keys = new List<CutsceneMover.Key> { K(0f, at, new Vector3(0f, yaw, 0f)), K(T.Drive, at, new Vector3(0f, yaw, 0f), true) };
			float speed = 0f, gone = 0f, along = 0f, time = 0f, turn = yaw;
			int next = 0;
			const float step = 0.02f, every = 0.16f;
			for (int i = 1; time < T.Finish - T.Drive + 0.5f; i++)
			{
				time = i * step;
				speed = Mathf.Min(gone > 11f ? 6f : 3.3f, speed + 1.5f * step);
				gone += speed * step;
				while (next + 1 < line.Count && along < gone)
					along += (line[next + 1] - line[next++]).magnitude;
				front = line[next];
				rear = front - (front - rear).normalized * (FrontAxle - RearAxle);
				var heading = (front - rear).normalized;
				turn += Mathf.DeltaAngle(turn, Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg);
				if (i % Mathf.RoundToInt(every / step) != 0)
					continue;
				var middle = front - heading * FrontAxle;
				keys.Add(K(T.Drive + time, new Vector3(middle.x, at.y, middle.y), new Vector3(0f, turn, 0f), go: true));
			}
			drive = _s.Move(van.transform, keys.ToArray());
			var wheels = Wheels(van.transform, out float radius, _s.Soft);
			drive.SetWheels(wheels, radius);
			Step(van.transform);

			var puffs = new GameObject("Exhaust smoke", typeof(MeshFilter), typeof(MeshRenderer));
			puffs.transform.SetParent(_s.Outside, false);
			puffs.GetComponent<MeshRenderer>().sharedMaterial = Own("Park_Exhaust", "Universal Render Pipeline/Particles/Unlit");
			puffs.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			var exhaust = puffs.AddComponent<CutsceneExhaust>();
			exhaust.Set(drive, new Vector3(-0.75f, 0.32f, -3.55f), new Vector2(T.Start + 0.9f, T.Finish));
			var so = new SerializedObject(exhaust);
			so.FindProperty("_near").colorValue = new Color(0.55f, 0.55f, 0.56f, 0.5f);
			so.FindProperty("_far").colorValue = new Color(0.72f, 0.73f, 0.74f, 0.25f);
			so.ApplyModifiedPropertiesWithoutUndo();
			_s.Data.FindProperty("_exhaust").objectReferenceValue = exhaust;
			return van.transform;
		}

		// The step under the door is a part of the model: it stays outside only until they get in.
		private static void Step(Transform van)
		{
			var body = van.GetComponentsInChildren<MeshFilter>().First(f => f.sharedMesh.name.EndsWith("_Body"));
			var mesh = body.sharedMesh;
			var v = mesh.vertices;
			var index = mesh.triangles;
			List<int> step = new(), rest = new();
			for (int i = 0; i < index.Length; i += 3)
				(Enumerable.Range(i, 3).Any(k => v[index[k]].x > 1.24f) && Enumerable.Range(i, 3).All(k => v[index[k]].x > 0.8f && v[index[k]].y < 0.5f && v[index[k]].z is > -1f and < 1.7f) ? step : rest).AddRange(index.Skip(i).Take(3));
			Debug.Log($"{Log} The step: {step.Count / 3} triangles.");
			if (step.Count == 0)
				return;
			var alone = Object.Instantiate(mesh);
			alone.name = "Motorhome_Step";
			alone.triangles = step.ToArray();
			alone.RecalculateBounds();
			mesh.triangles = rest.ToArray();
			EditorUtility.SetDirty(mesh);
			var go = new GameObject("Step", typeof(MeshFilter), typeof(MeshRenderer));
			go.transform.SetParent(body.transform, false);
			go.GetComponent<MeshFilter>().sharedMesh = _s.Soft.Keep(alone);
			go.GetComponent<MeshRenderer>().sharedMaterial = body.GetComponent<MeshRenderer>().sharedMaterial;
			_s.Show(go.transform, -1f, T.Start);
		}

		// Where somebody stands by the motorhome, in its axes.
		private static readonly Vector3 HerPlace = new(1.75f, 0f, 1.0f), HisPlace = new(1.85f, 0f, -0.5f);

		// ================================================================== cast

		private static void People(Transform van)
		{
			var cast = new GameObject("Characters").transform;
			const string rayIs = CutsceneCharacters.RayPrefab, jodyIs = CutsceneCharacters.JodyPrefab;
			var ray = _s.Cast(cast, rayIs, "Ray");
			CutsceneCharacters.SlingOnBack(ray.Actor.gameObject, AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/_Data/Weapons/ARConfig.asset"));
			var jody = _s.Cast(cast, jodyIs, "Jody", 0.95f); // 1.6 m, as in K2; still in her apron
			NightShiftCutsceneBuilder.Matt(jody.Actor.gameObject);

			var straight = CutsceneCharacters.RayStandEven();
			CutsceneActor.Cue Stands() => new() { Clip = straight, From = CutsceneCharacters.StandFrom, Span = CutsceneCharacters.StandSpan };
			CutsceneActor.Cue Plays(AnimationClip clip, float from = 0f, float span = 0f, float rate = 0f) => new() { Clip = clip, From = from, Span = span, Rate = rate };
			AnimationClip idle = CutsceneCharacters.Jody("Jody_Idle"), kneel = CutsceneCharacters.Jody("Jody_Kneel"), tablet = CutsceneCharacters.Jody("Jody_Tablet");
			float Yaw(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
			Vector3 Ground(Vector3 p) => new(p.x, FloorY + 0.04f, p.z);

			// The lot. He stands over Bob, she comes from the park.
			Vector3 hisStand = Ground(new Vector3(_hips.x + 0.35f, 0f, _side - 1.05f)), herStand = Ground(new Vector3(_hips.x + 1.75f, 0f, _side - 1.25f));
			ray.Put(0f, hisStand, Yaw(hisStand, _hips) - 8f, Stands());
			_s.Walk(jody, 0f, T.Stop, herStand, new Vector3(-1f, 0f, 0.14f), Yaw(herStand, _hips), CutsceneCharacters.Jody("Jody_Walk"), 1f, Plays(idle), "step_concrete", 10, 0.3f);
			ray.Actor.LookAt(jody.Bone("Head"), new[] { new Vector2(T.Stop + 0.2f, T.Belt - 1.6f) }, 60f, 0f, 0.25f, 0.6f);

			// On his knees at the belt.
			Vector3 knees = Ground(new Vector3(_hips.x - 0.05f, 0f, _side - 0.42f));
			ray.Put(T.Belt, knees, 0f, Plays(kneel));
			var belt = Child(_s.Outside, "HandWithKeys");
			Vector3 fingers = new(-1f, 0.05f, 0.4f);
			belt.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			var wrist = CutsceneStage.Spot(belt, "Wrist", belt, Vector3.zero, fingers, new Vector3(0.25f, 0.75f, 0.6f), rayIs, true);
			Vector3 low = new(_hips.x + 0.08f, FloorY + 0.62f, _side - 0.02f), high = knees + new Vector3(0.2f, 1f, 0.38f);
			_s.Move(belt, K(T.Belt, low, new Vector3(18f, 0f, 0f)), K(T.Lift, low, new Vector3(18f, 0f, 0f), true), K(T.Lift + 1f, high, stop: true), K(T.Tag, high, stop: true),
				K(T.Tag + 1.4f, high + new Vector3(0f, 0.008f, 0f), new Vector3(0f, 3f, 0f), true), K(T.Van, high, new Vector3(0f, -3f, 0f)));
			// The index finger is out, the others in the fist.
			using (var fist = new HandPoser(rayIs, true))
				ray.Actor.AddHold(wrist, ray.Bone("RightHand"), Vector3.zero, Quaternion.identity, T.Belt, 0f, T.Van, true, new Vector3(0.9f, -0.6f, -0.3f),
					fist.Curl(new Vector3(20f, 25f, 20f), new Vector3(6f, 16f, 12f), new Vector3(66f, 85f, 45f), new Vector3(72f, 88f, 48f)).For(ray.Actor), default, true, true);
			ray.Actor.Bow(new Vector3(T.Belt - 1f, T.Lift + 0.1f, 20f), new Vector3(T.Lift + 0.5f, T.Van - 0.8f, 8f));
			Vector3 herWatch = Ground(new Vector3(_hips.x - 1f, 0f, _side - 1.2f));
			jody.Put(T.Belt, herWatch, Yaw(herWatch, knees), Plays(CutsceneCharacters.Jody("Jody_IdleTough"), 0f, 1.2f, 0.5f));

			// By the motorhome: she has the notes, he has the keys.
			Vector3 her = van.TransformPoint(HerPlace), him = van.TransformPoint(HisPlace);
			float herYaw = Yaw(her, him) - 16f, hisYaw = Yaw(him, her) + 14f;
			jody.Put(T.Van, her, herYaw, Plays(tablet, tablet.length * 0.3f, tablet.length * 0.35f, 0.5f));
			jody.Cues.Add(new CutsceneActor.Cue { Clip = idle, Time = T.Both - 0.1f });
			ray.Put(T.Van, him, hisYaw, Stands());
			ray.SetTalk(T.HimAgain, T.Both, CutsceneCharacters.Ray("Ray_Talk"));
			Papers(jody, her, herYaw, tablet, T.Van, T.Both);
			jody.Actor.LookAt(ray.Bone("Head"), new[] { new Vector2(T.Van + 1.4f, T.Van + 3f), new Vector2(T.Him - 1.6f, T.HerAgain - 0.4f), new Vector2(T.HerAgain + 1f, T.Start) }, 50f, 3f, 0.15f, 0.55f);

			_s.Done(ray, new Vector2(-1f, T.Start));
			// The keys ride on the finger, so they are put on it as it is when he shows them.
			var cues = ray.Actor.Cues;
			ray.Actor.Cues = new[] { cues.Last(c => c.Time <= T.Tag) }; // outside of play mode only the first clip of a list is posed right
			ray.Actor.transform.SetPositionAndRotation(knees, Quaternion.identity);
			belt.SetPositionAndRotation(high, Quaternion.identity);
			ray.Actor.Evaluate(T.Tag + 1.4f);
			_s.Show(Keys(ray.Bone("RightHandIndex2"), ray.Bone("RightHandIndex3")), T.Lift, T.Van);
			ray.Actor.Cues = cues;
			ray.Actor.transform.SetLocalPositionAndRotation(ray.Keys[0].Position, Quaternion.Euler(ray.Keys[0].Euler));
			_s.Done(jody, new Vector2(-1f, T.Start));
			foreach (var who in new[] { ray, jody })
				PrefabUtility.RecordPrefabInstancePropertyModifications(who.Actor);
		}

		// His arms speak too, the legs stand.
		private static void SetTalk(this CutsceneStage.Person who, float from, float to, AnimationClip talk) =>
			who.Actor.SetLayer(PhoneMask(), new CutsceneActor.Cue { Clip = talk, Time = from, Fade = 0.4f, From = 0.15f },
				new CutsceneActor.Cue { Clip = who.Cues[0].Clip, Time = to, From = CutsceneCharacters.StandFrom, Span = CutsceneCharacters.StandSpan });

		// Hale's notes, a few sheets on a clip, in her left hand.
		private static void Papers(CutsceneStage.Person jody, Vector3 at, float yaw, AnimationClip clip, float from, float to)
		{
			jody.Sample(at, yaw, new CutsceneActor.Cue { Clip = clip, From = clip.length * 0.45f });
			var hand = jody.Bone("LeftHand");
			var papers = Child(hand, "Notes");
			papers.localScale = new Vector3(1f / papers.lossyScale.x, 1f / papers.lossyScale.y, 1f / papers.lossyScale.z);
			var body = jody.Actor.transform;
			Vector3 middle = Vector3.Lerp(hand.position, jody.Bone("RightHand").position, 0.35f) + body.forward * 0.1f + Vector3.up * 0.015f;
			papers.SetPositionAndRotation(middle, body.rotation * Quaternion.Euler(-28f, 0f, 0f));
			Material board = RoofCutsceneBuilder.Plain("Keys_Clipboard", new Color(0.3f, 0.2f, 0.12f)), paper = RoofCutsceneBuilder.Plain("Keys_Paper", new Color(0.78f, 0.77f, 0.72f)),
				ink = RoofCutsceneBuilder.Plain("Keys_Ink", new Color(0.12f, 0.14f, 0.24f));
			_s.Box("Board", papers, board, Vector3.zero, new Vector3(0.23f, 0.006f, 0.32f), 0.002f);
			_s.Box("Sheets", papers, paper, new Vector3(0f, 0.006f, -0.005f), new Vector3(0.205f, 0.006f, 0.285f), 0.001f, new Vector3(0f, 1.5f, 0f));
			_s.Box("Clip", papers, Own("Keys_Steel", "Universal Render Pipeline/Lit"), new Vector3(0f, 0.012f, 0.14f), new Vector3(0.09f, 0.012f, 0.03f), 0.003f);
			var random = new System.Random(8);
			for (int i = 0; i < 11; i++)
			{
				float w = 0.1f + 0.07f * (float)random.NextDouble();
				_s.Box("Line", papers, ink, new Vector3(-0.088f + w * 0.5f, 0.0095f, 0.105f - i * 0.021f), new Vector3(w, 0.0007f, 0.0035f), 0.0003f);
			}
			_s.Show(papers, from, to);
		}

		// ================================================================== camera, light

		private static void Director(Transform van, CutsceneMover drive)
		{
			var sun = CutsceneStage.Sun("Morning sun", Quaternion.LookRotation(new Vector3(-0.62f, -0.55f, 0.5f)), new Color(1f, 0.9f, 0.72f), 2.75f);
			var sky = CutsceneStage.Sky("Keys_Sky", new Color(0.86f, 0.95f, 1.05f), new Color(0.26f, 0.52f, 0.95f));
			_s.Ambient(new Color(0.78f, 0.86f, 0.98f), new Color(0.72f, 0.71f, 0.67f), new Color(0.4f, 0.37f, 0.3f), new Color(0.8f, 0.88f, 0.94f), 0.005f);

			Vector3 V(float x, float y, float z) => van.TransformPoint(new Vector3(x, y, z));
			float x = _hips.x, z = _side;
			_s.Shot("Lot", T.Faces, P(x + 3.6f, 1.75f, z - 6.4f), P(x + 0.4f, 0.8f, z - 0.2f), P(x + 2.7f, 1.6f, z - 5.4f), P(x + 0.4f, 0.85f, z - 0.2f), 40f, 38f, P(x + 0.4f, 1f, z - 0.8f));
			// Over Bob, at their faces.
			_s.Shot("Faces", T.Big, P(x + 1.5f, 1.5f, z + 3.9f), P(x + 1f, 1.22f, z - 1.1f), P(x + 1.4f, 1.48f, z + 3.6f), P(x + 1f, 1.22f, z - 1.1f), 36f, 34f, P(x + 1f, 1.3f, z - 1.1f));
			// All of him, from the head to the boots, and how small they are beside him.
			_s.Shot("Big", T.Beef, P(x - 3.9f, 1.05f, z + 1.6f), P(x + 0.5f, 0.75f, z - 0.2f), P(x - 3.6f, 1.1f, z + 1.1f), P(x + 0.5f, 0.78f, z - 0.25f), 42f, 40f, P(x + 0.6f, 0.9f, z - 0.4f), 0.15f);
			_s.Shot("Beef", T.Belt, P(x + 1.4f, 1.52f, z + 2.9f), P(x + 1.05f, 1.3f, z - 1.1f), P(x + 1.35f, 1.5f, z + 2.6f), P(x + 1.05f, 1.3f, z - 1.1f), 34f, 32f, P(x + 1f, 1.35f, z - 1.1f));
			_s.Shot("Belt", T.Tag, P(x + 2.5f, 1.15f, z - 2.5f), P(x, 0.72f, z), P(x + 2.2f, 1.1f, z - 2.3f), P(x, 0.8f, z), 38f, 35f, P(x, 0.9f, z - 0.3f));
			Vector3 back = -_tagAhead;
			_s.Shot("Tag", T.Van, _tag + back * 0.4f + new Vector3(0.02f, 0.03f, 0f), _tag + Vector3.up * 0.012f, _tag + back * 0.36f + new Vector3(0.015f, 0.025f, 0f), _tag + Vector3.up * 0.012f, 34f, 32f, _tag, 0.35f);
			Vector3 two = V(1.8f, 1.05f, 0.25f), herHead = V(HerPlace.x, 1.32f, HerPlace.z), hisHead = V(HisPlace.x, 1.45f, HisPlace.z);
			_s.Shot("Van", T.Her, V(5.5f, 1.5f, -0.6f), V(1.6f, 1.25f, 0.3f), V(5.1f, 1.48f, -0.4f), V(1.6f, 1.22f, 0.3f), 42f, 39f, two);
			Vector3 onHer = V(2.75f, 1.55f, -1.25f), onHim = V(2.85f, 1.5f, 1.35f);
			_s.Shot("Her", T.Him, onHer, herHead, V(2.7f, 1.54f, -1.15f), herHead, 26f, 25f, herHead);
			_s.Shot("Him", T.HerAgain, onHim, hisHead, V(2.8f, 1.5f, 1.28f), hisHead, 31f, 30f, hisHead);
			_s.Shot("Her again", T.HimAgain, V(2.7f, 1.54f, -1.15f), herHead, V(2.62f, 1.52f, -1.0f), herHead, 25f, 23f, herHead);
			_s.Shot("Him again", T.Both, V(2.8f, 1.5f, 1.28f), hisHead, V(2.75f, 1.5f, 1.2f), hisHead, 30f, 28f, hisHead);
			_s.Shot("Both", T.Start, V(4.6f, 1.35f, -1.1f), V(1.7f, 1.2f, 0.25f), V(4f, 1.38f, -0.8f), V(1.7f, 1.2f, 0.25f), 40f, 38f, two);

			_s.Shot("Start", T.Gate, V(5.2f, 1.35f, 8.6f), V(0.4f, 1.55f, 1.8f), V(4.9f, 1.3f, 8.4f), V(-1f, 1.5f, 5.2f), 44f, 44f, V(0f, 1.4f, 3f), 0.25f);
			_s.Shot("Gate", T.Leaves, P(-71.8f, 0.95f, -4.4f), P(-62f, 1.5f, -0.2f), P(-71.9f, 0.95f, -4.5f), P(-65f, 1.4f, -0.4f), 46f, 46f, P(-65f, 1.4f, -0.4f), 0.2f);
			// After them, through the gap in the wood.
			_s.Shot("Leaves", T.Finish, P(-86.5f, 1.8f, -6f), P(-95f, 1.3f, -1.2f), P(-88f, 1.85f, -5.6f), P(-104f, 1.4f, -1.6f), 44f, 38f, P(-100f, 1.2f, -1f), 0.2f);

			_s.Dip(T.Van);
			_s.Data.FindProperty("_title").stringValue = "8-Й ЧАС";
			_s.Data.FindProperty("_titleEn").stringValue = "HOUR 8";
			_s.Data.FindProperty("_titleTime").vector2Value = new Vector2(1f, 3.4f);
			_s.Finish(sun, sky, 320f, T.Finish, "morning_field.wav", 0.55f);
		}
	}
}
