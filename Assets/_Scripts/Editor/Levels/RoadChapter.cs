using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Campaign level "Колонна" — Tools ▸ Crowds ▸ Levels ▸ Build Convoy. A blocked entry road of the highway: the motorhome hides
	/// behind the pines, an army column passes with soldiers on foot (<see cref="ConvoyTraffic"/>), one of them shoots the bitten fisherman, and the player
	/// holds out on the grass by a house until the last truck is gone. The highway and its far side are scenery. +Z = the way the
	/// column goes, −X = the far side (up on the screen). See Docs/RoadChapter.md.
	/// </summary>
	public static partial class RoadChapter
	{
		private const string Name = "Level_Convoy";
		private const string LevelPath = LevelFolder + "/" + Name + ".prefab";

		// The play area, the highway (asphalt) and the patrolled shoulder.
		private const float X0 = -4f, X1 = 30f, Z0 = -34f, Z1 = 30f;
		private const float RoadX0 = -22f, RoadX1 = -9f, RailX = -4.6f, ShoulderX = -6.5f;
		private const float EntryHalf = 4f;                 // the entry road runs along z = 0
		private const float GapW = 4f, ApronDepth = 5f, FenceH = 2f;
		private static readonly Vector2 HousePlace = new(13.5f, -20f), PickupPlace = new(7f, 9f), VanPlace = new(25f, 14.5f);
		private const float PickupYaw = -30f;

		private static T Get<T>(string p) where T : Object => AssetDatabase.LoadAssetAtPath<T>(p) ?? throw new System.Exception(p);
		private static Material Surface(string name) => Get<Material>($"{MaterialFolder}/{name}.mat");
		private static GameObject Box(Transform root, string name, Material mat, Vector3 at, Vector3 size) =>
			Primitive(PrimitiveType.Cube, name, root, mat, at, Quaternion.identity, size);

		// A prefab as a picture: without physics, navigation and the mob's brain.
		internal static Transform Visual(string path, Transform parent, Vector3 p, float yaw = 0f)
		{
			var go = Object.Instantiate(Get<GameObject>(path), parent);
			go.name = System.IO.Path.GetFileNameWithoutExtension(path);
			go.transform.SetLocalPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
			foreach (var c in go.GetComponentsInChildren<Component>(true))
				if (c is Collider or NavMeshAgent or NavMeshObstacle or BulletBlocker or Rigidbody or Mob or CutsceneActor)
					Object.DestroyImmediate(c);
			go.SetActive(true);
			return go.transform;
		}

		public static void BuildAdTest()
		{
			Build();
			AndroidBuild.BuildFromCommandLine();
		}

		[MenuItem("Tools/Crowds/Levels/Build Convoy")]
		public static void Build()
		{
			Init();
			TownLevelBuilder.PrepareFences();
			_spawnCounter = 0;
			var l = Begin(Name, Surface("Trailer_Grass"), Rect.MinMaxRect(X0, Z0, X1, Z1));
			BuildGround(l);
			BuildRoadBlock(l);
			BuildFences(l);
			BuildHouse(l);
			BuildPines(l);
			BuildSpawns(l);
			BuildTraffic(l);

			var config = Config($"{ConfigFolder}/{Name}.asset", Stages(l), new Vector2(5f, 70f), new[] { "Pistol", "SMG", "Shotgun" }, new[] { "speedup" });
			foreach (var p in new[] { V(3f, -10f), V(13f, 4f), V(24f, -5f), V(24f, -24f), V(3f, 20f), V(15f, 22f) })
				FallbackPoint(l, p);
			Finish(l, config, V(22.5f, 7.5f), -90f, LevelPath);
			Definition(Get<GameObject>(LevelPath), Name, "Колонна");
			AssetDatabase.SaveAssets();
			LevelRenderOptimizer.Optimize(LevelPath);
			FootstepSurfaceBaker.Bake(LevelPath);
			CampaignShots.Shot("Convoy", -3f, 1f, 20f, 38f);
			AssetDatabase.Refresh();
			CampaignSetup.Apply();
		}

		// ================================================================== stages

		private static List<DifficultyStage> Stages(Level l)
		{
			var ray = WinterLevelBuilder.Hero();
			var jody = Get<DialogueSpeaker>("Assets/_Data/Dialogues/Speaker_Jody.asset");
			DialogueConfig Talk(string name, params (DialogueSpeaker, string)[] lines) =>
				WinterLevelBuilder.Dialogue($"Assets/_Data/Dialogues/{name}.asset", lines);
			DifficultyStage Reach(DifficultyLevel level, string id, Vector3 at, Vector3 size, string objective)
			{
				Zone(l.Mission, id, at, size);
				return Step(level, 0f, new[] { Condition<PlayerInZoneConditionWrapper>("Convoy_" + id, "_zoneId", id) }, objective);
			}

			var start = Reach(DifficultyLevel.tutorial, "Lookout", V(-0.5f, 0f), new Vector3(7f, 3f, 9f), "Идите к въезду на шоссе");
			start.DialogueDelay = 0.5f;
			start.Dialogue = Talk("Convoy_Entry",
				(jody, "Вон он, наш въезд на шоссе. И его, конечно, перегородили."),
				(ray, "Барьеры раздвинем. Но сначала пропустим вот этих. Слышишь? Целая колонна."),
				(ray, "Дом на колёсах постоит за соснами. С дороги его не видно."));

			var scene = Breather(DifficultyLevel.level1, 16f, "Не высовывайтесь. Ждите, пока пройдёт колонна");
			scene.ShowTimer = false;
			scene.DialogueDelay = 5f;
			scene.DialogueAsBark = true;
			scene.Dialogue = Talk("Convoy_Jody", (jody, "Может, просто попросим у них ещё ампулку?"));

			var reply = Breather(DifficultyLevel.level2, 4f, "Ждите, пока пройдёт колонна");
			reply.ShowTimer = false;
			reply.Dialogue = Talk("Convoy_Roof",
				(ray, "Думаю, про твой укус им лучше не говорить."),
				(jody, "Ага. Я уже передумала."),
				(jody, "Полезу на пикап, посмотрю, где у них хвост. А ты встречай гостей: выстрел слышали все."));

			var badges = Quota(DifficultyLevel.level5, 4f, 0.45f, MobsCleared(), "Волна 3 из 4. Осторожно, стрелки у дома",
				("GunnerBare", 4), ("Slow", 12), ("Fast", 6));
			badges.NearMobId = "GunnerBare";
			badges.NearMobDistance = 15f;
			badges.NearMobDialogue = Talk("Convoy_Deputies",
				(ray, "Помощники шерифа. Мёртвые. И стреляют!"),
				(ray, "Кусаться, значит, уже не модно."));

			var leave = Reach(DifficultyLevel.level7, "Van", V(22f, 13f), new Vector3(16f, 3f, 20f), "Колонна прошла. Возвращайтесь к дому на колёсах");
			leave.DifficultyTimer = leave.RestTime = 6f; // the wave may end inside this wide zone: Jody still has to get home
			leave.DialogueAsBark = true;
			leave.DialogueDelay = 0.5f;
			leave.Dialogue = Talk("Convoy_Tail", (jody, "Хвост прошёл! Шоссе наше."), (ray, "Заводи. Барьеры я беру на бампер."));

			StageLootPoint(l.Loot, "Supplies", V(4f, -3f), DifficultyLevel.level3, 1f, Ammo(Caliber.Mm9, 60), Grenade());
			StageLootPoint(l.Loot, "Break1", V(11f, 1f), DifficultyLevel.level4, 1.2f, Weapon("Shotgun"), Ammo(Caliber.Gauge12, 20), Ammo(Caliber.Mm9, 40), Health(25));
			StageLootPoint(l.Loot, "Break2", V(12f, -5f), DifficultyLevel.level5, 1.2f, Ammo(Caliber.Gauge12, 16), Ammo(Caliber.Mm9, 60), Health(35));
			StageLootPoint(l.Loot, "Break3", V(13f, 3f), DifficultyLevel.level6, 1.2f, Ammo(Caliber.Gauge12, 24), Ammo(Caliber.Mm9, 60), Health(35), Grenade());

			return new List<DifficultyStage>
			{
				start, scene, reply,
				Quota(DifficultyLevel.level3, 2f, 0.5f, MobsCleared(), "Продержитесь, пока идёт колонна. Волна 1 из 4", ("Slow", 14), ("Fast", 6)),
				Quota(DifficultyLevel.level4, 4f, 0.45f, MobsCleared(), "Волна 2 из 4", ("Slow", 16), ("Fast", 10)),
				badges,
				Quota(DifficultyLevel.level6, 4f, 0.4f, MobsCleared(), "Последняя волна. Хвост колонны уже виден", ("Slow", 16), ("Fast", 14), ("GunnerBare", 3), ("Fatman", 2)),
				leave, VenueKit.Finish(),
			};
		}

		// ================================================================== ground, road

		private static void BuildGround(Level l)
		{
			var random = new System.Random(4077);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			Material grass = Surface("Trailer_Grass"), far = Surface("Trailer_GrassFar"), dark = Surface("Trailer_GrassDark"), gravel = Surface("Trailer_Gravel"),
				asphalt = Surface("Tunnel_Asphalt"), white = Surface("Town_LineWhite"), soil = Surface("Trailer_Soil");
			var g = new GroundPainter();
			// Around the floor (its own mesh), one step down.
			g.Rect(grass, -0.04f, -70f, 90f, -120f, 120f);
			g.Rect(gravel, 0.012f, RoadX1, RoadX1 + 3.6f, -110f, 110f);
			g.Rect(gravel, 0.012f, RoadX0 - 3f, RoadX0, -110f, 110f);
			g.Rect(asphalt, 0.026f, RoadX0, RoadX1, -110f, 110f);
			foreach (float x in new[] { RoadX0 + 0.4f, RoadX1 - 0.4f })
				g.Rect(white, 0.038f, x - 0.07f, x + 0.07f, -110f, 110f);
			float middle = (RoadX0 + RoadX1) * 0.5f;
			for (float z = -108f; z < 108f; z += 7f)
				g.Rect(white, 0.038f, middle - 0.07f, middle + 0.07f, z, z + 3f);
			// The entry: widens into the highway.
			g.Rect(asphalt, 0.02f, RailX, 70f, -EntryHalf, EntryHalf);
			g.Poly(asphalt, 0.02f, new[] { new Vector2(RailX, -EntryHalf), new Vector2(RailX, EntryHalf), new Vector2(RoadX1, EntryHalf + 4f), new Vector2(RoadX1, -EntryHalf - 4f) });
			foreach (float z in new[] { -EntryHalf + 0.25f, EntryHalf - 0.25f })
				g.Rect(white, 0.034f, RailX, 70f, z - 0.06f, z + 0.06f);
			// The drive of the house and the track the motorhome left behind the pines.
			g.Trail(gravel, 0.008f, new[] { new Vector2(6.5f, -EntryHalf), new Vector2(6.2f, -11f), new Vector2(5f, -18f), new Vector2(4.6f, -25f) }, 3.2f, 0.16f, random);
			foreach (float side in new[] { -0.85f, 0.85f })
				g.Trail(soil, 0.008f, new[] { new Vector2(28f + side, EntryHalf), new Vector2(26.6f + side, 8f), new Vector2(25f + side, 12f), new Vector2(VanPlace.x + side, 17f) }, 0.34f, 0.07f, random);
			for (int i = 0; i < 46; i++)
			{
				var c = new Vector2(R(X0 + 2f, X1 + 20f), R(Z0 - 12f, Z1 + 12f));
				if (Mathf.Abs(c.y) < EntryHalf + 2f)
					continue;
				float r = R(0.8f, 2.4f), turn = R(0f, 360f);
				g.Poly(i % 2 == 0 ? dark : far, 0.004f, Enumerable.Range(0, 9).Select(k => c + Dir(turn + k * 40f) * (r * R(0.7f, 1.1f))).ToArray());
			}
			g.Build(l.Sector.transform, Name + "_Ground");

			var blades = new List<Vector3>();
			for (int i = 0; i < 620; i++)
			{
				var p = new Vector2(R(RailX + 0.3f, X1 + 14f), R(Z0 - 10f, Z1 + 10f));
				if (Mathf.Abs(p.y) < EntryHalf + 0.4f || OnHouse(p, 0.5f) || Mathf.Abs(p.x - 5.6f) < 2.2f && p.y is < 0f and > -26f)
					continue;
				GrassTufts.Add(blades, p, random);
			}
			GrassTufts.Build(l.Props, Name + "_Tufts", blades, Surface("Trailer_Tuft"));
		}

		// Guardrails, the closed entry.
		private static void BuildRoadBlock(Level l)
		{
			var steel = Surface("Tunnel_Guardrail");
			var decor = new GameObject("RoadBlockDecor");
			var d = decor.transform;
			void Rail(float x, float from, float to, bool solid)
			{
				float length = to - from, mid = (from + to) * 0.5f;
				Box(d, "Beam", steel, V(x, mid) + Vector3.up * 0.62f, new Vector3(0.07f, 0.3f, length));
				for (float z = from + 0.4f; z < to; z += 3f)
					Box(d, "Post", steel, V(x - 0.1f, z) + Vector3.up * 0.36f, new Vector3(0.12f, 0.72f, 0.12f));
				if (!solid)
					return;
				var body = Child(l.Walls, "Guardrail");
				body.position = V(x, mid);
				Solid(body.gameObject, new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 1.2f, length), true);
			}
			Rail(RailX, Z0 - 60f, Z0, false);
			Rail(RailX, Z0, -EntryHalf - 1f, true);
			Rail(RailX, EntryHalf + 1f, Z1, true);
			Rail(RailX, Z1, Z1 + 60f, false);
			Rail(RoadX0 - 3.2f, -100f, 100f, false); // the far side is only a picture
			// Only wooden barriers across the entry; what really stops the player and the bullets is this box behind them.
			var closed = Child(l.Walls, "EntryClosed");
			closed.position = V(RailX, 0f);
			Solid(closed.gameObject, new Vector3(0f, 0.6f, 0f), new Vector3(0.6f, 1.2f, 2f * EntryHalf + 2f), true);
			YieldSign(d, V(-3.6f, EntryHalf + 1.5f), 98f);
			var post = Child(l.Walls, "YieldSign");
			post.position = V(-3.6f, EntryHalf + 1.5f);
			Solid(post.gameObject, Vector3.up, new Vector3(0.25f, 2f, 0.25f), false);
			Combine(decor, l.Props, Name + "_RoadBlock", true);
			foreach (var (x, z, yaw) in new[] { (RailX, -3.85f, 87f), (RailX + 0.25f, -1.3f, 95f), (RailX, 1.35f, 86f), (RailX + 0.2f, 3.9f, 93f) })
			{
				var go = (GameObject)PrefabUtility.InstantiatePrefab(Get<GameObject>("Assets/_Prefabs/Suburb/Prop_Barricade.prefab"), l.Props);
				go.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			}
		}

		// The American YIELD (R1-2) at the end of the entry, on the right of those who drive onto the highway.
		private static void YieldSign(Transform parent, Vector3 at, float yaw)
		{
			const string picture = "Assets/Textures/Sign_Yield.png";
			const float side = 1.05f, corner = 0.06f, top = 2.95f;
			var face = Mat("Road_SignYield", Color.white, 0f, 0.3f);
			face.SetTexture("_BaseMap", Get<Texture2D>(picture));
			EditorUtility.SetDirty(face);
			var steel = Surface("Tunnel_Guardrail");
			var root = Child(parent, "YieldSign");
			root.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f)); // +Z = the face
			Box(root, "Post", steel, new Vector3(0f, top * 0.5f - 0.02f, -0.05f), new Vector3(0.07f, top - 0.04f, 0.05f));

			// A triangle standing on its tip, corners rounded; clockwise as seen from the front.
			float height = side * Mathf.Sqrt(3f) * 0.5f;
			var center = new Vector2(0f, -height / 3f); // from the middle of the upper edge
			var outline = new List<Vector2>();
			foreach (float angle in new[] { 150f, 30f, -90f })
			{
				var middle = center + Turn(angle) * (height * 2f / 3f - corner * 2f);
				for (int k = -3; k <= 3; k++)
					outline.Add(middle + Turn(angle - k * 20f) * corner);
			}
			static Vector2 Turn(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
			Mesh Plate(string name, float z, bool front)
			{
				var points = outline.Prepend(center).ToArray();
				// Seen from the front, +X is on the left.
				var mesh = new Mesh
				{
					name = name,
					vertices = points.Select(p => new Vector3(-p.x, top + p.y, z)).ToArray(),
					uv = points.Select(p => new Vector2(0.5f + p.x / side, 1f + p.y / side)).ToArray(),
					triangles = Enumerable.Range(0, outline.Count).SelectMany(i =>
					{
						int a = 1 + i, b = 1 + (i + 1) % outline.Count;
						return front ? new[] { 0, a, b } : new[] { 0, b, a };
					}).ToArray(),
				};
				mesh.RecalculateNormals();
				mesh.RecalculateTangents();
				return mesh;
			}
			foreach (bool front in new[] { true, false })
			{
				var plate = Child(root, front ? "Face" : "Back").gameObject;
				plate.AddComponent<MeshFilter>().sharedMesh = Plate(plate.name, front ? 0.012f : -0.012f, front);
				plate.AddComponent<MeshRenderer>().sharedMaterial = front ? face : steel;
			}
		}

		private static void BuildFences(Level l)
		{
			var decor = new GameObject("FenceDecor");
			void Fence(Vector2 a, Vector2 b, params float[] gaps) =>
				TownLevelBuilder.ChainFenceGaps(decor.transform, l.Walls, a, b, FenceH, GapW, gaps);
			Fence(new Vector2(RailX, Z1), new Vector2(X1, Z1), NorthGaps.Select(x => x - RailX).ToArray());
			Fence(new Vector2(RailX, Z0), new Vector2(X1, Z0), SouthGaps.Select(x => x - RailX).ToArray());
			Fence(new Vector2(X1, Z0), new Vector2(X1, Z1), EastGaps.Select(z => z - Z0).ToArray());
			Combine(decor, l.Props, Name + "_Fences", true);
		}

		// ================================================================== the house, the cars, the crates

		private static Bounds _house;
		private static bool OnHouse(Vector2 p, float margin) =>
			p.x > HousePlace.x - 6f - margin && p.x < HousePlace.x + 6f + margin && p.y < HousePlace.y + 2.5f + margin && p.y > HousePlace.y - 10f - margin;

		private static void BuildHouse(Level l)
		{
			var house = (GameObject)PrefabUtility.InstantiatePrefab(Get<GameObject>("Assets/_Prefabs/Suburb/House_Cape.prefab"), l.Props);
			house.transform.SetPositionAndRotation(To3(HousePlace), Quaternion.identity); // the front looks at the entry road
			_house = house.GetComponent<MeshRenderer>().bounds;
			var solid = Child(l.Walls, "HouseBody");
			solid.position = new Vector3(_house.center.x, FloorY, _house.center.z);
			Solid(solid.gameObject, Vector3.up * 1.5f, new Vector3(_house.size.x - 0.6f, 3f, _house.size.z - 0.6f), true);
			Debug.Log($"[RoadChapter] House {_house.min} … {_house.max}");

			TunnelLevelBuilder.Car(l.Props, "Sheriff_Cruiser_Lights", 4.4f, -21f, 24f);
			TunnelLevelBuilder.Car(l.Props, "Motorhome_Cream", VanPlace.x, VanPlace.y, 8f);
			var crate = Get<GameObject>(CratePrefabPath);
			foreach (var (x, z, yaw) in new[] { (_house.max.x + 1.3f, -21.6f, 8f), (_house.max.x + 1.1f, -23.4f, -12f) })
			{
				var go = (GameObject)PrefabUtility.InstantiatePrefab(crate, l.Props);
				go.transform.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, yaw, 0f));
			}
		}

		// ================================================================== pines

		private static void BuildPines(Level l)
		{
			var random = new System.Random(615);
			float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
			var shapes = new[] { SoftMesh.PineShape(1), SoftMesh.PineShape(2), SoftMesh.PineShape(3) };
			Material needles = Surface("Roadside_Pine"), tips = Surface("Roadside_Spruce");
			var cells = new Dictionary<Vector2Int, GameObject>();
			void Pine(Vector2 p, float height)
			{
				var cell = new Vector2Int(Mathf.FloorToInt(p.x / 40f), Mathf.FloorToInt(p.y / 40f));
				if (!cells.TryGetValue(cell, out var root))
					cells[cell] = root = new GameObject("Pines");
				var tree = Child(root.transform, "Pine");
				tree.SetPositionAndRotation(To3(p) + Vector3.down * 0.1f, Quaternion.Euler(R(-3f, 3f), R(0f, 360f), R(-3f, 3f)));
				tree.localScale = new Vector3(Mathf.Max(height, 3f), height, Mathf.Max(height, 3f));
				tree.gameObject.AddComponent<MeshFilter>().sharedMesh = shapes[random.Next(3)];
				tree.gameObject.AddComponent<MeshRenderer>().sharedMaterial = random.Next(3) == 0 ? tips : needles;
			}

			// What has to be seen from the game camera: it looks from +X+Z, a tree of height h hides about as much behind it.
			bool Seen(Vector2 p) => p.x > RoadX0 - 4f && p.x < X1 + 1f && p.y > Z0 - 1f && p.y < Z1 + 1f;
			var toCamera = new Vector2(10.13f, 8.07f).normalized;
			for (float x = -64f; x < 62f; x += 3.1f)
				for (float z = -74f; z < 78f; z += 3.1f)
				{
					var p = new Vector2(x + R(-1.3f, 1.3f), z + R(-1.3f, 1.3f));
					bool road = p.x > RoadX0 - 5.5f && p.x < RailX + 2f, entry = p.x > 0f && Mathf.Abs(p.y) < EntryHalf + 2.6f;
					if (road || entry || p.x > RoadX0 && p.x < X1 + 2.2f && p.y > Z0 - 2.2f && p.y < Z1 + 2.2f || InApron(p))
						continue;
					float height = R(4.4f, 8.2f);
					for (float s = 0.5f; s < 16f; s += 0.5f)
						if (Seen(p - toCamera * s))
						{
							height = Mathf.Min(height, Mathf.Min(s * 0.8f + 1.1f, 5.6f));
							break;
						}
					if (height > 1.7f)
						Pine(p, height);
				}

			// The ones that hide the motorhome from the highway, and a few about the field.
			foreach (var (x, z, h) in new[]
			         {
				         (20.2f, 11.2f, 3.9f), (19.4f, 13.6f, 4.6f), (20.4f, 15.8f, 4.8f), (19.2f, 18f, 4.4f), (21.6f, 19.6f, 4.2f), (17.4f, 15.4f, 4f), (17f, 19.4f, 4.4f),
				         (1.2f, -13.5f, 4.2f), (-1.4f, -27f, 4.6f), (26.6f, -15f, 3.6f), (1.5f, 25.5f, 3.8f), (12.4f, 20.5f, 3.8f), (27f, -29.5f, 3.4f),
			         })
			{
				Pine(new Vector2(x, z), h);
				var trunk = Child(l.Walls, "Trunk");
				trunk.position = V(x, z);
				Solid(trunk.gameObject, Vector3.up, new Vector3(0.7f, 2f, 0.7f), true);
			}
			foreach (var (cell, root) in cells)
				Combine(root, l.Props, $"{Name}_Pines_{cell.x}_{cell.y}", true);
			foreach (var shape in shapes)
				Object.DestroyImmediate(shape);
		}

		// ================================================================== spawns

		private static readonly float[] NorthGaps = { 7f, 22f }, SouthGaps = { 2f, 25f }, EastGaps = { -13f, 0f, 24f };

		private static bool InApron(Vector2 p)
		{
			const float w = GapW * 0.5f + 1.2f, d = ApronDepth + 1.5f;
			return NorthGaps.Any(x => Mathf.Abs(p.x - x) < w && p.y > 0f && p.y < Z1 + d) || SouthGaps.Any(x => Mathf.Abs(p.x - x) < w && p.y < 0f && p.y > Z0 - d) ||
			       EastGaps.Any(z => Mathf.Abs(p.y - z) < w && p.x > 0f && p.x < X1 + d);
		}

		private static void BuildSpawns(Level l)
		{
			var aprons = Child(l.Walls, "Aprons");
			var ground = Surface("Trailer_Grass");
			Vector3 Apron(string name, Vector2 mouth, Vector2 outward, Material m)
			{
				var apron = Primitive(PrimitiveType.Cube, name, aprons, m, To3(mouth + outward * (ApronDepth * 0.5f - 0.02f)) + Vector3.down * 0.025f,
					Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y)), new Vector3(GapW, 0.05f, ApronDepth));
				apron.GetComponent<MeshRenderer>().renderingLayerMask = FloorRenderingLayers;
				var modifier = apron.AddComponent<NavMeshModifier>();
				modifier.overrideArea = true;
				modifier.area = HockeyLevelBuilder.MobOnlyAreaIndex;
				return To3(mouth + outward * (ApronDepth * 0.65f));
			}

			MobEntry[] Crowd() => new[]
			{
				Mob("Slow", 3f, (DifficultyLevel.level3, 2.4f), (DifficultyLevel.level4, 2.2f), (DifficultyLevel.level5, 2.4f), (DifficultyLevel.level6, 2f)),
				Mob("Fast", 2f, (DifficultyLevel.level3, 3f), (DifficultyLevel.level4, 2.6f), (DifficultyLevel.level5, 3f), (DifficultyLevel.level6, 2.2f)),
				Mob("Fatman", 1f, (DifficultyLevel.level6, 8f)),
			};
			foreach (float x in NorthGaps)
				Spawn(l.Spawns, "North", Apron("Apron_N", new Vector2(x, Z1), Vector2.up, ground), Crowd());
			foreach (float x in SouthGaps)
				Spawn(l.Spawns, "South", Apron("Apron_S", new Vector2(x, Z0), Vector2.down, ground), Crowd());
			foreach (float z in EastGaps)
				Spawn(l.Spawns, "East", Apron("Apron_E", new Vector2(X1, z), Vector2.right, ground), Crowd());
			// The deputies come from behind the house, past their own car.
			foreach (float x in new[] { _house.min.x + 1.5f, _house.center.x })
				Spawn(l.Spawns, "Deputies", V(x, _house.min.z - 1.4f), new[] { Mob("GunnerBare", 1f, (DifficultyLevel.level5, 2.5f), (DifficultyLevel.level6, 5f)) });
		}

		// ================================================================== the column, the patrol, Jody

		private static void BuildTraffic(Level l)
		{
			var traffic = l.Root.AddComponent<ConvoyTraffic>();
			var scene = Child(l.Root.transform, "Traffic");
			scene.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

			// --- the column
			string[] kinds = { "Humvee_Olive", "Mrap_Tan", "Truck_Hazmat", "Mrap_Tan" };
			var cars = new Transform[14];
			var bodies = new Transform[cars.Length];
			var sags = new float[cars.Length];
			var axles = new Transform[cars.Length * 2];
			var radii = new float[cars.Length];
			var pipes = new Vector3[cars.Length];
			var fumes = new float[cars.Length];
			for (int i = 0; i < cars.Length; i++)
			{
				var car = cars[i] = Visual($"Assets/_Prefabs/Vehicles/{kinds[i % 4]}.prefab", scene, new Vector3(i % 3 == 0 ? -18.4f : -12.6f, -0.46f, i * 14f - 98f));
				(bodies[i], axles[i * 2], axles[i * 2 + 1], radii[i], pipes[i]) = OnSprings(car, kinds[i % 4] == "Mrap_Tan");
				var body = bodies[i];
				fumes[i] = (i % 4) switch { 0 => 0.35f, 1 => 0.75f, _ => 1f }; // the two trucks smoke most
				sags[i] = kinds[i % 4] switch { "Mrap_Tan" => 0.2f, "Truck_Hazmat" => 0.07f, _ => 0.05f }; // the wheel arches of an MRAP are half empty
				if (i % 4 == 3)
				{
					Box(body, "Canvas", Mat("ArmyCanvas", new Color(0.24f, 0.28f, 0.135f), 0f, 0.1f), new Vector3(0f, 2.25f, -2.05f), new Vector3(2.56f, 2f, 4.2f));
					for (int k = 0; k < 5; k++)
						Box(body, "Bows", Surface("Ball_WallPad"), new Vector3(0f, 2.26f, -k), new Vector3(2.61f, 2.05f, 0.07f));
				}
				if (i != 7)
					continue;
				var tick = Visual("Assets/_Prefabs/Mobs/Tick.prefab", body, new Vector3(0.87f, 3.31f, -1f));
				if (tick.Find("HealthBar"))
					tick.Find("HealthBar").gameObject.SetActive(false);
			}
			SetField(traffic, "_vehicles", cars);
			SetField(traffic, "_bodies", bodies);
			SetField(traffic, "_sags", sags);
			SetField(traffic, "_axles", axles);
			SetField(traffic, "_radii", radii);
			SetField(traffic, "_pipes", pipes);
			SetField(traffic, "_fumes", fumes);
			SetField(traffic, "_smoke", Exhaust(scene));

			// --- the patrol and the fisherman, both on the near shoulder
			SetField(traffic, "_walkSpeed", AllySoldierBuilder.BuildPatrol());
			SetField(traffic, "_gun", Get<GunConfig>("Assets/_Data/Weapons/AllyAR.asset"));
			// One every 22 m here: whoever comes behind the one who shoots is still out of sight then. Fewer on the far side; they pass the body by the edge of the asphalt.
			const float loop = 130f;
			const int near = 6, opposite = 4;
			SetField(traffic, "_walkLoop", loop);
			SetField(traffic, "_soldiers", Enumerable.Range(0, near + opposite).Select(i =>
			{
				bool here = i < near;
				float z = here ? i * loop / near : 4f + (i - near) * loop / opposite + (i % 2) * 5f;
				var soldier = Visual(AllySoldierBuilder.PatrolPath, scene, V(here ? RoadX1 + 1.3f : RoadX0 - 1.5f, z - loop * 0.5f)).GetComponentInChildren<PlayerAnimator>();
				soldier.Animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
				return soldier;
			}).ToArray());
			SetField(traffic, "_from", V(ShoulderX, 17f));
			SetField(traffic, "_to", V(ShoulderX, 5f));
			var man = Visual(FishermanBuilder.PrefabPath, scene, V(ShoulderX, 17f), 180f);
			man.gameObject.SetActive(false);
			SetField(traffic, "_witness", man.GetComponent<Animator>());
			SetField(traffic, "_jogSpeed", FishermanBuilder.JogSpeed());
			var shot = scene.gameObject.AddComponent<AudioSource>();
			shot.playOnAwake = false;
			shot.clip = Get<AudioClip>("Assets/_Sounds/ar_shot.mp3");
			SetField(traffic, "_shot", shot);
			var flash = Box(scene, "Flash", Surface("Ball_LightGlow"), V(0f, 0f), Vector3.one * 0.3f);
			flash.SetActive(false);
			SetField(traffic, "_flash", flash);

			// --- the pickup she climbs
			var pickup = TunnelLevelBuilder.Car(l.Props, "Pickup_Red", PickupPlace.x, PickupPlace.y, PickupYaw);
			var profile = Enumerable.Range(0, 60).Select(i => -3.2f + i * 0.09f).Select(z => (z, y: TopAt(pickup, 0f, z))).Where(p => p.y > 0.3f).ToArray();
			float roof = profile.Max(p => p.y);
			float front = profile.Where(p => p.y > roof - 0.06f).Max(p => p.z), back = profile.Where(p => p.y > roof - 0.06f).Min(p => p.z);
			float tail = profile.Min(p => p.z), bedZ = (tail + back) * 0.5f, bed = profile.Where(p => Mathf.Abs(p.z - bedZ) < 0.3f).Min(p => p.y);
			Vector3 On(float z, float y) => pickup.transform.TransformPoint(new Vector3(0f, y, z));
			Debug.Log($"[RoadChapter] Pickup: roof {roof:0.00} at z {back:0.00}…{front:0.00}, bed {bed:0.00} at {bedZ:0.00}, tail {tail:0.00}");

			var (jody, hips, climbTime) = BuildJody(scene);
			SetField(traffic, "_climbTime", climbTime);
			var van = new Vector3(21f, FloorY, 6.2f);
			jody.transform.parent.SetLocalPositionAndRotation(van, Quaternion.Euler(0f, -80f, 0f));
			SetField(traffic, "_jody", jody);
			SetField(traffic, "_wayOut", new[] { V(12f, 2.5f), V(-1.6f, 2.4f) });
			SetField(traffic, "_wayUp", new[] { On(tail - 0.95f, 0f), On(tail - 0.3f, 0f), On(tail + 0.4f, bed), On(back - 0.42f, bed), On(back + 0.25f, roof) });
			SetField(traffic, "_wayHome", new[] { V(14f, 4.6f), V(21.5f, 7f), V(23f, 12f) });
			var seat = Child(scene, "Seat"); // on the front edge of the roof, feet on the windscreen, the highway before her
			seat.SetPositionAndRotation(On(front - 0.12f, roof - hips.y) - pickup.transform.forward * hips.z, pickup.transform.rotation);
			SetField(traffic, "_seat", seat);

			var ray = WinterLevelBuilder.Hero();
			var her = Get<DialogueSpeaker>("Assets/_Data/Dialogues/Speaker_Jody.asset");
			DialogueConfig Remark(int n, params (DialogueSpeaker, string)[] lines) => WinterLevelBuilder.Dialogue($"Assets/_Data/Dialogues/Convoy_Perch{n}.asset", lines);
			SetField(traffic, "_remarks", new[]
			{
				Remark(1, (ray, "Удобно устроилась?"), (her, "Отличный вид. Вон того, справа, ты пропустил.")),
				Remark(2, (her, "Ты пришёл помочь мне сидеть? Спасибо, я справляюсь.")),
				Remark(3, (ray, "Может, спустишься и поможешь?"), (her, "Я помогаю. Я считаю. Ты отстаёшь.")),
				Remark(4, (her, "Слева! Нет, другое слева."), (ray, "Спасибо, штурман.")),
			});
		}

		// The body and the two axles as objects of their own: ConvoyTraffic sways the first and rolls the others. Three meshes for each
		// kind of vehicle. stack = a tall exhaust pipe behind the cab, made here; otherwise the pipe is under the rear bumper.
		internal static (Transform body, Transform front, Transform rear, float radius, Vector3 pipe) OnSprings(Transform car, bool stack)
		{
			var filter = car.GetComponentInChildren<MeshFilter>();
			var renderer = filter.GetComponent<MeshRenderer>();
			var mesh = filter.sharedMesh;
			var wheelOf = VehicleDebrisBuilder.Wheels(mesh);
			if (wheelOf.Max() < 0)
				throw new System.Exception($"{car.name}: no wheels found");
			var vertices = mesh.vertices;
			var triangles = mesh.triangles;
			var boxes = Enumerable.Range(0, wheelOf.Max() + 1).Select(w =>
			{
				var points = Enumerable.Range(0, triangles.Length).Where(t => wheelOf[t / 3] == w).Select(t => vertices[triangles[t]]).ToArray();
				var box = new Bounds(points[0], Vector3.zero);
				foreach (var p in points)
					box.Encapsulate(p);
				return box;
			}).ToArray();
			float middle = boxes.Average(w => w.center.z);

			Transform Part(string name, Vector3 pivot, System.Func<int, bool> mine, Vector3? pipeFoot = null)
			{
				var part = Object.Instantiate(mesh);
				part.name = $"Convoy_{car.name}_{name}";
				int first = 0;
				for (int s = 0; s < mesh.subMeshCount; s++)
				{
					var all = mesh.GetTriangles(s);
					part.SetTriangles(all.Where((_, t) => mine(wheelOf[(first + t) / 3])).ToArray(), s);
					first += all.Length;
				}
				part.vertices = vertices.Select(v => v - pivot).ToArray();
				if (pipeFoot is { } foot)
				{
					int tyre = triangles[System.Array.FindIndex(wheelOf, w => w >= 0) * 3];
					Stack(part, foot, mesh.uv[tyre]);
				}
				part.Optimize();
				part.RecalculateBounds();
				var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
				go.transform.SetParent(filter.transform, false);
				go.transform.localPosition = pivot;
				go.GetComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(part, $"Assets/_Prefabs/Props/Meshes/{part.name}.asset");
				EditorUtility.CopySerialized(renderer, go.GetComponent<MeshRenderer>());
				return go.transform;
			}

			Transform Axle(bool front)
			{
				var own = Enumerable.Range(0, boxes.Length).Where(w => boxes[w].center.z > middle == front).ToArray();
				return Part(front ? "Front" : "Rear", new Vector3(0f, own.Average(w => boxes[w].center.y), own.Average(w => boxes[w].center.z)), own.Contains);
			}

			var size = mesh.bounds;
			// Between the two doors of an MRAP, on the side of the camera.
			Vector3 stackFoot = new(1.32f, 1.5f, 0.23f), pipe = stack ? stackFoot + Vector3.up * StackHeight : new Vector3(size.max.x - 0.45f, 0.45f, size.min.z);
			var body = Part("Body", Vector3.zero, w => w < 0, stack ? stackFoot : null);
			Transform front = Axle(true), rear = Axle(false);
			float radius = boxes.Average(w => w.extents.y);
			Object.DestroyImmediate(renderer);
			Object.DestroyImmediate(filter);
			return (body, front, rear, radius, pipe);
		}

		private const float StackHeight = 2.05f;

		// A pipe with a wider muffler at the bottom, in one colour of the palette.
		private static void Stack(Mesh mesh, Vector3 foot, Vector2 colour)
		{
			var v = mesh.vertices.ToList();
			var n = mesh.normals.ToList();
			var u = mesh.uv.ToList();
			var added = new List<int>();
			void Tube(float r, float y0, float y1)
			{
				const int sides = 8;
				for (int i = 0; i < sides; i++)
				{
					Vector3 a = Quaternion.Euler(0f, i * 360f / sides, 0f) * Vector3.forward, b = Quaternion.Euler(0f, (i + 1) * 360f / sides, 0f) * Vector3.forward;
					Quad(a * r + Vector3.up * y0, a * r + Vector3.up * y1, b * r + Vector3.up * y1, b * r + Vector3.up * y0, a, b);
					Quad(a * r + Vector3.up * y1, Vector3.up * y1, Vector3.up * y1, b * r + Vector3.up * y1, Vector3.up, Vector3.up);
				}
			}
			void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 from, Vector3 to)
			{
				int at = v.Count;
				v.AddRange(new[] { foot + a, foot + b, foot + c, foot + d });
				n.AddRange(new[] { from, from, to, to });
				u.AddRange(Enumerable.Repeat(colour, 4));
				added.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
			}
			Tube(0.11f, 0f, 0.95f);
			Tube(0.055f, 0.95f, StackHeight);
			// Facing out, whatever the winding of the quads above came out as.
			for (int i = 0; i < added.Count; i += 3)
				if (Vector3.Dot(Vector3.Cross(v[added[i + 1]] - v[added[i]], v[added[i + 2]] - v[added[i]]), n[added[i]]) < 0f)
					(added[i + 1], added[i + 2]) = (added[i + 2], added[i + 1]);
			var tangents = mesh.tangents;
			var all = mesh.GetTriangles(0).Concat(added).ToArray();
			mesh.SetVertices(v);
			mesh.SetNormals(n);
			mesh.SetUVs(0, u);
			if (tangents.Length > 0)
				mesh.SetTangents(tangents.Concat(Enumerable.Repeat(new Vector4(1f, 0f, 0f, 1f), v.Count - tangents.Length)).ToArray());
			mesh.SetTriangles(all, 0);
		}

		// The smoke of the whole column: ConvoyTraffic emits the puffs.
		private static ParticleSystem Exhaust(Transform parent)
		{
			const string path = MaterialFolder + "/Convoy_Exhaust.mat";
			var smoke = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (smoke == null)
				AssetDatabase.CreateAsset(smoke = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")), path);
			smoke.SetTexture("_BaseMap", Get<Texture2D>("Assets/Epic Toon FX/Textures/cloud_2x2_soft.png"));
			smoke.SetFloat("_Surface", 1f);
			smoke.SetFloat("_Blend", 0f);
			BaseShaderGUI.SetupMaterialBlendMode(smoke);
			EditorUtility.SetDirty(smoke);

			var go = new GameObject("Exhaust");
			go.transform.SetParent(parent, false);
			var puffs = go.AddComponent<ParticleSystem>();
			var main = puffs.main;
			main.loop = main.playOnAwake = true;
			main.startSpeed = 0f;
			main.simulationSpace = ParticleSystemSimulationSpace.World;
			main.maxParticles = 360;
			var emission = puffs.emission;
			emission.enabled = false;
			var shape = puffs.shape;
			shape.enabled = false;
			var drag = puffs.limitVelocityOverLifetime;
			drag.enabled = true;
			drag.drag = 1.1f;
			drag.multiplyDragByParticleSize = drag.multiplyDragByParticleVelocity = false;
			var grow = puffs.sizeOverLifetime;
			grow.enabled = true;
			grow.size = new ParticleSystem.MinMaxCurve(4.2f, new AnimationCurve(new Keyframe(0f, 0.24f, 0f, 2f), new Keyframe(1f, 1f, 0.3f, 0f)));
			var fade = puffs.colorOverLifetime;
			fade.enabled = true;
			var gradient = new Gradient();
			gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
				new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.6f, 0.45f), new GradientAlphaKey(0f, 1f) });
			fade.color = gradient;
			var turn = puffs.rotationOverLifetime;
			turn.enabled = false;
			var sheet = puffs.textureSheetAnimation;
			sheet.enabled = true;
			sheet.numTilesX = sheet.numTilesY = 2;
			sheet.frameOverTime = 0f;
			sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
			var renderer = go.GetComponent<ParticleSystemRenderer>();
			renderer.sharedMaterial = smoke;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			return puffs;
		}

		// Her cutscene body at the size of the game's player; the parent is what ConvoyTraffic moves.
		// hips = where her seat is when she sits, from the feet.
		private static (Animator animator, Vector3 hips, float climbTime) BuildJody(Transform parent)
		{
			const string path = "Assets/_Animations/Npc/ConvoyJody.controller";
			CutsceneCharacters.ImportJodyClips();
			var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
			if (controller == null)
				controller = AnimatorController.CreateAnimatorControllerAtPath(path);
			var machine = controller.layers[0].stateMachine;
			foreach (var s in machine.states)
				machine.RemoveState(s.state);
			AnimationClip Clip(string name) => CutsceneCharacters.Jody(name) ?? throw new System.Exception(name);
			var sit = Clip("Jody_SitIdle");
			EditorUtility.SetDirty(controller);

			var root = Child(parent, "Jody");
			const float scale = 2f / 1.72f;
			var body = Visual(CutsceneCharacters.JodyPrefab, root, Vector3.zero);
			body.localScale *= scale;
			CutsceneCharacters.TakeApronOff(body.gameObject);
			if (!body.TryGetComponent<Animator>(out var animator))
				animator = body.gameObject.AddComponent<Animator>();
			animator.avatar = AssetDatabase.LoadAllAssetsAtPath(CutsceneCharacters.JodyModel).OfType<Avatar>().First();
			animator.runtimeAnimatorController = controller;
			animator.applyRootMotion = false;
			animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
			var (up, down) = Climbs(body.gameObject, animator, Clip("Jody_ClimbUp"));
			foreach (var (name, clip) in new[] { ("idle", Clip("Jody_Idle")), ("run", Clip("Jody_Jog")), ("sit", sit), ("climb", up), ("climbdown", down) })
			{
				var state = machine.AddState(name);
				state.motion = clip;
				if (name == "run")
					state.speed = 0.86f; // her strides at 4.2 m/s
			}
			EditorUtility.SetDirty(controller);
			sit.SampleAnimation(body.gameObject, 0f);
			var hips = root.InverseTransformPoint(CutsceneCharacters.Bone(body.gameObject, "Hips").position) + Vector3.down * 0.13f;
			Clip("Jody_Idle").SampleAnimation(body.gameObject, 0f);
			body.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
			Debug.Log($"[RoadChapter] Jody sits {hips} from her feet");
			return (animator, hips, up.length);
		}

		// Up onto a ledge: the end of the Mixamo climb, without the hanging before it, and the same backwards. Her feet are at the origin
		// at both ends, so the way up is the straight line ConvoyTraffic moves her along, for a ledge of any height.
		private static (AnimationClip up, AnimationClip down) Climbs(GameObject body, Animator animator, AnimationClip source)
		{
			const float from = 0.4f, rate = 30f; // s: the hands are on the edge, the knees begin to rise
			float length = source.length - from, unit = animator.humanScale * body.transform.lossyScale.y;
			(float y, float z) Feet(float time)
			{
				source.SampleAnimation(body, time);
				Vector3 left = body.transform.InverseTransformPoint(CutsceneCharacters.Bone(body, "LeftFoot").position), right = body.transform.InverseTransformPoint(CutsceneCharacters.Bone(body, "RightFoot").position);
				float scale = body.transform.lossyScale.y;
				return ((Mathf.Min(left.y, right.y) - 0.1f) * scale, (left.z + right.z) * 0.5f * scale); // 0.1 = the ankle over the sole
			}
			var (y0, z0) = Feet(from);
			var (y1, z1) = Feet(source.length);
			AnimationClip Make(string name, bool back)
			{
				var clip = new AnimationClip { name = name, frameRate = rate };
				int count = Mathf.CeilToInt(length * rate);
				foreach (var binding in AnimationUtility.GetCurveBindings(source))
				{
					var curve = AnimationUtility.GetEditorCurve(source, binding);
					var keys = new Keyframe[count + 1];
					for (int i = 0; i <= count; i++)
					{
						float share = i / (float)count, at = back ? 1f - share : share;
						float value = curve.Evaluate(from + at * length);
						if (binding.propertyName == "RootT.y")
							value -= Mathf.Lerp(y0, y1, at) / unit;
						else if (binding.propertyName == "RootT.z")
							value -= Mathf.Lerp(z0, z1, at) / unit;
						keys[i] = new Keyframe(share * length, value);
					}
					var made = new AnimationCurve(keys);
					for (int i = 0; i <= count; i++)
						made.SmoothTangents(i, 0f);
					AnimationUtility.SetEditorCurve(clip, binding, made);
				}
				var settings = AnimationUtility.GetAnimationClipSettings(source);
				settings.startTime = 0f;
				settings.stopTime = length;
				settings.loopTime = false;
				AnimationUtility.SetAnimationClipSettings(clip, settings);
				string path = $"Assets/_Animations/Npc/{name}.anim";
				var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
				if (existing == null)
				{
					AssetDatabase.CreateAsset(clip, path);
					return clip;
				}
				EditorUtility.CopySerialized(clip, existing);
				return existing;
			}
			var result = (Make("ConvoyJody_Climb", false), Make("ConvoyJody_ClimbDown", true));
			Debug.Log($"[RoadChapter] Climb {length:0.00} s, feet y {y0:0.00} → {y1:0.00}, z {z0:0.00} → {z1:0.00}, unit {unit:0.00}");
			return result;
		}

		// Height of the highest surface of the car at (x, z) of its own space.
		private static float TopAt(GameObject car, float x, float z)
		{
			float top = 0f;
			foreach (var filter in car.GetComponentsInChildren<MeshFilter>())
			{
				var toCar = car.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
				var v = filter.sharedMesh.vertices.Select(p => toCar.MultiplyPoint3x4(p)).ToArray();
				var t = filter.sharedMesh.triangles;
				for (int i = 0; i < t.Length; i += 3)
				{
					Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
					float area = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
					if (Mathf.Abs(area) < 1e-6f)
						continue;
					float u = ((b.x - x) * (c.z - z) - (b.z - z) * (c.x - x)) / area, w = ((c.x - x) * (a.z - z) - (c.z - z) * (a.x - x)) / area;
					if (u >= 0f && w >= 0f && u + w <= 1f)
						top = Mathf.Max(top, a.y * u + b.y * w + c.y * (1f - u - w));
				}
			}
			return top;
		}
	}
}
