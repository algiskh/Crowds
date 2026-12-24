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
	/// Tools ▸ Crowds ▸ Debug ▸ Check Player Crouch In Play Mode: on the liquidator probe, by the touch controls. Behind a block the player has
	/// to duck by himself and take no bullets over it; holding the fire he gets up and shoots over the block; released he is down again;
	/// walking he is on his feet. "[Crouch check]" in the console, frames Logs/Crouch_*.png. See Docs/CrouchFeature.md.
	/// </summary>
	public static class PlayerCrouchCheck
	{
		private const string Key = "Crowds.PlayerCrouch.Check", Log = "[Crouch check]";
		private static readonly Vector3 Place = V(-16.75f, -12f); // 0.85 m behind the block at (−18, −12), they are at −X

		[MenuItem("Tools/Crowds/Debug/Check Player Crouch In Play Mode")]
		public static void Check()
		{
			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;
			SessionState.SetBool(Key, true);
			EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/SampleScene.unity");
			EditorApplication.EnterPlaymode();
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void OnPlay()
		{
			if (!SessionState.GetBool(Key, false))
				return;
			SessionState.EraseBool(Key);
			GameSession.Select(GameMode.Campaign, AssetDatabase.LoadAssetAtPath<LevelDefinition>($"{DefinitionFolder}/Level_LiquidatorProbe.asset"), -1,
				AssetDatabase.LoadAssetAtPath<LevelLibrary>(CampaignSetup.LibraryPath));
			bool background = Application.runInBackground, forced = MobileInput.ForcedInEditor;
			Application.runInBackground = true;
			MobileInput.ForcedInEditor = true;
			double deadline = EditorApplication.timeSinceStartup + 90;
			EcsWorld world = null;
			int phase = 0, lastFrame = 0, shots0 = 0, over = 0, bulletHits = 0, hits0 = 0;
			float at = 0f, low = 0f, time = 0f, hurt = 0f, wentUp = -1f, wentDown = -1f, originLow = float.MaxValue;
			bool shot = false, blocked = false;
			string problems = "", hitList = "";

			void Stop(string problem)
			{
				EditorApplication.update -= Tick;
				Application.runInBackground = background;
				MobileInput.ForcedInEditor = forced;
				MobileInput.Reset();
				EditorSceneManager.playModeStartScene = null;
				problems += problem;
				string line = $"{Log} {(problems == "" ? "done: all good" : "FAILED: " + problems)}. Behind the block {time:0.0} s, down {low:0.0} s, damage while down {hurt:0}, " +
				              $"hits {bulletHits} (HP:{hitList}); their shots {LiquidatorSystem.Stats.Shots}, grenades {LiquidatorSystem.Stats.Grenades}, flanks {LiquidatorSystem.Stats.Flanks}; " +
				              $"up to the first shot {wentUp:0.00} s, bullets over the block {(over > 0 ? "yes" : "no")}, lowest {originLow:0.00} m; down again after {wentDown:0.00} s";
				if (problems == "") Debug.Log(line); else Debug.LogError(line);
				EditorApplication.ExitPlaymode();
			}

			void Next()
			{
				phase++;
				at = Time.time;
				shot = false;
			}

			void Tick()
			{
				if (!EditorApplication.isPlaying)
				{
					EditorApplication.update -= Tick;
					MobileInput.ForcedInEditor = forced;
					EditorSceneManager.playModeStartScene = null;
					return;
				}
				if (EditorApplication.timeSinceStartup > deadline)
				{
					Stop($"timeout in phase {phase}");
					return;
				}
				var player = Object.FindFirstObjectByType<Player>();
				if (!player || LoadingScreen.Instance || Time.timeScale == 0f || Time.frameCount == lastFrame)
					return;
				lastFrame = Time.frameCount;
				world ??= (EcsWorld)typeof(EntryPoint).GetField("_world", BindingFlags.NonPublic | BindingFlags.Instance)
					.GetValue(Object.FindFirstObjectByType<EntryPoint>());
				if (world == null || !world.IsAlive() || LiquidatorSystem.Stats.Spawned == 0 || !world.TryGetAsSingleton<CrouchComponent>(out var crouch) ||
				    world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused)
					return;
				int hits = 0;
				float damage = 0f;
				foreach (int e in world.Filter<PlayerComponent>().Inc<HealthComponent>().End())
				{
					ref var health = ref world.GetPool<HealthComponent>().Get(e);
					damage = health.MaxHealth - health.CurrentHealth;
					health.CurrentHealth = health.MaxHealth;
					hits = health.HitCounter;
				}
				var weapon = world.GetAsSingleton<WeaponComponent>();
				float t = Time.time - at;
				if (t > 1f && !shot)
				{
					shot = true;
					RoadChapter.Frame($"Logs/Crouch_{phase}.png");
					CloseUp(player.transform, $"Logs/Crouch_{phase}_close.png");
				}
				switch (phase)
				{
					case 0:
						player.GetComponent<NavMeshAgent>().Warp(Place);
						foreach (int e in world.Filter<LiquidatorComponent>().Inc<MobComponent>().End())
						{
							ref var wake = ref world.CreateSimpleEntity<RequestDamageComponent>(); // the squad knows
							wake.Target = world.PackEntity(e);
							wake.Damage = 1f;
							break;
						}
						hits0 = hits;
						Next();
						break;
					case 1: // stands still, nobody touches anything
						time += Time.deltaTime;
						if (crouch.Low >= 1f)
						{
							low += Time.deltaTime;
							hurt += damage;
							bulletHits += hits - hits0;
							if (hits != hits0)
								hitList += $" {damage:0.#}";
						}
						hits0 = hits;
						if (t < 12f)
							break;
						if (low < 9f) problems += $"down only {low:0.0} s of 12; ";
						if (LiquidatorSystem.Stats.Grenades + LiquidatorSystem.Stats.Flanks + LiquidatorSystem.Stats.CoverMoves == 0) problems += "they do nothing about a hiding player; ";
						player.GetComponent<NavMeshAgent>().Warp(Place);
						Next();
						break;
					case 2: // holds the fire button towards them
						if (t < 0.6f)
						{
							shots0 = weapon.ShotCounter;
							break;
						}
						MobileInput.AimHeld = true;
						MobileInput.Aim = ScreenDirection(player.transform, Vector3.left);
						if (weapon.ShotCounter > shots0 && wentUp < 0f)
							wentUp = t - 0.6f;
						foreach (int e in world.Filter<BulletComponent>().Inc<MoveComponent>().End())
						{
							if (world.GetPool<BulletComponent>().Get(e).Team != BulletTeam.Player || world.GetPool<MoveComponent>().Get(e).Transform is not { } bullet)
								continue;
							originLow = Mathf.Min(originLow, bullet.position.y - player.transform.position.y);
							if (bullet.position.x < -19.5f)
								over++;
						}
						blocked |= crouch.Low > 0.9f && t > 1.5f && weapon.CurrentMagazineCount > 0 && !world.TryGetAsSingleton<ReloadingComponent>(out _);
						if (t < 3.2f)
							break;
						if (wentUp < 0f) problems += "no shot; ";
						if (over == 0) problems += "no bullet got over the block; ";
						if (blocked) problems += "stays down with the fire held; ";
						MobileInput.AimHeld = false;
						MobileInput.Aim = Vector2.zero;
						Next();
						break;
					case 3: // lets go
						if (crouch.Down && wentDown < 0f)
							wentDown = t;
						if (t < 2.5f)
							break;
						if (wentDown < 0f) problems += "doesn't duck again; ";
						MobileInput.Move = Vector2.right;
						Next();
						break;
					default:
						if (t > 0.4f && crouch.Down)
							problems += "walks ducked; ";
						if (t > 1.2f)
							Stop("");
						break;
				}
			}
			EditorApplication.update += Tick;
		}

		private static Vector2 ScreenDirection(Transform player, Vector3 world)
		{
			var cam = Camera.main;
			return ((Vector2)(cam.WorldToScreenPoint(player.position + world) - cam.WorldToScreenPoint(player.position))).normalized;
		}

		private static void CloseUp(Transform who, string path)
		{
			var rt = new RenderTexture(700, 500, 24);
			var picture = new Texture2D(700, 500, TextureFormat.RGB24, false);
			var cam = new GameObject("CloseUp").AddComponent<Camera>();
			cam.fieldOfView = 40f;
			cam.targetTexture = rt;
			cam.transform.position = who.position + new Vector3(1.2f, 2f, 3.6f);
			cam.transform.LookAt(who.position + new Vector3(-0.4f, 0.8f, 0f));
			cam.Render();
			RenderTexture.active = rt;
			picture.ReadPixels(new Rect(0, 0, 700, 500), 0, 0);
			RenderTexture.active = null;
			System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
			Object.Destroy(cam.gameObject);
			Object.Destroy(rt);
			Object.Destroy(picture);
		}
	}
}
