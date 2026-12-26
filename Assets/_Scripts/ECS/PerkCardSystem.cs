using Leopotam.EcsLite;
using UnityEngine;

namespace ECS
{
	/// <summary>
	/// Campaign perk cards (Docs/PerkFeature.md, "Карточки в кампании"): on a campaign level with
	/// <see cref="LevelConfig.AllowPerkCards"/> every wave (a stage with a mob quota, or a timed spawning stage) drops one
	/// <see cref="LootType.PerkCard"/>: from the mob whose kill reaches a random share of the wave's quota
	/// (<see cref="PerkConfigHolder.CardQuotaShare"/>), or earlier from a destroyed crate / dumpster
	/// (<see cref="PerkConfigHolder.CardBreakableChance"/>). Picking it up asks <see cref="PerkSystem"/> for an offer.
	/// A squad of liquidators is a wave too, though its stage has no quota: the last of the squad drops the card
	/// (<see cref="SquadFallenComponent"/>), whatever the stage.
	/// The card is an extra request (source Quest: it never despawns), the mob / crate keeps its own drop.
	/// Never on survival / Infinite Scroll (they get perks on every stage change) and not on levels that turn it off.
	/// Registered after BreakableSystem, before LootSystem (it reads this frame's loot requests).
	/// </summary>
	public sealed class PerkCardSystem : IEcsInitSystem, IEcsRunSystem
	{
		private static readonly PossibleLoot[] CardTable = { new() { LootType = LootType.PerkCard, Count = 1, Chance = 1f } };

		private bool _enabled;
		private PerkConfigHolder _holder;
		private DifficultyStage _lastStage;
		private bool _pending;
		private int _kills, _threshold;

		public void Init(IEcsSystems systems)
		{
			var world = systems.GetWorld();
			_enabled = IsCardRun(world);
			if (_enabled)
				_holder = world.GetAsSingleton<MainHolderComponent>().Value.PerkConfigHolder;
		}

		/// <summary>Campaign level with perk cards on (a perk catalogue exists, not a stage-perk run, level allows it).</summary>
		public static bool IsCardRun(EcsWorld world)
		{
			if (PerkSystem.IsPerkRun(world))
				return false;
			if (!world.TryGetAsSingleton<MainHolderComponent>(out var main) || main.Value == null ||
			    main.Value.PerkConfigHolder == null || main.Value.PerkConfigHolder.Perks.Count == 0)
				return false;
			return world.TryGetAsSingleton<CurrentLevelConfigComponent>(out var level) && level.Value != null &&
			       level.Value.AllowPerkCards;
		}

		public void Run(IEcsSystems systems)
		{
			if (!_enabled)
				return;
			var world = systems.GetWorld();
			var fallen = world.GetPool<SquadFallenComponent>();
			foreach (int entity in world.Filter<SquadFallenComponent>().End())
			{
				var at = fallen.Get(entity).Position;
				world.DelEntity(entity);
				Drop(world, at);
				Debug.Log($"[PerkCard] A squad is down: a card at {at}.");
			}
			if (!world.TryGetAsSingleton<DifficultyComponent>(out var difficulty))
				return;
			if (difficulty.Stage != _lastStage)
			{
				_lastStage = difficulty.Stage;
				StartStage(difficulty.Stage);
			}
			if (!_pending)
				return;

			var pool = world.GetPool<RequestLootSpawn>();
			bool breakableRolled = false;
			Vector3? dropAt = null;
			foreach (var entity in world.Filter<RequestLootSpawn>().End())
			{
				ref var request = ref pool.Get(entity);
				if (request.Source == RequestSpawnSource.Mob)
				{
					if (++_kills >= _threshold && dropAt == null)
						dropAt = request.Position;
				}
				else if (request.Source == RequestSpawnSource.Breakable && !breakableRolled && dropAt == null)
				{
					breakableRolled = true; // one roll per destroyed breakable (its requests share the frame)
					if (Random.value < _holder.CardBreakableChance)
						dropAt = request.Position;
				}
			}
			if (dropAt == null)
				return;

			_pending = false;
			Drop(world, dropAt.Value);
		}

		private static void Drop(EcsWorld world, Vector3 at)
		{
			ref var card = ref world.CreateSimpleEntity<RequestLootSpawn>();
			card.Source = RequestSpawnSource.Quest;
			card.SourceEntity = -1;
			card.PossibleLoots = CardTable;
			card.Position = at + new Vector3(0.6f, 0f, 0.4f); // beside the mob's own drop
		}

		private void StartStage(DifficultyStage stage)
		{
			_pending = false;
			_kills = 0;
			if (stage == null || stage.DifficultyLevel == DifficultyLevel.finish || stage.NoLootDrops)
				return;
			if (stage.HasMobQuota)
			{
				int total = 0;
				foreach (var q in stage.MobQuota)
					total += Mathf.Max(0, q.Count);
				if (total <= 0)
					return;
				var share = _holder.CardQuotaShare;
				_threshold = Mathf.Clamp(Mathf.RoundToInt(total * Random.Range(share.x, share.y)), 1, total);
			}
			else if (!stage.HasEndConditions && stage.DifficultyTimer > 0f)
			{
				var kills = _holder.CardKillsNoQuota;
				_threshold = Mathf.RoundToInt(Random.Range(kills.x, kills.y));
			}
			else
				return; // a step stage (walk somewhere): not a wave
			_pending = true;
		}
	}
}
