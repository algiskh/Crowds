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
	/// Plays "Перекличка" by itself: Tools ▸ Crowds ▸ Debug ▸ Check Roll Call Level In Play Mode. Watches the three scenes, walks the level
	/// (NavMeshAgent paths of the player, so a closed way is found), shoots like a mediocre player who never hides, respawns once after
	/// the doctor's scene; can't be killed, stops before the win is recorded. Frames: Logs/RollCall_NN_&lt;stage&gt;.png; the damage taken and the
	/// hits spent on every stage: "[Roll call check]" in the console. In batch mode quits with a code.
	/// </summary>
	public static partial class TownLevelBuilder
	{
		private const string RcTestKey = "Crowds.RollCall.Check", RcCheckLog = "[Roll call check]";
		private const float BotSpeed = 5f, BotRange = 15f, BotAccuracy = 0.4f;

		[MenuItem("Tools/Crowds/Debug/Check Roll Call Level In Play Mode")]
		public static void CheckRollCall()
		{
			SessionState.SetBool(RcTestKey, true);
			EditorSceneManager.playModeStartScene = RcLoad<SceneAsset>("Assets/Scenes/SampleScene.unity");
			EditorApplication.EnterPlaymode();
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void RcTestStart()
		{
			if (!SessionState.GetBool(RcTestKey, false))
				return;
			SessionState.EraseBool(RcTestKey);
			bool background = Application.runInBackground;
			Application.runInBackground = true;
			var library = RcLoad<LevelLibrary>(CampaignSetup.LibraryPath);
			var level = RcLoad<LevelDefinition>($"{VenueKit.DefinitionFolder}/{RcAssetName}.asset");
			GameSession.Select(GameMode.Campaign, level, library.Levels.ToList().IndexOf(level), library);

			double deadline = EditorApplication.timeSinceStartup + 720;
			EcsWorld world = null;
			DifficultyStage stage = null;
			var path = new NavMeshPath();
			float since = 0f, line = 0f, nextFrame = 0f, hurt = 0f, fire = 0f, reload = 0f, stuck = 0f, low = 0f, theirs = 0f;
			int lastTick = 0, frames = 0, shots = 0, mag = 30, spawned = 0, seen = 0;
			bool sceneShot = false, respawned = false;

			void Stop(string problem)
			{
				EditorApplication.update -= Tick;
				Application.runInBackground = background;
				EditorSceneManager.playModeStartScene = null;
				var s = LiquidatorSystem.Stats;
				Debug.Log($"{RcCheckLog} {(problem == null ? "done" : "FAILED: " + problem)}, {frames} frames; liquidators {s.Spawned}, dead {s.Deaths}, shots {s.Shots}, " +
				          $"sniper {s.SniperShots}, grenades {s.Grenades}, flanks {s.Flanks}, into walls {s.WallShots}");
				if (Application.isBatchMode)
					EditorApplication.Exit(problem == null ? 0 : 1);
				else
					EditorApplication.ExitPlaymode();
			}

			void Report()
			{
				if (stage != null)
					Debug.Log($"{RcCheckLog} {stage.DifficultyLevel} took {Time.time - since:0.0} s, damage taken {hurt:0}, rounds {shots}; so far their shots {LiquidatorSystem.Stats.Shots}, sniper {LiquidatorSystem.Stats.SniperShots}, grenades {LiquidatorSystem.Stats.Grenades}");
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
					Debug.Log($"{RcCheckLog} {stage.DifficultyLevel}: {stage.Objective}");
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
				float t = Time.time - since;
				var at = stage.DifficultyLevel;
				var me = player.transform.position;
				var cam = Camera.main;

				// Nobody may appear before the player's eyes.
				if (LiquidatorSystem.Stats.Spawned != spawned)
				{
					spawned = LiquidatorSystem.Stats.Spawned;
					foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().End())
					{
						var p = world.GetPool<LiquidatorComponent>().Get(e).View.transform.position;
						var v = cam.WorldToViewportPoint(p + Vector3.up);
						Debug.Log($"{RcCheckLog} {at} post {p}, {(p - me).magnitude:0} m, on screen {v.z > 0f && v.x is > 0f and < 1f && v.y is > 0f and < 1f} ({v.x:0.00}, {v.y:0.00})");
					}
				}

				// Once from the checkpoint: the scene must not play again, the doctor lies there, the two stand in their places.
				if (at == DifficultyLevel.level6 && !respawned && t > 2.5f)
				{
					respawned = true;
					Report();
					world = null;
					stage = null;
					spawned = 0;
					Debug.Log($"{RcCheckLog} respawn at the checkpoint");
					CheckpointSession.RequestRestore();
					CheckpointSession.ReloadLevel();
					return;
				}

				if (t > nextFrame)
				{
					nextFrame = t + (world.IsStoryScene() ? 1.2f : 3.5f);
					RoadChapter.Frame($"Logs/RollCall_{frames++:00}_{at}.png");
					if (world.IsStoryScene())
						ScreenCapture.CaptureScreenshot($"Logs/RollCall_ui_{frames - 1:00}.png"); // with the dialogue panel
					Debug.Log($"{RcCheckLog} frame {frames - 1} {at} {t:0.0} s: player {me}, mobs {world.Filter<MobComponent>().Inc<HealthComponent>().End().GetEntitiesCount()}, hurt {hurt:0}");
				}
				if (world.TryGetAsSingleton<BarkComponent>(out var bark) && bark.Line < bark.Config.Lines.Count && bark.Config.GetInstanceID() * 10 + bark.Line != seen)
				{
					seen = bark.Config.GetInstanceID() * 10 + bark.Line;
					Debug.Log($"{RcCheckLog} bark: {bark.Config.Lines[bark.Line].Text}");
				}
				if (world.IsDialogueActive())
				{
					if ((line += dt) < 1.3f)
						return;
					line = 0f;
					ref var talk = ref world.GetAsSingleton<DialogueComponent>();
					Debug.Log($"{RcCheckLog} line: {talk.Config.Lines[talk.Line].Text}");
					if (talk.Line < talk.Config.Lines.Count - 1)
						talk.Line++;
					else
						world.DeleteAllWith<DialogueComponent>();
					return;
				}
				if (world.IsStoryScene())
				{
					if (!sceneShot && Object.FindFirstObjectByType<LevelScenes>().Flash.activeSelf)
					{
						sceneShot = true;
						RoadChapter.Frame("Logs/RollCall_shot.png");
					}
					return;
				}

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
				// First behind a planter without shooting: does he duck, does it save him, do they hide as well.
				bool hiding = at == DifficultyLevel.level7 && t < 12f;
				if (hiding && t > 5f)
				{
					if (world.GetAsSingleton<CrouchComponent>().Low > 0.9f)
						low += dt;
					foreach (int e in world.Filter<LiquidatorComponent>().End())
						if (world.GetPool<LiquidatorComponent>().Get(e).Cover != null)
							theirs += dt;
				}
				else if (low >= 0f && at == DifficultyLevel.level7 && !hiding)
				{
					Debug.Log($"{RcCheckLog} behind the planter for 7 s: ducked {low:0.0} s, hurt {hurt:0} since the stage began, liquidators holding a cover {theirs:0.0} man-seconds");
					low = -1f;
				}
				bool visible = target >= 0 && best < BotRange && LiquidatorLevelBuilder.Sees(me, pool.Get(target).Value.transform.position);
				Vector3 goal = me;
				switch (at)
				{
					case DifficultyLevel.level4: goal = V(-65f, 0f); break;
					case DifficultyLevel.level7 when hiding: goal = V(-76.4f, -4.5f); break;
					case DifficultyLevel.level8: goal = To3(RcMedic); break;
					case DifficultyLevel.boss: goal = V(RcExitGate.x - 8f, RcExitGate.y); break;
					default:
						if (target >= 0 && !visible)
							goal = pool.Get(target).Value.transform.position;
						break;
				}
				var agent = player.GetComponent<NavMeshAgent>();
				goal.y = me.y;
				if ((goal - me).magnitude > 0.5f)
				{
					if (NavMesh.SamplePosition(goal, out var hit, 3f, agent.areaMask) && NavMesh.CalculatePath(me, hit.position, agent.areaMask, path) &&
					    path.status == NavMeshPathStatus.PathComplete && path.corners.Length > 1)
					{
						stuck = 0f;
						agent.Warp(Vector3.MoveTowards(me, path.corners[1], BotSpeed * Mathf.Min(dt, 0.05f)));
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
				else if (visible && !hiding && fire <= 0f)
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
	}
}
