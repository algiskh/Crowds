using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ECS;
using Leopotam.EcsLite;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// T-013 probe level "Проба: ликвидаторы" — Tools ▸ Crowds ▸ Levels ▸ Build Liquidator Probe (after Content ▸ Build
	/// Liquidator). A plain walled lot, 48 × 34 m, the player at the +X end (bottom of the screen), three bands of cars and
	/// concrete blocks toward −X, the squad of T-024 at its posts behind the far band: two pairs of riflemen, a gunner, a sniper. Cover spots (LiquidatorCover) are
	/// put around every car and block, 0.85 m out, every ~2 m. One stage: kill them all. Not in the campaign or survival:
	/// LevelLibrary.DevLevels of the campaign library (Editor and development builds only). Play: Levels ▸ Play Liquidator
	/// Probe; self-playing check: Debug ▸ Check Liquidators In Play Mode. See Docs/LiquidatorFeature.md.
	/// </summary>
	public static class LiquidatorProbeBuilder
	{
		private const string Log = "[LiquidatorProbe]";
		private const string Name = "Level_X_LiquidatorProbe";
		private const string PrefabPath = LevelFolder + "/" + Name + ".prefab";
		private const string ConfigPath = ConfigFolder + "/Level_LiquidatorProbe.asset";
		private const string DefinitionName = "Level_LiquidatorProbe";
		private const string DisplayName = "Проба: ликвидаторы";
		private const string IconFrom = DefinitionFolder + "/Level_Curfew.asset";
		private const string ArPath = "Assets/_Data/Weapons/ARConfig.asset";

		private const float XMin = -48f, XMax = 0f, HalfZ = 17f, WallH = 3f;
		private const float CoverOut = 0.85f, CoverStep = 2f;

		private static readonly (string name, float x, float z, float yaw)[] Cars =
		{
			("Sedan_Silver", -10f, -8f, 90f), ("Pickup_Teal", -11f, 8f, 80f),   // the player's side
			("Truck_Mail", -20f, 1f, 5f),                                       // the middle
			("Sedan_Red", -29f, -7f, 95f), ("Pickup_Red", -30f, 8f, 85f), ("Sedan_Navy", -37f, 1f, 10f), // theirs
		};
		private static readonly Vector2[] Blocks = { new(-18f, -12f), new(-19f, 13f), new(-36f, -12f), new(-37f, 12f),
			new(-45f, -7f), new(-45f, 7f) }; // the last two: far spots for the sniper
		internal static readonly Vector3 BlockSize = new(0.8f, 1.3f, 3f); // across the line of fire
		// Riflemen pair up with the nearest one: two on each side.
		private static readonly (string config, float x, float z)[] Posts =
		{
			(LiquidatorBuilder.ConfigPath, -40f, -6f), (LiquidatorBuilder.ConfigPath, -41f, -9f),
			(LiquidatorBuilder.ConfigPath, -40f, 6f), (LiquidatorBuilder.ConfigPath, -41f, 9f),
			(LiquidatorBuilder.GunnerLiquidatorConfigPath, -40.5f, 1f), (LiquidatorBuilder.SniperConfigPath, -46.5f, 7f),
		};

		[MenuItem("Tools/Crowds/Levels/Build Liquidator Probe")]
		public static void Build()
		{
			var configs = new Dictionary<string, LiquidatorConfig>();
			foreach (var (path, _, _) in Posts)
			{
				var liquidator = AssetDatabase.LoadAssetAtPath<LiquidatorConfig>(path);
				if (liquidator == null || liquidator.Prefab == null)
				{
					Debug.LogError($"{Log} {path} is missing: run Tools ▸ Crowds ▸ Content ▸ Build Liquidator first.");
					return;
				}
				configs[path] = liquidator;
			}
			Init();
			var asphalt = Mat("Probe_Asphalt", new Color(0.3f, 0.3f, 0.31f), 0f, 0.12f);
			LevelSurfaces.Tex(asphalt, LevelTextures.Asphalt, new Color(0.3f, 0.3f, 0.31f), 6f);
			var concrete = Mat("Probe_Concrete", new Color(0.62f, 0.6f, 0.56f), 0f, 0.1f);
			var wall = Mat("Probe_Wall", new Color(0.42f, 0.43f, 0.45f), 0f, 0.08f);

			var config = BuildConfig();
			var l = Begin(Name, new Rect(XMin, -HalfZ, XMax - XMin, HalfZ * 2f), asphalt);
			Vector2 a = new(XMin, -HalfZ), b = new(XMax, -HalfZ), c = new(XMax, HalfZ), d = new(XMin, HalfZ);
			WallSeg(l.Walls, "Wall_S", a, b, WallH, wall, null);
			WallSeg(l.Walls, "Wall_E", b, c, WallH, wall, null);
			WallSeg(l.Walls, "Wall_N", c, d, WallH, wall, null);
			WallSeg(l.Walls, "Wall_W", d, a, WallH, wall, null);

			var covers = Child(l.Root.transform, "Covers");
			var cars = Child(l.Props, "Cars");
			foreach (var (name, x, z, yaw) in Cars)
			{
				var car = TunnelLevelBuilder.Car(cars, name, x, z, yaw);
				if (car.TryGetComponent<NavMeshObstacle>(out var obstacle))
					CoverAround(covers, car.transform, obstacle.center, obstacle.size);
			}
			var blocks = Child(l.Props, "Blocks");
			for (int i = 0; i < Blocks.Length; i++)
			{
				var block = Primitive(PrimitiveType.Cube, $"Block_{i + 1}", blocks, concrete,
					V(Blocks[i].x, Blocks[i].y) + Vector3.up * BlockSize.y * 0.5f, Quaternion.identity, BlockSize);
				Solid(block, Vector3.zero, Vector3.one, true);
				CoverAround(covers, block.transform, Vector3.zero, Vector3.one);
			}

			var posts = Child(l.Root.transform, "Liquidators");
			foreach (var (path, x, z) in Posts)
			{
				var post = Child(posts, "Post_" + configs[path].Role);
				post.SetPositionAndRotation(V(x, z), Quaternion.Euler(0f, 90f, 0f)); // facing +X, the player's side
				SetField(post.gameObject.AddComponent<LiquidatorPost>(), "_config", configs[path]);
			}
			FallbackPoint(l, V(-3f, 5f));
			FallbackPoint(l, V(-3f, -5f));

			int coverCount = covers.childCount;
			var prefab = VenueKit.Finish(l, config, V(-3f, 0f), -90f, PrefabPath);
			Definition(prefab, DefinitionName, DisplayName);
			var definition = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/{DefinitionName}.asset");
			var iconFrom = AssetDatabase.LoadAssetAtPath<LevelDefinition>(IconFrom);
			if (definition != null && iconFrom != null)
			{
				var so = new SerializedObject(definition);
				so.FindProperty("_icon").objectReferenceValue = iconFrom.Icon;
				so.ApplyModifiedPropertiesWithoutUndo();
			}
			AddToDevLevels(definition);
			LevelRenderOptimizer.Optimize(PrefabPath);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built {PrefabPath}: {coverCount} cover spots, {Posts.Length} liquidators.");
		}

		// Cover spots on all four sides of a box obstacle (local centre/size), CoverOut beyond its face, every ~CoverStep.
		internal static void CoverAround(Transform parent, Transform t, Vector3 center, Vector3 size)
		{
			Vector3 half = Vector3.Scale(size, t.lossyScale) * 0.5f;
			Vector3 worldCenter = t.TransformPoint(center);
			var rot = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
			void Side(Vector3 normal, Vector3 along, float faceDistance, float length)
			{
				int n = Mathf.Max(1, Mathf.RoundToInt(length / CoverStep));
				for (int i = 0; i < n; i++)
				{
					float s = n == 1 ? 0f : Mathf.Lerp(-length * 0.5f + 0.5f, length * 0.5f - 0.5f, i / (n - 1f));
					Vector3 p = worldCenter + rot * (normal * (faceDistance + CoverOut) + along * s);
					var spot = Child(parent, "Cover");
					spot.position = new Vector3(p.x, FloorY, p.z);
					spot.gameObject.AddComponent<LiquidatorCover>();
				}
			}
			Side(Vector3.right, Vector3.forward, half.x, half.z * 2f);
			Side(Vector3.left, Vector3.forward, half.x, half.z * 2f);
			Side(Vector3.forward, Vector3.right, half.z, half.x * 2f);
			Side(Vector3.back, Vector3.right, half.z, half.x * 2f);
		}

		/// <summary>One fighter from 4 m, from the front and the side, by a camera of its own.</summary>
		private static void CloseUp(Transform who, string path)
		{
			const int size = 500;
			var rt = new RenderTexture(size, size, 24);
			var picture = new Texture2D(size * 2, size, TextureFormat.RGB24, false);
			var cam = new GameObject("CloseUp").AddComponent<Camera>();
			cam.fieldOfView = 40f;
			cam.targetTexture = rt;
			for (int i = 0; i < 2; i++)
			{
				Vector3 from = i == 0 ? who.forward : who.right, at = who.position + Vector3.up;
				cam.transform.position = at + (from + Vector3.up * 0.6f) * 3.5f;
				cam.transform.LookAt(at);
				cam.Render();
				RenderTexture.active = rt;
				picture.ReadPixels(new Rect(0, 0, size, size), i * size, 0);
				RenderTexture.active = null;
			}
			System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
			Object.Destroy(cam.gameObject);
			Object.Destroy(rt);
			Object.Destroy(picture);
		}

		private static LevelConfig BuildConfig()
		{
			var stages = new List<DifficultyStage>
			{
				Breather(DifficultyLevel.level1, 3f, "Проба: впереди отряд ликвидаторов"),
				Step(DifficultyLevel.level2, 0f, new[] { MobsCleared() }, "Убей ликвидаторов: пулемётчик прижимает, лазер снайпера — отойди в сторону"),
				VenueKit.Finish(),
			};
			var config = Config(ConfigPath, stages, new Vector2(6f, 60f), new[] { "AR" }, System.Array.Empty<string>());
			SetField(config, "_startGun", AssetDatabase.LoadAssetAtPath<GunConfig>(ArPath));
			SetField(config, "_startGunAmmo", 240);
			SetField(config, "_allowCheckpoints", false);
			SetField(config, "_allowPerkCards", false);
			SetField(config, "_allowBloodPools", false);
			EditorUtility.SetDirty(config);
			return config;
		}

		private static void AddToDevLevels(LevelDefinition definition)
		{
			var library = AssetDatabase.LoadAssetAtPath<LevelLibrary>(CampaignSetup.LibraryPath);
			if (library == null || definition == null)
				return;
			var so = new SerializedObject(library);
			var list = so.FindProperty("_devLevels");
			for (int i = 0; i < list.arraySize; i++)
				if (list.GetArrayElementAtIndex(i).objectReferenceValue == definition)
					return;
			list.arraySize++;
			list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = definition;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(library);
		}

		// ================================================================== play / check

		private const string PlayKey = "Crowds.LiquidatorProbe.Play", CheckKey = "Crowds.LiquidatorProbe.Check", NightKey = "Crowds.LiquidatorProbe.Night",
			RushKey = "Crowds.LiquidatorProbe.Rush";
		private const string CheckLog = "[Liquidator check]";
		private const string ScenePath = "Assets/Scenes/SampleScene.unity";

		[MenuItem("Tools/Crowds/Levels/Play Liquidator Probe")]
		public static void Play() => Enter(PlayKey);

		[MenuItem("Tools/Crowds/Debug/Check Liquidators In Play Mode")]
		public static void Check() => Enter(CheckKey);

		/// <summary>The same lot under NightLighting: the look of the squad and the visors on a dark level.</summary>
		[MenuItem("Tools/Crowds/Levels/Play Liquidator Probe (Night)")]
		public static void PlayNight() => Enter(PlayKey, true);

		[MenuItem("Tools/Crowds/Debug/Check Liquidators In Play Mode (Night)")]
		public static void CheckNight() => Enter(CheckKey, true);

		/// <summary>The player walks straight at them, never hides, and kills whoever they see: what does it cost?</summary>
		[MenuItem("Tools/Crowds/Debug/Check Liquidator Rush In Play Mode")]
		public static void CheckRush()
		{
			SessionState.SetBool(RushKey, true);
			Enter(CheckKey);
		}

		private static void Enter(string key, bool night = false)
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			SessionState.SetBool(NightKey, night);
			SessionState.SetBool(key, true);
			EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
			EditorApplication.EnterPlaymode();
		}

		[InitializeOnLoadMethod]
		private static void HookPlayMode() => EditorApplication.playModeStateChanged += state =>
		{
			if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(PlayKey, false))
				return;
			SessionState.EraseBool(PlayKey);
			EditorSceneManager.playModeStartScene = null;
		};

		private static bool Select()
		{
			var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/{DefinitionName}.asset");
			if (level == null)
			{
				Debug.LogError($"{Log} Not built yet: Tools ▸ Crowds ▸ Levels ▸ Build Liquidator Probe.");
				return false;
			}
			GameSession.Select(GameMode.Campaign, level, -1, AssetDatabase.LoadAssetAtPath<LevelLibrary>(CampaignSetup.LibraryPath));
			return true;
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void OnPlay()
		{
			bool probe = SessionState.GetBool(PlayKey, false) || SessionState.GetBool(CheckKey, false);
			if (probe && SessionState.GetBool(NightKey, false))
				UnityEngine.SceneManagement.SceneManager.sceneLoaded += AddNight;
			if (SessionState.GetBool(PlayKey, false))
				Select();
			if (!SessionState.GetBool(CheckKey, false))
				return;
			SessionState.EraseBool(CheckKey);
			if (!Select())
				return;
			if (SessionState.GetBool(RushKey, false))
				RunRush();
			else
				RunCheck();
			SessionState.EraseBool(RushKey);
		}

		private const float RushClose = 10f, RushSilence = 2.5f, RushAccuracy = 0.75f, RushDeadBy = 15f;

		// A simulated player: 5.5 m/s along the path to the nearest liquidator, the AR of the probe (10 shots/s, 70, 30 rounds, 2 s
		// reload) at the nearest one in sight within 14 m. The health is endless and the damage counted.
		private static void RunRush()
		{
			bool background = Application.runInBackground;
			Application.runInBackground = true;
			double deadline = EditorApplication.timeSinceStartup + 180;
			const float pool0 = 100000f;
			EcsWorld world = null;
			float start = -1f, taken = 0f, fire = 0f, reload = 0f, diedAt = -1f, nextFrame = 0f, wokenAt = -1f;
			int mag = 30, frames = 0;
			var seen = new Dictionary<int, float>();      // entity → seconds in sight and close, since his last shot
			var silence = new Dictionary<LiquidatorRole, float>();
			var close = new Dictionary<LiquidatorRole, float>();
			var path = new NavMeshPath();

			void Stop(string problem)
			{
				EditorApplication.update -= Tick;
				Application.runInBackground = background;
				EditorSceneManager.playModeStartScene = null;
				var s = LiquidatorSystem.Stats;
				string roles = string.Join(", ", close.Select(c => $"{c.Key} in sight {c.Value:0.0} s, longest silence {silence.GetValueOrDefault(c.Key):0.0} s"));
				string line = $"{CheckLog} rush {(problem == null ? "done: all good" : "FAILED: " + problem)}. {Time.time - wokenAt:0.0} s of fight, damage {taken:0}, " +
				              $"100 health gone after {diedAt:0.0} s; deaths {s.Deaths} of {s.Spawned}, shots {s.Shots} (gunner {s.GunnerShots}, sniper {s.SniperShots}), into walls {s.WallShots}, wild {s.WildShots}; closer than {RushClose} m: {roles}";
				if (problem == null) Debug.Log(line); else Debug.LogError(line);
				EditorApplication.ExitPlaymode();
			}

			bool Sees(Vector3 a, Vector3 b)
			{
				a.y += 1.2f; // the floor is not at zero
				b.y += 1.3f;
				return !BulletBlocker.Active.Any(x => x != null && x.Intersects(a, b, out _));
			}

			void Tick()
			{
				if (!EditorApplication.isPlaying)
				{
					EditorApplication.update -= Tick;
					EditorSceneManager.playModeStartScene = null;
					return;
				}
				if (EditorApplication.timeSinceStartup > deadline)
				{
					Stop("timeout");
					return;
				}
				var player = Object.FindFirstObjectByType<Player>();
				if (!player || LoadingScreen.Instance || Time.timeScale == 0f)
					return;
				world ??= (EcsWorld)typeof(EntryPoint).GetField("_world", BindingFlags.NonPublic | BindingFlags.Instance)
					.GetValue(Object.FindFirstObjectByType<EntryPoint>());
				if (world == null || !world.IsAlive() || LiquidatorSystem.Stats.Spawned == 0 ||
				    world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
					return;
				if (start < 0f)
					start = Time.time;
				float dt = Time.deltaTime;
				foreach (int e in world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
				{
					ref var health = ref world.GetPool<HealthComponent>().Get(e);
					if (Time.time > start + 0.5f)
						taken += Mathf.Max(0f, pool0 - health.CurrentHealth);
					health.CurrentHealth = health.MaxHealth = pool0;
				}
				if (taken >= 100f && diedAt < 0f && wokenAt > 0f)
					diedAt = Time.time - wokenAt;

				var pool = world.GetPool<LiquidatorComponent>();
				Vector3 me = player.transform.position;
				int target = -1, visible = -1;
				float best = float.MaxValue, bestVisible = 14f;
				foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().End())
				{
					ref var l = ref pool.Get(e);
					Vector3 p = l.View.transform.position;
					float distance = Vector3.Distance(p, me);
					if (distance < best) (best, target) = (distance, e);
					if (wokenAt < 0f && distance < 22f) wokenAt = Time.time;
					bool sees = Sees(me, p);
					if (sees && distance < bestVisible) (bestVisible, visible) = (distance, e);
					var role = l.Config.Role;
					if (!sees || distance > RushClose)
					{
						seen[e] = 0f;
						continue;
					}
					close[role] = close.GetValueOrDefault(role) + dt;
					seen[e] = l.LastShot > Time.time - dt * 1.5f && l.LastShot > 0f ? 0f : seen.GetValueOrDefault(e) + dt;
					silence[role] = Mathf.Max(silence.GetValueOrDefault(role), seen[e]);
				}
				if (Time.time > nextFrame && wokenAt > 0f)
				{
					nextFrame = Time.time + 0.4f;
					Debug.Log($"{CheckLog} rushing {Time.time - wokenAt:0.0} s, damage {taken:0}: " + string.Join(" | ", world.Filter<LiquidatorComponent>().Inc<MobComponent>().End().GetRawEntities()
						.Take(world.Filter<LiquidatorComponent>().Inc<MobComponent>().End().GetEntitiesCount()).Select(e =>
						{
							ref var l = ref pool.Get(e);
							var p = l.View.transform.position;
							return $"{l.Config.Role}{e} {l.State} {Vector3.Distance(p, me):0.0} m {(Sees(me, p) ? "sees" : "-")} aim {l.AimTimer:0.0} burst {l.BurstLeft} rest {l.BurstRest:0.0} cd {l.FireCooldown:0.0} mag {l.Magazine} rel {l.ReloadTimer:0.0} lost {l.SightLost:0.0} off {Vector3.Angle(l.View.transform.forward, me - p):0}{(e == visible ? " <<" : "")}";
						})));
					RoadChapter.Frame($"Logs/LiquidatorRush_{frames++:00}.png");
				}
				if (target < 0)
				{
					var problems = new List<string>();
					foreach (var (role, longest) in silence)
						if (longest > (role == LiquidatorRole.Sniper ? RushSilence + 1f : RushSilence))
							problems.Add($"{role} silent for {longest:0.0} s in front of the player");
					if (diedAt < 0f || diedAt > RushDeadBy) problems.Add("walking straight in is survivable");
					if (LiquidatorSystem.Stats.WallShots > 0) problems.Add($"{LiquidatorSystem.Stats.WallShots} shots into an obstacle");
					Stop(problems.Count == 0 ? null : string.Join(", ", problems));
					return;
				}
				var agent = player.GetComponent<NavMeshAgent>();
				if (best > 2.5f && NavMesh.CalculatePath(me, pool.Get(target).View.transform.position, agent.areaMask, path) && path.corners.Length > 1)
					agent.Warp(Vector3.MoveTowards(me, path.corners[1], 5.5f * dt));

				fire -= dt;
				if (reload > 0f)
				{
					reload -= dt;
					if (reload <= 0f)
						mag = 30;
				}
				else if (visible >= 0 && fire <= 0f)
				{
					fire = 0.1f;
					if (--mag <= 0)
						reload = 2f;
					if (Random.value < RushAccuracy)
					{
						ref var hit = ref world.CreateSimpleEntity<RequestDamageComponent>();
						hit.Target = world.PackEntity(visible);
						hit.Damage = 70f;
					}
				}
			}

			EditorApplication.update += Tick;
		}

		private static void AddNight(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
		{
			UnityEngine.SceneManagement.SceneManager.sceneLoaded -= AddNight;
			SessionState.EraseBool(NightKey);
			var night = new GameObject("Night");
			night.SetActive(false);
			night.AddComponent<NightLighting>();
			night.SetActive(true);
		}

		/// <summary>
		/// Plays the probe by itself with an unkillable, idle player: wakes the squad, stands still (they should peek, shoot
		/// at most MaxShooters at a time, grenade and flank the camper), moves to the side (covers seen → they move), hides
		/// behind the mail van (the gunner fires at its edge), then kills them (bodies stay, the stage ends). Roles by the
		/// counters of LiquidatorSystem.Stats: pairs, gunner, sniper. Frames: Logs/Liquidators_NN.png; "[Liquidator check]" in the console.
		/// </summary>
		private static void RunCheck()
		{
			bool background = Application.runInBackground;
			Application.runInBackground = true;
			double deadline = EditorApplication.timeSinceStartup + 240;
			EcsWorld world = null;
			float start = -1f, nextLog = 0f;
			double killedAt = 0;
			int phase = 0, frames = 0;
			bool laserShot = false, crouchShot = false;
			float inCover = 0f, crouched = 0f;
			var hurt = new float[6]; // damage to the player by phase
			var bodies = new List<Liquidator>();

			void Stop(int code, string why)
			{
				EditorApplication.update -= Tick;
				Application.runInBackground = background;
				EditorSceneManager.playModeStartScene = null;
				var s = LiquidatorSystem.Stats;
				string line = $"{CheckLog} {(code == 0 ? "done" : "FAILED")}: {why}. spawned {s.Spawned}, peeks {s.Peeks}, shots {s.Shots}, " +
				              $"max shooters {s.MaxShooters}, grenades {s.Grenades}, flanks {s.Flanks}, cover moves {s.CoverMoves}, deaths {s.Deaths}, frames {frames}; " +
				              $"reloads {s.Reloads} (pair overlaps {s.PairReloadOverlaps}); gunner shots {s.GunnerShots}, reloads {s.GunnerReloads}, edge bursts {s.EdgeBursts}; into walls {s.WallShots}, wild {s.WildShots}; " +
				              $"sniper shots {s.SniperShots}, without laser {s.SniperNoLaser}, min interval {s.SniperMinInterval:0.00} s, min range {s.SniperMinRange:0.0} m; crouched {crouched:0.0} of {inCover:0.0} s in cover; damage in the open (19.5 s) {hurt[2]:0}, round their flank (12 s) {hurt[3]:0}, behind the van (16 s) {hurt[4]:0}";
				if (code == 0) Debug.Log(line); else Debug.LogError(line);
				if (Application.isBatchMode)
					EditorApplication.Exit(code);
				else
					EditorApplication.ExitPlaymode();
			}

			void Warp(Player player, float x, float z) =>
				player.GetComponent<NavMeshAgent>().Warp(V(x, z));

			void Tick()
			{
				if (!EditorApplication.isPlaying)
				{
					EditorApplication.update -= Tick;
					EditorSceneManager.playModeStartScene = null;
					return;
				}
				if (EditorApplication.timeSinceStartup > deadline)
				{
					Stop(1, $"timeout in phase {phase}");
					return;
				}
				// After the kill the win window pauses the game: judge by the editor clock.
				if (phase == 5)
				{
					if (EditorApplication.timeSinceStartup > killedAt + 5)
						Judge();
					return;
				}
				var player = Object.FindFirstObjectByType<Player>();
				if (!player || LoadingScreen.Instance || Time.timeScale == 0f)
					return;
				world ??= (EcsWorld)typeof(EntryPoint).GetField("_world", BindingFlags.NonPublic | BindingFlags.Instance)
					.GetValue(Object.FindFirstObjectByType<EntryPoint>());
				if (world == null || !world.IsAlive())
					return;
				foreach (int e in world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
				{
					ref var health = ref world.GetPool<HealthComponent>().Get(e);
					hurt[Mathf.Clamp(phase, 0, 5)] += health.MaxHealth - health.CurrentHealth;
					health.CurrentHealth = health.MaxHealth;
				}
				if (world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
					return;
				var pool = world.GetPool<LiquidatorComponent>();
				var filter = world.Filter<LiquidatorComponent>().Inc<MobComponent>().End();
				if (start < 0f)
				{
					if (LiquidatorSystem.Stats.Spawned == 0)
						return;
					start = Time.time;
					foreach (int e in filter)
						bodies.Add(pool.Get(e).View);
					Debug.Log($"{CheckLog} {bodies.Count} liquidators at their posts.");
				}
				float t = Time.time - start;

				foreach (int e in filter)
				{
					ref var l = ref pool.Get(e);
					if (l.State != LiquidatorState.Cover)
						continue;
					inCover += Time.deltaTime;
					if (!l.View.Body.Animator.GetCurrentAnimatorStateInfo(0).IsName("Crouch"))
						continue;
					crouched += Time.deltaTime;
					if (!crouchShot && t > 6f && l.ReloadTimer <= 0f && l.Timer < 0.5f && l.Config.Role == LiquidatorRole.Rifleman && !l.View.Body.Animator.IsInTransition(0))
					{
						crouchShot = true;
						CloseUp(l.View.transform, "Logs/Liquidators_crouch.png");
					}
				}
				if (!laserShot)
					foreach (int e in filter)
						if (pool.Get(e).Locked)
						{
							laserShot = true;
							RoadChapter.Frame("Logs/Liquidators_laser.png");
						}
				if (t >= nextLog)
				{
					nextLog = t + 2f;
					RoadChapter.Frame($"Logs/Liquidators_{frames++:00}_p{phase}.png");
					var states = string.Join(" | ", filter.GetRawEntities().Take(filter.GetEntitiesCount()).Select(e =>
					{
						ref var l = ref pool.Get(e);
						var p = l.View.transform.position;
						return $"{l.Config.Role} {l.State}{(l.HasToken ? "*" : "")} ({p.x:0.0},{p.z:0.0}) mag {l.Magazine}{(l.LaserOn ? $" laser, aim {l.AimTimer:0.0}" : "")}{(l.OnEdge ? " edge" : "")}";
					}));
					Debug.Log($"{CheckLog} {t:0.0} s phase {phase}, player {player.transform.position}: {states}");
				}

				switch (phase)
				{
					case 0 when t > 1f:
						Warp(player, -15f, -3f); // in the open in front of the middle band
						phase = 1;
						break;
					case 1 when t > 2.5f:
						// "A shot": wakes the squad even if no one is within AlertRange yet.
						foreach (int e in filter)
						{
							ref var hit = ref world.CreateSimpleEntity<RequestDamageComponent>();
							hit.Target = world.PackEntity(e);
							hit.Damage = 1f;
							break;
						}
						phase = 2;
						break;
					case 2 when t > 22f: // camped long enough: grenades and a flank expected
						Warp(player, -22f, 14.5f); // round the north side: their covers become visible
						phase = 3;
						break;
					case 3 when t > 34f:
						Warp(player, -17f, 1f); // hidden behind the mail van: the gunner keeps its edge under fire
						phase = 4;
						break;
					case 4 when t > 50f:
						foreach (int e in filter)
						{
							ref var kill = ref world.CreateSimpleEntity<RequestDamageComponent>();
							kill.Target = world.PackEntity(e);
							kill.Damage = 10000f;
						}
						killedAt = EditorApplication.timeSinceStartup;
						phase = 5;
						break;
				}
			}

			void Judge()
			{
					{
						var filter = world.Filter<LiquidatorComponent>().Inc<MobComponent>().End();
						var s = LiquidatorSystem.Stats;
						int maxAllowed = bodies.Count > 0 && bodies[0] != null && bodies[0].TryGetComponent<Mob>(out _)
							? AssetDatabase.LoadAssetAtPath<LiquidatorConfig>(LiquidatorBuilder.ConfigPath).MaxShooters : 2;
						var problems = new List<string>();
						if (s.Spawned != Posts.Length) problems.Add($"spawned {s.Spawned} of {Posts.Length}");
						if (s.Shots == 0) problems.Add("no shots");
						if (s.MaxShooters > maxAllowed) problems.Add($"{s.MaxShooters} shooters at once");
						if (s.Grenades + s.Flanks == 0) problems.Add("no grenade or flank against a camper");
						if (s.CoverMoves == 0) problems.Add("nobody changed cover");
						if (s.Reloads == 0) problems.Add("nobody reloaded");
						if (s.PairReloadOverlaps > 0) problems.Add($"both of a pair reloading {s.PairReloadOverlaps} times");
						if (s.GunnerShots == 0) problems.Add("the gunner never fired");
						if (s.GunnerReloads > 0) problems.Add($"the gunner reloaded {s.GunnerReloads} times");
						if (s.EdgeBursts == 0) problems.Add("the gunner never fired at an edge");
						if (s.WallShots > 0) problems.Add($"{s.WallShots} shots into an obstacle at the muzzle");
						if (s.WildShots > 0) problems.Add($"{s.WildShots} shots far off the player");
						if (crouched < inCover * 0.5f) problems.Add("they hardly crouch in cover");
						var sniper = AssetDatabase.LoadAssetAtPath<LiquidatorConfig>(LiquidatorBuilder.SniperConfigPath);
						if (s.SniperShots == 0) problems.Add("the sniper never fired");
						if (s.SniperNoLaser > 0) problems.Add($"{s.SniperNoLaser} sniper shots without the laser");
						if (s.SniperShots > 1 && s.SniperMinInterval < sniper.ShotInterval - 0.05f) problems.Add($"sniper shots {s.SniperMinInterval:0.00} s apart");
						if (s.SniperShots > 0 && s.SniperMinRange < sniper.MinRange) problems.Add($"the sniper fired from {s.SniperMinRange:0.0} m");
						if (s.Deaths != s.Spawned) problems.Add($"{s.Deaths} deaths");
						if (bodies.Any(v => v == null || !v.gameObject.activeInHierarchy)) problems.Add("a body vanished");
						if (filter.GetEntitiesCount() != 0) problems.Add("liquidators left in the world");
						Stop(problems.Count == 0 ? 0 : 1, problems.Count == 0 ? "all good" : string.Join(", ", problems));
					}
			}

			EditorApplication.update += Tick;
		}
	}
}
