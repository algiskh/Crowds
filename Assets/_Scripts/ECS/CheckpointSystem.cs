using System.Collections.Generic;
using Leopotam.EcsLite;
using UnityEngine;
using UnityEngine.AI;

namespace ECS
{
	/// <summary>
	/// Campaign checkpoints (Docs/CheckpointFeature.md).
	///  • Every stage start after the first one (a new platform or wave) saves the run into
	///    <see cref="CheckpointSession.Current"/>: player position, gun + magazine, ammo, grenades, perks, max HP,
	///    kills, run time, open gates / keys and the level events that already fired.
	///  • On the first frame of a respawned run (<see cref="CheckpointSession.Restoring"/>) puts that state back:
	///    DifficultySystem already started the checkpoint stage and EntryPoint placed the player; here the inventory,
	///    perks, full health, gates (opened instantly), keys and fired level events (their crates come back whole).
	/// Registered right after MissionSystem: a stage's own gates are already open when it is saved. Restore runs in
	/// Run, not Init, because PerkSystem.Init (registered later) creates the perk state.
	/// Off on survival, Infinite Scroll (recycling sectors) and levels with LevelConfig.AllowCheckpoints off.
	/// </summary>
	public sealed class CheckpointSystem : IEcsRunSystem
	{
		/// <summary>From this many deaths on one checkpoint every respawn comes with a medkit and ammo.</summary>
		public const int HelpFromDeath = 3;
		private const int HelpHealth = 50;
		private const int HelpMagazines = 3;
		private const float HelpDistance = 2f;

		private bool _started;
		private bool _enabled;
		private DifficultyStage _lastStage;

		public static bool IsCheckpointRun(EcsWorld world)
		{
			if (GameSession.SelectedMode == GameMode.Survival)
				return false;
			return world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) && level.Value != null &&
			       level.Value.SectorMode == SectorMode.Sliding && level.Value.AllowCheckpoints;
		}

		public void Run(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			if (!world.TryGetAsSingleton<DifficultyComponent>(out var difficulty))
				return;

			if (!_started)
			{
				_started = true;
				_enabled = IsCheckpointRun(world);
				var restore = CheckpointSession.Restoring;
				if (restore != null)
				{
					if (_enabled)
						Restore(world, restore);
					CheckpointSession.FinishRestore();
				}
				// The first stage (or the restored one) is where the run starts, not a new checkpoint.
				_lastStage = difficulty.Stage;
				return;
			}

			var stage = difficulty.Stage;
			if (!_enabled || stage == null || stage == _lastStage)
				return;
			_lastStage = stage;

			if (stage.DifficultyLevel == DifficultyLevel.finish)
				return;
			if (world.TryGetAsSingleton<FailSequenceComponent>(out var fail) && fail.Phase != FailSequencePhase.Inactive)
				return;
			if (!TryGetPlayer(world, out var player, out int playerEntity))
				return;
			var healthPool = world.GetPool<HealthComponent>();
			if (!healthPool.Has(playerEntity) || healthPool.Get(playerEntity).CurrentHealth <= 0f)
				return;

			CheckpointSession.Save(Take(world, stage, player, healthPool.Get(playerEntity)));
		}

		#region Save
		private static CheckpointSnapshot Take(EcsWorld world, DifficultyStage stage, Player player, in HealthComponent health)
		{
			var snapshot = new CheckpointSnapshot
			{
				Level = world.GetAsSingleton<CurrentLevelConfigComponent>().Value,
				Stage = stage.DifficultyLevel,
				Position = player.transform.position,
				Yaw = player.transform.eulerAngles.y,
				MaxHealth = health.MaxHealth,
			};

			if (world.TryGetAsSingleton<WeaponComponent>(out var weapon))
			{
				snapshot.Gun = weapon.GunConfig;
				snapshot.Magazine = weapon.CurrentMagazineCount;
			}
			if (world.TryGetAsSingleton<AmmoInventoryComponent>(out var ammo) && ammo.Ammo != null)
				snapshot.Ammo = new Dictionary<Caliber, int>(ammo.Ammo);
			if (world.TryGetAsSingleton<GrenadeStateComponent>(out var grenades))
			{
				snapshot.Grenades = grenades.Count;
				snapshot.GrenadeConfig = grenades.CurrentConfig;
			}
			if (world.TryGetAsSingleton<PerkStateComponent>(out var perks) && perks.Values != null)
			{
				snapshot.PerkValues = (float[])perks.Values.Clone();
				snapshot.PerkStacks = perks.Stacks != null ? new Dictionary<string, int>(perks.Stacks) : new();
				snapshot.PerkPicks = perks.Picks;
				snapshot.FavoriteGun = perks.FavoriteGun;
			}
			if (world.TryGetAsSingleton<FragCountComponent>(out var frags))
				snapshot.Frags = frags.Value;
			if (world.TryGetAsSingleton<RunStatsComponent>(out var runStats))
				snapshot.RunTime = runStats.Time;

			if (world.TryGetAsSingleton<MissionComponent>(out var mission))
			{
				snapshot.OpenGates = new List<string>();
				if (mission.Gates != null)
					foreach (var gate in mission.Gates)
						if (gate != null && gate.IsOpen)
							snapshot.OpenGates.Add(CheckpointSession.PathOf(gate.transform));
				snapshot.AvailableKeys = new List<string>();
				if (mission.Keys != null)
					foreach (var key in mission.Keys)
						if (key != null && key.IsAvailable)
							snapshot.AvailableKeys.Add(CheckpointSession.PathOf(key.transform));
				snapshot.OpenedGateIds = mission.OpenedGates != null ? new HashSet<string>(mission.OpenedGates) : new();
				snapshot.CollectedKeys = mission.CollectedKeys != null ? new HashSet<string>(mission.CollectedKeys) : new();
			}

			snapshot.BrokenObjectives = new List<string>();
			var objectiveIds = ObjectiveBreakableIds(snapshot.Level);
			if (objectiveIds.Count > 0)
				foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
					if (b != null && !b.Pooled && b.IsBroken && b.Config != null && objectiveIds.Contains(b.Config.Id))
						snapshot.BrokenObjectives.Add(CheckpointSession.PathOf(b.transform));

			snapshot.FiredEvents = new List<string>();
			var observers = world.GetPool<LevelEventObserverComponent>();
			foreach (var entity in world.Filter<LevelEventObserverComponent>().End())
			{
				ref var observer = ref observers.Get(entity);
				if (observer.Fired && !string.IsNullOrEmpty(observer.Key))
					snapshot.FiredEvents.Add(observer.Key);
			}
			return snapshot;
		}
		// Breakable ids some stage waits for (BreakablesClearedCondition): the tick nest, tutorial crates/barricades.
		// These stay destroyed after a respawn — a whole nest would bury the key, a whole barricade block the way.
		private static HashSet<string> ObjectiveBreakableIds(LevelConfig level)
		{
			var ids = new HashSet<string>();
			if (level == null || level.Stages == null)
				return ids;
			foreach (var stage in level.Stages)
			{
				if (stage?.EndConditions == null)
					continue;
				foreach (var wrapper in stage.EndConditions)
					if (wrapper != null && wrapper.GetCopyUntyped() is BreakablesClearedCondition c && !string.IsNullOrEmpty(c.ConfigId))
						ids.Add(c.ConfigId);
			}
			return ids;
		}
		#endregion

		#region Restore
		private static void Restore(EcsWorld world, CheckpointSnapshot s)
		{
			// Perks first: magazine capacity / grenade cap read them.
			if (s.PerkValues != null && world.TryGetAsSingleton<PerkStateComponent>(out _))
			{
				ref var perks = ref world.GetAsSingleton<PerkStateComponent>();
				if (perks.Values != null && perks.Values.Length == s.PerkValues.Length)
					System.Array.Copy(s.PerkValues, perks.Values, s.PerkValues.Length);
				perks.Stacks = new Dictionary<string, int>(s.PerkStacks);
				perks.Picks = s.PerkPicks;
				perks.FavoriteGun = s.FavoriteGun;
			}

			if (TryGetPlayer(world, out _, out int playerEntity))
			{
				var healthPool = world.GetPool<HealthComponent>();
				if (healthPool.Has(playerEntity))
				{
					ref var health = ref healthPool.Get(playerEntity);
					if (s.MaxHealth > 0f)
						health.MaxHealth = s.MaxHealth;
					health.CurrentHealth = health.MaxHealth; // bonuses aren't kept, health is full
					world.CreateSimpleEntity<UpdateHealthViewRequestComponent>();
				}
				var reloadPool = world.GetPool<ReloadingComponent>();
				if (reloadPool.Has(playerEntity))
				{
					ref var reload = ref reloadPool.Get(playerEntity);
					reload.ReloadTime = 0f;
					reload.ShutteringTime = 0f;
				}
			}

			if (s.Gun != null)
			{
				ref var weapon = ref world.GetAsSingleton<WeaponComponent>();
				weapon.GunConfig = s.Gun;
				weapon.CurrentMagazineCount = s.Magazine;
				weapon.CoolDown = 0f;
				weapon.SpinUp = 0f;
			}
			if (s.Ammo != null)
			{
				ref var ammo = ref world.GetAsSingleton<AmmoInventoryComponent>();
				ammo.Ammo = new Dictionary<Caliber, int>(s.Ammo);
			}
			world.CreateSimpleEntity<UpdateWeaponViewRequestComponent>();
			world.CreateSimpleEntity<UpdateAmmoViewRequestComponent>();

			ref var grenades = ref world.GetAsSingleton<GrenadeStateComponent>();
			grenades.Count = s.Grenades;
			if (s.GrenadeConfig != null)
				grenades.CurrentConfig = s.GrenadeConfig;
			world.CreateSimpleEntity<UpdateGrenadeViewRequestComponent>();

			world.GetAsSingleton<FragCountComponent>().Value = s.Frags;
			world.CreateSimpleEntity<RequestUpdateFragCountComponent>();
			if (world.TryGetAsSingleton<RunStatsComponent>(out _))
				world.GetAsSingleton<RunStatsComponent>().Time = s.RunTime;

			RestoreBrokenObjectives(world, s);
			RestoreMission(world, s);
			RestoreLevelEvents(world, s);

			ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
			log.Message = "Контрольная точка";

			if (s.Deaths >= HelpFromDeath)
				DropSupplies(world, s);
		}

		// Stuck on a stage: a medkit and ammo for the gun in hand wait next to the player. Health is full after a respawn,
		// so the medkit stays on the floor for later.
		private static void DropSupplies(EcsWorld world, CheckpointSnapshot s)
		{
			Drop(Vector3.left, new PossibleLoot { LootType = LootType.Health, Count = HelpHealth, Chance = 1f });
			if (s.Gun != null)
				Drop(Vector3.right, new PossibleLoot
				{
					LootType = LootType.Ammo, Count = s.Gun.MagazineCapacity * HelpMagazines, Chance = 1f, AmmoCaliber = s.Gun.Caliber,
				});

			ref var log = ref world.CreateSimpleEntity<RequestUILogComponent>();
			log.Message = "Помощь: аптечка и патроны рядом";
			log.Color = new Color(0.35f, 1f, 0.45f, 1f);

			void Drop(Vector3 side, PossibleLoot loot)
			{
				var position = s.Position + side * HelpDistance;
				// Not behind a wall: stop where the floor ends.
				if (NavMesh.SamplePosition(s.Position, out var from, 2f, NavMesh.AllAreas))
					position = NavMesh.Raycast(from.position, position, out var wall, NavMesh.AllAreas) ? wall.position : position;
				ref var request = ref world.CreateSimpleEntity<RequestLootSpawn>();
				request.SourceEntity = -1;
				request.Source = RequestSpawnSource.MapLoot;
				request.Position = position;
				request.PossibleLoots = new[] { loot };
			}
		}

		private static void RestoreMission(EcsWorld world, CheckpointSnapshot s)
		{
			if (!world.TryGetAsSingleton<MissionComponent>(out _))
				return;
			ref var mission = ref world.GetAsSingleton<MissionComponent>();

			if (s.CollectedKeys != null)
				mission.CollectedKeys.UnionWith(s.CollectedKeys);
			if (s.OpenedGateIds != null)
				mission.OpenedGates.UnionWith(s.OpenedGateIds);

			if (s.OpenGates != null && s.OpenGates.Count > 0 && mission.Gates != null)
			{
				var open = new HashSet<string>(s.OpenGates);
				foreach (var gate in mission.Gates)
					if (gate != null && open.Contains(CheckpointSession.PathOf(gate.transform)))
						gate.OpenInstant();
			}

			if (mission.Keys != null)
			{
				var available = s.AvailableKeys != null ? new HashSet<string>(s.AvailableKeys) : new HashSet<string>();
				foreach (var key in mission.Keys)
				{
					if (key == null)
						continue;
					if (mission.CollectedKeys.Contains(key.KeyId))
					{
						// Picked up before the checkpoint: gone, and so is the marker over it.
						key.Collect();
						MissionSystem.DismissMarkersAt(mission, key.transform.position);
					}
					else if (available.Contains(CheckpointSession.PathOf(key.transform)))
					{
						key.Appear();
					}
				}
			}
		}

		// Objective breakables destroyed before the checkpoint: straight to their destroyed state, no effects or loot.
		private static void RestoreBrokenObjectives(EcsWorld world, CheckpointSnapshot s)
		{
			if (s.BrokenObjectives == null || s.BrokenObjectives.Count == 0)
				return;
			var broken = new HashSet<string>(s.BrokenObjectives);
			var pool = world.GetPool<BreakableComponent>();
			var toDelete = new List<int>();
			foreach (var entity in world.Filter<BreakableComponent>().End())
			{
				ref var breakable = ref pool.Get(entity);
				var view = breakable.Value;
				if (view == null || breakable.Pooled || !broken.Contains(CheckpointSession.PathOf(view.transform)))
					continue;
				var config = breakable.Config;
				if (config != null && config.AfterDestruction == AfterDestruction.Debris)
					view.ShowDebris(config.DebrisKeepsObstacle);
				else
					view.Vanish();
				toDelete.Add(entity);
			}
			foreach (int entity in toDelete)
				world.DelEntity(entity);
		}

		// Entries of earlier stages that had fired spawn their breakables again (whole); the checkpoint stage's own
		// entries arm as usual on its start in LevelEventSystem.
		private static void RestoreLevelEvents(EcsWorld world, CheckpointSnapshot s)
		{
			if (s.FiredEvents == null || s.FiredEvents.Count == 0)
				return;
			var fired = new HashSet<string>(s.FiredEvents);
			var observers = world.GetPool<LevelEventObserverComponent>();
			foreach (var entity in world.Filter<LevelEventObserverComponent>().End())
			{
				ref var observer = ref observers.Get(entity);
				if (observer.Fired || observer.Level == s.Stage || !fired.Contains(observer.Key))
					continue;
				LevelEventSystem.Fire(world, ref observer);
				observer.Fired = true;
			}
		}
		#endregion

		private static bool TryGetPlayer(EcsWorld world, out Player player, out int entity)
		{
			player = null;
			entity = -1;
			if (!world.TryGetAsSingleton<PlayerComponent>(out var component) || component.Value == null)
				return false;
			player = component.Value;
			entity = component.Value.Entity;
			return true;
		}
	}
}
