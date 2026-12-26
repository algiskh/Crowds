using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;
using static Crowds.EditorTools.TunnelLevelBuilder;
using D = DifficultyLevel;

namespace Crowds.EditorTools
{
	/// <summary>
	/// "Короткий путь", right after the tunnel: the night highway toward −X (up the screen), a hole in the guardrail on the right (+Z),
	/// a path down through the wood and a container yard 1.8 m lower, whose gate opens on the road to the diner.
	/// The scenery is in HighwayLevelBuilder.Scenery.cs. See Docs/HighwayLevelFeature.md.
	/// </summary>
	public static partial class HighwayLevelBuilder
	{
		const string Name = "Level_00_Highway";
		internal const string Path = "Assets/_Prefabs/Levels/" + Name + ".prefab";

		const float Drop = 1.8f, SlopeZ = 8.4f, SlopeLength = 9;
		const float RoadEnd = -49, RoadHalf = 8;                                     // where the player can walk
		const float YardX0 = -74, YardX1 = -20, YardZ0 = 48, YardZ1 = 76;
		const float ExitZ = 62, ExitHalf = 4, ExitEnd = -87;
		const float BreachX = -36.5f, BreachHalf = 2.45f;                            // the hole in the guardrail
		const float HoleX = -37, HoleHalf = 2.6f;                                    // the hole in the yard fence
		const float TrailHalf = 3.3f;
		const float SmgX = -54, SmgZ = 60.7f;

		// The path from the guardrail to the fence; both ends run straight along Z to meet the floors.
		static readonly Vector2[] TrailPoints =
		{
			new(BreachX, RoadHalf), new(BreachX, 14), new(-34.6f, 21), new(-31, 28), new(-31.6f, 34.5f), new(-35.6f, 40), new(HoleX, 44.5f), new(HoleX, YardZ0),
		};
		static List<Vector2> trail;

		// Where mobs come in: a hole in a rail / fence with a strip of floor behind it that only they can use.
		static readonly float[] RoadHoles = { -18, -31 };                            // in the far guardrail
		const float RoadHoleHalf = 1.8f, YardHoleHalf = 1.8f;

		static float Dip(float z) => Drop * Mathf.SmoothStep(0, 1, (z - SlopeZ) / SlopeLength);
		static Vector3 Ground(float x, float z) => V(x, z) - Vector3.up * Dip(z);
		static Material MaterialAt(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{name}.mat");
		static GameObject Prefab(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
		static Material steel, white, yellow, asphalt, grass, gravel;

		[MenuItem("Tools/Crowds/Levels/Build Highway")]
		public static void Build()
		{
			Init();
			steel = MaterialAt("Tunnel_Guardrail");
			white = MaterialAt("Town_LineWhite");
			asphalt = MaterialAt("Tunnel_Asphalt");
			grass = MaterialAt("Tunnel_Grass");
			gravel = MaterialAt("Tunnel_Gravel");
			yellow = Mat("Highway_Ochre", new Color(.97f, .56f, .06f), .1f, .32f);
			trail = Smooth(TrailPoints, 1);
			if ((trail[^1] - TrailPoints[^1]).sqrMagnitude > .0001f)
				trail.Add(TrailPoints[^1]);
			TownLevelBuilder.LoadFenceMaterials();

			var config = Stages();
			var l = Begin(Name, asphalt,
				new Rect(RoadEnd, -RoadHalf, -RoadEnd, RoadHalf * 2),
				new Rect(YardX0, YardZ0, YardX1 - YardX0, YardZ1 - YardZ0),
				new Rect(ExitEnd, ExitZ - ExitHalf, YardX0 - ExitEnd, ExitHalf * 2));
			Floor(l);
			_spawnCounter = 0;
			Landscape(l);
			Forest(l);
			Road(l);
			Wreck(l);
			Yard(l);
			Guard(l);
			Blood(l);
			Mission(l);
			Night(l);
			var prefab = VenueKit.Finish(l, config, V(-8, 0), -90, Path);
			Definition(prefab, "Level_Highway", "Короткий путь");
			AssetDatabase.SaveAssets();
			LevelRenderOptimizer.Optimize(Path);
			FootstepSurfaceBaker.Bake(Path);
			CampaignShots.Highway();
			AssetDatabase.Refresh();
			CampaignSetup.Apply();
			Debug.Log("[Highway] Built");
		}

		static LevelConfig Stages()
		{
			var cleared = new[] { MobsCleared() };
			DifficultyStage Reach(D stage, string id, string hint) => Step(stage, 0,
				new[] { Condition<PlayerInZoneConditionWrapper>("PlayerInZone_Highway_" + id, "_zoneId", id) }, hint);
			var path = Reach(D.level3, "hw_yard", "Спустись через пролом и иди по тропе к контейнерам");
			path.Dialogue = RayLines("Highway_Shortcut", "О! Так даже лучше, можно сократить");
			path.DialogueDelay = WreckRollTime + .2f; // the car is down in the wood
			// The SMG lies at the guard from level3 on, so it may be in the player's hands before this stage.
			var smg = Condition<LootCollectedConditionWrapper>("LootCollected_HighwaySMG", p =>
			{
				p.FindPropertyRelative("_lootType").enumValueIndex = (int)LootType.Weapon;
				p.FindPropertyRelative("_id").stringValue = "SMG";
				p.FindPropertyRelative("_placedEarlier").boolValue = true;
			});
			var heavy = TutorialLevelBuilder.Quota(D.level6, 3, .34f, cleared,
				"Склад · 2/2. Держи дистанцию с толстяками", ("Slow", 14), ("Fast", 12), ("Fatman", 3));
			heavy.Dialogue = RayLines("Highway_Smg", "Спасибо, напарник. Дальше я сам.");
			heavy.DialogueDelay = .4f;
			heavy.DialogueAsBark = true;
			heavy.NearMobId = "Fatman";
			heavy.NearMobDistance = 13;
			heavy.NearMobDialogue = RayLines("Highway_Fatman", "Ого, какой большой. Зато не промахнусь.");
			var stages = new List<DifficultyStage>
			{
				TutorialLevelBuilder.Quota(D.tutorial, 4, .45f, cleared,
					"За волны теперь дают карточки. Подбери карту и выбери бонус до конца уровня", ("Slow", 13), ("Fast", 5)),
				TutorialLevelBuilder.Quota(D.level1, 4, .33f, cleared,
					"Шоссе · 2/2. Выйди на свободную полосу и встречай толпу дробью", ("Slow", 16), ("Fast", 10)),
				Reach(D.level2, "hw_wreck", "Впереди завал. Осмотри горящую машину у ограждения"),
				path,
				TutorialLevelBuilder.Quota(D.level4, 3, .36f, cleared, "Склад · 1/2. Зачисти погрузочную площадку", ("Slow", 15), ("Fast", 8)),
				Step(D.level5, 0, new[] { smg }, "Забери SMG у погибшего охранника возле почтового фургона"),
				heavy,
				Reach(D.level7, "hw_exit", "Ворота открыты. Выйди на дорогу к закусочной"),
				VenueKit.Finish()
			};
			var config = Config("Assets/_Data/Levels/Configs/Level_Highway.asset", stages, new Vector2(12, 75),
				new[] { "__none__" }, System.Array.Empty<string>());
			SetField(config, "_allowPerkCards", true);
			SetField(config, "_scriptedWeapons", true);
			SetField(config, "_allowBloodBlobs", false); // first met at the diner, the next level
			EditorUtility.SetDirty(config);
			return config;
		}

		static void Mission(Level l)
		{
			Zone(l.Mission, "hw_wreck", V(BreachX, 2.6f), new Vector3(10, 4, 5.4f));
			Zone(l.Mission, "hw_yard", Ground(-46, 62), new Vector3(52, 4, 25));
			Zone(l.Mission, "hw_exit", Ground(-82, ExitZ), new Vector3(9, 4, 9));

			void Loot(string name, float x, float z, D stage, params PossibleLoot[] items) =>
				StageLootPoint(l.Loot, name, Ground(x, z), stage, items.Length > 1 ? .75f : 0, items);
			Loot("Shotgun", -11.5f, 0, D.tutorial, Weapon("Shotgun"), Ammo(Caliber.Gauge12, 38));
			Loot("RoadSupply", -22, -3, D.level1, Ammo(Caliber.Gauge12, 22), Health(30));
			Loot("Depot", -36, 52, D.level4, Ammo(Caliber.Gauge12, 28), Health(40));
			Loot("Guard", SmgX + .3f, SmgZ + 1.7f, D.level3, Weapon("SMG"), Ammo(Caliber.Mm9, 120));
			SetField(l.Loot.Find("Loot_Guard").GetComponent<StageLoot>(), "_waitsUntil", D.level5);
			foreach (var p in new[] { V(-7, -1), V(-20, 0), V(-35, 0), Ground(-36, 54), Ground(-50, 63), Ground(-67, 62) })
				FallbackPoint(l, p);

			var marker = Prefab(TutorialLevelBuilder.ArrowMarkerPath);
			void Mark(D stage, float x, float z) => TutorialLevelBuilder.Marker(marker, l.Mission, stage, Ground(x, z));
			Mark(D.level2, BreachX, 5.6f);
			Mark(D.level3, HoleX, YardZ0 - 1.5f);
			Mark(D.level5, SmgX + .3f, SmgZ + 1.7f);
			Mark(D.level7, -78, ExitZ);
			var arrow = Prefab(TutorialLevelBuilder.ArrowFloorPath);
			for (int i = 3; i < trail.Count - 4; i += 5)
			{
				Vector2 a = trail[i - 1], b = trail[i + 1];
				var go = (GameObject)PrefabUtility.InstantiatePrefab(arrow, l.Mission);
				go.transform.SetPositionAndRotation(Ground(trail[i].x, trail[i].y) + Vector3.up * .14f,
					Quaternion.LookRotation(Ground(b.x, b.y) - Ground(a.x, a.y)));
				TutorialLevelBuilder.SetupArrow(go, D.level3, i * .05f);
			}

			// They come out of the dark: the tunnel, the wood behind the far guardrail, the jam ahead; then the holes in the yard fence.
			MobEntry[] Traffic() => new[]
			{
				Mob("Slow", 3, (D.tutorial, .8f), (D.level1, .7f)), Mob("Fast", 2, (D.tutorial, 1f), (D.level1, .7f))
			};
			foreach (float x in RoadHoles)
				Spawn(l.Spawns, "Wood", V(x, -13.6f), Traffic());
			foreach (float z in new[] { -3f, 3 })
				Spawn(l.Spawns, "Tunnel", V(4.6f, z), Traffic());
			foreach (float z in new[] { -2f, 5 })
				Spawn(l.Spawns, "Jam", V(-66, z), Traffic());
			foreach (var hole in YardHoles)
			{
				var p = (hole.a + hole.b) * .5f - hole.inward * 5.4f;
				Spawn(l.Spawns, "Depot", Ground(p.x, p.y), new[]
				{
					Mob("Slow", 3, (D.level4, .7f), (D.level6, .7f)), Mob("Fast", 2, (D.level4, .8f), (D.level6, .7f)), Mob("Fatman", 1, (D.level6, 2f))
				});
			}
		}

		// The same night as in front of the tunnel.
		static void Night(Level l)
		{
			var light = l.Root.AddComponent<NightLighting>();
			var look = StreetNight;
			SetField(light, "_sunColor", look.Sun);
			SetField(light, "_sunIntensity", look.SunIntensity);
			SetField(light, "_ambientSky", look.Sky);
			SetField(light, "_ambientEquator", look.Equator);
			SetField(light, "_ambientGround", look.Ground);
			SetField(light, "_fogColor", look.Fog);
			SetField(light, "_fogDensity", look.FogDensity);
			SetField(light, "_playerLightIntensity", 1.6f);
			SetField(light, "_profile", AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(NeonUiBuilder.VolumeProfilePath));

			var lamps = Child(l.Root.transform, "Lamps");
			foreach (float x in new[] { -10f, -26, -42, -58, -74, -90 })
				Lamp(lamps, x, -8.7f, 0, x > -80);
			Lamp(lamps, -80, ExitZ - ExitHalf - .7f, 0, true);
			Lamp(lamps, -100, ExitZ - ExitHalf - .7f, 0, false);
			// The yard: one over the guard, one at the hole in the fence.
			Solid(Lamp(lamps, -49.2f, 60.4f, -90, true), Vector3.up, new Vector3(.5f, 2, .5f), false);
			Solid(Lamp(lamps, -31, 55.5f, -90, true), Vector3.up, new Vector3(.5f, 2, .5f), false);
		}

		static GameObject Lamp(Transform parent, float x, float z, float yaw, bool lit)
		{
			var lamp = (GameObject)PrefabUtility.InstantiatePrefab(Prefab("Assets/_Prefabs/Suburb/Prop_StreetLamp.prefab"), parent);
			lamp.transform.SetPositionAndRotation(Ground(x, z), Quaternion.Euler(0, yaw, 0));
			if (lit)
				PointLight(parent, "LampLight",
					lamp.transform.TransformPoint(new Vector3(0, SuburbLevelsBuilder.LampHeadY - .3f, SuburbLevelsBuilder.LampHeadZ)), LampColor, 30, 15);
			return lamp;
		}
	}
}
