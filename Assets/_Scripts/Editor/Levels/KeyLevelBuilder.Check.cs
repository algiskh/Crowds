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
	/// Tools ▸ Crowds ▸ Debug ▸ Check Blob Boss In Play Mode: the Key level by itself. A blood blob chews on the player for a few
	/// seconds (contact damage; the small ones it splits into follow to the boss), then straight to the boss: surfaces, is hurt little by little, dies, the last gate opens.
	/// The player can't die. Frames: Logs/BlobBoss_NN.png, what happened: "[Blob boss check]" in the console.
	/// </summary>
	public static partial class KeyLevelBuilder
	{
		private const string CheckKey = "Crowds.Key.CheckBoss", CheckLog = "[Blob boss check]";

		[MenuItem("Tools/Crowds/Debug/Check Blob Boss In Play Mode")]
		private static void CheckBoss()
		{
			SessionState.SetBool(CheckKey, true);
			Play();
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void CheckStart()
		{
			if (!SessionState.GetBool(CheckKey, false))
				return;
			SessionState.EraseBool(CheckKey);
			bool background = Application.runInBackground;
			Application.runInBackground = true;
			double deadline = EditorApplication.timeSinceStartup + 150;
			EcsWorld world = null;
			float clock = 0f, nextFrame = 0f, nextHit = 0f, exitAt = -1f;
			int frames = 0;
			bool jumped = false, spawned = false;
			string said = null;

			void Stop(string result)
			{
				EditorApplication.update -= Tick;
				Application.runInBackground = background;
				Debug.Log($"{CheckLog} {result}, {frames} frames");
				EditorApplication.ExitPlaymode();
			}

			void Tick()
			{
				if (!EditorApplication.isPlaying)
				{
					EditorApplication.update -= Tick;
					return;
				}
				if (EditorApplication.timeSinceStartup > deadline)
				{
					Stop("FAILED: timeout");
					return;
				}
				var player = Object.FindFirstObjectByType<Player>();
				if (!player || LoadingScreen.Instance || Time.timeScale == 0f)
					return;
				world ??= (EcsWorld)typeof(EntryPoint).GetField("_world", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Object.FindFirstObjectByType<EntryPoint>());
				if (!world.TryGetAsSingleton<DifficultyComponent>(out var now) || now.Stage == null)
					return;
				if (world.IsDialogueActive())
				{
					world.DeleteAllWith<DialogueComponent>();
					return;
				}
				var healthPool = world.GetPool<HealthComponent>();
				foreach (int e in world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
					healthPool.Get(e).CurrentHealth = healthPool.Get(e).MaxHealth;
				if (world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
				{
					if (Object.FindFirstObjectByType<PerkChoiceWindow>() is { IsOpen: true } perks)
						SetField(perks, "_choice", 0);
					return;
				}
				clock += Time.deltaTime;
				var mobs = world.Filter<MobComponent>().Inc<HealthComponent>().End();
				var mobPool = world.GetPool<MobComponent>();
				void Hurt(int e, float amount)
				{
					ref var damage = ref world.GetPool<RequestDamageComponent>().Add(world.NewEntity());
					damage.Target = world.PackEntity(e);
					damage.Damage = amount;
				}

				if (!jumped)
				{
					foreach (int e in mobs)
						if (mobPool.Get(e).Config is not MoldBlobConfig)
							Hurt(e, 9999f);
					if (!spawned && clock > 1f)
					{
						spawned = true;
						player.GetComponent<NavMeshAgent>().Warp(new Vector3(30f, FloorY, -3f));
						MobSpawnSystem.CreateMob(world, AssetDatabase.LoadAssetAtPath<MobConfig>("Assets/_Data/Mobs/BloodBlob.asset"), new Vector3(26f, FloorY, -3f));
					}
					if (clock < 9f)
					{
						if (spawned && clock > nextFrame)
						{
							nextFrame = clock + 1f;
							Vector3 at = player.transform.position;
							foreach (int e in mobs)
								if (mobPool.Get(e) is { Config: MoldBlobConfig } blob)
									Debug.Log($"{CheckLog} {clock:0.0} s: {blob.Config.Id} is {Vector3.Distance(blob.Value.transform.position, at):0.00} m away, hits within {blob.Config.HitRadius}");
						}
						return;
					}
					nextFrame = 0f;
					string hits = world.TryGetAsSingleton<PlayerDamageStatsComponent>(out var stats) && stats.ByCause != null
						? string.Join(", ", stats.ByCause.Select(p => $"{p.Key} {p.Value:0}")) : "none";
					Debug.Log($"{CheckLog} damage to the player: {hits}");
					foreach (int e in mobs)
						Hurt(e, 9999f);
					jumped = true;
					player.GetComponent<NavMeshAgent>().Warp(new Vector3(-18f, FloorY, 20f));
					// As if the last wave were over.
					ref var difficulty = ref world.GetAsSingleton<DifficultyComponent>();
					difficulty.Stage = world.GetAsSingleton<CurrentLevelConfigComponent>().Value.GetNextStage(DifficultyLevel.level8);
					difficulty.Conditions = System.Array.Empty<ISmartCondition>();
					difficulty.DifficultyTimer = -1f;
					clock = 0f;
					return;
				}

				if (world.TryGetAsSingleton<BarkComponent>(out var bark) && bark.Line < bark.Config.Lines.Count && bark.Config.Lines[bark.Line].Text != said)
					Debug.Log($"{CheckLog} bark {clock:0.0} s: {said = bark.Config.Lines[bark.Line].Text}");
				if (now.Stage.DifficultyLevel == DifficultyLevel.level11)
				{
					if (exitAt < 0f)
					{
						exitAt = clock;
						Debug.Log($"{CheckLog} {clock:0.0} s: level11, gate open {world.GetAsSingleton<MissionComponent>().Gates.First(g => g.Id == GateNorth).IsOpen}");
					}
					if (clock > exitAt + 2f)
					{
						RoadChapter.Frame($"Logs/BlobBoss_{frames++:00}.png");
						Stop("done; damage to the player: " + (world.TryGetAsSingleton<PlayerDamageStatsComponent>(out var all) && all.ByCause != null
							? string.Join(", ", all.ByCause.Select(p => $"{p.Key} {p.Value:0}")) : "none"));
					}
					return;
				}

				int boss = -1;
				foreach (int e in mobs)
					if (mobPool.Get(e).Config.Id == MoldBlobBuilder.BossId)
						boss = e;
				if (clock > nextFrame)
				{
					nextFrame = clock + 0.75f;
					RoadChapter.Frame($"Logs/BlobBoss_{frames++:00}.png");
					string crowd = string.Join(", ", mobs.GetRawEntities().Take(mobs.GetEntitiesCount()).GroupBy(e => mobPool.Get(e).Config.Id).Select(g => $"{g.Key} {g.Count()}"));
					Debug.Log($"{CheckLog} {frames - 1} {clock:0.0} s {now.Stage.DifficultyLevel}: boss {(boss < 0 ? "-" : $"{healthPool.Get(boss).CurrentHealth:0} HP at {mobPool.Get(boss).Value.transform.position}")}; {crowd}");
				}
				if (clock < 9f || clock < nextHit)
					return;
				nextHit = clock + 0.2f;
				if (boss >= 0)
					Hurt(boss, 70f);
				else
					foreach (int e in mobs)
					{
						Hurt(e, 9999f);
						break;
					}
			}
			EditorApplication.update += Tick;
		}
	}
}
