using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.CallCutsceneBuilder;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Cutscene "Сорок восьмой час", right after the ice arena — Tools ▸ Crowds ▸ Cutscenes ▸ Build «Сорок восьмой час» →
	/// Assets/Scenes/Cutscene_Dose.unity. Jody sits on the plaid on the ice under the scoreboard that counts her hours, feels neither cold nor hunger and has
	/// no breath in the cold air; Ray gives her the first dose made of his plasma; a minute later she breathes, freezes and wants to eat.
	/// The lines make the timing (<see cref="Script"/>). Safe to re-run, hand-made changes in the scene are lost. Docs/CutsceneFeature.md.
	/// </summary>
	public static class DoseCutsceneBuilder
	{
		internal const string ScenePath = "Assets/Scenes/Cutscene_Dose.unity";
		private const string Log = "[Dose]", MeshPath = "Assets/_Prefabs/Props/Meshes/Cutscene_Dose.asset";
		private const string Arena = "Assets/_Prefabs/Levels/Level_03_Hockey.prefab";

		private static class T
		{
			internal static float Talk, Case, Take, Joke, Face, Count, Prick, Wait, Pulse, Droop, Quiet, Breath, Up, Cold, Stage, Light, Give, Blow, Hungry, Last, Reset, Finish;
		}

		private static CutsceneStage _s;
		private static Transform _ice, _stage; // two sets of their own, ahead is +Z: the boards at z = 0 and the ice at y = 0; the edge of the musicians' stage at Edge, SeatY
		private const string RayIs = CutsceneCharacters.RayPrefab, JodyIs = CutsceneCharacters.JodyPrefab;

		[MenuItem("Tools/Crowds/Cutscenes/Build «Сорок восьмой час»")]
		public static void Build()
		{
			_s = CutsceneStage.Begin(ScenePath, Log, MeshPath);
			if (_s == null)
				return;
			Script();
			var level = _s.Level(Arena, "Cheerleaders");
			Board(level);
			var cast = new GameObject("Characters").transform;
			cast.SetParent(_s.Outside, false);
			_ice = Child(cast, "On the ice");
			_stage = Child(cast, "On the stage");
			OnIce();
			OnStage();
			_ice.SetPositionAndRotation(new Vector3(-29.83f, FloorY + 0.02f, 3.1f), Quaternion.Euler(0f, 90f, 0f));
			// Between the monitor and the guitar, their feet over the passage.
			var deck = level.GetComponentsInChildren<Transform>(true).First(t => t.name == "MusicStage");
			_stage.SetPositionAndRotation(deck.TransformPoint(new Vector3(1.05f, 0.9f - SeatY, -2.55f + Edge)), deck.rotation * Quaternion.Euler(0f, 180f, 0f));
			Director();
			CutsceneListing.SetEarlier("Level_CulDeSac", ScenePath);
			Debug.Log($"{Log} Built: {ScenePath}, {T.Finish:0.0} s. Talk {T.Talk:0.0}, case {T.Case:0.0}, face {T.Face:0.0}, count {T.Count:0.0}, prick {T.Prick:0.0}, wait {T.Wait:0.0}, droop {T.Droop:0.0}, " +
			          $"quiet {T.Quiet:0.0}, breath {T.Breath:0.0}, cold {T.Cold:0.0}, stage {T.Stage:0.0}, give {T.Give:0.0}, blow {T.Blow:0.0}, hungry {T.Hungry:0.0}, last {T.Last:0.0}.");
			_s = null;
		}

		// ================================================================== script

		private static void Script()
		{
			const bool ray = false, jody = true;
			_s.Clock = 2.4f;
			_s.Say(jody, "Ты поставил меня на табло?", "You put me on the scoreboard?");
			_s.Say(ray, "Стекла тут нет. Чертить не на чем.", "No windshield in here. Nothing to draw on.");
			_s.Pause(0.4f);
			T.Talk = _s.Clock;
			_s.Pause(0.4f);
			_s.Say(ray, "Замёрзла?", "Are you cold?");
			_s.Pause(0.4f);
			_s.Say(jody, "Нет. Мне вообще никак. Даже лёд никакой.", "No. I’m nothing at all. Even the ice is nothing.");
			_s.Pause(0.8f);

			T.Case = _s.Clock;
			T.Take = T.Case + 0.9f;
			_s.Pause(1.2f);
			_s.Say(ray, "Плазма моя, рецепт Хейла. Ты два года училась. Куда колоть?", "My plasma, Hale’s recipe. You did two years of med school. Where does it go?");
			_s.Say(jody, "В бедро. И не смотри на иголку, тебя затошнит.", "The thigh. And don’t look at the needle, you’ll get sick.");
			T.Joke = _s.Clock;
			_s.Say(ray, "Я сегодня сотню зомби уложил.", "I put down a hundred zombies today.");
			_s.Say(jody, "Зомби не иголка.", "Zombies aren’t needles.");
			_s.Pause(0.7f);

			T.Face = _s.Clock;
			_s.Pause(0.5f);
			_s.Say(jody, "Рэй. Если не сработает, ты знаешь, что делать.", "Ray. If it doesn’t work, you know what to do.");
			_s.Pause(0.5f);
			_s.Say(ray, "Знаю. Уколю ещё раз.", "I do. I’ll stick you again.");
			_s.Pause(0.6f);

			T.Count = _s.Clock;
			_s.Pause(0.4f);
			_s.Say(ray, "На три. Раз. Два...", "On three. One. Two...");
			T.Prick = _s.Clock - 0.15f;
			_s.Pause(1.9f);
			_s.Say(jody, "Мог не считать. Я не чувствую.", "No need to count. I can’t feel it.");
			_s.Pause(0.5f);

			T.Wait = _s.Clock;
			_s.Pause(0.5f);
			_s.Say(ray, "Сколько ждать?", "How long do we wait?");
			T.Pulse = _s.Clock;
			_s.Say(jody, "Хейл пишет, минуту. Дальше у него клякса.", "Hale says a minute. After that there’s an ink blot.");
			_s.Pause(1.6f);
			T.Droop = _s.Clock;
			_s.Pause(1.8f);
			_s.Say(ray, "Джоди?", "Jody?");
			_s.Pause(1.7f);
			T.Quiet = _s.Clock;
			_s.Pause(2.2f);
			_s.Say(ray, "Джоди.", "Jody.");
			_s.Pause(2f);

			T.Breath = _s.Clock;
			T.Up = T.Breath + 0.8f;
			_s.Pause(3.1f);
			_s.Say(jody, "...Холодно.", "...Cold.");
			_s.Pause(0.4f);
			T.Cold = _s.Clock;
			_s.Say(ray, "Это хорошо?", "Is that good?");
			_s.Say(jody, "Это лёд, Рэй. Даже через плед. Сними меня отсюда.", "It’s ice, Ray. Even through the blanket. Get me off it.");
			_s.Pause(1f);

			T.Stage = _s.Clock;
			_s.Pause(1.2f);
			_s.Say(ray, "Сорок восемь. С меня торт.", "Forty-eight. I owe you a cake.");
			_s.Say(jody, "Это кекс.", "That’s a cupcake.");
			_s.Say(ray, "Из автомата. Зато свечка настоящая.", "From the machine. The candle’s real, though.");
			_s.Pause(0.3f);
			T.Give = _s.Clock;
			_s.Pause(2f);
			T.Blow = _s.Clock;
			_s.Pause(1.6f);
			T.Hungry = _s.Clock;
			_s.Say(jody, "Рэй. Я есть хочу.", "Ray. I’m hungry.");
			_s.Pause(0.8f);
			_s.Say(ray, "Ешь. Там ещё целый автомат.", "Eat. There’s a whole machine of them.");
			_s.Pause(1.2f);
			T.Last = _s.Clock;
			_s.Pause(1f);
			_s.Say(jody, "И обнули табло.", "And reset the clock.");
			T.Reset = _s.Clock + 0.5f;
			_s.Pause(4.4f);
			T.Finish = _s.Clock;

			_s.Sound("injection.wav", T.Prick, 0.7f);
			for (int i = 0; i < 3; i++) // his heart, not hers; then nothing at all
				_s.Sound("Assets/_Sounds/Level/heart.wav", T.Pulse + i * 4f, 0.32f - i * 0.05f);
			_s.Sound("gasp.wav", T.Breath, 0.85f);
			_s.Sound("wrapper.wav", T.Stage + 0.2f, 0.4f);
			_s.Sound("blow.wav", T.Blow, 0.7f);
			foreach (float tick in new[] { T.Prick + 0.1f, T.Breath - 0.9f })
				_s.Sound("lamp_relay.wav", tick, 0.3f);
			_s.Sound("power_clunk.wav", T.Reset - 0.05f, 0.4f);
		}

		// ================================================================== the scoreboard

		// Hours and minutes since the bite.
		private static void Board(Transform level)
		{
			var board = new GameObject("Board").AddComponent<CutsceneBoard>();
			board.transform.SetParent(_s.Outside, false);
			CutsceneBoard.Moment At(float time, string home, string away) => new() { Time = time, Home = home, Away = away };
			board.Set(level.GetComponentInChildren<ArenaScoreboard>(true), At(0f, "47", "58"), At(T.Face - 0.6f, "47", "59"), At(T.Prick + 0.1f, "48", "00"), At(T.Breath - 0.9f, "48", "01"),
				At(T.Stage, "48", "09"), At(T.Reset, "0", "00"));
			_s.Data.FindProperty("_board").objectReferenceValue = board;
		}

		// ================================================================== on the ice

		private static readonly Vector3 HisKnees = new(-0.47f, 0f, 0.48f);

		private static void OnIce()
		{
			var jody = _s.Cast(_ice, JodyIs, "Jody on the ice", 0.95f);
			CutsceneCharacters.TakeApronOff(jody.Actor.gameObject);
			NightShiftCutsceneBuilder.Matt(jody.Actor.gameObject, "Roof");
			var sits = new CutsceneActor.Cue { Clip = SitOnIce() };
			// Her back against the boards, her seat on the plaid.
			jody.Sample(Vector3.zero, 0f, sits);
			var skin = RoofCutsceneBuilder.Baked(jody.Actor.gameObject);
			Vector3 hips = jody.Bone("Hips").position;
			float back = skin.Where(p => p.y > hips.y + 0.12f).Min(p => p.z), low = skin.Where(p => (p - hips).magnitude < 0.25f).Min(p => p.y);
			var seat = new Vector3(-hips.x, -low + 0.004f, 0.012f - back);
			jody.Put(0f, seat, 0f, sits);
			jody.Sample(seat, 0f, sits);
			Debug.Log($"{Log} She sits: hips {jody.Bone("Hips").position}, head {jody.Bone("Head").position}, knees {jody.Bone("LeftLeg").position} {jody.Bone("RightLeg").position}, " +
			          $"feet {jody.Bone("LeftFoot").position} {jody.Bone("RightFoot").position}, lowest {RoofCutsceneBuilder.Baked(jody.Actor.gameObject).Min(p => p.y):0.000}.");

			hips = jody.Bone("Hips").position;
			// Her right hand lies on the edge of the plaid, palm up: it doesn't feel it. She props herself on the left one.
			var onIce = CutsceneStage.Spot(_ice, "HandOnIce", _ice, new Vector3(hips.x + 0.33f, 0.062f, hips.z + 0.16f), new Vector3(0.35f, -0.03f, 1f), new Vector3(-0.1f, -1f, 0f), JodyIs, true);
			CutsceneStage.Hand(jody, onIce, true, 0f, 0f, 0f, 0.8f, new Vector3(0.8f, 0.2f, -0.7f), atOnce: true);
			var lap = CutsceneStage.Spot(_ice, "PropOnIce", _ice, new Vector3(hips.x - 0.31f, 0.075f, 0.13f), new Vector3(-0.35f, -0.1f, 1f), new Vector3(0f, 1f, 0.1f), JodyIs, false);
			CutsceneStage.Hand(jody, lap, false, 0f, 0f, 0f, 0.7f, new Vector3(-0.8f, 0.1f, -0.7f), atOnce: true);

			var ray = _s.Cast(_ice, RayIs, "Ray on the ice");
			var kneels = new CutsceneActor.Cue { Clip = CutsceneCharacters.Jody("Jody_Kneel") };
			ray.Put(0f, HisKnees, 90f, kneels);
			ray.Sample(HisKnees, 90f, kneels);

			Plaid(RoofCutsceneBuilder.Baked(jody.Actor.gameObject).Concat(RoofCutsceneBuilder.Baked(ray.Actor.gameObject)).ToArray());

			// The open case stands on the ice in front of him, the syringe is in his hand. The shot itself is out of the frame: we see her face.
			var open = Case();
			var syringe = Syringe();
			Vector3 shown = Quaternion.LookRotation(new Vector3(0.35f, 0.75f, 0.5f)).eulerAngles, ready = HisKnees + new Vector3(0.27f, 0.82f, 0.04f);
			_s.Move(syringe, K(0f, ready, shown), K(T.Take, ready, shown, true), K(T.Take + 1.1f, ready + new Vector3(0f, 0.14f, -0.04f), shown, true), K(T.Take + 3.6f, ready + new Vector3(0f, 0.13f, -0.04f), shown, true),
				K(T.Take + 4.7f, ready, shown, true), K(T.Count - 0.02f, ready, shown), K(T.Count, new Vector3(-0.2f, 0.33f, 0.54f), shown)).Shown = new Vector2(-1f, T.Wait);
			var empty = Syringe(); // back in the case
			empty.SetLocalPositionAndRotation(open + new Vector3(0f, 0.1f, 0f), Quaternion.LookRotation(new Vector3(0.1f, 0f, 1f)));
			_s.Show(empty, T.Wait, T.Stage);
			// Held like a pencil: the wrist behind it and above.
			syringe.localPosition = Vector3.zero;
			syringe.localRotation = Quaternion.identity;
			var grip = CutsceneStage.Spot(syringe, "Grip", syringe, new Vector3(0.035f, 0.055f, -0.095f), new Vector3(-0.2f, -0.35f, 1f), new Vector3(0.35f, 1f, 0.3f), RayIs, true);
			CutsceneStage.Hand(ray, grip, true, 0f, 0f, T.Wait, 1.7f, new Vector3(0.2f, -0.7f, -0.8f), atOnce: true, lean: true, drop: true);
			// When she goes quiet his left hand is on her shoulder.
			var shoulder = CutsceneStage.Spot(jody.Bone("Spine2"), "RayHand", _ice, jody.Bone("LeftArm").position + new Vector3(-0.05f, 0.075f, 0.12f), new Vector3(0.5f, 0.05f, -0.85f), new Vector3(-0.3f, 1f, 0f), RayIs, false);
			CutsceneStage.Hand(ray, shoulder, false, T.Droop + 1.5f, 0.8f, T.Up + 0.9f, 0.6f, new Vector3(-0.4f, -0.7f, 0.6f), lean: true);

			// He talks to her, she to him; in between they look at the board, at the case, at the needle (he doesn't).
			ray.Actor.LookAt(jody.Bone("Head"), new[] { new Vector2(-1f, T.Case + 0.1f), new Vector2(T.Take + 2.6f, T.Take + 6.5f), new Vector2(T.Face - 2.6f, T.Count + 0.2f), new Vector2(T.Prick + 0.4f, T.Wait), new Vector2(T.Wait + 0.2f, T.Stage) }, 40f, -14f, 0.25f, 0.6f);
			jody.Actor.LookAt(ray.Bone("Head"), new[] { new Vector2(T.Talk - 0.4f, T.Case), new Vector2(T.Case + 5f, T.Count), new Vector2(T.Wait - 1.8f, T.Droop - 0.6f), new Vector2(T.Up + 1.6f, T.Stage) }, 52f, 6f, 0.12f, 0.8f);
			jody.Actor.Bow(new Vector3(T.Droop, T.Up, 15f));
			ray.Actor.Bow(new Vector3(T.Count + 0.1f, T.Prick + 1.6f, 16f), new Vector3(T.Droop + 1.3f, T.Up + 0.8f, 20f));
			jody.Actor.Startle(new Vector2(T.Breath, 9f));
			ray.Actor.Startle(new Vector2(T.Breath + 0.15f, 4f));

			_s.Done(jody, new Vector2(-1f, T.Stage));
			_s.Done(ray, new Vector2(-1f, T.Stage));
			// Not while he bends over her: the puffs are born where his mouth is when he kneels upright.
			ray.Sample(HisKnees, 90f, kneels);
			var his = Mouth(ray, new Vector3(0.85f, -0.35f, -0.25f));
			Breath("Ray's breath", _ice, his, new Vector2(0.3f, T.Count - 0.2f), 2.9f, 0.4f);
			Breath("Ray's breath", _ice, his, new Vector2(T.Wait + 0.3f, T.Droop + 0.6f), 2.9f, 0.4f);
			Breath("Ray's breath", _ice, his, new Vector2(T.Up + 1.8f, T.Stage), 2.7f, 0.4f);
			jody.Sample(seat, 0f, sits);
			Breath("Jody's breath", _ice, Mouth(jody, new Vector3(-0.6f, 0.1f, 0.75f)), new Vector2(T.Up + 0.45f, T.Stage), 1.8f, 1.15f);
		}

		// The plaid from the motorhome, thrown down in folds: they lie flat under whoever is on it.
		private static void Plaid(Vector3[] skin)
		{
			const int nx = 60, nz = 56;
			const float width = 1.12f, depth = 1.08f, thin = 0.008f;
			var random = new System.Random(5);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			var folds = Enumerable.Range(0, 15).Select(_ => (at: new Vector2(R(-0.55f, 0.5f), R(0f, 1.1f)), turn: R(0f, Mathf.PI), high: R(0.04f, 0.085f), half: R(0.02f, 0.036f), length: R(0.18f, 0.42f), bend: R(-1.2f, 1.2f))).ToArray();
			var near = skin.Where(p => p.y < 0.12f).ToArray();
			var v = new System.Collections.Generic.List<Vector3>();
			var uv = new System.Collections.Generic.List<Vector2>();
			var t = new System.Collections.Generic.List<int>();
			for (int i = 0; i <= nx; i++)
				for (int k = 0; k <= nz; k++)
				{
					float a = i / (float)nx - 0.5f, b = k / (float)nz;
					// The edges wander, a corner is pulled in.
					float x = -0.13f + a * (width + 0.07f * Mathf.Sin(b * 7f + 1f)) + 0.05f * (b - 0.4f) + 0.03f * Mathf.Sin(b * 13f) * a;
					float z = 0.03f + b * (depth + 0.09f * Mathf.Sin(a * 6f) + 0.03f * Mathf.Sin(a * 17f));
					float corner = Mathf.Max(0f, a + b - 1.2f);
					x -= corner * 0.45f;
					z -= corner * 0.6f;
					float h = 0f;
					foreach (var f in folds)
					{
						Vector2 off = new Vector2(x, z) - f.at, along = new(Mathf.Cos(f.turn), Mathf.Sin(f.turn));
						float s = Vector2.Dot(off, along), side = off.x * along.y - off.y * along.x - f.bend * s * s;
						h = Mathf.Max(h, f.high * Mathf.Exp(-side * side / (f.half * f.half)) * Mathf.Clamp01(1.4f - Mathf.Abs(s) / f.length * 1.4f));
					}
					h += corner * 0.2f + 0.004f * Mathf.PerlinNoise(x * 9f + 3f, z * 9f);
					foreach (var p in near)
						if ((new Vector2(p.x - x, p.z - z)).sqrMagnitude < 0.045f * 0.045f)
							h = Mathf.Min(h, Mathf.Max(0f, p.y - thin - 0.004f));
					v.Add(new Vector3(x, thin + h, z));
					uv.Add(new Vector2(a * width, b * depth));
				}
			for (int i = 0; i < nx; i++)
				for (int k = 0; k < nz; k++)
				{
					int a = i * (nz + 1) + k, b = a + nz + 1;
					t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
				}
			var mesh = new Mesh { name = "Plaid", vertices = v.ToArray(), uv = uv.ToArray(), triangles = t.ToArray() };
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			var go = new GameObject("Plaid", typeof(MeshFilter), typeof(MeshRenderer));
			go.transform.SetParent(_ice, false);
			go.GetComponent<MeshFilter>().sharedMesh = _s.Soft.Keep(mesh);
			go.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Cutscene/Counter_Blanket.mat");
			_s.Show(go.transform, -1f, T.Stage);
		}

		// Reclines on the ice with her knees up, from her crawling clip; the back is raised to the boards.
		private static AnimationClip SitOnIce()
		{
			var crawl = CutsceneCharacters.Jody("Jody_Crawl");
			using var pose = new SitPoser(CutsceneStage.Freeze(crawl, crawl.length * 0.25f), "Jody_SitOnIce", JodyIs);
			pose.Lean(() => pose.Of("Neck").position.z - pose.Of("Hips").position.z + 0.15f);
			float Climb(string a, string b)
			{
				Vector3 way = pose.Of(b).position - pose.Of(a).position;
				return Mathf.Atan2(way.y, way.z) * Mathf.Rad2Deg;
			}
			foreach (var (side, x, thigh, shin) in new[] { ("Left", -1f, 40f, -38f), ("Right", 1f, 12f, -11f) }) // degrees over the ice
			{
				pose.Fit(() => (Climb(side + "UpLeg", side + "Leg") - thigh) * 0.01f, side + " Upper Leg Front-Back");
				pose.Fit(() => pose.Of(side + "Leg").position.x - pose.Of("Hips").position.x - 0.07f * x, side + " Upper Leg In-Out");
				pose.Fit(() => pose.Of(side + "Foot").position.x - pose.Of("Hips").position.x - 0.08f * x, side + " Upper Leg Twist In-Out");
				pose.Fit(() => (Climb(side + "Leg", side + "Foot") - shin) * 0.01f, side + " Lower Leg Stretch");
			}
			pose.Head(-0.12f);
			return pose.Save();
		}

		// A flat army case, open: foam, two empty nests and an ampoule. Returns where the syringe lies.
		private static Vector3 Case()
		{
			var root = Child(_ice, "Case");
			root.SetLocalPositionAndRotation(new Vector3(-0.5f, 0f, 1.12f), Quaternion.Euler(0f, 78f, 0f)); // the lid to the boards: one looks into it
			_s.Show(root, -1f, T.Stage);
			Material shell = RoofCutsceneBuilder.Plain("Dose_Case", new Color(0.16f, 0.2f, 0.14f)), foam = RoofCutsceneBuilder.Plain("Dose_Foam", new Color(0.09f, 0.09f, 0.1f)),
				amber = Amber(), white = RoofCutsceneBuilder.Plain("Dose_White", new Color(0.75f, 0.77f, 0.78f));
			_s.Box("Bottom", root, shell, new Vector3(0f, 0.045f, 0f), new Vector3(0.28f, 0.09f, 0.4f), 0.012f);
			_s.Box("Foam", root, foam, new Vector3(0f, 0.082f, 0f), new Vector3(0.25f, 0.02f, 0.37f), 0.004f);
			_s.Box("Lid", root, shell, new Vector3(0.2f, 0.19f, 0f), new Vector3(0.05f, 0.28f, 0.4f), 0.012f, new Vector3(0f, 0f, -18f));
			_s.Box("Lid foam", root, foam, new Vector3(0.172f, 0.193f, 0f), new Vector3(0.012f, 0.25f, 0.37f), 0.004f, new Vector3(0f, 0f, -18f));
			_s.Box("Notes", root, white, new Vector3(0.16f, 0.2f, 0.06f), new Vector3(0.004f, 0.19f, 0.15f), 0.001f, new Vector3(0f, 0f, -18f));
			foreach (float z in new[] { -0.13f, -0.09f })
			{
				Primitive(PrimitiveType.Cylinder, "Ampoule", root, amber, new Vector3(-0.07f, 0.1f, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.018f, 0.07f, 0.018f));
				Primitive(PrimitiveType.Cylinder, "Cap", root, white, new Vector3(-0.112f, 0.1f, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.012f, 0.018f, 0.012f));
			}
			_s.Box("Plasma bag", root, amber, new Vector3(-0.05f, 0.1f, 0.11f), new Vector3(0.12f, 0.025f, 0.1f), 0.012f, new Vector3(0f, 12f, 0f));
			return root.localPosition + root.localRotation * new Vector3(0.03f, 0f, -0.07f);
		}

		private static Material Amber()
		{
			var m = RoofCutsceneBuilder.Plain("Dose_Plasma", new Color(0.86f, 0.52f, 0.1f));
			m.SetFloat("_Smoothness", 0.7f);
			m.EnableKeyword("_EMISSION");
			m.SetColor("_EmissionColor", new Color(0.3f, 0.15f, 0.02f)); // light goes through it
			return m;
		}

		// Along +Z, the origin in the middle of the barrel.
		private static Transform Syringe()
		{
			var root = Child(_ice, "Syringe");
			Material white = RoofCutsceneBuilder.Plain("Dose_White", new Color(0.75f, 0.77f, 0.78f)), steel = Own("Keys_Steel", "Universal Render Pipeline/Lit"), amber = Amber();
			void Tube(Transform on, string name, Material m, float from, float to, float width) => CutsceneStage.Rod(name, on, m, new Vector3(0f, 0f, from), new Vector3(0f, 0f, to), width);
			Tube(root, "Plasma", amber, -0.035f, 0.045f, 0.021f);
			Tube(root, "Neck", white, 0.045f, 0.062f, 0.01f);
			Tube(root, "Front", white, 0.043f, 0.049f, 0.024f);
			Tube(root, "Back", white, -0.052f, -0.034f, 0.024f);
			_s.Box("Wings", root, white, new Vector3(0f, 0f, -0.052f), new Vector3(0.05f, 0.016f, 0.004f), 0.0015f);
			Tube(root, "Needle", steel, 0.06f, 0.098f, 0.0018f);
			var plunger = Child(root, "Plunger");
			Tube(plunger, "Rod", white, -0.115f, -0.05f, 0.012f);
			Tube(plunger, "Thumb", white, -0.12f, -0.115f, 0.026f);
			return root;
		}

		// ================================================================== on the edge of the stage

		private const float SeatY = 0.46f, Edge = 0.39f; // the deck: its height over the zero of the set, its front edge

		private static void OnStage()
		{
			AnimationClip Sits(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/_Animations/Cutscene/{name}.anim"); // made by the roof
			var ray = _s.Cast(_stage, RayIs, "Ray on the stage");
			var jody = _s.Cast(_stage, JodyIs, "Jody on the stage", 0.95f);
			CutsceneCharacters.TakeApronOff(jody.Actor.gameObject);
			NightShiftCutsceneBuilder.Matt(jody.Actor.gameObject, "Roof");
			foreach (var (who, clip, x) in new[] { (ray, "Ray_SitEdge", -0.26f), (jody, "Jody_SitEdge", 0.24f) })
			{
				var cue = new CutsceneActor.Cue { Clip = Sits(clip) };
				who.Actor.Cues = new[] { cue };
				RoofCutsceneBuilder.Seat(who.Actor, new Vector3(x, SeatY, 0.27f));
				who.Put(T.Stage, who.Actor.transform.localPosition, 0f, cue);
				Debug.Log($"{Log} {who.Actor.name}: head {who.Bone("Head").position}, feet {who.Bone("LeftFoot").position}, lowest {RoofCutsceneBuilder.Baked(who.Actor.gameObject).Min(p => p.y):0.000}.");
			}
			Vector3 Thigh(CutsceneStage.Person who, string side, float share) => Vector3.Lerp(who.Bone(side + "UpLeg").position, who.Bone(side + "Leg").position, share);

			// The cupcake: from his hand to hers.
			var cake = Cupcake(out var flame);
			Vector3 his = new(-0.08f, 0.84f, 0.62f), hers = new(0.2f, 0.88f, 0.58f), eaten = new(0.24f, 0.74f, 0.56f);
			_s.Move(cake, K(T.Stage, his + new Vector3(-0.1f, -0.08f, -0.05f)), K(T.Stage + 1.1f, his, stop: true), K(T.Give, his, stop: true), K(T.Give + 1.1f, hers, stop: true), K(T.Blow + 1f, hers, stop: true),
				K(T.Blow + 2.2f, eaten, stop: true)).Shown = new Vector2(T.Stage, 1000f);
			_s.Show(flame, T.Stage, T.Blow + 0.25f);
			var from = CutsceneStage.Spot(cake, "RayGrip", cake, new Vector3(-0.09f, -0.035f, -0.1f), new Vector3(0.75f, 0.1f, 0.65f), new Vector3(-0.25f, -1f, 0.1f), RayIs, true);
			CutsceneStage.Hand(ray, from, true, T.Stage, 0.7f, T.Give + 1.25f, 1.1f, new Vector3(0.1f, -1f, -0.3f), atOnce: true, lean: true);
			foreach (bool right in new[] { false, true })
			{
				float x = right ? 1f : -1f;
				var spot = CutsceneStage.Spot(cake, "JodyGrip", cake, new Vector3(0.075f * x, -0.05f, -0.1f), new Vector3(-0.45f * x, 0.2f, 0.85f), new Vector3(0.8f * x, -0.65f, 0f), JodyIs, right);
				CutsceneStage.Hand(jody, spot, right, T.Give + 0.3f, 0.75f, 0f, 1.2f, new Vector3(0.7f * x, -1f, -0.2f), lean: true);
				string side = right ? "Right" : "Left";
				var knee = CutsceneStage.Spot(jody.Bone(side + "UpLeg"), "HandOnThigh", _stage, Thigh(jody, side, 0.45f) + new Vector3(0.01f * x, 0.085f, 0f), new Vector3(-0.45f * x, -0.12f, 1f), new Vector3(0.15f * x, 1f, 0.1f), JodyIs, right);
				CutsceneStage.Hand(jody, knee, right, T.Stage, 0.5f, T.Give + 0.3f, 0.9f, new Vector3(0.7f * x, -0.6f, -0.6f), atOnce: true);
			}
			foreach (bool right in new[] { false, true })
			{
				string side = right ? "Right" : "Left";
				float x = right ? 1f : -1f;
				var knee = CutsceneStage.Spot(ray.Bone(side + "UpLeg"), "HandOnKnee", _stage, Thigh(ray, side, 0.8f) + new Vector3(-0.02f * x, 0.1f, 0f), new Vector3(-0.35f * x, -0.55f, 1f), new Vector3(0f, 1f, 0.5f), RayIs, right);
				CutsceneStage.Hand(ray, knee, right, right ? T.Give + 1.2f : T.Stage, right ? 0.8f : 0f, 0f, 1.5f, new Vector3(x, -0.6f, -0.2f), atOnce: !right);
			}

			ray.Actor.LookAt(jody.Bone("Head"), new[] { new Vector2(T.Stage + 0.6f, T.Stage + 3.4f), new Vector2(T.Give - 0.6f, T.Last + 1.5f) }, 50f, 2f, 0.15f, 0.6f);
			jody.Actor.LookAt(ray.Bone("Head"), new[] { new Vector2(T.Stage + 2.6f, T.Give - 0.8f), new Vector2(T.Hungry - 0.3f, T.Last - 1.2f) }, 55f, 4f, 0.2f, 0.6f);
			jody.Actor.Bow(new Vector3(T.Blow - 0.6f, T.Blow + 0.4f, 13f));
			jody.Actor.LeanOn(new CutsceneActor.Rest { Head = RoofCutsceneBuilder.Shoulder(ray.Actor.gameObject), From = T.Last + 0.6f, In = 1.6f, To = T.Finish + 5f, Out = 1f });
			_s.Done(ray, new Vector2(T.Stage, 1000f));
			_s.Done(jody, new Vector2(T.Stage, 1000f));
			foreach (var who in new[] { ray, jody })
				who.Sample(who.Keys[0].Position, 0f, who.Cues[0]);
			Breath("Ray's breath", _stage, Mouth(ray, new Vector3(0.75f, 0f, 0.65f)), new Vector2(T.Stage + 1f, T.Finish), 3.1f, 0.35f);
			Breath("Jody's breath", _stage, Mouth(jody, new Vector3(-0.3f, 0f, 1f)), new Vector2(T.Stage - 0.4f, T.Blow - 0.8f), 2.7f, 0.4f);
			Breath("Jody's breath", _stage, Mouth(jody, new Vector3(-0.8f, 0.1f, 0.6f)), new Vector2(T.Hungry + 0.2f, T.Last + 0.6f), 2.7f, 0.4f);
		}

		// The origin is the middle of the cup; the candle is a match.
		private static Transform Cupcake(out Transform flame)
		{
			var root = Child(_stage, "Cupcake");
			Material paper = RoofCutsceneBuilder.Plain("Dose_Cup", new Color(0.75f, 0.16f, 0.2f)), cream = RoofCutsceneBuilder.Plain("Dose_Cream", new Color(0.85f, 0.75f, 0.62f)),
				wood = RoofCutsceneBuilder.Plain("Dose_Match", new Color(0.72f, 0.55f, 0.35f));
			CutsceneStage.Rod("Cup", root, paper, new Vector3(0f, -0.028f, 0f), new Vector3(0f, 0.012f, 0f), 0.066f);
			foreach (var (y, w, h) in new[] { (0.016f, 0.082f, 0.045f), (0.036f, 0.06f, 0.036f), (0.052f, 0.034f, 0.026f) })
				Primitive(PrimitiveType.Sphere, "Cream", root, cream, new Vector3(0f, y, 0f), Quaternion.identity, new Vector3(w, h, w));
			CutsceneStage.Rod("Match", root, wood, new Vector3(0f, 0.045f, 0f), new Vector3(0.004f, 0.105f, 0f), 0.0035f);
			flame = Child(root, "Flame");
			flame.localPosition = new Vector3(0.004f, 0.118f, 0f);
			var fire = CutsceneStage.Glow("Dose_Flame", new Color(4.2f, 2.3f, 0.7f));
			Primitive(PrimitiveType.Sphere, "Fire", flame, fire, Vector3.zero, Quaternion.identity, new Vector3(0.011f, 0.03f, 0.011f)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
			Lamp("Glow", flame, LightType.Point, new Vector3(0f, 0.03f, 0.05f), new Color(1f, 0.6f, 0.28f), 0.16f, 1.8f);
			return root;
		}

		// ================================================================== breath

		// In the axes of the set, measured on the posed body; the head looks at somebody by then, so the way is given.
		private static (Vector3 at, Vector3 way) Mouth(CutsceneStage.Person who, Vector3 way) => (who.Bone("Head").position + way.normalized * 0.19f + Vector3.up * 0.03f, way.normalized);

		private static void Breath(string name, Transform set, (Vector3 at, Vector3 way) mouth, Vector2 when, float every, float strength)
		{
			var spot = Child(set, name + ": mouth");
			var turn = Quaternion.LookRotation(-mouth.way + Vector3.up * 0.25f).eulerAngles; // puffs fly to the back of the frame, like from a car
			var mover = _s.Move(spot, K(0f, mouth.at, turn));
			var puffs = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
			puffs.transform.SetParent(set, false);
			var renderer = puffs.GetComponent<MeshRenderer>();
			renderer.sharedMaterial = Own("Park_Exhaust", "Universal Render Pipeline/Particles/Unlit");
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			var breath = puffs.AddComponent<CutsceneExhaust>();
			breath.Set(mover, Vector3.zero, when);
			var so = new SerializedObject(breath);
			so.FindProperty("_rate").floatValue = 16f;
			so.FindProperty("_life").floatValue = 1.35f;
			so.FindProperty("_size").vector2Value = new Vector2(0.035f, 0.3f);
			so.FindProperty("_throw").vector3Value = new Vector3(0.08f, 0f, -0.28f);
			so.FindProperty("_beat").vector2Value = new Vector2(every, 0.7f);
			so.FindProperty("_near").colorValue = new Color(0.85f, 0.9f, 1f, 0.3f * strength);
			so.FindProperty("_far").colorValue = new Color(0.8f, 0.87f, 1f, 0.24f * strength);
			so.ApplyModifiedPropertiesWithoutUndo();
			var all = _s.Data.FindProperty("_breaths");
			all.arraySize++;
			all.GetArrayElementAtIndex(all.arraySize - 1).objectReferenceValue = breath;
		}

		// ================================================================== camera, light

		private static void Director()
		{
			// The lamps of the arena, as in the level: one light with a map of the pools.
			var sun = CutsceneStage.Sun("Arena lamps", Quaternion.Euler(66f, -100f, 0f), new Color(0.9f, 0.96f, 1f), 1.5f);
			var sky = CutsceneStage.Sky("Dose_Dark", new Color(0.02f, 0.025f, 0.035f), new Color(0.01f, 0.012f, 0.02f));
			_s.Ambient(new Color(0.17f, 0.21f, 0.29f), new Color(0.2f, 0.23f, 0.29f), new Color(0.15f, 0.18f, 0.22f), new Color(0.03f, 0.04f, 0.055f), 0.006f);
			Vector3 I(float x, float y, float z) => _ice.TransformPoint(new Vector3(x, y, z));
			Lamp("OnFaces", _s.Outside, LightType.Point, I(0.9f, 1.7f, 2.3f), new Color(0.82f, 0.92f, 1f), 2.6f, 4.5f, true);
			Lamp("Amber board", _s.Outside, LightType.Point, new Vector3(-36.5f, 4.6f, 0f), new Color(1f, 0.6f, 0.15f), 5f, 9f);

			Vector3 her = I(0.02f, 0.55f, 0.24f), him = I(-0.72f, 1.05f, 0.62f), pair = I(-0.35f, 0.7f, 0.45f), board = new(-39f, 5.2f, 0f);
			_s.Shot("Arena", T.Talk, I(3.6f, 2.1f, 13.5f), I(1.2f, 2.0f, 0f), I(3.2f, 1.8f, 10.5f), I(1.2f, 2.0f, 0f), 40f, 38f, I(0f, 1f, 0f), 0.15f);
			_s.Shot("Talk", T.Case, I(1.5f, 0.95f, 3.1f), I(-0.3f, 0.66f, 0.4f), I(1.3f, 0.92f, 2.85f), I(-0.28f, 0.66f, 0.4f), 34f, 32f, pair);
			_s.Shot("Case", T.Joke, I(0.75f, 1.0f, 2.75f), I(-0.42f, 0.66f, 0.6f), I(0.6f, 0.98f, 2.55f), I(-0.42f, 0.7f, 0.6f), 37f, 34f, him);
			_s.Shot("Joke", T.Face, I(0.85f, 0.88f, 1.35f), I(-0.42f, 1.05f, 0.46f), I(0.8f, 0.87f, 1.25f), I(-0.42f, 1.05f, 0.46f), 34f, 32f, him, 0.15f);
			_s.Shot("Face", T.Count, I(-0.28f, 0.98f, 1.95f), her + Vector3.down * 0.02f, I(-0.24f, 0.95f, 1.75f), her, 27f, 25f, her, 0.15f);
			// The shot itself is under the frame: she doesn't feel it.
			_s.Shot("Count", T.Wait, I(0.5f, 0.74f, 1.55f), her + new Vector3(0.02f, 0.05f, 0f), I(0.42f, 0.73f, 1.4f), her + new Vector3(0.02f, 0.05f, 0f), 23f, 22f, her, 0.15f);
			_s.Shot("Wait", T.Quiet, I(1.7f, 0.8f, 2.6f), I(-0.25f, 0.7f, 0.4f), I(1.2f, 0.78f, 2.2f), I(-0.18f, 0.7f, 0.38f), 34f, 30f, pair, 0.15f);
			// The clock over them; nobody moves.
			_s.Shot("Quiet", T.Breath, I(-1.2f, 0.5f, 3.7f), I(-0.1f, 1.32f, 0f), I(-1.17f, 0.5f, 3.55f), I(-0.1f, 1.3f, 0f), 44f, 43f, I(0f, 0.8f, 0.3f), 0.08f);
			_s.Shot("Breath", T.Cold, I(0.55f, 0.72f, 1.75f), her, I(0.42f, 0.74f, 1.5f), her + Vector3.up * 0.03f, 29f, 26f, her, 0.2f);
			_s.Shot("Cold", T.Stage, I(1.5f, 0.9f, 2.7f), I(-0.32f, 0.72f, 0.42f), I(1.35f, 0.9f, 2.5f), I(-0.32f, 0.72f, 0.42f), 35f, 33f, pair);

			// On the stage, the instruments behind them.
			Vector3 B(float x, float y, float z) => _stage.TransformPoint(new Vector3(x, y, z));
			Lamp("Stage light", _s.Outside, LightType.Point, B(0.9f, 2f, 2.3f), new Color(0.82f, 0.92f, 1f), 2.6f, 4.5f, true);
			Vector3 heads = B(0f, 1.0f, 0.4f);
			_s.Shot("Stage", T.Give, B(1.1f, 1.05f, 3.3f), B(0f, 0.86f, 0.3f), B(0.9f, 1.05f, 3f), B(0f, 0.88f, 0.3f), 42f, 39f, heads);
			_s.Shot("Give", T.Last, B(-0.35f, 1.08f, 2.1f), B(0.08f, 0.96f, 0.45f), B(-0.25f, 1.06f, 1.85f), B(0.1f, 0.97f, 0.45f), 34f, 31f, B(0.15f, 0.98f, 0.5f));
			// Along the edge of the stage: the board that goes to zero is behind them.
			_s.Shot("Last", T.Finish, B(3f, 1.05f, 1.35f), B(0f, 1.35f, 0.85f), B(3.6f, 1.15f, 1.6f), B(0f, 1.5f, 1.05f), 42f, 42f, heads, 0.12f);

			_s.Dip(T.Stage);
			_s.Data.FindProperty("_titleTime").vector2Value = new Vector2(-2f, -1f); // the scoreboard says it
			_s.Finish(sun, sky, 160f, T.Finish, "room_hum.ogg", 0.5f);
		}
	}
}
