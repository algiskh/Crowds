using System.Linq;
using System.Reflection;
using ECS;
using Leopotam.EcsLite;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Plays "Колонна" by itself: Tools ▸ Crowds ▸ Debug ▸ Check Convoy In Play Mode. Goes to the road block, skips the dialogues,
	/// watches the scene, walks up to Jody, kills each wave after a while; an unkillable player, stops before the win (nothing is
	/// recorded). Frames: Logs/Convoy_NN_&lt;stage&gt;.png, what happened: "[Convoy check]" in the console. In batch mode quits with a code.
	/// </summary>
	public static partial class RoadChapter
	{
		private const string TestKey = "Crowds.Convoy.Check", CheckLog = "[Convoy check]";

		[MenuItem("Tools/Crowds/Debug/Check Convoy In Play Mode")]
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
			var level = Get<LevelDefinition>(VenueKit.DefinitionFolder + "/Level_Convoy.asset");
			GameSession.Select(GameMode.Campaign, level, library.Levels.ToList().IndexOf(level), library);

			double deadline = EditorApplication.timeSinceStartup + 240;
			EcsWorld world = null;
			DifficultyStage stage = null;
			float since = 0f, line = 0f, nextFrame = 0f;
			int frames = 0;
			string said = null;
			bool moved = false, won = false;

			void Stop(int code)
			{
				EditorApplication.update -= Tick;
				Application.runInBackground = background;
				EditorSceneManager.playModeStartScene = null;
				Debug.Log($"{CheckLog} {(code == 0 ? "done" : "FAILED")}, {frames} frames");
				if (Application.isBatchMode)
					EditorApplication.Exit(code);
				else
					EditorApplication.ExitPlaymode();
			}

			void Tick()
			{
				if (!EditorApplication.isPlaying)
				{
					EditorApplication.update -= Tick; // stopped by hand
					EditorSceneManager.playModeStartScene = null;
					return;
				}
				if (EditorApplication.timeSinceStartup > deadline)
				{
					Debug.LogError($"{CheckLog} timeout in {stage?.DifficultyLevel}");
					Stop(1);
					return;
				}
				var player = Object.FindFirstObjectByType<Player>();
				if (!player || LoadingScreen.Instance || Time.timeScale == 0f)
					return;
				world ??= (EcsWorld)typeof(ECS.EntryPoint).GetField("_world", BindingFlags.NonPublic | BindingFlags.Instance)
					.GetValue(Object.FindFirstObjectByType<ECS.EntryPoint>());
				if (!world.TryGetAsSingleton<DifficultyComponent>(out var difficulty) || difficulty.Stage == null)
					return;

				foreach (int e in world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
				{
					ref var health = ref world.GetPool<HealthComponent>().Get(e);
					health.CurrentHealth = health.MaxHealth;
				}
				void Warp(float x, float z)
				{
					if (!moved)
						player.GetComponent<NavMeshAgent>().Warp(new Vector3(x, -0.5f, z));
					moved = true;
				}

				if (stage != difficulty.Stage)
				{
					stage = difficulty.Stage;
					since = Time.time;
					nextFrame = 1f;
					moved = false;
					Debug.Log($"{CheckLog} {stage.DifficultyLevel}: {stage.Objective}");
				}
				if (world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
				{
					since += Time.deltaTime;
					if (Object.FindFirstObjectByType<PerkChoiceWindow>() is { IsOpen: true } perks)
						KeyLevelBuilder.SetField(perks, "_choice", 0); // takes the first card
					return;
				}
				float t = Time.time - since;
				var at = stage.DifficultyLevel;

				if (t > nextFrame)
				{
					nextFrame = t + (at == DifficultyLevel.level1 ? 1.5f : 3f);
					Frame($"Logs/Convoy_{frames++:00}_{at}.png");
					var root = Object.FindFirstObjectByType<ConvoyTraffic>().transform.Find("Traffic");
					var cam = Camera.main;
					int mobs = world.Filter<MobComponent>().End().GetEntitiesCount();
					Debug.Log($"{CheckLog} {frames - 1} {at} {t:0.0} s: player {player.transform.position}, fisherman {root.Find("Fisherman").position}, " +
					          $"soldiers {root.Cast<Transform>().Count(c => c.name == "PatrolSoldier" && c.gameObject.activeSelf)}, Jody {root.Find("Jody").position}, mobs {mobs}, near shoulder: " + string.Join(" ", root.Cast<Transform>().Where(c => c.name == "PatrolSoldier" && c.gameObject.activeSelf && c.localPosition.x > -12f).Select(c => $"{c.localPosition.z:0}{(cam.WorldToViewportPoint(c.position + Vector3.up) is { x: > 0f and < 1f, y: > 0f and < 1f } ? "*" : "")}")));
				}

				if (world.TryGetAsSingleton<BarkComponent>(out var bark) && bark.Line < bark.Config.Lines.Count && bark.Config.Lines[bark.Line].Text != said)
					Debug.Log($"{CheckLog} bark {t:0.0} s: {said = bark.Config.Lines[bark.Line].Text}");
				if (world.IsDialogueActive())
				{
					line += Time.deltaTime;
					if (line < 1.5f)
						return;
					line = 0f;
					ref var talk = ref world.GetAsSingleton<DialogueComponent>();
					Debug.Log($"{CheckLog} line {t:0.0} s: {talk.Config.Lines[talk.Line].Text}");
					if (talk.Line < talk.Config.Lines.Count - 1)
						talk.Line++;
					else
						world.DeleteAllWith<DialogueComponent>();
					return;
				}

				switch (at)
				{
					case DifficultyLevel.tutorial when t > 9f:
						Warp(0f, 0f);
						break;
					case DifficultyLevel.level3 or DifficultyLevel.level4 or DifficultyLevel.level6 when t > 4f:
						Warp(9.5f, 6f); // to her perch
						break;
					case DifficultyLevel.level5 when t > 1f:
						Warp(7f, -10f);
						break;
					case DifficultyLevel.level7 when t > 12f && !won:
						// As after a win (without recording one): a deadly hit and a late defeat must change nothing.
						won = true;
						world.GetAsSingleton<DifficultyComponent>().Won = true;
						foreach (int e in world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
						{
							ref var hit = ref world.GetPool<RequestDamageComponent>().Add(world.NewEntity());
							hit.Target = world.PackEntity(e);
							hit.Damage = 9999f;
						}
						world.GetPool<EndGameComponent>().Add(world.NewEntity()).isWin = false;
						break;
					case DifficultyLevel.level7 when t > 14f:
						bool safe = world.GetAsSingleton<FailSequenceComponent>().Phase == FailSequencePhase.Inactive;
						Debug.Log($"{CheckLog} after the win: {(safe ? "can't be killed" : "DIED")}");
						Stop(safe ? 0 : 1);
						return;
				}
				if (at is >= DifficultyLevel.level3 and <= DifficultyLevel.level6 && t > 16f)
					foreach (int e in world.Filter<MobComponent>().Inc<HealthComponent>().End())
					{
						if (world.GetPool<HealthComponent>().Get(e).CurrentHealth <= 0f)
							continue;
						ref var damage = ref world.GetPool<RequestDamageComponent>().Add(world.NewEntity());
						damage.Target = world.PackEntity(e);
						damage.Damage = 9999f;
						break; // one a frame
					}
			}
			EditorApplication.update += Tick;
		}

		internal static void Frame(string path)
		{
			var cam = Camera.main;
			if (!cam)
				return;
			var rt = RenderTexture.GetTemporary(1280, 720, 24);
			var old = cam.targetTexture;
			var active = RenderTexture.active;
			var frame = new Texture2D(1280, 720, TextureFormat.RGB24, false);
			try
			{
				cam.targetTexture = rt;
				cam.Render();
				RenderTexture.active = rt;
				frame.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
				System.IO.File.WriteAllBytes(path, frame.EncodeToPNG());
			}
			finally
			{
				RenderTexture.active = active;
				cam.targetTexture = old;
				RenderTexture.ReleaseTemporary(rt);
				Object.Destroy(frame);
			}
		}
	}
}
