using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Scripted-level glue between the difficulty stages and the scene mission objects (MissionComponent):
	///  • on each stage start — opens LevelGates with OpenMode.OnStage for that stage, shows LevelKeyPickups whose
	///    AppearOnStage matches, spawns StageLoot, and puts DifficultyStage.Objective into the ObjectiveBanner;
	///  • the stage's own lines (DifficultyStage.Dialogue) a moment after its start, once the loading curtain is up, and
	///    those after the player's first shot (ShotDialogue) or when a mob of some kind comes close (NearMobDialogue);
	///  • every frame — key pickup by proximity (→ CollectedKeys), key gates open when the player brings the key,
	///    gate/key animations; in wave mode (SpawnOnlyWhileTimer) after the spawn window the banner adds
	///    "Осталось: N".
	/// Stage flow itself stays in DifficultySystem; stages wait on GateOpenedCondition / PlayerInZoneCondition /
	/// MobsClearedCondition. Registered right after LevelEventSystem. No-op on levels without mission objects.
	/// See Docs/KeyLevelFeature.md.
	/// </summary>
	public sealed class MissionSystem : IEcsRunSystem
	{
		private ObjectiveBanner _banner;
		private DifficultyStage _stage;
		private int _shownRemaining = -1;
		// Stage objective with the {Action} tokens replaced by key names (InputHintFormatter).
		private string _objective;
		private bool _bannerHidden;
		private DialogueConfig _dialogue; // waits for its delay and the loading curtain
		private float _dialogueDelay;
		private DialogueConfig _shotDialogue; // waits for a shot
		private int _shots;
		private DialogueConfig _nearMobDialogue; // waits for the mob
		private bool _asBark;
		private ConvoyTraffic _convoy; // the army column (Docs/RoadChapter.md); null on other levels

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<MissionComponent>(out _))
				return;
			ref var mission = ref world.GetAsSingleton<MissionComponent>();
			ref var difficulty = ref world.GetAsSingleton<DifficultyComponent>();

			_banner ??= new ObjectiveBanner();
			_banner.EnsureCreated();
			_banner.Tick(Time.unscaledDeltaTime);

			if (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
			{
				_banner.Hide();
				return;
			}

			// Dialogues, the intro's fly-in and cutscene are clean of UI.
			if (_dialogue != null && LoadingScreen.Instance == null && (_dialogueDelay -= world.GameDeltaTime()) <= 0f)
			{
				// Disturbed at its meal before he could say a word: nobody to talk to.
				if (mission.Feast == null || _stage == null || !mission.Feast.Spoiled(_stage.DifficultyLevel))
				{
					if (_asBark)
						world.StartBark(_dialogue);
					else
						world.StartDialogue(_dialogue);
				}
				_dialogue = null;
			}
			if (_nearMobDialogue != null && _dialogue == null && !world.IsDialogueActive() &&
			    !world.TryGetAsSingleton<BarkComponent>(out _) && IsMobNear(world, _stage.NearMobId, _stage.NearMobDistance))
			{
				world.StartBark(_nearMobDialogue);
				_nearMobDialogue = null;
			}
			if (_shotDialogue != null)
			{
				int shots = world.GetAsSingleton<WeaponComponent>().ShotCounter;
				if (_dialogue == null && !world.IsDialogueActive() && shots != _shots)
				{
					world.StartBark(_shotDialogue);
					_shotDialogue = null;
				}
				_shots = shots;
			}
			mission.DialoguePending = _dialogue != null && !_asBark;
			bool clean = world.IsDialogueActive() || world.IsStoryScene() || (world.TryGetAsSingleton<IntroComponent>(out var intro) &&
			             intro.Phase is IntroPhase.FlyIn or IntroPhase.Talk or IntroPhase.Lookout);
			if (clean != _bannerHidden)
			{
				_bannerHidden = clean;
				if (clean)
					_banner.Hide();
				else
					_banner.SetText(_objective);
			}

			var stage = difficulty.Stage;
			if (stage != null && stage != _stage)
			{
				_stage = stage;
				_shownRemaining = -1;
				OnStageStart(world, ref mission, stage);
				if (_convoy == null && mission.Zones is { Count: > 0 } && mission.Zones[0] != null)
					_convoy = mission.Zones[0].GetComponentInParent<ConvoyTraffic>();
				if (_convoy != null)
					_convoy.Stage(stage.DifficultyLevel);
			}

			bool paused = world.TryGetAsSingleton<PauseStateComponent>(out var pause) && pause.IsPaused;
			if (mission.Gates != null)
				foreach (var gate in mission.Gates)
					if (gate != null)
						gate.SetPaused(paused);
			if (_convoy != null)
				_convoy.SetPaused(paused);
			if (paused)
				return;

			if (_convoy != null)
			{
				bool talking = _dialogue != null || world.IsDialogueActive();
				_convoy.Talking(talking);
				_convoy.Tick(Time.deltaTime);
				if (world.TryGetAsSingleton<PlayerComponent>(out var listener) && listener.Value != null &&
				    _convoy.Remark(listener.Value.transform.position, !talking && !world.TryGetAsSingleton<BarkComponent>(out _)) is { } remark)
					world.StartBark(remark);
			}
			float dt = Time.deltaTime;

			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return;
			Vector3 playerPos = player.Value.transform.position;

			// --- Keys: animate + pick up ---
			if (mission.Keys != null)
			{
				foreach (var key in mission.Keys)
				{
					if (key == null || !key.IsAvailable)
						continue;
					key.Tick(dt);
					if (FlatDistance(playerPos, key.transform.position) > key.PickupRadius)
						continue;

					key.Collect();
					mission.CollectedKeys.Add(key.KeyId);
					Log(world, key.PickupMessage);
					Effect(world, "collect", key.transform.position);
					DismissMarkersAt(mission, key.transform.position);
				}
			}

			// --- Gates: key opening + animation ---
			if (mission.Gates != null)
			{
				foreach (var gate in mission.Gates)
				{
					if (gate == null)
						continue;
					if (!gate.IsOpen && !gate.IsSealed && gate.Mode == LevelGate.OpenMode.WithKey &&
					    mission.CollectedKeys.Contains(gate.RequiredKey) &&
					    FlatDistance(playerPos, gate.transform.position) <= gate.KeyOpenRadius)
					{
						OpenGate(world, ref mission, gate);
					}
					// "The way back is closed": shut an open gate once the player is deep enough in the next area.
					else if (gate.IsOpen && !string.IsNullOrEmpty(gate.CloseWhenPlayerInZone) &&
					         FlatDistance(playerPos, gate.transform.position) >= gate.CloseMinDistance &&
					         IsInZone(mission, gate.CloseWhenPlayerInZone, playerPos))
					{
						gate.Close();
						Log(world, gate.CloseMessage);
					}
					gate.Tick(dt);
				}
			}

			if (mission.Collapse != null && mission.Collapse.Tick(dt, out var fallen, out bool first))
			{
				Effect(world, first ? CollapseEffectId : CollapseDustId, fallen); // the first one brings the sound of it all
				CameraShakeSystem.Shake(world, first ? 0.9f : 0.5f, 0.28f);
			}

			if (mission.Tape != null)
				UpdateTape(world, mission.Tape, playerPos);

			UpdateRemainingCounter(world, ref difficulty);
		}

		private void UpdateTape(EcsWorld world, TapeRecorder tape, Vector3 playerPos)
		{
			if (_stage != null && _dialogue == null && !world.IsDialogueActive() && Crowds.Bench.BenchConfig.Pending == null &&
			    tape.TryPlay(playerPos, _stage.DifficultyLevel))
				world.StartDialogue(tape.Dialogue);
			bool active = world.TryGetAsSingleton<DialogueComponent>(out var dialogue) && dialogue.Config == tape.Dialogue;
			var lines = tape.Dialogue.Lines;
			tape.Tick(active, active && dialogue.Line < lines.Count && lines[dialogue.Line].Speaker == lines[0].Speaker);
		}

		public const string CollapseEffectId = "tunnel_collapse", CollapseDustId = "tunnel_dust"; // TunnelLevelBuilder

		private void OnStageStart(EcsWorld world, ref MissionComponent mission, DifficultyStage stage)
		{
			var level = stage.DifficultyLevel;

			if (mission.Gates != null)
				foreach (var gate in mission.Gates)
					if (gate != null && gate.Mode == LevelGate.OpenMode.OnStage && gate.OpenOnStage == level)
						OpenGate(world, ref mission, gate);

			if (mission.Keys != null)
				foreach (var key in mission.Keys)
					if (key != null && !key.IsAvailable && key.AppearOnStage == level &&
					    !mission.CollectedKeys.Contains(key.KeyId))
					{
						key.Appear();
						if (!string.IsNullOrEmpty(key.AppearEffectId))
							Effect(world, key.AppearEffectId, key.transform.position);
					}

			if (mission.StageLoots != null)
				foreach (var stageLoot in mission.StageLoots)
					if (stageLoot != null && (stageLoot.OnStage == level || stageLoot.IsMissingAfter(CheckpointSession.Restoring, level)))
						SpawnStageLoot(world, stageLoot);

			if (mission.Arrows != null)
				foreach (var arrow in mission.Arrows)
					if (arrow != null)
						arrow.ApplyStage(level);

			if (mission.Lights != null)
				mission.Lights.ApplyStage(level);

			// A checkpoint respawn goes on from the middle of the story: nothing falls or is said twice.
			bool restored = CheckpointSession.Restoring != null;
			if (mission.Collapse != null)
				mission.Collapse.ApplyStage(level, restored);
			if (mission.Feast != null)
				mission.Feast.ApplyStage(level);
			if (mission.Crowd != null)
				mission.Crowd.ApplyStage(level);
			_dialogue = restored || Crowds.Bench.BenchConfig.Pending != null ? null : stage.Dialogue;
			_dialogueDelay = stage.DialogueDelay;
			_asBark = stage.DialogueAsBark;
			mission.DialoguePending = _dialogue != null && !_asBark;
			_nearMobDialogue = restored ? null : stage.NearMobDialogue;
			_shotDialogue = restored || Crowds.Bench.BenchConfig.Pending != null ? null : stage.ShotDialogue;
			_shots = world.GetAsSingleton<WeaponComponent>().ShotCounter;

			// {Attack} / {Melee} / {Move}… → current key names (rebinds respected).
			var map = world.TryGetAsSingleton<InputActionsComponent>(out var input) ? input.ActionMap : null;
			_objective = MobileInput.Wanted && !string.IsNullOrEmpty(stage.ObjectiveTouch)
				? stage.ObjectiveTouch
				: InputHintFormatter.Format(stage.Objective, map);
			if (!_bannerHidden)
				_banner.SetText(_objective);
		}

		private static bool IsMobNear(EcsWorld world, string id, float distance)
		{
			if (!world.TryGetAsSingleton<PlayerComponent>(out var player) || player.Value == null)
				return false;
			var position = player.Value.transform.position;
			var mobs = world.GetPool<MobComponent>();
			foreach (int entity in world.Filter<MobComponent>().Inc<HealthComponent>().End())
			{
				ref var mob = ref mobs.Get(entity);
				if (mob.Value != null && mob.Config != null && mob.Config.Id == id &&
				    FlatDistance(mob.Value.transform.position, position) <= distance)
					return true;
			}
			return false;
		}

		// A marker arrow floats over the key and is shown for a whole stage, which may go on after the pickup (Cold
		// Storage: the hall wave ends on entering the next platform) — the arrow must not point at an empty spot.
		private const float KeyMarkerRadius = 2.5f;

		internal static void DismissMarkersAt(in MissionComponent mission, Vector3 position)
		{
			if (mission.Arrows == null)
				return;
			foreach (var arrow in mission.Arrows)
				if (arrow != null && arrow.ArrowStyle == TutorialArrow.Style.Marker &&
				    FlatDistance(arrow.transform.position, position) <= KeyMarkerRadius)
					arrow.Dismiss();
		}

		/// <summary>The main thing of a StageLoot (its first entry) was picked up: a marker right over that spot has nothing to show any more.</summary>
		internal static void OnLootTaken(EcsWorld world, in LootComponent loot)
		{
			if (!world.TryGetAsSingleton<MissionComponent>(out var mission) || mission.StageLoots == null || mission.Arrows == null)
				return;
			var position = loot.Loot.transform.position;
			foreach (var stageLoot in mission.StageLoots)
			{
				if (stageLoot == null || stageLoot.Loot == null || stageLoot.Loot.Length == 0 || stageLoot.Loot[0] == null)
					continue;
				var main = stageLoot.Loot[0];
				var spot = stageLoot.transform.position;
				if (main.LootType != loot.LootType || (main.LootType == LootType.Weapon && main.Id != loot.Id) ||
				    FlatDistance(spot, position) > stageLoot.Spread + LootMarkerRadius)
					continue;
				foreach (var arrow in mission.Arrows)
					if (arrow != null && arrow.ArrowStyle == TutorialArrow.Style.Marker && FlatDistance(arrow.transform.position, spot) <= LootMarkerRadius)
						arrow.Dismiss();
			}
		}

		private const float LootMarkerRadius = 1f;

		private static void OpenGate(EcsWorld world, ref MissionComponent mission, LevelGate gate)
		{
			if (gate.IsOpen)
				return;
			gate.Open();
			mission.OpenedGates.Add(gate.Id);
			Log(world, gate.OpenMessage);
		}

		private static void SpawnStageLoot(EcsWorld world, StageLoot stageLoot)
		{
			var loots = stageLoot.Loot;
			if (loots == null || loots.Length == 0)
				return;

			var center = stageLoot.transform.position;
			var pool = world.GetPool<RequestLootSpawn>();
			for (int i = 0; i < loots.Length; i++)
			{
				var entry = loots[i];
				if (entry == null)
					continue;
				float angle = i * Mathf.PI * 2f / loots.Length;
				Vector3 offset = loots.Length > 1
					? new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * stageLoot.Spread
					: Vector3.zero;

				ref var request = ref pool.Add(world.NewEntity());
				request.Position = center + offset;
				request.SourceEntity = -1;
				request.Source = RequestSpawnSource.MapLoot; // no despawn timer
				request.PossibleLoots = new[]
				{
					new PossibleLoot
					{
						LootType = entry.LootType,
						Id = entry.Id,
						Count = entry.Count,
						AmmoCaliber = entry.AmmoCaliber,
						Chance = 1f
					}
				};
				Effect(world, "collect", request.Position);
			}
		}

		// Wave mode: after the spawn window, show how many mobs are left (rebuilds the string only on change).
		private void UpdateRemainingCounter(EcsWorld world, ref DifficultyComponent difficulty)
		{
			var stage = difficulty.Stage;
			if (stage == null)
				return;
			// Quota waves: alive + still to spawn, from the first second. Timer waves: alive, once spawning stopped.
			bool quotaWave = stage.HasMobQuota;
			if (!quotaWave && (!stage.SpawnOnlyWhileTimer || difficulty.DifficultyTimer > 0f || !EndsWhenCleared(stage)))
				return;

			// Extras (ticks, MobConfig.CountsTowardClear) aren't needed to clear the wave — not counted.
			int remaining = WaveQuota.AliveRequired(world, out int pending);
			if (quotaWave)
				remaining += WaveQuota.RemainingRequired(world, stage) + pending;
			if (remaining == _shownRemaining)
				return;
			_shownRemaining = remaining;
			string counter = "Осталось: " + remaining;
			_banner.SetText(string.IsNullOrEmpty(_objective) ? counter : _objective + "\n" + counter);
		}

		// A stage that ends another way (reach a zone, break the parcels) has nothing to count.
		private static bool EndsWhenCleared(DifficultyStage stage)
		{
			if (stage.EndConditions != null)
				foreach (var condition in stage.EndConditions)
					if (condition is MobsClearedConditionWrapper)
						return true;
			return false;
		}

		/// <summary>True when <paramref name="position"/> is inside any LevelZone with <paramref name="zoneId"/>.</summary>
		public static bool IsInZone(in MissionComponent mission, string zoneId, Vector3 position)
		{
			if (mission.Zones == null)
				return false;
			foreach (var zone in mission.Zones)
				if (zone != null && zone.Id == zoneId && zone.Contains(position))
					return true;
			return false;
		}

		private static float FlatDistance(Vector3 a, Vector3 b)
		{
			float dx = a.x - b.x, dz = a.z - b.z;
			return Mathf.Sqrt(dx * dx + dz * dz);
		}

		private static void Log(EcsWorld world, string message)
		{
			if (string.IsNullOrEmpty(message))
				return;
			ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
			log.Message = message;
		}

		private static void Effect(EcsWorld world, string id, Vector3 position)
		{
			ref var fx = ref world.CreateSimpleEntity<RequestEffectComponent>();
			fx.EffectId = id;
			fx.Position = position;
		}
	}
}
