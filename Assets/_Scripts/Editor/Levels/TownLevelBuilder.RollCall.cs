using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;
using D = DifficultyLevel;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Перекличка" (Level_12_RollCall) — Tools ▸ Crowds ▸ Levels ▸ Build Roll Call Level. After the curfew streets, the same
	/// downtown by day: the first meeting with the liquidators. Up the screen is −X, right is +Z.
	///   Street  x[−58,0]     z[−12,12]  — five soldiers shot at a blank wall (the opening scene), three waves of the dead.
	///   Square  x[−106,−58]  z[−26,26]  — an army aid station behind a chain-link gate; concrete planters = the cover; the liquidators shoot
	///                                     the doctor (scene), two squads, the dying doctor tells about Jody's treatment (scene), a last wave.
	///   Exit                            — the gate in the NBC road block of the west road.
	/// Scenes: LevelScenes / ECS.LevelSceneSystem. Shares Building / Barricade / Jersey of this partial class; same camera rule and door
	/// check as Curfew. Safe to re-run. See Docs/RollCallLevelFeature.md.
	/// </summary>
	public static partial class TownLevelBuilder
	{
		internal const string RcName = "Level_12_RollCall";
		internal const string RcPrefabPath = LevelFolder + "/" + RcName + ".prefab";
		internal const string RcAssetName = "Level_RollCall";
		internal const string RcDisplayName = "Перекличка";
		private const string PlanterPath = PropFolder + "/StreetPlanter.prefab";
		private const string RcDialogues = "Assets/_Data/Dialogues/RollCall_";
		private const string RcSpeakers = "Assets/_Data/Dialogues/Speaker_";

		private const string RcSquareZone = "rc_square", RcMedicZone = "rc_medic", RcExitZone = "rc_exit";

		private static readonly Rect RcStreet = R(-58f, 0f, -12f, 12f);
		private static readonly Rect RcSquare = R(-106f, -58f, -26f, 26f);
		private static readonly Vector2 RcExitGate = new(-106f - ApronDepth - 0.35f, 15f);
		private static readonly Rect RcWestRoad = R(-142f, -112.95f, 4f, 26f); // overlaps the apron edge (2 cm higher)
		internal static readonly Vector2 RcMedic = new(-84f, 3.6f);
		private static readonly Vector2 RcWall = new(-20.6f, -10.4f); // the shot soldiers
		private static readonly Vector2[] RcShooters = { new(-87.6f, 2.4f), new(-87.6f, 5f) };

		// Low enough to shoot over, high enough to hide a crouched man (PlayerConfig.Crouch 0.8…1.5 m).
		private static readonly Vector3 PlanterSize = new(1.1f, 1.3f, 3.1f);

		private static readonly Wave RcW1 = new(D.level1, ("Slow", 14, 2.2f), ("Fast", 8, 3f));
		private static readonly Wave RcW2 = new(D.level2, ("Fast", 18, 1.8f), ("SlowSoldier", 6, 3f), ("SlowStrong", 3, 5f), ("GunnerBare", 2, 9f));
		private static readonly Wave RcW3 = new(D.level3, ("Fast", 20, 1.6f), ("SlowSoldier", 10, 2.6f), ("Fatman", 2, 9f), ("GunnerMob", 2, 9f), ("Grenadier", 1, 12f));
		private static readonly Wave RcW4 = new(D.level10, ("Fast", 22, 1.5f), ("SlowSoldier", 10, 2.4f), ("SlowStrong", 6, 3.5f), ("Fatman", 2, 9f), ("GunnerMob", 2, 9f));

		private static T RcLoad<T>(string path) where T : Object
		{
			var asset = AssetDatabase.LoadAssetAtPath<T>(path);
			return asset != null ? asset : throw new System.Exception($"{Log} {path} is missing.");
		}

		[MenuItem("Tools/Crowds/Levels/Build Roll Call Level")]
		public static void BuildRollCall()
		{
			Init();
			EnsureFolder(PropFolder);
			CreateTownMaterials();
			BulletMarks.Ensure();
			DumpsterBuilder.Build();
			var gate = AssetDatabase.LoadAssetAtPath<GameObject>(ChainGatePath) ?? BuildChainGatePrefab();
			var planter = BuildPlanterPrefab();
			var config = RollCallConfig();
			GameObject prefab;
			try
			{
				_meshPrefix = RcName;
				prefab = RollCallLevel(config, gate, planter);
			}
			finally
			{
				_meshPrefix = Name;
			}
			Definition(prefab, RcAssetName, RcDisplayName);
			AssetDatabase.SaveAssets();
			LevelRenderOptimizer.Optimize(RcPrefabPath);
			FootstepSurfaceBaker.Bake(RcPrefabPath);
			TireTracks.Apply(RcPrefabPath);
			WallArt.Apply(RcPrefabPath);
			DialoguePortraits.Setup();
			RollCallIcon();
			AssetDatabase.Refresh();
			CampaignSetup.Apply();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built {RcPrefabPath}\n{LevelNavCheck.Check(RcPrefabPath, false)}\n--- gates closed ---\n{LevelNavCheck.Check(RcPrefabPath, true)}");
		}

		internal static void RollCallIcon() => CampaignShots.Shot("RollCall", -84f, 4f, 13f, 30f, -118f);

		// ================================================================== stages and lines

		private static DialogueSpeaker RcSpeaker(string name) => RcLoad<DialogueSpeaker>($"{RcSpeakers}{name}.asset");
		private static DialogueConfig RcLines(string name, params (DialogueSpeaker, string)[] lines) => WinterLevelBuilder.Dialogue($"{RcDialogues}{name}.asset", lines);

		private static LevelConfig RollCallConfig()
		{
			DialogueSpeaker ray = WinterLevelBuilder.Hero(), jody = RcSpeaker("Jody");
			var cleared = MobsCleared();
			SmartConditionWrapper InZone(string zone) => Condition<PlayerInZoneConditionWrapper>($"PlayerInZone_RC_{zone.Substring(3)}", "_zoneId", zone);
			DifficultyStage Bark(DifficultyStage stage, string name, params (DialogueSpeaker, string)[] lines)
			{
				stage.Dialogue = RcLines(name, lines);
				stage.DialogueAsBark = true;
				stage.DialogueDelay = 0.8f;
				return stage;
			}
			DifficultyStage Scene(D level) => Step(level, 0f, new[]
			{
				Condition<SceneOverConditionWrapper>($"SceneOver_{level}", p => p.FindPropertyRelative("_stage").intValue = (int)level),
			}, "");

			var stages = new List<DifficultyStage>
			{
				Scene(D.tutorial),
				QuotaOf(RcW1, 2f, 0.45f, cleared, "На голоса идут мертвецы. Отбейтесь"),
				Bark(QuotaOf(RcW2, 5f, 0.35f, cleared, "Держите улицу"), "Casings",
					(ray, "Гильзы ещё блестят. Кто бы это ни был, он ушёл недавно.")),
				Bark(QuotaOf(RcW3, 5f, 0.3f, cleared, "Держите улицу. Среди них солдаты"), "Shots",
					(jody, "Рэй, я слышу стрельбу. Это ты?"), (ray, "Не вся.")),
				Bark(Step(D.level4, 0f, new[] { InZone(RcSquareZone) }, "Ворота на площадь открыты. Узнайте, кто там стреляет"), "Bursts",
					(ray, "Короткие очереди, по три патрона. Заражённые так не стреляют."), (jody, "Значит, там люди. Это хорошо?"), (ray, "Спроси тех пятерых.")),
				Scene(D.level5),
				Bark(Step(D.level6, 1f, new[] { cleared }, "Ликвидаторы! Прячьтесь за бетонными клумбами"), "Cover",
					(ray, "Эти не лезут под пули. Прячутся и прикрывают друг друга."), (ray, "Бетонная клумба пулю держит. Значит, и мне подойдёт.")),
				Bark(Step(D.level7, 1f, new[] { cleared }, "С запада идёт второй отряд. Не стойте на открытом месте"), "Second",
					(jody, "Сколько их там?"), (ray, "Было двое. Теперь ещё трое, с запада.")),
				Bark(Step(D.level8, 3f, new[] { InZone(RcMedicZone) }, "Врач ещё жив. Подойдите к нему"), "Alive",
					(ray, "Врач шевелится. Он ещё жив.")),
				Scene(D.level9),
				QuotaOf(RcW4, 3f, 0.4f, cleared, "На стрельбу сбежался весь квартал. Отбейтесь"),
				Bark(Step(D.boss, 0f, new[] { InZone(RcExitZone) }, "Площадь зачищена. Уходите по западной дороге"), "Leave",
					(ray, "Иду к тебе. Журнал у меня."), (jody, "Рэй, они проверяют рукава. Свой никому не показывай.")),
				VenueKit.Finish(),
			};
			var config = Config($"{ConfigFolder}/{RcAssetName}.asset", stages, new Vector2(4f, 50f), new[] { "AR", "SMG", "Shotgun" }, System.Array.Empty<string>());
			SetField(config, "_startGun", RcLoad<GunConfig>("Assets/_Data/Weapons/ARConfig.asset"));
			SetField(config, "_startGunAmmo", 120);
			SetField(config, "_allowBloodPools", false); // a slippery pool in the fight for the planters
			SetField(config, "_allowBloodBlobs", false);
			EditorUtility.SetDirty(config);
			return config;
		}

		private static void RollCallScenes(Level l)
		{
			DialogueSpeaker ray = WinterLevelBuilder.Hero(), jody = RcSpeaker("Jody"), liquidator = RcSpeaker("Liquidator");
			var green = new Color(0.62f, 0.75f, 0.42f);
			// Two sides of the screen: against the liquidator on the right, against Ray (on the right himself) on the left.
			var medic = WinterLevelBuilder.Speaker(RcSpeakers + "Medic.asset", "Военврач", green, true);
			var ross = WinterLevelBuilder.Speaker(RcSpeakers + "MedicWounded.asset", "Капитан Росс", green, false);

			var root = Child(l.Root.transform, "Scenes");
			root.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			Transform Focus(string name, float x, float z)
			{
				var t = Child(root, name);
				t.position = V(x, z);
				return t;
			}

			// --- the doctor and the two who question him
			var controller = LiquidatorLevelBuilder.Controller("RollCallMedic", ("idle", CutsceneCharacters.Ray("Ray_Talk")),
				("fall", AllySoldierBuilder.ReadyClip("SoldierUCP@Death From Front Headshot")));
			var doctor = LiquidatorLevelBuilder.Unarmed(root, To3(RcMedic), -92f, controller, "Assets/_Prefabs/Npc/AllySoldier_NoHelmet.prefab");
			Armband(doctor.transform);
			var them = RcShooters.Select(p =>
			{
				var to = RcMedic - p;
				return LiquidatorLevelBuilder.Questioner(root, To3(p), Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg);
			}).ToArray();
			var trace = Stains(root, "DoctorBlood", (RcMedic.x + 1.1f, RcMedic.y, 2.3f, 1, 2, 40f));

			var flash = Primitive(PrimitiveType.Cube, "Flash", root, RcLoad<Material>($"{MaterialFolder}/Ball_LightGlow.mat"), To3(RcMedic), Quaternion.identity, Vector3.one * 0.14f);
			var glow = flash.AddComponent<Light>();
			glow.type = LightType.Point;
			glow.color = new Color(1f, 0.8f, 0.5f);
			glow.intensity = 20f;
			glow.range = 8f;
			flash.SetActive(false);
			var noise = Child(root, "Noise").gameObject.AddComponent<AudioSource>();
			noise.playOnAwake = false;

			var scenes = l.Root.AddComponent<LevelScenes>();
			SetField(scenes, "_gun", RcLoad<GunConfig>(LiquidatorBuilder.GunPath));
			SetField(scenes, "_flash", flash);
			SetField(scenes, "_noise", noise);
			SetField(scenes, "_shotClip", RcLoad<AudioClip>("Assets/_Sounds/ar_shot.mp3"));
			SetField(scenes, "_scenes", new[]
			{
				new LevelScenes.Scene
				{
					Stage = D.tutorial, Focus = Focus("WallFocus", RcWall.x, RcWall.y + 1f), Zoom = 0.55f, FaceFocus = true,
					Lines = RcLines("Wall",
						(ray, "Джоди, я нашёл солдат. Пятеро, у стены."),
						(jody, "Покусаны?"),
						(ray, "Ни одного укуса. Всех застрелили."),
						(jody, "Может, свои? Помнишь того, в жёлтой рубашке?"),
						(ray, "Свои забрали бы жетоны. А тут у каждого закатан левый рукав."),
						(jody, "Левый. Туда прививки колют."),
						(ray, "Кто-то проверил всех по очереди."),
						(jody, "Рэй, мертвецы рукава не закатывают."),
						(ray, "И в шеренгу не строят. В городе есть кто-то ещё.")),
					Back = RcLines("Company", (ray, "Потом договорим. На голоса уже идут.")),
				},
				new LevelScenes.Scene
				{
					Stage = D.level5, Focus = Focus("DoctorFocus", RcMedic.x - 1.6f, RcMedic.y), Zoom = 0.55f, FaceFocus = true,
					Victims = new[] { doctor }, Shooters = them, Traces = new[] { trace },
					Lines = RcLines("Question",
						(medic, "Не стреляйте! Я врач! Капитан Росс, медслужба!"),
						(liquidator, "Росс. Есть такой. Рукав."),
						(medic, "Вы из штаба? У меня в палатке раненые, их надо вывозить!"),
						(liquidator, "Раненых уже нет. Рукав, капитан.")),
					AfterShots = RcLines("Struck",
						(liquidator, "Росс. Вычёркивай. Палатки сжечь, журналы тоже."),
						(liquidator, "У ворот гражданский. Всё видел."),
						(liquidator, "Тогда и его.")),
					Back = RcLines("Orange",
						(ray, "Джоди, я их вижу. Оранжевые костюмы, автоматы и список."),
						(jody, "Рэй, уходи оттуда!"),
						(ray, "Поздно. Они меня тоже видят.")),
				},
				new LevelScenes.Scene
				{
					Stage = D.level9, Focus = Focus("RossFocus", RcMedic.x + 0.8f, RcMedic.y), Zoom = 0.5f, FaceFocus = true,
					Lines = RcLines("Ross",
						(ross, "Вы... не из них."),
						(ray, "Нет. Кто они?"),
						(ross, "Ликвидаторы. Проект «Сеятель» убирает за собой. Всех, кому кололи ту прививку. И всех, кто о ней знает."),
						(ray, "Мою девушку укусили. Вторую неделю держу её на своей плазме."),
						(ross, "Значит, вы привиты и у вас сработало. Тогда слушайте."),
						(ross, "Отсрочка не убивает вирус, она его усыпляет. Пропустите одну дозу, и второй раз он не уснёт."),
						(ray, "А вылечить её можно?"),
						(ross, "В журнале есть один случай. Полгода на плазме, без единого пропуска. Потом тело справилось само."),
						(ray, "Полгода. Столько крови во мне нет."),
						(ross, "На складе инженерной части есть запас. В холодной камере. Дозы держите на холоде, в тепле они портятся за час."),
						(ross, "Журнал... заберите. Они пришли за ним.")),
					Back = RcLines("Journal",
						(ray, "Джоди, ты слышала?"),
						(jody, "Полгода без пропусков. Рэй, я таблетки от аллергии через день забывала."),
						(ray, "Я напомню."),
						(jody, "Он сказал: «справилось само». То есть я могу выздороветь."),
						(ray, "Это один случай, Джоди."),
						(jody, "Один — это не ноль. Забирай журнал и выбирайся, я завожу дом.")),
				},
			});
		}

		// ================================================================== the level

		private static GameObject RollCallLevel(LevelConfig config, GameObject gate, GameObject planter)
		{
			_spawnCounter = 0;
			ResetDoorChecks();
			_fenceEnds.Clear();
			var l = Begin(RcName, _asphalt, RcStreet, RcSquare, RcWestRoad);
			var paint = new GroundPainter();
			var buildings = Child(l.Root.transform, "Buildings");
			var decor = new GameObject("Decor_Temp").transform;
			var street = MobsFor(RcW1, RcW2, RcW3);
			var square = MobsFor(RcW4);

			RollCallBlocks(l, buildings, street, square);

			// The fence between the street and the square, the gate in the middle.
			ChainFenceGaps(decor, l.Walls, new Vector2(-58f, -12f), new Vector2(-58f, 12f), FenceH, GateW + 0.2f, 12f);
			var gates = Child(l.Root.transform, "Gates");
			Gate(gate, gates, "Gate_Square", V(-58f, 0f), 90f, "rc_g_square", LevelGate.OpenMode.OnStage, D.level4, null,
				"Ворота на площадь открыты", RcSquareZone, "Ворота за спиной закрылись");
			Gate(gate, gates, "Gate_West", To3(RcExitGate), 90f, "rc_g_exit", LevelGate.OpenMode.OnStage, D.boss, null, "Западная дорога открыта", null, null);

			Barricade(l, decor, new Vector2(-106f, 26f), new Vector2(-106f, 4f), Vector2.left, "BarW", square, GateW * 0.5f + 0.2f,
				"Humvee_Olive", "Truck_Hazmat", "Humvee_Olive");
			ArmyBlock(l, decor, "Checkpoint", 0f, -11f, 11f, 0f);
			RollCallStreet(l, decor);
			RollCallSquare(l, planter);
			ShotSoldiers(l);
			RollCallScenes(l);
			RollCallMission(l);
			RollCallGround(l, paint);

			int blocked = CheckDoorClearance(1.6f, l.Props, l.Walls, l.Mission, gates, buildings, decor);
			Debug.Log($"{Log} Roll call: mob door clearance — {(blocked == 0 ? "all clear" : blocked + " door(s) blocked, see warnings")}.");
			Combine(decor.gameObject, l.Root.transform, $"{RcName}_Decor", castShadows: true);
			paint.Build(l.Root.transform, $"{RcName}_Paint");
			return VenueKit.Finish(l, config, V(-6f, -1f), -110f, RcPrefabPath);
		}

		private static void RollCallBlocks(Level l, Transform parent, MobEntry[] street, MobEntry[] square)
		{
			_bldSeed = 200;
			var list = new List<Bld>
			{
				// --- the street: one storey on the camera's side, tall ones across.
				B("St_N1", R(-20f, 0f, 12f, 26f), 1, _brickSlate).Back(Side.NZ).MobDoor(Side.NZ, -13f, "St", street),
				B("St_N2", R(-40f, -20f, 12f, 26f), 1, _brickRed).Back(Side.NZ).MobDoor(Side.NZ, -27f, "St", street).MobDoor(Side.NZ, -36f, "St", street, tall: true),
				B("St_N3", R(-58f, -40f, 12f, 26f), 1, _brickTan, _trimDark).Back(Side.NZ).MobDoor(Side.NZ, -46f, "St", street),
				B("St_S1", R(-11f, 0f, -26f, -12f), 2, _brickRed).Shop(Side.PZ, 4, _awnBlue),
				// A blank wall: here they were shot.
				B("St_S2", R(-31f, -11f, -26f, -12f), 2, _brickCream, _trimDark).Stencil(Side.PZ, 1, -20.6f, 5.6f, 9f),
				B("St_S3", R(-43f, -31f, -26f, -12f), 3, _brickSlate).Shop(Side.PZ, 9, _awnCream).MobDoor(Side.PZ, -39f, "St", street, tall: true),
				// One storey: the square's south arm lies behind it, up the screen.
				B("St_S4", R(-58f, -43f, -26f, -12f), 1, _brickRed).Back(Side.PZ).MobDoor(Side.PZ, -52f, "St", street),

				// --- the square.
				B("Sq_N1", R(-82f, -58f, 26f, 40f), 1, _brickCream, _trimDark).Back(Side.NZ).MobDoor(Side.NZ, -66f, "Sq", square).MobDoor(Side.NZ, -76f, "Sq", square, tall: true),
				B("Sq_N2", R(-106f, -82f, 26f, 40f), 1, _brickSage).Back(Side.NZ).MobDoor(Side.NZ, -90f, "Sq", square),
				B("Sq_S1", R(-74f, -56f, -42f, -26f), 2, _brickRed).Shop(Side.PZ, 2, _awnRed).MobDoor(Side.PZ, -70f, "Sq", square),
				B("Sq_S2", R(-90f, -74f, -42f, -26f), 3, _brickTan, _trimDark).Shop(Side.PZ, 8, _awnGreen).MobDoor(Side.PZ, -86f, "Sq", square, tall: true),
				B("Sq_S3", R(-106f, -90f, -42f, -26f), 2, _brickSlate).Shop(Side.PZ, 5, _awnBlue),
				B("Sq_Pharmacy", R(-126f, -106f, -26f, 3f), 3, _brickCream, _trimDark).Shop(Side.PX, 1, _awnBlue).MobDoor(Side.PX, -1f, "Sq", square),
			};
			foreach (var b in list)
				Building(l, parent, b);

			foreach (var b in new[]
			         {
				         B("BG_W_N", R(-140f, -114.5f, 27f, 42f), 1, _brickRed),
				         B("BG_W_S", R(-152f, -127f, -20f, 3f), 2, _brickSage).Shop(Side.PZ, 6, _awnGreen),
				         B("BG_SW", R(-128f, -107f, -44f, -27f), 2, _brickRed).Back(Side.PZ),
				         B("BG_S", R(-54f, -14f, -44f, -28f), 3, _brickCream, _trimDark),
				         B("BG_E_S", R(2f, 26f, -30f, -12f), 1, _brickSlate).Back(Side.PX),
				         B("BG_E_N", R(2f, 26f, 12f, 28f), 1, _brickRed),
			         })
			{
				b.Solid = false;
				Building(l, parent, b);
			}
		}

		private static void RollCallStreet(Level l, Transform decor)
		{
			var bags = Child(l.Props, "Sandbags");
			SandbagNest(decor, bags, new Vector2(-37f, 1f), Vector2.right, 5f);
			Sandbags(decor, bags, new Vector2(-50f, -5f), 0f, 4f);
			var cars = Child(l.Props, "Vehicles");
			foreach (var (n, x, z, yaw) in new[] { ("Sedan_Red", -13f, 6.4f, 86f), ("Humvee_Olive", -28f, 5.6f, 100f), ("Mrap_Wreck", -46f, 5f, 72f), ("Pickup_Teal", -33.5f, -6.3f, -84f) })
				TunnelLevelBuilder.Car(cars, n, x, z, yaw);
			var props = Child(l.Props, "Street");
			var lamp = RcLoad<GameObject>($"{SuburbFolder}/Prop_StreetLamp.prefab");
			foreach (var (x, z, yaw) in new[] { (-31.5f, -9.45f, 0f), (-9f, -9.45f, 0f), (-20f, 9.45f, 180f), (-55f, 9.45f, 180f), (-62f, -24.5f, 0f), (-90f, -24.5f, 0f) })
				Place(props, lamp, V(x, z), yaw);
			Place(props, RcLoad<GameObject>($"{SuburbFolder}/Prop_TrashCans.prefab"), V(-41.5f, 10.8f), 0f);
			DumpsterBuilder.Place(Child(l.Props, "Dumpsters"), V(-46f, -10.8f), 0f, "Dumpster_Street");
			Crates(l.Props, (-4.5f, 10.4f), (-22f, 10.4f), (-56.4f, -10.4f), (-60f, 24.4f), (-104.4f, -24.4f));
		}

		// The planters are the cover on the square, for both sides; the cars of the aid station help.
		private static void RollCallSquare(Level l, GameObject planter)
		{
			var covers = Child(l.Root.transform, "Covers");
			var planters = Child(l.Props, "Planters");
			foreach (var (x, z, yaw) in new[]
			         {
				         (-64f, 7f, 0f), (-64.5f, -7f, 0f), (-70.5f, 13f, 0f), (-71f, 1f, 0f), (-70.5f, -13.5f, 0f), (-77f, 7.8f, 0f), (-77.5f, -4.5f, 0f), (-77f, 19f, 0f),
				         (-83.5f, 12.5f, 0f), (-84f, -5f, 0f), (-84f, -15f, 0f), (-91f, -1.8f, 0f), (-91f, 9.6f, 0f), (-91f, 19.5f, 0f), (-97.5f, 3.8f, 0f), (-97.5f, 14.5f, 0f),
			         })
			{
				var p = Place(planters, planter, V(x, z), yaw);
				LiquidatorProbeBuilder.CoverAround(covers, p.transform, Vector3.up * (PlanterSize.y * 0.5f), PlanterSize);
			}
			var cars = Child(l.Props, "AidStation");
			foreach (var (n, x, z, yaw) in new[] { ("Truck_Hazmat", -92f, -19f, 92f), ("Humvee_Olive", -76f, -20.5f, 70f), ("Mrap_Tan", -65f, 19.5f, 12f) })
			{
				var car = TunnelLevelBuilder.Car(cars, n, x, z, yaw);
				if (car.TryGetComponent<NavMeshObstacle>(out var box))
					LiquidatorProbeBuilder.CoverAround(covers, car.transform, box.center, box.size);
			}
			var tent = RcLoad<GameObject>($"{SuburbFolder}/Prop_HazmatTent.prefab");
			Place(cars, tent, V(-101.5f, -17f), 90f);
			Place(cars, tent, V(-101.5f, -9.5f), 90f);
			Place(cars, RcLoad<GameObject>($"{SuburbFolder}/Prop_HazmatBags.prefab"), V(-96.5f, -13f), 40f);

			var posts = Child(l.Root.transform, "Liquidators");
			var rifleman = RcLoad<LiquidatorConfig>(LiquidatorBuilder.ConfigPath);
			void Post(Vector2 at, float yaw, D stage)
			{
				var post = Child(posts, "Post_" + stage);
				post.SetPositionAndRotation(To3(at), Quaternion.Euler(0f, yaw, 0f));
				var p = post.gameObject.AddComponent<LiquidatorPost>();
				SetField(p, "_config", rifleman);
				SetField(p, "_stage", stage);
				SetField(p, "_until", stage);
				SetField(p, "_alerted", true);
			}
			// The two of the scene, from where they stood; then three through the road block.
			foreach (var p in RcShooters)
				Post(p, 95f, D.level6);
			foreach (float z in new[] { 9.5f, 15f, 20.5f })
				Post(new Vector2(-110.3f, z), 90f, D.level7);
		}

		private static void RollCallMission(Level l)
		{
			Zone(l.Mission, RcSquareZone, V(-64.5f, 0f), new Vector3(8f, 2f, 22f));
			Zone(l.Mission, RcMedicZone, V(RcMedic.x + 0.5f, RcMedic.y), new Vector3(6f, 2f, 6f));
			var exit = V(RcExitGate.x - 8f, RcExitGate.y);
			Zone(l.Mission, RcExitZone, exit, new Vector3(8f, 2f, 20f));
			Primitive(PrimitiveType.Cylinder, "ExitMarker", l.Mission, _exitMark, exit + Vector3.up * 0.03f, Quaternion.identity, new Vector3(4f, 0.01f, 4f))
				.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var marker = RcLoad<GameObject>(MarkerArrowPath);
			TutorialLevelBuilder.Marker(marker, l.Mission, D.level4, V(-58f, 0f));
			TutorialLevelBuilder.Marker(marker, l.Mission, D.level8, To3(RcMedic));
			TutorialLevelBuilder.Marker(marker, l.Mission, D.boss, V(RcExitGate.x + 2f, RcExitGate.y));

			void Loot(string name, float x, float z, D stage, float spread, params PossibleLoot[] loot) => StageLootPoint(l.Loot, name, V(x, z), stage, spread, loot);
			Loot("Start", -9f, 1.5f, D.level1, 1.2f, Ammo(Caliber.Cal556, 40), Grenade());
			Loot("Wave2", -24f, 0f, D.level2, 1.5f, Ammo(Caliber.None, 60), Health(35));
			Loot("Wave3", -41f, -4f, D.level3, 1.5f, Ammo(Caliber.None, 70), Health(35), Grenade(), Grenade());
			Loot("Gate", -53.5f, 0f, D.level4, 1.5f, Weapon("AR"), Ammo(Caliber.Cal556, 90), Health(50));
			Loot("Square1", -67.5f, 7f, D.level6, 0.9f, Bonus("shield"), Grenade());
			Loot("Square2", -74f, -7f, D.level7, 1.3f, Ammo(Caliber.Cal556, 90), Health(50), Grenade());
			Loot("Square2b", -80.5f, 15.5f, D.level7, 0.9f, Ammo(Caliber.None, 60), Bonus("shield"));
			Loot("AidStation", -96f, -7f, D.level8, 1.5f, Health(50), Health(40), Ammo(Caliber.None, 90), Grenade());
			Loot("LastWave", -80f, 1f, D.level10, 1.6f, Ammo(Caliber.None, 90), Grenade(), Grenade());
			foreach (var p in new[] { V(-10f, -2f), V(-25f, -2f), V(-42f, 1f), V(-54f, 3f), V(-67f, -3f), V(-74f, 14f), V(-80f, -10f), V(-94f, 7f), V(-88f, 16f), V(-97f, -4f) })
				FallbackPoint(l, p);
		}

		private static void RollCallGround(Level l, GroundPainter paint)
		{
			var plane = Primitive(PrimitiveType.Cube, "GroundPlane", l.Root.transform, _asphalt, new Vector3(-60f, FloorY - 0.06f, 0f), Quaternion.identity, new Vector3(280f, 0.02f, 200f));
			plane.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var r = plane.GetComponent<MeshRenderer>();
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.renderingLayerMask = FloorRenderingLayers;
			StreetPaint(paint, RcStreet.xMin, RcStreet.xMax, RcStreet.yMin, RcStreet.yMax, 4.5f);
			StreetPaint(paint, 1f, 26f, -12f, 12f, 0f);
			StreetPaint(paint, -170f, -114f, 4f, 26f, 0f);
			Manhole(paint, -22f, 3f);
			Manhole(paint, -48f, -2f);
			CurbGrate(paint, -16f, 9f, 0f);
			CurbGrate(paint, -40f, -9f, 0f);
			// The square: paved, big slabs with stone joints, a kerb round it.
			const float x0 = -104f, x1 = -60f, z0 = -24.5f, z1 = 24.5f;
			paint.Rect(_sidewalk, LySidewalk, x0, x1, z0, z1);
			for (float x = x0 + 5.5f; x < x1 - 1f; x += 5.5f)
				paint.Rect(_curb, LyCurb, x - 0.05f, x + 0.05f, z0, z1);
			for (float z = z0 + 7f; z < z1 - 1f; z += 7f)
				paint.Rect(_curb, LyCurb + 0.004f, x0, x1, z - 0.05f, z + 0.05f);
			foreach (float x in new[] { x0, x1 })
				paint.Rect(_curb, LyCurb, x - 0.12f, x + 0.12f, z0, z1);
			foreach (float z in new[] { z0, z1 })
				paint.Rect(_curb, LyCurb, x0, x1, z - 0.12f, z + 0.12f);
		}

		// ================================================================== the shot soldiers

		private static void ShotSoldiers(Level l)
		{
			var root = Child(l.Props, "ShotSoldiers");
			root.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			var bodies = new[]
			{
				DeadSoldier("SoldierUCP@Death From The Back", RcName + "_Dead_0"),
				DeadSoldier("SoldierUCP@Death From Front Headshot", RcName + "_Dead_1"),
			};
			const float ground = LySidewalk + 0.02f;
			void Lay(int kind, float x, float z, float yaw)
			{
				var (mesh, materials) = bodies[kind];
				var body = Child(root, "Soldier");
				body.SetPositionAndRotation(V(x, z) + Vector3.up * ground, Quaternion.Euler(0f, yaw, 0f));
				body.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
				var r = body.gameObject.AddComponent<MeshRenderer>();
				r.sharedMaterials = materials;
				r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			}
			var stains = new List<(float, float, float, int, int, float)>();
			var turns = new[] { 184f, 171f, 193f, 178f, 166f };
			for (int i = 0; i < 5; i++)
			{
				float x = RcWall.x + (i - 2) * 1.75f;
				bool faceUp = i is 1 or 3; // the bare arm shows
				Lay(faceUp ? 1 : 0, x, RcWall.y + (i % 2) * 0.15f, faceUp ? 14f - i * 6f : turns[i]);
				stains.Add((x + 0.1f, RcWall.y - 0.5f, 1.9f + (i % 3) * 0.2f, i % 4, i % 2 == 0 ? 2 : 0, i * 67f));
			}
			// Two more by the tents of the aid station.
			Lay(1, -97.4f, -18.4f, 60f);
			Lay(0, -98.2f, -6.6f, 250f);
			stains.Add((-97.4f, -18.4f, 2f, 1, 2, 20f));
			stains.Add((-98.2f, -6.6f, 2.1f, 2, 2, 140f));
			Stains(root, RcName + "_Blood", stains.ToArray());

			for (int i = 0; i < 12; i++)
				BulletMarks.Hole(root, new Vector3(RcWall.x - 4.2f + i * 0.76f, FloorY + 1.05f + (i * 5 % 7) * 0.13f, -12f), Vector3.forward, i);
			for (int i = 0; i < 3; i++)
				BulletMarks.Scatter(root, BulletMarks.Rifle, V(RcWall.x - 3f + i * 2.8f, -5.6f + (i % 2) * 0.5f) + Vector3.up * 0.01f, i * 70f);
		}

		// The last frame of a death clip as one plain mesh on y 0, the pivot under its middle; the left sleeve is rolled up.
		private static (Mesh mesh, Material[] materials) DeadSoldier(string clip, string name)
		{
			var actor = LiquidatorLevelBuilder.Unarmed(null, Vector3.zero, 0f, null);
			var root = actor.transform.root.gameObject;
			try
			{
				var fall = AllySoldierBuilder.ReadyClip(clip);
				fall.SampleAnimation(actor.gameObject, fall.length);
				RollSleeve(root.transform);
				var parts = new List<CombineInstance>();
				var materials = new List<Material>();
				foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
				{
					var baked = new Mesh();
					skin.BakeMesh(baked, true);
					for (int s = 0; s < baked.subMeshCount; s++)
					{
						parts.Add(new CombineInstance { mesh = baked, subMeshIndex = s, transform = skin.transform.localToWorldMatrix });
						materials.Add(skin.sharedMaterials[Mathf.Min(s, skin.sharedMaterials.Length - 1)]);
					}
				}
				foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
					if (filter.transform.parent.name == "Sleeve")
					{
						parts.Add(new CombineInstance { mesh = filter.sharedMesh, transform = filter.transform.localToWorldMatrix });
						materials.Add(filter.GetComponent<MeshRenderer>().sharedMaterial);
					}
				var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
				mesh.CombineMeshes(parts.ToArray(), false, true);
				foreach (var baked in parts.Select(p => p.mesh).Distinct())
					if (!AssetDatabase.Contains(baked))
						Object.DestroyImmediate(baked);
				mesh.RecalculateBounds();
				var b = mesh.bounds;
				var shift = new Vector3(b.center.x, b.min.y + 0.02f, b.center.z);
				mesh.vertices = mesh.vertices.Select(v => v - shift).ToArray();
				mesh.RecalculateBounds();
				Debug.Log($"{Log} {name}: {mesh.vertexCount} vertices, size {mesh.bounds.size}.");
				return (SuburbBuilder.SaveMesh(mesh, $"{MeshFolder}/{name}.asset"), materials.ToArray());
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		// The left forearm bare and a cuff at the elbow: somebody looked for the mark of the shot.
		private static void RollSleeve(Transform man)
		{
			Transform Bone(string end) => man.GetComponentsInChildren<Transform>().First(b => b.name.EndsWith(end));
			Vector3 elbow = Bone("LeftForeArm").position, wrist = Bone("LeftHand").position;
			var sleeve = Child(man, "Sleeve");
			sleeve.position = elbow;
			sleeve.rotation = Quaternion.FromToRotation(Vector3.up, wrist - elbow);
			sleeve.localScale = new Vector3(1f / man.lossyScale.x, 1f / man.lossyScale.y, 1f / man.lossyScale.z);
			float length = (wrist - elbow).magnitude;
			Primitive(PrimitiveType.Cylinder, "Arm", sleeve, Mat("RollCall_Skin", new Color(0.78f, 0.55f, 0.43f), 0f, 0.25f), Vector3.up * (length * 0.55f),
				Quaternion.identity, new Vector3(0.125f, length * 0.45f, 0.125f));
			Primitive(PrimitiveType.Cylinder, "Cuff", sleeve, Mat("RollCall_Cuff", new Color(0.42f, 0.43f, 0.38f), 0f, 0.1f), Vector3.up * (length * 0.12f),
				Quaternion.identity, new Vector3(0.17f, 0.045f, 0.17f));
		}

		// Blood on the ground as quads of the stain atlas (4 × 4) in one mesh, above the paving. See TunnelLevelBuilder.BuildBlood.
		private static GameObject Stains(Transform parent, string name, params (float x, float z, float size, int column, int row, float yaw)[] stains)
		{
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			foreach (var (x, z, size, column, row, yaw) in stains)
			{
				var turn = Quaternion.Euler(0f, yaw, 0f);
				int first = v.Count;
				foreach (var (a, b) in new[] { (-0.5f, -0.5f), (-0.5f, 0.5f), (0.5f, 0.5f), (0.5f, -0.5f) })
				{
					v.Add(V(x, z) + Vector3.up * (LyCurb + 0.012f + first * 0.0002f) + turn * new Vector3(a, 0f, b) * size);
					uv.Add(new Vector2((column + 0.5f + a) * 0.25f, (3 - row + 0.5f + b) * 0.25f));
				}
				t.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
			}
			var mesh = new Mesh { name = name };
			mesh.SetVertices(v);
			mesh.SetNormals(Enumerable.Repeat(Vector3.up, v.Count).ToList());
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateBounds();
			string file = name.StartsWith(RcName) ? name : $"{RcName}_{name}";
			var go = Child(parent, name).gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(mesh, $"{MeshFolder}/{file}.asset");
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = TunnelLevelBuilder.BloodMaterial();
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			return go;
		}

		// A white band with a red cross on both upper arms: the doctor is told apart from above.
		private static void Armband(Transform man)
		{
			Material white = RcLoad<Material>($"{MaterialFolder}/Town_LineWhite.mat"), red = Mat("RollCall_RedCross", new Color(0.8f, 0.05f, 0.04f), 0f, 0.2f);
			foreach (string side in new[] { "LeftArm", "RightArm" })
			{
				var arm = man.GetComponentsInChildren<Transform>().FirstOrDefault(b => b.name.EndsWith(side));
				var elbow = man.GetComponentsInChildren<Transform>().FirstOrDefault(b => b.name.EndsWith(side.Replace("Arm", "ForeArm")));
				if (arm == null || elbow == null)
				{
					Debug.LogWarning($"{Log} No {side} bone for the armband.");
					continue;
				}
				var band = Child(arm, "Armband");
				band.position = Vector3.Lerp(arm.position, elbow.position, 0.5f);
				band.rotation = Quaternion.FromToRotation(Vector3.up, elbow.position - arm.position);
				band.localScale = Vector3.one / arm.lossyScale.x; // metres
				Primitive(PrimitiveType.Cylinder, "Band", band, white, Vector3.zero, Quaternion.identity, new Vector3(0.2f, 0.065f, 0.2f));
				for (int i = 0; i < 4; i++)
				{
					var turn = Quaternion.Euler(0f, i * 90f, 0f);
					Primitive(PrimitiveType.Cube, "Cross", band, red, turn * Vector3.forward * 0.1f, turn, new Vector3(0.09f, 0.03f, 0.012f));
					Primitive(PrimitiveType.Cube, "Cross", band, red, turn * Vector3.forward * 0.1f, turn, new Vector3(0.03f, 0.09f, 0.012f));
				}
			}
		}

		// ================================================================== the planter

		/// <summary>
		/// The cover of the square: a concrete street planter with a clipped shrub and flowers, 3.1 m long (across the line of fire), 1.3 m high.
		/// Stops bullets and carves, both sides hide behind it. One baked mesh.
		/// </summary>
		private static GameObject BuildPlanterPrefab() => SavePrefab(PlanterPath, root =>
		{
			Solid(root, Vector3.up * (PlanterSize.y * 0.5f), PlanterSize, blocksBullets: true);
			Material hedge = RcLoad<Material>("Assets/_Materials/Suburb/Suburb_Hedge.mat"), top = RcLoad<Material>("Assets/_Materials/Suburb/Suburb_HedgeTop.mat"),
				red = Mat("Planter_FlowerRed", new Color(0.85f, 0.16f, 0.14f), 0f, 0.15f), yellow = Mat("Planter_FlowerYellow", new Color(0.95f, 0.75f, 0.18f), 0f, 0.15f);
			var temp = new GameObject("Temp");
			void Box(Material m, Vector3 at, Vector3 size, float yaw = 0f) =>
				Primitive(PrimitiveType.Cube, "Part", temp.transform, m, at, Quaternion.Euler(0f, yaw, 0f), size);
			Box(_curb, new Vector3(0f, 0.06f, 0f), new Vector3(0.86f, 0.12f, 2.86f));     // the shadow gap at the ground
			Box(_jersey, new Vector3(0f, 0.48f, 0f), new Vector3(1f, 0.76f, 3f));
			foreach (float x in new[] { -0.49f, 0.49f })                                      // a light rim, 12 cm wide
				Box(_curb, new Vector3(x, 0.93f, 0f), new Vector3(0.12f, 0.16f, 3.1f));
			foreach (float z in new[] { -1.49f, 1.49f })
				Box(_curb, new Vector3(0f, 0.93f, z), new Vector3(0.86f, 0.16f, 0.12f));
			for (int i = 0; i < 5; i++)
			{
				float z = -1.12f + i * 0.56f, h = i % 2 == 0 ? 0.32f : 0.24f;
				Box(hedge, new Vector3(0f, 0.9f + h * 0.5f, z), new Vector3(0.8f, h, 0.57f));
				Box(top, new Vector3(0f, 0.9f + h, z), new Vector3(0.7f, 0.05f, 0.48f), (i - 2) * 2f);
			}
			for (int i = 0; i < 14; i++)
				Box(i % 3 == 0 ? yellow : red, new Vector3((i * 5 % 7 - 3) * 0.1f, (i * 3 % 5) % 2 == 0 ? 1.24f : 1.2f, -1.3f + i * 0.2f), Vector3.one * 0.11f, i * 31f);
			Combine(temp, root.transform, "StreetPlanter_Mesh", true);
		});
	}
}
