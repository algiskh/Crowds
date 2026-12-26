using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;
using D = DifficultyLevel;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Пит-стоп" (Level_Liquidators) — Tools ▸ Crowds ▸ Levels ▸ Build Liquidators Level. A ring round a freight depot held by the liquidators:
	/// the motorhome bursts a tyre on their spikes (+X), Jody stays with it; the player goes through the left leg (−Z), takes a wheel off
	/// their van in the camp (−X), comes back through the right leg (+Z) and the gate, and holds the yard until the wheel is on.
	/// −X is up on the screen, the camera looks from +X+Z. The scenes: WheelStory / ECS.WheelStorySystem. See Docs/LiquidatorLevelFeature.md.
	/// </summary>
	public static partial class LiquidatorLevelBuilder
	{
		private const string Log = "[LiquidatorLevel]", Name = "Level_Liquidators";
		private const string LevelPath = LevelFolder + "/" + Name + ".prefab";
		private const string WheelId = "wheel";
		private const string Dialogues = "Assets/_Data/Dialogues/";

		// Yard: YardX…0. Legs: CampX…YardX on both sides of the depot. Camp: X0…CampX.
		private const float X0 = -84f, CampX = -60f, YardX = -24f, HalfZ = 32f, CoreZ = 12f, LegZ = 22f;
		private const float FenceH = 2.4f, GateHalf = 4f, GapW = 4f, ApronDepth = 5f, RoadHalf = 3.6f;
		private const float VanX = -9f, BoomAhead = 1.15f;
		private static readonly Vector2 WheelPlace = new(-71.5f, 17.5f);

		private static T Get<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new System.Exception(path);
		private static Material Surface(string name) => Get<Material>($"{MaterialFolder}/{name}.mat");
		private static GameObject Box(Transform root, string name, Material mat, Vector3 at, Vector3 size) =>
			Primitive(PrimitiveType.Cube, name, root, mat, at, Quaternion.identity, size);

		[MenuItem("Tools/Crowds/Levels/Build Liquidators Level")]
		public static void Build()
		{
			Init();
			TownLevelBuilder.PrepareFences();
			_spawnCounter = 0;
			var l = Begin(Name, Surface("Tunnel_Asphalt"), Rect.MinMaxRect(X0, -HalfZ, 0f, HalfZ));
			Ground(l);
			Fences(l);
			Depot(l);
			Cover(l);
			Sandbags(l);
			PitStop(l);
			Camp(l);
			Pines(l);
			Spawns(l);
			Squads(l);
			Night(l);
			Story(l);

			var config = Config($"{ConfigFolder}/{Name}.asset", Stages(l), new Vector2(9f, 60f), new[] { "AR" }, new[] { "speedup" });
			SetField(config, "_startGun", Get<GunConfig>("Assets/_Data/Weapons/ARConfig.asset"));
			SetField(config, "_pitStopMusic", Get<AudioClip>("Assets/_Sounds/Level/mus_pit_stop.mp3"));
			SetField(config, "_startGunAmmo", 150);
			SetField(config, "_allowBloodPools", false);
			SetField(config, "_allowBloodBlobs", false);
			EditorUtility.SetDirty(config);
			foreach (var p in new[] { V(-12f, -12f), V(-14f, 8f), V(-40f, -28f), V(-56f, -20f), V(-66f, 0f), V(-70f, 26f), V(-50f, 29f), V(-30f, 16f) })
				FallbackPoint(l, p);
			VenueKit.Finish(l, config, V(-5.5f, 26.4f), -110f, LevelPath);
			Definition(Get<GameObject>(LevelPath), Name, "Пит-стоп");
			AssetDatabase.SaveAssets();
			LevelRenderOptimizer.Optimize(LevelPath);
			FootstepSurfaceBaker.Bake(LevelPath);
			Icon();
			AssetDatabase.Refresh();
			CampaignSetup.Apply();
			Debug.Log($"{Log} Built {LevelPath}\n{LevelNavCheck.Check(LevelPath, false)}\n--- gates closed ---\n{LevelNavCheck.Check(LevelPath, true)}");
		}

		internal static void Icon() => CampaignShots.Shot("Liquidators", -72f, 14f, 13f, 27f, -118f);

		// ================================================================== stages

		private static List<DifficultyStage> Stages(Level l)
		{
			var ray = WinterLevelBuilder.Hero();
			var jody = Get<DialogueSpeaker>(Dialogues + "Speaker_Jody.asset");

			DifficultyStage Bark(DifficultyStage stage, string name, params (DialogueSpeaker, string)[] lines)
			{
				stage.Dialogue = WinterLevelBuilder.Dialogue($"{Dialogues}Liquidators_{name}.asset", lines);
				stage.DialogueAsBark = true;
				stage.DialogueDelay = 0.6f;
				return stage;
			}
			DifficultyStage Reach(D level, string id, Vector3 at, Vector3 size, string objective)
			{
				Zone(l.Mission, id, at, size);
				return Step(level, 0f, new[] { Condition<PlayerInZoneConditionWrapper>("Liquidators_" + id, "_zoneId", id) }, objective);
			}
			DifficultyStage Kill(D level, string objective) => Step(level, 1f, new[] { MobsCleared() }, objective);

			var wave = Quota(D.level7, 3f, 0.5f, MobsCleared(), "Прикройте Джоди: на стрельбу идут гости", ("Slow", 14), ("Fast", 9));
			wave.Dialogue = WinterLevelBuilder.Dialogue(Dialogues + "Liquidators_Repair.asset",
				(jody, "Это колесо? Настоящее, круглое? Рэй, я сейчас заплачу. Давай сюда."),
				(ray, "Сколько тебе надо?"),
				(jody, "Шесть гаек. Две я уже ненавижу."),
				(ray, "Стрельбу слышал весь город. Крути, а я тебя прикрою."),
				(jody, "Обожаю, когда ты командуешь. Нет."));
			wave.DialogueDelay = 0.3f;

			// The wheel in the hands: CarryLoad / CarrySystem.
			const string drop = "бросить и взять оружие", fire = "кнопка огня";
			var carry = Step(D.level6, 0f, new[] { Condition<KeyCollectedConditionWrapper>("Liquidators_WheelHome", "_keyId", "wheel_home") },
				$"Отнесите колесо Джоди ({drop}: {{Attack}})");
			carry.ObjectiveTouch = $"Отнесите колесо Джоди ({drop}: {fire})";
			var fight = Kill(D.level5, $"Несите колесо к шлагбауму, там отряд ({drop}: {{Attack}})");
			fight.ObjectiveTouch = $"Несите колесо к шлагбауму, там отряд ({drop}: {fire})";

			// The motorhome drives off for this long, then the win.
			var leave = Step(D.level10, 5.5f, null, "");
			Bark(leave, "Leave", (jody, "Рэй. Мы ведь тоже в их списке?"), (ray, "Были. Список я забрал."));

			return new List<DifficultyStage>
			{
				Reach(D.tutorial, "LeftLeg", V(-31f, -LegZ), new Vector3(12f, 3f, 18f), "Снимите колесо с фургона ликвидаторов. Обход слева"),
				Bark(Kill(D.level1, "Уберите патруль"), "Patrol",
					(ray, "Двое. Прикрывают друг друга, как в учебнике."), (ray, "Один перезаряжается, второй стреляет. Значит, начинаем со второго.")),
				Bark(Reach(D.level2, "Camp", V(-67f, -LegZ), new Vector3(10f, 3f, 18f), "Идите к лагерю ликвидаторов"), "Radio",
					(jody, "Рэй, у машины кто-то ходит. А, нет. Это я."), (ray, "Экономь рацию.")),
				Bark(Kill(D.level3, "Зачистите лагерь"), "Gunner",
					(ray, "Пулемётчик. Долго за одним укрытием не посидишь.")),
				Bark(Step(D.level4, 0f, new[] { Condition<KeyCollectedConditionWrapper>("Liquidators_Wheel", "_keyId", WheelId) }, "Поднимите колесо у фургона: его придётся нести в руках"), "Wheel",
					(ray, "Колёса один в один. Спасибо, коллеги."), (ray, "Катить нельзя, тут везде их шипы. Понесу на руках.")),
				Bark(fight, "Sniper",
					(jody, "За шлагбаумом зашевелились. У одного какая-то указка."), (ray, "Это прицел. Красная точка на мне, и я шагаю в сторону.")),
				Bark(carry, "Back",
					(ray, "Джоди, поднимаю шлагбаум. Не стреляй."), (jody, "Из чего?!")),
				wave,
				Bark(Kill(D.level8, "Остались две гайки. Отбейте последний отряд"), "Last",
					(ray, "Вернулись остальные. С двух сторон."), (jody, "Две гайки, Рэй! Займи их чем-нибудь!")),
				Bark(Reach(D.level9, "Door", V(VanX - 0.5f, 25f), new Vector3(9f, 3f, 5f), "Колесо на месте. Садитесь в дом на колёсах"), "Ready",
					(jody, "Готово! Карета подана, прошу без аплодисментов.")),
				leave,
				VenueKit.Finish(),
			};
		}

		private static void Loot(Level l)
		{
			void At(string name, float x, float z, D stage, float spread, params PossibleLoot[] loot) => StageLootPoint(l.Loot, name, V(x, z), stage, spread, loot);
			At("Start", -13f, -14f, D.tutorial, 1.1f, Ammo(Caliber.Cal556, 60), KeyLevelBuilder.Grenade(), KeyLevelBuilder.Grenade());
			At("Patrol", -51f, -24f, D.level2, 1.2f, Ammo(Caliber.Cal556, 60), KeyLevelBuilder.Health(40));
			At("Camp", -70f, -4f, D.level4, 1.5f, Ammo(Caliber.Cal556, 90), KeyLevelBuilder.Health(50), KeyLevelBuilder.Grenade());
			At("BeforeSniper", -64f, 27f, D.level5, 0.8f, Bonus("shield"));
			At("Gate", -30f, 18f, D.level6, 1.3f, Ammo(Caliber.Cal556, 150), KeyLevelBuilder.Health(50), KeyLevelBuilder.Grenade());
			At("Yard", -15.5f, 17f, D.level7, 1.2f, Ammo(Caliber.Cal556, 60), KeyLevelBuilder.Grenade());
			At("LastSquad", -5f, 14f, D.level8, 1.6f, Ammo(Caliber.Cal556, 120), KeyLevelBuilder.Health(50), KeyLevelBuilder.Grenade(), Bonus("shield"));
		}

		// ================================================================== squads

		private static void Squads(Level l)
		{
			var posts = Child(l.Root.transform, "Liquidators");
			string rifle = LiquidatorBuilder.ConfigPath, gunner = LiquidatorBuilder.GunnerLiquidatorConfigPath, sniper = LiquidatorBuilder.SniperConfigPath;
			void Post(string config, float x, float z, float yaw, D from, D until, bool alerted = false)
			{
				var c = Get<LiquidatorConfig>(config);
				var post = Child(posts, $"Post_{from}_{c.Role}");
				post.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
				var p = post.gameObject.AddComponent<LiquidatorPost>();
				SetField(p, "_config", c);
				SetField(p, "_stage", from);
				SetField(p, "_until", until);
				SetField(p, "_alerted", alerted);
			}
			// The patrol of the left leg.
			Post(rifle, -47f, -19.5f, 90f, D.tutorial, D.level1);
			Post(rifle, -49f, -25f, 90f, D.tutorial, D.level1);
			// The camp: they are there before the player comes in sight.
			Post(rifle, -77f, 2f, 170f, D.level2, D.level3);
			Post(rifle, -70f, 6f, 180f, D.level2, D.level3);
			Post(gunner, -75f, 10f, 175f, D.level2, D.level3);
			// Behind the camp's gate.
			Post(rifle, -39f, 17f, -90f, D.level5, D.level5, true);
			Post(rifle, -41f, 27.5f, -90f, D.level5, D.level5, true);
			Post(sniper, -33f, 28.4f, -90f, D.level5, D.level5, true);
			// The last squad runs in from both sides.
			Post(rifle, -50f, -20f, 90f, D.level8, D.level8, true);
			Post(rifle, -52f, -24f, 90f, D.level8, D.level8, true);
			Post(rifle, -52f, 24f, 90f, D.level8, D.level8, true);
			Post(gunner, -45f, 22f, 90f, D.level8, D.level8, true);
		}

		// Zombies only come in the wave at the motorhome: the road and the holes in the yard's fence.
		private static readonly float[] EastGaps = { -20f, 0f };
		private const float SideGapX = -13f;
		// Holes in the fence of the right leg: zombies come out of them once the wheel is here and the squad is dead.
		private static readonly float[] LegGaps = { -40.5f, -29f };
		private static readonly Vector2 WheelRest = new(-52f, 21.6f); // behind the camp's barrier: here after a checkpoint respawn

		private static void Spawns(Level l)
		{
			var aprons = Child(l.Walls, "Aprons");
			Transform Hole(string name, Vector2 mouth, Vector2 outward, float width, Material ground, bool wave = true)
			{
				var apron = Primitive(PrimitiveType.Cube, "Apron_" + name, aprons, ground, To3(mouth + outward * (ApronDepth * 0.5f - 0.02f)) + Vector3.down * 0.025f,
					Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y)), new Vector3(width, 0.05f, ApronDepth));
				apron.GetComponent<MeshRenderer>().renderingLayerMask = FloorRenderingLayers;
				var modifier = apron.AddComponent<NavMeshModifier>();
				modifier.overrideArea = true;
				modifier.area = HockeyLevelBuilder.MobOnlyAreaIndex;
				Vector3 at = To3(mouth + outward * (ApronDepth * 0.65f));
				if (wave)
					Spawn(l.Spawns, name, at, new[] { Mob("Slow", 3f, (D.level7, 2.2f)), Mob("Fast", 2f, (D.level7, 2.8f)) });
				var point = Child(l.Spawns, "Ambush_" + name); // CarryLoad
				point.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(-outward.x, 0f, -outward.y)));
				return point;
			}
			Material grass = Surface("Trailer_Grass"), asphalt = Surface("Tunnel_Asphalt");
			var east = EastGaps.Select(z => Hole("East", new Vector2(0f, z), Vector2.right, GapW, grass)).ToArray();
			var road = Hole("Road", new Vector2(0f, LegZ), Vector2.right, GateHalf * 2f, asphalt);
			Hole("South", new Vector2(SideGapX, -HalfZ), Vector2.down, GapW, grass);
			var north = Hole("North", new Vector2(SideGapX, HalfZ), Vector2.up, GapW, grass);
			var leg = LegGaps.Select(x => Hole("Leg", new Vector2(x, HalfZ), Vector2.up, GapW, grass, wave: false)).ToArray();
			// The way is ~48 m (from x −60 or, after a respawn, −52), 22 s without a stop. Mobs go for the nearest of Ray and Jody, and nobody can cover her from the
			// leg: a hole is used only once he is nearer to it than she is, and the yard wakes when he is at the gates and sees her.
			// The fat ones are the reason to drop the wheel.
			Transform[] first = { leg[0] }, twice = { leg[0], leg[0] }, second = { leg[1] }, secondTwice = { leg[1], leg[1] };
			Wheel(l,
				(0f, "Slow", twice), (2f, "Fast", twice), (5f, "Toxic", first), (7f, "Slow", twice), (9f, "Fast", first), (10f, "Fatman", first), (13f, "Toxic", first),
				(16f, "Toxic", second), (16.5f, "Fast", secondTwice), (18f, "Slow", secondTwice), (20f, "Fatman", second), (23f, "Toxic", first), (24f, "Slow", twice), (26f, "Fast", secondTwice),
				(31f, "Slow", new[] { north, road }), (34f, "Fast", new[] { east[1] }), (37f, "Toxic", new[] { road }), (40f, "Slow", new[] { east[1] }), (40f, "Fast", new[] { north }));
			Loot(l);
		}

		// ================================================================== ground, fences, trees, light

		private static void Ground(Level l)
		{
			Material grass = Surface("Trailer_Grass"), gravel = Surface("Trailer_Gravel"), asphalt = Surface("Tunnel_Asphalt"), white = Surface("Town_LineWhite"),
				yellow = Surface("Town_LineYellow"), soil = Surface("Trailer_Soil");
			var g = new GroundPainter();
			var random = new System.Random(2007);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			// Around the floor, one step down.
			g.Rect(grass, -0.04f, X0 - 45f, 50f, -HalfZ - 45f, HalfZ + 45f);
			g.Rect(asphalt, -0.02f, 0f, 50f, LegZ - RoadHalf, LegZ + RoadHalf);
			g.Rect(asphalt, -0.02f, X0 - 45f, X0, LegZ - RoadHalf, LegZ + RoadHalf);
			// Gravel lots beside the asphalt road and lanes.
			g.Rect(gravel, 0.012f, YardX, 0f, -HalfZ, LegZ - RoadHalf - 1.5f);
			g.Rect(gravel, 0.012f, X0, CampX, -HalfZ, LegZ - RoadHalf - 1.5f);
			g.Rect(gravel, 0.012f, CampX, YardX, -CoreZ, CoreZ);
			foreach (float z in new[] { LegZ - RoadHalf + 0.3f, LegZ + RoadHalf - 0.3f })
				g.Rect(white, 0.034f, X0, 44f, z - 0.06f, z + 0.06f);
			for (float x = X0 + 1f; x < 42f; x += 6f)
				g.Rect(yellow, 0.034f, x, x + 2.6f, LegZ - 0.07f, LegZ + 0.07f);
			// Loading bays along the containers.
			for (float x = CampX + 4f; x < YardX - 2f; x += 4.5f)
			{
				g.Rect(white, 0.034f, x - 0.05f, x + 0.05f, -CoreZ - 5f, -CoreZ - 0.6f);
				g.Rect(white, 0.034f, x - 0.05f, x + 0.05f, CoreZ + 0.6f, CoreZ + 4f);
			}
			for (int i = 0; i < 34; i++)
			{
				var c = new Vector2(R(X0 + 3f, -3f), R(-HalfZ + 3f, HalfZ - 3f));
				if (Mathf.Abs(c.y - LegZ) < RoadHalf + 2.5f)
					continue;
				float r = R(0.6f, 1.7f), turn = R(0f, 360f);
				g.Poly(soil, 0.024f, Enumerable.Range(0, 9).Select(k => c + Dir(turn + k * 40f) * (r * R(0.7f, 1.1f))).ToArray());
			}
			g.Build(l.Sector.transform, Name + "_Ground");
		}

		private static void Fences(Level l)
		{
			var decor = new GameObject("FenceDecor");
			void Fence(Vector2 a, Vector2 b, float gapW, params float[] gaps) => TownLevelBuilder.ChainFenceGaps(decor.transform, l.Walls, a, b, FenceH, gapW, gaps);
			// Outside.
			Fence(new Vector2(0f, -HalfZ), new Vector2(0f, LegZ - GateHalf), GapW, EastGaps.Select(z => z + HalfZ).ToArray());
			Fence(new Vector2(0f, LegZ + GateHalf), new Vector2(0f, HalfZ), GapW);
			foreach (float side in new[] { -HalfZ, HalfZ })
				Fence(new Vector2(X0, side), new Vector2(0f, side), GapW, (side > 0f ? LegGaps.Append(SideGapX) : new[] { SideGapX }).Select(x => x - X0).ToArray());
			Fence(new Vector2(X0, -HalfZ), new Vector2(X0, HalfZ), GateHalf * 2f, LegZ + HalfZ); // the road goes on
			// Between the parts; the left leg stays open, the road has barriers.
			foreach (float x in new[] { CampX, YardX })
			{
				Fence(new Vector2(x, -HalfZ), new Vector2(x, -CoreZ), GateHalf * 2f, HalfZ - LegZ);
				Fence(new Vector2(x, CoreZ), new Vector2(x, HalfZ), GateHalf * 2f, LegZ - CoreZ);
			}
			Combine(decor, l.Props, Name + "_Fences", true);

			var signs = new WarningKit.Batch();
			TownLevelBuilder.FenceSign(signs, new Vector2(YardX, CoreZ), new Vector2(YardX, LegZ - GateHalf), 0.5f, new Vector2(0f, LegZ), WarningKit.Sign.Danger, 2f);
			TownLevelBuilder.FenceSign(signs, new Vector2(YardX, -HalfZ), new Vector2(YardX, -LegZ - GateHalf), 0.5f, new Vector2(0f, -LegZ), WarningKit.Sign.Caution, -3f);
			signs.Emit(l.Props, Name + "_Signs");

			// The posts stand on the far side of the road, so a raised boom doesn't cross the picture.
			// The home one is double: chain-link gates in the line of the fence, the boom before them on the side of the yard.
			var gate = RoadBarrier();
			Gate(Get<GameObject>(TownLevelBuilder.ChainGatePath), l.Mission, "HomeFence", V(YardX, LegZ), -90f, "liq_home_fence", LevelGate.OpenMode.OnStage, D.level6, "", "", "", "");
			Gate(gate, l.Mission, "CampGate", V(CampX, LegZ), -90f, "liq_camp", LevelGate.OpenMode.OnStage, D.level5, "", "Ликвидаторы поднимают шлагбаум", "", "");
			Gate(gate, l.Mission, "HomeGate", V(YardX + BoomAhead, LegZ), -90f, "liq_home", LevelGate.OpenMode.OnStage, D.level6, "", "Ворота к дому на колёсах открыты", "", "");
			Gate(gate, l.Mission, "RoadGate", V(X0, LegZ), -90f, "liq_road", LevelGate.OpenMode.OnStage, D.level10, "", "", "", "");
		}

		private static void Pines(Level l)
		{
			var random = new System.Random(411);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			var shapes = new[] { SoftMesh.PineShape(1), SoftMesh.PineShape(2), SoftMesh.PineShape(3) };
			Material needles = Surface("Roadside_Pine"), tips = Surface("Roadside_Spruce");
			var cells = new Dictionary<Vector2Int, GameObject>();
			for (float x = X0 - 24f; x < 24f; x += 3.3f)
				for (float z = -HalfZ - 24f; z < HalfZ + 24f; z += 3.3f)
				{
					var p = new Vector2(x + R(-1.2f, 1.2f), z + R(-1.2f, 1.2f));
					float outX = Mathf.Max(X0 - p.x, p.x), outZ = Mathf.Abs(p.y) - HalfZ, depth = Mathf.Max(outX, outZ);
					if (depth < 2.5f || Mathf.Abs(p.y - LegZ) < RoadHalf + 2f && outX > 0f)
						continue;
					bool hole = p.x > 0f && EastGaps.Any(g => Mathf.Abs(p.y - g) < 3.6f) || Mathf.Abs(p.x - SideGapX) < 3.6f ||
					            p.y > HalfZ && LegGaps.Any(g => Mathf.Abs(p.x - g) < 3.6f);
					if (hole && depth < 9f || random.NextDouble() < 0.22)
						continue;
					bool near = p.x > 0f || p.y > HalfZ; // on the camera's side: low, or they hide the yard
					float height = near ? Mathf.Min(R(3.5f, 6f), 1.2f + depth * 0.55f) : R(4.8f, 8.5f);
					var cell = new Vector2Int(Mathf.FloorToInt(p.x / 36f), Mathf.FloorToInt(p.y / 36f));
					if (!cells.TryGetValue(cell, out var root))
						cells[cell] = root = new GameObject("Pines");
					var tree = Child(root.transform, "Pine");
					tree.SetPositionAndRotation(To3(p) + Vector3.down * 0.1f, Quaternion.Euler(R(-3f, 3f), R(0f, 360f), R(-3f, 3f)));
					tree.localScale = new Vector3(Mathf.Max(height, 3f), height, Mathf.Max(height, 3f));
					tree.gameObject.AddComponent<MeshFilter>().sharedMesh = shapes[random.Next(3)];
					tree.gameObject.AddComponent<MeshRenderer>().sharedMaterial = random.Next(3) == 0 ? tips : needles;
				}
			foreach (var (cell, root) in cells)
				Combine(root, l.Props, $"{Name}_Pines_{cell.x}_{cell.y}", false);
			foreach (var shape in shapes)
				Object.DestroyImmediate(shape);
		}

		private static void Night(Level l)
		{
			var light = l.Root.AddComponent<NightLighting>();
			var look = TunnelLevelBuilder.StreetNight;
			SetField(light, "_sunColor", look.Sun);
			SetField(light, "_sunIntensity", look.SunIntensity);
			SetField(light, "_ambientSky", look.Sky);
			SetField(light, "_ambientEquator", look.Equator);
			SetField(light, "_ambientGround", look.Ground);
			SetField(light, "_fogColor", look.Fog);
			SetField(light, "_fogDensity", look.FogDensity);
			SetField(light, "_playerLightIntensity", 1.6f);
			SetField(light, "_profile", Get<VolumeProfile>(NeonUiBuilder.VolumeProfilePath));

			var lamps = Child(l.Root.transform, "Lamps");
			// At the fences, the arm over the ground: yaw 0 looks at +Z.
			foreach (var (x, z, yaw) in new[]
			         {
				         (-12f, 31f, 180f), (-27.5f, 31f, 180f), (-46f, 31f, 180f), (-72f, 31f, 180f), (-83f, 4f, 90f), (-72f, -31f, 0f), (-52f, -31f, 0f),
				         (-34f, -31f, 0f), (-9f, -31f, 0f), (-1f, 9f, -90f),
			         })
			{
				var lamp = (GameObject)PrefabUtility.InstantiatePrefab(Get<GameObject>("Assets/_Prefabs/Suburb/Prop_StreetLamp.prefab"), lamps);
				lamp.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
				Solid(lamp, Vector3.up, new Vector3(0.5f, 2f, 0.5f), false);
				TunnelLevelBuilder.PointLight(lamps, "LampLight",
					lamp.transform.TransformPoint(new Vector3(0f, SuburbLevelsBuilder.LampHeadY - 0.3f, SuburbLevelsBuilder.LampHeadZ)), TunnelLevelBuilder.LampColor, 30f, 16f);
			}
		}

		// ================================================================== the depot, cover, the camp

		// A ring of shipping containers with the burnt records inside: nobody gets in, bullets don't pass.
		private static void Depot(Level l)
		{
			Material red = Surface("Highway_Rust"), blue = Surface("Highway_Blue"), ochre = Surface("Highway_Ochre"), steel = Surface("Tunnel_Guardrail");
			var cargo = new GameObject("Cargo");
			void Container(float x, float z, float yaw, Material color, float y = 0f)
			{
				var t = Child(cargo.transform, "Container");
				t.SetPositionAndRotation(V(x, z) + Vector3.up * y, Quaternion.Euler(0f, yaw, 0f));
				Box(t, "Box", color, new Vector3(0f, 1.3f, 0f), new Vector3(8f, 2.6f, 2.5f));
				for (int i = -10; i <= 10; i++)
					Box(t, "Rib", color, new Vector3(i * 0.36f, 1.35f, 0f), new Vector3(0.16f, 2.64f, 2.61f));
				foreach (float s in new[] { -1f, 1f })
				{
					foreach (float h in new[] { 0.12f, 2.52f })
						Box(t, "Rail", color, new Vector3(0f, h, s * 1.27f), new Vector3(8.15f, 0.17f, 0.17f));
					foreach (float offset in new[] { -0.85f, -0.35f, 0.35f, 0.85f })
						Box(t, "Lock", steel, new Vector3(4.05f * s, 1.3f, offset), new Vector3(0.09f, 2.5f, 0.07f));
				}
				if (y > 0f)
					return;
				var solid = Child(l.Walls, "Container");
				solid.SetPositionAndRotation(t.position, t.rotation);
				Solid(solid.gameObject, new Vector3(0f, 1.3f, 0f), new Vector3(8.2f, 2.7f, 2.7f), true);
			}
			var colors = new[] { red, blue, ochre, red, ochre, red, blue, blue };
			for (int i = 0; i < 4; i++)
			{
				float x = CampX + 4.5f + i * 9f;
				Container(x, -CoreZ + 1.3f, 0f, colors[i]);
				Container(x, CoreZ - 1.3f, 0f, colors[i + 4]);
			}
			foreach (float x in new[] { CampX + 1.3f, YardX - 1.3f })
			{
				Container(x, -4.4f, 90f, x < -40f ? blue : ochre);
				Container(x, 4.4f, 90f, x < -40f ? red : blue);
			}
			// A second floor only on the far side of the ring: it would hide the leg behind it.
			Container(-46.5f, -CoreZ + 1.3f, 0f, ochre, 2.62f);
			Container(-34f, 0f, 74f, red);
			Combine(cargo, l.Props, Name + "_Containers", true);

			// What burns in the middle: papers, beds, whatever was the clinic of the depot.
			var pit = new GameObject("Pit");
			var random = new System.Random(12);
			Material ash = Surface("Level_TunnelBlack"), ember = Mat("Liquidators_Ember", new Color(0.25f, 0.06f, 0.02f), 0f, 0.1f, new Color(4.5f, 1.3f, 0.2f));
			for (int i = 0; i < 46; i++)
			{
				var d = Dir(i * 47f) * (2.6f * Mathf.Sqrt((float)random.NextDouble()));
				Primitive(PrimitiveType.Cube, "Ash", pit.transform, i % 4 == 0 ? ember : ash, V(-46f + d.x, d.y) + Vector3.up * (0.12f + 0.45f * (1f - d.magnitude / 2.7f)),
					Quaternion.Euler(i * 31f, i * 73f, i * 17f), new Vector3(0.9f, 0.22f, 0.6f) * (0.6f + (float)random.NextDouble() * 0.7f));
			}
			Combine(pit, l.Props, Name + "_Pit", false);
			TunnelLevelBuilder.PointLight(l.Props, "PitGlow", V(-46f, 0f) + Vector3.up * 2.4f, new Color(1f, 0.42f, 0.12f), 34f, 17f);
			Prop(l.Props, "Assets/_Prefabs/Suburb/Prop_HazmatBags.prefab", -51f, 3f, 30f);
			Prop(l.Props, "Assets/_Prefabs/Suburb/Prop_HazmatBags.prefab", -41f, -5f, 200f);
		}

		private static GameObject Prop(Transform parent, string path, float x, float z, float yaw)
		{
			var go = (GameObject)PrefabUtility.InstantiatePrefab(Get<GameObject>(path), parent);
			go.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			return go;
		}

		private static Transform _covers;

		private static void Vehicle(Level l, string name, float x, float z, float yaw)
		{
			var car = TunnelLevelBuilder.Car(l.Props, name, x, z, yaw);
			if (car.TryGetComponent<NavMeshObstacle>(out var obstacle))
				LiquidatorProbeBuilder.CoverAround(_covers, car.transform, obstacle.center, obstacle.size);
		}

		// Tyre walls round the shop, the liquidators' steel cases on their ground, and cars, with cover spots round each, for both sides: nobody has to cross more than ~8 m in the open.
		private static void Cover(Level l)
		{
			_covers = Child(l.Root.transform, "Covers");
			GameObject cases = null;
			int number = 0;
			void Block(float x, float z, float yaw = 0f)
			{
				if (cases == null)
					cases = new GameObject("Cases");
				SteelCases(l, cases.transform, x, z, yaw, number++);
			}
			void Save(string part)
			{
				Combine(cases, l.Props, $"{Name}_Cases_{part}", true);
				cases = null;
			}
			// The yard. The lane of the motorhome (z 19…25) stays free up to the gate and behind it.
			TyreWall(l, -14.2f, 13.6f);
			TyreWall(l, -19f, 28f);
			TyreWall(l, -3.5f, 17f, 90f);
			TyreWall(l, -12f, 5f, 15f);
			TyreWall(l, -13.8f, -4.2f);
			TyreWall(l, -6.5f, -15.8f, 90f);
			TyreWall(l, -17f, -20f);
			TyreWall(l, -19f, -27f);
			Vehicle(l, "Sedan_Silver", -7f, -8f, 24f);
			Vehicle(l, "Pickup_Teal", -9f, -24f, -70f);
			// The left leg.
			Block(-31f, -18f);
			Block(-31.5f, -27f);
			Vehicle(l, "Sedan_Navy", -38f, -23f, 14f);
			Block(-45f, -17f);
			Block(-45.5f, -27.5f);
			Vehicle(l, "Truck_Mail", -53f, -18.5f, 86f);
			Block(-54f, -27f);
			Save("Left");
			// The camp.
			Block(-65f, -16f, 90f);
			Block(-66f, -26f);
			Block(-73f, -13f, 90f);
			Block(-65f, -5f, 90f);
			Block(-72.5f, 0f, 90f);
			Block(-79f, -2f, 90f);
			Block(-66f, 6f, 90f);
			Block(-73f, 9f, 90f);
			Save("Camp");
			// The right leg.
			Block(-54f, 16f);
			Block(-55f, 28f);
			Vehicle(l, "Sedan_Red", -46f, 28.4f, 82f);
			Block(-46f, 16.4f);
			Block(-38f, 15.6f);
			Block(-37f, 28f);
			Block(-34.5f, 29.6f, 90f);
			Block(-29.5f, 14.8f);
			Save("Right");
		}

		private static void Camp(Level l)
		{
			Vehicle(l, "Truck_Hazmat", -76f, 17.5f, 90f);
			Vehicle(l, "Truck_Hazmat", -80f, -24f, 8f);
			Vehicle(l, "Mrap_Tan", -80.5f, 27.5f, 96f);
			Prop(l.Props, "Assets/_Prefabs/Suburb/Prop_HazmatTent.prefab", -80.5f, -10f, 90f);
			Prop(l.Props, "Assets/_Prefabs/Suburb/Prop_HazmatTent.prefab", -80.5f, 6f, 90f);
			Prop(l.Props, "Assets/_Prefabs/Suburb/Prop_HazmatBags.prefab", -66f, 14f, 15f);
			Prop(l.Props, "Assets/_Prefabs/Suburb/Prop_HazmatBags.prefab", -70f, -29.5f, 100f);
			var crate = Get<GameObject>(CratePrefabPath);
			foreach (var (x, z, yaw) in new[] { (-62.5f, 0f, 8f), (-62.7f, 1.6f, -14f), (-82.5f, 13f, 5f), (-57f, -30f, 20f), (-25.8f, 30f, -8f), (-21.5f, -13f, 12f) })
				((GameObject)PrefabUtility.InstantiatePrefab(crate, l.Props)).transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));

			var marker = Get<GameObject>(TutorialLevelBuilder.ArrowMarkerPath);
			TutorialLevelBuilder.Marker(marker, l.Mission, D.tutorial, V(YardX, -LegZ));
			TutorialLevelBuilder.Marker(marker, l.Mission, D.level9, V(VanX - 1.5f, 24.6f));
		}

		// The wheel off the van: Ray carries it by hand all the way from there to the motorhome (CarryLoad).
		private static void Wheel(Level l, params (float metres, string mob, Transform[] points)[] ambushes)
		{
			var root = Child(l.Mission, "Wheel");
			root.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var load = root.gameObject.AddComponent<CarryLoad>();
			var model = Child(root, "Model");
			WheelModel(model);
			model.gameObject.SetActive(false);
			Transform place = Child(root, "Place"), rest = Child(root, "CheckpointPlace");
			place.SetPositionAndRotation(To3(WheelPlace), Quaternion.Euler(0f, 70f, 0f));
			rest.SetPositionAndRotation(To3(WheelRest), Quaternion.Euler(0f, 90f, 0f));
			var arrow = Get<GameObject>(TutorialLevelBuilder.ArrowMarkerPath);
			var ground = Child(root, "GroundMark");
			ground.position = To3(WheelPlace);
			Primitive(PrimitiveType.Cylinder, "Glow", ground, Surface("Level_KeyGlow"), new Vector3(0f, 0.045f, 0f), Quaternion.identity, new Vector3(1.6f, 0.01f, 1.6f));
			Stages(TutorialLevelBuilder.Marker(arrow, ground, D.level4, To3(WheelPlace)), D.level4, D.level5, D.level6);
			var goal = Child(root, "GoalMark");
			TutorialLevelBuilder.Marker(arrow, goal, D.level6, Vector3.zero); // Story puts it at the wheel being changed
			ground.gameObject.SetActive(false);
			goal.gameObject.SetActive(false);
			SetField(load, "_model", model);
			SetField(load, "_place", place);
			SetField(load, "_checkpointPlace", rest);
			SetField(load, "_ambushArea", Rect.MinMaxRect(CampX, CoreZ, YardX, HalfZ)); // the squad's ground behind the barrier
			SetField(load, "_takenMessage", "Колесо тяжёлое: идёте медленно, руки заняты");
			SetField(load, "_droppedMessage", "Оружие в руках. Подойдите к колесу, чтобы поднять его снова");
			SetField(load, "_groundMark", ground.gameObject);
			SetField(load, "_goalMark", goal.gameObject);
			SetField(load, "_goal", goal);
			var mobs = AssetDatabase.FindAssets("t:MobConfig").Select(g => AssetDatabase.LoadAssetAtPath<MobConfig>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
			SetField(load, "_ambushes", ambushes.Select(a => new CarryLoad.Ambush { Metres = a.metres, Mob = mobs.First(m => m.Id == a.mob), Points = a.points }).ToArray());
		}

		// A truck wheel standing upright, its axis along X.
		private static void WheelModel(Transform root)
		{
			Material rubber = Surface("Level_TunnelBlack"), steel = Surface("Tunnel_Guardrail");
			var side = Quaternion.Euler(0f, 0f, 90f);
			Primitive(PrimitiveType.Cylinder, "Tyre", root, rubber, Vector3.zero, side, new Vector3(0.82f, 0.26f, 0.82f));
			Primitive(PrimitiveType.Cylinder, "Rim", root, steel, Vector3.zero, side, new Vector3(0.5f, 0.28f, 0.5f));
			Primitive(PrimitiveType.Cylinder, "Hub", root, rubber, Vector3.zero, side, new Vector3(0.17f, 0.31f, 0.17f));
		}

		private static void Stages(GameObject arrow, params D[] stages) => SetField(arrow.GetComponent<TutorialArrow>(), "_stages", stages);

		// ================================================================== the scenes

		/// <summary>An allied soldier as an actor of a scene: no gun, no brain, his own controller.</summary>
		internal static Animator Unarmed(Transform parent, Vector3 at, float yaw, RuntimeAnimatorController controller, string prefab = AllySoldierBuilder.PrefabPath)
		{
			var man = RoadChapter.Visual(prefab, parent, at, yaw);
			man.name = "Soldier";
			Object.DestroyImmediate(man.GetComponent<AllySoldier>());
			foreach (var extra in man.GetComponentsInChildren<AllyIndicator>(true))
				Object.DestroyImmediate(extra.gameObject);
			var animator = man.GetComponentInChildren<PlayerAnimator>(true).Animator;
			foreach (var ik in man.GetComponentsInChildren<WeaponHandIK>(true))
				Object.DestroyImmediate(ik);
			foreach (var view in man.GetComponentsInChildren<PlayerAnimator>(true))
				Object.DestroyImmediate(view);
			foreach (var gun in man.GetComponentsInChildren<WeaponModel>(true))
				Object.DestroyImmediate(gun.gameObject);
			animator.runtimeAnimatorController = controller;
			animator.applyRootMotion = false;
			return animator;
		}

		/// <summary>A liquidator as an actor of a scene.</summary>
		internal static Liquidator Questioner(Transform parent, Vector3 at, float yaw)
		{
			var who = RoadChapter.Visual(LiquidatorBuilder.PrefabPath, parent, at, yaw);
			who.name = "Questioner";
			foreach (var bar in who.GetComponentsInChildren<Scene.UI.ValueBar>(true))
				bar.gameObject.SetActive(false);
			return who.GetComponent<Liquidator>();
		}

		internal static AnimatorController Controller(string name, params (string state, AnimationClip clip)[] states)
		{
			string path = $"Assets/_Animations/Npc/{name}.controller";
			var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
			if (controller == null)
				controller = AnimatorController.CreateAnimatorControllerAtPath(path);
			var machine = controller.layers[0].stateMachine;
			foreach (var s in machine.states)
				machine.RemoveState(s.state);
			foreach (var (state, clip) in states)
				machine.AddState(state).motion = clip != null ? clip : throw new System.Exception($"{name}: no clip for {state}");
			EditorUtility.SetDirty(controller);
			return controller;
		}

		private static void Story(Level l)
		{
			var story = l.Root.AddComponent<WheelStory>();
			var scene = Child(l.Root.transform, "Story");
			scene.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

			// --- the motorhome: a picture that drives, and a fixed box at its place
			var car = Get<GameObject>("Assets/_Prefabs/Vehicles/Motorhome_Cream.prefab");
			var box = car.GetComponent<NavMeshObstacle>();
			var van = RoadChapter.Visual("Assets/_Prefabs/Vehicles/Motorhome_Cream.prefab", scene, V(VanX, LegZ), -90f);
			var (body, front, rear, radius, _) = RoadChapter.OnSprings(van, false);
			var solid = Child(l.Walls, "Motorhome");
			solid.SetPositionAndRotation(van.position, van.rotation);
			Solid(solid.gameObject, box.center, box.size, true);
			LiquidatorProbeBuilder.CoverAround(_covers, solid, box.center, box.size);
			var lights = Child(body, "Headlights");
			lights.localPosition = new Vector3(0f, 0.9f, box.size.z * 0.5f + 0.2f);
			var spot = lights.gameObject.AddComponent<Light>();
			spot.type = LightType.Spot;
			spot.spotAngle = 62f;
			spot.color = new Color(1f, 0.88f, 0.66f);
			spot.intensity = 55f;
			spot.range = 22f;
			spot.shadows = LightShadows.None;
			lights.localRotation = Quaternion.Euler(7f, 0f, 0f);
			// A lamp over the door: Jody and the wheel must be seen.
			var door = Child(body, "DoorLight").gameObject.AddComponent<Light>();
			door.transform.localPosition = new Vector3(box.size.x * 0.5f + 1.1f, 2.6f, -0.8f);
			door.type = LightType.Point;
			door.color = new Color(1f, 0.82f, 0.58f);
			door.intensity = 9f;
			door.range = 7f;
			SetField(story, "_van", van);
			SetField(story, "_vanBody", body);
			var near = NearWheel(rear);
			Vector3 hub = near.TransformPoint(near.GetComponent<MeshFilter>().sharedMesh.bounds.center);
			float side = LegZ + box.size.x * 0.5f;
			SetField(story, "_nearWheel", near.gameObject);
			SetField(story, "_jack", Jack(scene, hub, side));
			SetField(story, "_burstWheel", BurstWheel(scene, new Vector2(hub.x + 2.4f, side + 1.5f)));
			SetField(story, "_axles", new[] { front, rear });
			SetField(story, "_wheelRadius", radius);
			SetField(story, "_headlights", lights.gameObject);

			var spare = Child(scene, "Spare");
			spare.SetPositionAndRotation(V(rear.position.x + 1.5f, LegZ + 1.95f) + Vector3.up * 0.41f, Quaternion.Euler(0f, 74f, 0f));
			WheelModel(spare);
			spare.gameObject.SetActive(false);
			SetField(story, "_spare", spare.gameObject);
			l.Root.GetComponentInChildren<CarryLoad>(true).Goal.position = V(spare.position.x, spare.position.z + 0.6f);

			// --- the spikes, across the road where the front wheels burst
			var spikes = new GameObject("Spikes");
			float strip = VanX + 7.7f - 1.8f;
			var steel = Surface("Tunnel_Guardrail");
			Box(spikes.transform, "Band", Surface("Level_TunnelBlack"), V(strip, LegZ) + Vector3.up * 0.05f, new Vector3(0.42f, 0.03f, RoadHalf * 2f));
			for (float z = -RoadHalf + 0.1f; z < RoadHalf; z += 0.22f)
				foreach (float x in new[] { -0.12f, 0.12f })
					Primitive(PrimitiveType.Cube, "Spike", spikes.transform, steel, V(strip + x, LegZ + z) + Vector3.up * 0.11f, Quaternion.Euler(40f, 45f, 0f), new Vector3(0.035f, 0.13f, 0.035f));
			Combine(spikes, l.Props, Name + "_Spikes", false);

			// --- Jody
			CutsceneCharacters.ImportJodyClips();
			var root = Child(scene, "Jody");
			var her = RoadChapter.Visual(CutsceneCharacters.JodyPrefab, root, Vector3.zero);
			her.localScale *= 2f / 1.72f; // the size of the game's people
			CutsceneCharacters.TakeApronOff(her.gameObject);
			if (!her.TryGetComponent<Animator>(out var jody))
				jody = her.gameObject.AddComponent<Animator>();
			jody.avatar = AssetDatabase.LoadAllAssetsAtPath(CutsceneCharacters.JodyModel).OfType<Avatar>().First();
			jody.applyRootMotion = false;
			var stand = Child(scene, "JodyStands");
			stand.SetPositionAndRotation(V(VanX - 0.8f, 25.2f), Quaternion.Euler(0f, 70f, 0f));
			var work = Child(scene, "JodyWorks");
			work.SetPositionAndRotation(V(rear.position.x, LegZ + 2.1f), Quaternion.Euler(0f, 180f, 0f));
			// Her work: at the nut on the top of the hub, the wrench just before the face of the wheel.
			float face = near.GetComponent<MeshRenderer>().bounds.max.z;
			work.position = V(hub.x - 0.12f, face + 0.07f + 0.46f); // the arm's length, the nut a little to her left
			root.SetPositionAndRotation(work.position, work.rotation);
			var wrench = Wrench(her, new Vector3(hub.x, hub.y + 0.2f, face + 0.07f));
			var working = WorkClip(jody, wrench);
			var death = AssetDatabase.LoadAllAssetsAtPath(JodyEscortBuilder.DeathClip).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
			jody.runtimeAnimatorController = Controller("WheelJody", ("idle", CutsceneCharacters.Jody("Jody_Idle")), ("work", working), (EscortNpc.DeathState, death));
			SetField(story, "_wrench", wrench.gameObject);
			wrench.gameObject.SetActive(false);
			root.SetPositionAndRotation(stand.position, stand.rotation);
			// Covered like in "Запертая дверь", from the first zombies until the last of them.
			var npc = root.gameObject.AddComponent<EscortNpc>();
			var indicator = AllySoldierBuilder.BuildIndicator(root);
			indicator.transform.localPosition = Vector3.up * 1.95f; // she kneels
			SetField(npc, "_animator", jody);
			SetField(npc, "_indicator", indicator);
			SetField(npc, "_placed", true);
			SetField(npc, "_guardStage", D.level6);
			SetField(npc, "_enterStage", D.level8);
			SetField(story, "_jody", jody);
			SetField(story, "_standPlace", stand);
			SetField(story, "_workPlace", work);

			// --- the barrier, shown while Ray and Jody get out
			var focus = Child(scene, "Focus");
			focus.position = V(-25.5f, 23f);
			SetField(story, "_focus", focus);

			// --- the lookout behind it: peers at the road, then runs to the camp for the others
			var lookout = Questioner(scene, V(-25.3f, 21.4f), 78f);
			lookout.name = "Lookout";
			lookout.gameObject.SetActive(false);
			var goal = Child(scene, "LookoutGoal");
			goal.position = V(CampX + 1.5f, 21f);
			SetField(story, "_lookout", lookout);
			SetField(story, "_lookoutGun", Get<GunConfig>(LiquidatorBuilder.GunPath));
			SetField(story, "_lookoutGoal", goal);

			// --- sound
			AudioSource Source(string name, AudioClip clip)
			{
				var source = Child(scene, name).gameObject.AddComponent<AudioSource>();
				source.playOnAwake = false;
				source.clip = clip;
				return source;
			}
			SetField(story, "_engine", Source("Engine", Get<AudioClip>("Assets/_Sounds/Cutscene/rv_drive.ogg")));
			SetField(story, "_noise", Source("Noise", null));
			// The burst is a one-shot, the ratchet follows the wheel.
			var nuts = Source("Nuts", Ordered("lug_nuts"));
			nuts.transform.position = hub;
			nuts.loop = true;
			nuts.spatialBlend = 1f;
			nuts.rolloffMode = AudioRolloffMode.Linear;
			nuts.minDistance = 10f; // the camera listens from far above
			nuts.maxDistance = 32f;
			SetField(story, "_nuts", nuts);
			SetField(story, "_burstClip", Ordered("tyre_burst"));

			// --- lines
			var ray = WinterLevelBuilder.Hero();
			var she = Get<DialogueSpeaker>(Dialogues + "Speaker_Jody.asset");
			DialogueConfig Lines(string name, params (DialogueSpeaker, string)[] lines) => WinterLevelBuilder.Dialogue($"{Dialogues}Liquidators_{name}.asset", lines);
			SetField(story, "_flatLines", Lines("Flat",
				(she, "Рэй, скажи, что это был хлопок в радио."),
				(ray, "Шипы. Поперёк дороги. Гаси фары.")));
			SetField(story, "_gateLines", Lines("Gate",
				(ray, "Склад ликвидаторов. Шипы тоже их.")));
			SetField(story, "_planLines", Lines("Plan",
				(she, "Заднее колесо в клочья. Запаска есть?"),
				(ray, "Была. На ней и ехали."),
				(she, "Рэй, мы сломались у «Пит-стопа». Тут покрышек до неба!"),
				(ray, "Легковые и лысые. Ни одна не выдержит наш дом."),
				(ray, "У их фургона колёса такие же. Обойду склад слева, сниму одно и вернусь к тебе через этот шлагбаум."),
				(she, "А я?"),
				(ray, "Ты с домом. Мотор не глуши: дозы в холодильнике."),
				(she, "Ладно. Захвати два. Я не жадная, я опытная.")));
		}
	}
}
