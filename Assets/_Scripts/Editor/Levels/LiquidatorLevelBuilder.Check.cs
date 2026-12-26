using System.Linq;
using System.Reflection;
using ECS;
using Leopotam.EcsLite;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Plays "Пит-стоп" by itself: Tools ▸ Crowds ▸ Debug ▸ Check Liquidators Level In Play Mode. Watches the opening, walks the ring
	/// (NavMeshAgent paths of the player, so a closed way is found), shoots like a mediocre player who never hides, holds the yard, leaves
	/// with the motorhome; can't be killed, stops before the win is recorded. Frames: Logs/LiqLevel_NN_&lt;stage&gt;.png; the damage taken and the
	/// hits spent on every stage: "[Liquidators level check]" in the console. In batch mode quits with a code.
	/// </summary>
	public static partial class LiquidatorLevelBuilder
	{
		private const string TestKey = "Crowds.LiquidatorLevel.Check", CheckLog = "[Liquidators level check]";
		private const float BotSpeed = 5f, BotRange = 15f, BotAccuracy = 0.4f;

		internal static bool Sees(Vector3 from, Vector3 to) =>
			!BulletBlocker.Active.Any(b => b != null && b.Intersects(from + Vector3.up * 1.3f, to + Vector3.up * 1.3f, out _));

		[MenuItem("Tools/Crowds/Debug/Check Liquidators Level In Play Mode")]
		public static void CheckGameplay()
		{
			SessionState.SetBool(TestKey, true);
			EditorSceneManager.playModeStartScene = Get<SceneAsset>("Assets/Scenes/SampleScene.unity");
			EditorApplication.EnterPlaymode();
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void TestStart()
		{
			if (!SessionState.GetBool(TestKey, false))
				return;
			SessionState.EraseBool(TestKey);
			bool background = Application.runInBackground;
			Application.runInBackground = true;
			var library = Get<LevelLibrary>(CampaignSetup.LibraryPath);
			var level = Get<LevelDefinition>($"{VenueKit.DefinitionFolder}/{Name}.asset");
			GameSession.Select(GameMode.Campaign, level, library.Levels.ToList().IndexOf(level), library);

			double deadline = EditorApplication.timeSinceStartup + 720;
			EcsWorld world = null;
			DifficultyStage stage = null;
			var path = new NavMeshPath();
			float since = 0f, line = 0f, nextFrame = 0f, hurt = 0f, fire = 0f, reload = 0f, stuck = 0f;
			int lastTick = 0, frames = 0, shots = 0, mag = 30, spawned = 0, seen = 0;
			int wheels = 0, closeUps = 0;
			float closeUpAt = 0f;
			bool respawned = false, carried = false;
			float herLeast = float.MaxValue, workAt = 0f;
			int works = 0, cards = 0;
			Liquidator lookout = null;
			Vector3 lookoutAt = default, lookoutFrom = default;
			int lookoutShots = 0;
			float lookoutShotAt = 0f;

			void Stop(string problem)
			{
				EditorApplication.update -= Tick;
				Application.runInBackground = background;
				EditorSceneManager.playModeStartScene = null;
				var s = LiquidatorSystem.Stats;
				Debug.Log($"{CheckLog} {(problem == null ? "done" : "FAILED: " + problem)}, {frames} frames; liquidators {s.Spawned}, dead {s.Deaths}, shots {s.Shots}, " +
				          $"sniper {s.SniperShots}, grenades {s.Grenades}, flanks {s.Flanks}, into walls {s.WallShots}");
				if (Application.isBatchMode)
					EditorApplication.Exit(problem == null ? 0 : 1);
				else
					EditorApplication.ExitPlaymode();
			}

			void Report()
			{
				if (stage != null && herLeast < float.MaxValue)
					Debug.Log($"{CheckLog} {stage.DifficultyLevel}: Jody's least health {herLeast:0}");
				herLeast = float.MaxValue;
				if (stage != null)
					Debug.Log($"{CheckLog} {stage.DifficultyLevel} took {Time.time - since:0.0} s, damage taken {hurt:0}, rounds {shots}; so far their shots {LiquidatorSystem.Stats.Shots}, sniper {LiquidatorSystem.Stats.SniperShots}, grenades {LiquidatorSystem.Stats.Grenades}");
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
					Report();
					Stop($"timeout in {stage?.DifficultyLevel}");
					return;
				}
				var player = Object.FindFirstObjectByType<Player>();
				if (!player || LoadingScreen.Instance || Time.timeScale == 0f)
					return;
				if (world != null && !world.IsAlive())
					world = null;
				world ??= (EcsWorld)typeof(EntryPoint).GetField("_world", BindingFlags.NonPublic | BindingFlags.Instance)
					.GetValue(Object.FindFirstObjectByType<EntryPoint>());
				if (!world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) || difficulty.Stage == null)
					return;
				if (Time.frameCount == lastTick) // the Editor ticks more often than the game
					return;
				lastTick = Time.frameCount;
				float dt = Time.deltaTime;

				if (world.TryGetAsSingleton<EscortComponent>(out var escort) && stage != null)
				{
					if (escort.State == EscortState.Dead)
					{
						Report();
						RoadChapter.Frame("Logs/LiqLevel_jody_dead.png");
						Stop($"Jody is killed in {stage.DifficultyLevel}");
						return;
					}
					foreach (int e in world.Filter<EscortComponent>().Inc<HealthComponent>().End())
						herLeast = Mathf.Min(herLeast, world.GetPool<HealthComponent>().Get(e).CurrentHealth);
					if (stage.DifficultyLevel is DifficultyLevel.level7 or DifficultyLevel.level8 && !world.IsDialogueActive() && works < 6 && Time.time > workAt)
					{
						workAt = Time.time + 2.3f;
						CloseUp($"Logs/LiqLevel_jody_{works}.png", escort.View.transform, works++ % 2 == 0 ? new Vector3(2.2f, 1.6f, -1.2f) : new Vector3(-0.4f, 2.6f, -2.8f));
					}
				}
				foreach (int e in world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
				{
					ref var health = ref world.GetPool<HealthComponent>().Get(e);
					hurt += health.MaxHealth - health.CurrentHealth;
					health.CurrentHealth = health.MaxHealth;
				}
				if (stage != difficulty.Stage)
				{
					Report();
					stage = difficulty.Stage;
					since = Time.time;
					nextFrame = 0.4f;
					hurt = 0f;
					shots = 0;
					stuck = 0f;
					Debug.Log($"{CheckLog} {stage.DifficultyLevel}: {stage.Objective}");
					if (stage.DifficultyLevel == DifficultyLevel.finish)
					{
						Stop(LiquidatorSystem.Stats.Deaths != LiquidatorSystem.Stats.Spawned ? "liquidators left" : null);
						return;
					}
				}
				if (world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
				{
					since += dt;
					if (Object.FindFirstObjectByType<PerkChoiceWindow>() is { IsOpen: true } perks)
						KeyLevelBuilder.SetField(perks, "_choice", 0);
					return;
				}
				int lying = 0;
				foreach (int e in world.Filter<LootComponent>().End())
					if (world.GetPool<LootComponent>().Get(e).LootType == LootType.PerkCard)
						lying++;
				if (lying != cards)
				{
					Debug.Log($"{CheckLog} perk cards on the ground {cards} → {lying} in {stage.DifficultyLevel}");
					cards = lying;
				}
				float t = Time.time - since;
				var at = stage.DifficultyLevel;
				var me = player.transform.position;
				var cam = Camera.main;

				// The lookout of the opening must leave the picture on his feet.
				if (Object.FindFirstObjectByType<WheelStory>() is { Lookout: { } watcher } && !respawned)
				{
					if (watcher.gameObject.activeSelf)
					{
						if (lookout == null)
							lookoutFrom = watcher.transform.position;
						(lookout, lookoutAt) = (watcher, watcher.transform.position);
						// How he runs, from near: a dozen frames of the way.
						if ((lookoutAt - lookoutFrom).magnitude > 0.05f && lookoutShots < 12 && Time.time > lookoutShotAt)
						{
							lookoutShotAt = Time.time + 0.09f;
							CloseUp($"Logs/LiqLevel_lookout_{lookoutShots:00}.png", watcher.transform, lookoutShots++ % 2 == 0 ? new Vector3(3.6f, 1.6f, 0.6f) : new Vector3(1.6f, 1.8f, 3.4f));
						}
					}
					else if (lookout != null)
					{
						lookout = null;
						Debug.Log($"{CheckLog} the lookout is gone at {lookoutAt}, on screen {cam.WorldToViewportPoint(lookoutAt + Vector3.up)}, {t:0.0} s, scene {world.IsStoryScene()}");
					}
				}

				// Nobody may appear before the player's eyes.
				if (LiquidatorSystem.Stats.Spawned != spawned)
				{
					spawned = LiquidatorSystem.Stats.Spawned;
					foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().End())
					{
						var p = world.GetPool<LiquidatorComponent>().Get(e).View.transform.position;
						var v = cam.WorldToViewportPoint(p + Vector3.up);
						Debug.Log($"{CheckLog} {at} post {p}, {(p - me).magnitude:0} m, on screen {v.z > 0f && v.x is > 0f and < 1f && v.y is > 0f and < 1f} ({v.x:0.00}, {v.y:0.00})");
					}
				}

				// Once from the checkpoint: the scene must not play again, the squad and Jody's work must be in place.
				if (at == DifficultyLevel.level8 && !respawned && t > 2.5f)
				{
					respawned = true;
					Report();
					world = null;
					stage = null;
					spawned = 0;
					Debug.Log($"{CheckLog} respawn at the checkpoint");
					CheckpointSession.RequestRestore();
					CheckpointSession.ReloadLevel();
					return;
				}

				if (t > nextFrame)
				{
					nextFrame = t + (world.IsStoryScene() ? 1.2f : at is DifficultyLevel.level5 or DifficultyLevel.level6 ? 1f : 3.5f);
					RoadChapter.Frame($"Logs/LiqLevel_{frames++:00}_{at}.png");
					if (world.IsStoryScene() || at is >= DifficultyLevel.level4 and <= DifficultyLevel.level6 && t < 6f)
						ScreenCapture.CaptureScreenshot($"Logs/LiqLevel_ui_{frames - 1:00}.png"); // with the dialogue panel or the hints
					Debug.Log($"{CheckLog} frame {frames - 1} {at} {t:0.0} s: player {me}, mobs {world.Filter<MobComponent>().Inc<HealthComponent>().End().GetEntitiesCount()}, hurt {hurt:0}");
				}
				if (world.TryGetAsSingleton<BarkComponent>(out var bark) && bark.Line < bark.Config.Lines.Count && bark.Config.GetInstanceID() * 10 + bark.Line != seen)
				{
					seen = bark.Config.GetInstanceID() * 10 + bark.Line;
					Debug.Log($"{CheckLog} bark: {bark.Config.Lines[bark.Line].Text}");
				}
				if (world.IsDialogueActive())
				{
					if ((line += dt) < 1.3f)
						return;
					line = 0f;
					ref var talk = ref world.GetAsSingleton<DialogueComponent>();
					Debug.Log($"{CheckLog} line: {talk.Config.Lines[talk.Line].Text}");
					if (talk.Line < talk.Config.Lines.Count - 1)
						talk.Line++;
					else
						world.DeleteAllWith<DialogueComponent>();
					return;
				}
				if (world.IsStoryScene())
					return;

				// Fight whoever is in sight, otherwise walk.
				int target = -1;
				float best = float.MaxValue;
				var pool = world.GetPool<MobComponent>();
				var healths = world.GetPool<HealthComponent>();
				foreach (int e in world.Filter<MobComponent>().Inc<HealthComponent>().End())
				{
					float d = (pool.Get(e).Value.transform.position - me).magnitude;
					if (healths.Get(e).CurrentHealth <= 0f || d >= best)
						continue;
					best = d;
					target = e;
				}
				bool visible = target >= 0 && best < BotRange && Sees(me, pool.Get(target).Value.transform.position);
				Vector3 goal = me;
				if (at == DifficultyLevel.level5 && visible && world.IsCarrying())
					world.CreateSimpleEntity<RequestDropLoadComponent>();
				switch (at)
				{
					case DifficultyLevel.tutorial: goal = V(-31f, -LegZ); break;
					case DifficultyLevel.level2: goal = V(-67f, -LegZ); break;
					case DifficultyLevel.level4: goal = world.GetAsSingleton<CarryComponent>().Position; break;
					case DifficultyLevel.level5 when wheels < 2 && !visible: // carries it to the squad, leaves it for the fight
					case DifficultyLevel.level6:
						if (!world.IsCarrying())
						{
							goal = world.GetAsSingleton<CarryComponent>().Position;
							break;
						}
						goal = at == DifficultyLevel.level5 ? To3(WheelRest) : Object.FindFirstObjectByType<CarryLoad>().Goal.position + Vector3.forward;
						if (at == DifficultyLevel.level5 && (goal - me).magnitude < 1f || visible && best < 7f) // drops it, shoots, picks it up again
							world.CreateSimpleEntity<RequestDropLoadComponent>();
						break;
					case DifficultyLevel.level9: goal = V(VanX, 25.2f); break;
					case DifficultyLevel.level7: goal = V(-11f, 27f); break;
					default:
						if (target >= 0 && !visible)
							goal = pool.Get(target).Value.transform.position;
						break;
				}
				var agent = player.GetComponent<NavMeshAgent>();
				goal.y = me.y;
				bool carrying = world.IsCarrying();
				if (carrying && closeUps < 5 && Time.time > closeUpAt)
				{
					closeUpAt = Time.time + 0.45f;
					CloseUp($"Logs/LiqLevel_near_{closeUps}.png", player.transform, new[] { new Vector3(0f, 1.6f, 3.6f), new Vector3(2.6f, 1.5f, 2.4f), new Vector3(-3.4f, 1.3f, 0.6f), new Vector3(0.4f, 4.2f, 3f), new Vector3(-2.4f, 1.6f, 2.6f) }[closeUps++]);
				}
				if (carrying != carried)
				{
					carried = carrying;
					closeUpAt = Time.time + 0.6f;
					Debug.Log($"{CheckLog} {(carrying ? "takes" : "lets go of")} the wheel at {me}, {t:0.0} s, enemy {(target >= 0 ? best : -1f):0.0} m");
					RoadChapter.Frame($"Logs/LiqLevel_wheel_{wheels++:00}.png");
				}
				if ((goal - me).magnitude > 0.5f)
				{
					if (NavMesh.SamplePosition(goal, out var hit, 3f, agent.areaMask) && NavMesh.CalculatePath(me, hit.position, agent.areaMask, path) &&
					    path.status == NavMeshPathStatus.PathComplete && path.corners.Length > 1)
					{
						stuck = 0f;
						float speed = carrying ? world.GetPool<MoveComponent>().Get(player.Entity).Speed : BotSpeed;
						agent.Warp(Vector3.MoveTowards(me, path.corners[1], speed * Mathf.Min(dt, 0.05f)));
						if (carrying)
							player.transform.rotation = Quaternion.LookRotation(new Vector3(path.corners[1].x - me.x, 0f, path.corners[1].z - me.z) + player.transform.forward * 0.001f);
					}
					else if ((stuck += dt) > 12f)
					{
						Stop($"no way from {me} to {goal} in {at}");
						return;
					}
				}

				fire -= dt;
				if (reload > 0f)
				{
					if ((reload -= dt) <= 0f)
						mag = 30;
				}
				else if (visible && !carrying && fire <= 0f)
				{
					fire = 0.1f;
					shots++;
					if (--mag <= 0)
						reload = 2f;
					if (Random.value < BotAccuracy)
					{
						ref var hit = ref world.CreateSimpleEntity<RequestDamageComponent>();
						hit.Target = world.PackEntity(target);
						hit.Damage = 70f;
					}
				}
			}
			EditorApplication.update += Tick;
		}

		// The player from near: how he holds the wheel.
		private static void CloseUp(string file, Transform who, Vector3 from)
		{
			var camera = new GameObject("CloseUp").AddComponent<Camera>();
			camera.transform.position = who.position + who.rotation * from;
			camera.transform.LookAt(who.position + Vector3.up * 1.05f);
			camera.fieldOfView = 40f;
			camera.backgroundColor = Color.gray;
			camera.clearFlags = CameraClearFlags.SolidColor;
			var lamp = camera.gameObject.AddComponent<Light>();
			(lamp.type, lamp.range, lamp.intensity) = (LightType.Point, 12f, 14f);
			var target = new RenderTexture(700, 700, 24);
			camera.targetTexture = target;
			camera.Render();
			RenderTexture.active = target;
			var picture = new Texture2D(700, 700, TextureFormat.RGB24, false);
			picture.ReadPixels(new Rect(0, 0, 700, 700), 0, 0);
			System.IO.File.WriteAllBytes(file, picture.EncodeToPNG());
			RenderTexture.active = null;
			Object.DestroyImmediate(camera.gameObject);
		}
	}
}
