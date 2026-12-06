using Leopotam.EcsLite;
using Leopotam.EcsLite.Di;

namespace ECS
{
	/// <summary>
	/// Daily login bonus in a run. SKELETON — not registered in EntryPoint yet (Docs/tasks/T-004.md).
	///  Init: DailyBonus.GetActiveFor(holder, level id) → singleton <see cref="DailyBonusComponent"/>; one-shot
	///        start-of-run stats (MaxHealth, StartReserveMagazines, StartGrenades, MagazineSize of owned guns).
	///  Run:  refresh DailyBonusComponent.Context (health, run time, since kill / damage, magazine, crowd) so the
	///        consumers can test player-state conditions cheaply; drive DailyBonusRegenerationEffect.
	/// Planned slot: right after ModifiersSystem (before combat / movement read the stats).
	/// Consumers read values through <see cref="DailyBonusExtensions.GetDailyBonus"/>, never the config directly.
	/// </summary>
	public class DailyBonusSystem : IEcsInitSystem, IEcsRunSystem
	{
		private readonly EcsCustomInject<DailyBonusConfigHolder> _holder = default;

		public void Init(IEcsSystems systems)
		{
			if (_holder.Value == null)
				return; // holder not injected → no daily bonus in this scene
			// TODO(T-004): DailyBonus.GetActiveFor(_holder.Value, level id) → create DailyBonusComponent; start-of-run stats.
		}

		public void Run(IEcsSystems systems)
		{
			// TODO(T-004): world.TryGetAsSingleton<DailyBonusComponent>; early out when there's no bonus.
		}
	}

	/// <summary>What a consumer knows at the moment it asks (unused fields = default).</summary>
	public struct DailyBonusQuery
	{
		public string WeaponId;
		public Caliber Caliber;
		public string MobId;
		public DamageType DamageType;
		public bool IsMelee;
		/// <summary>Hit-time target health 0..1 for DailyBonusTargetHealthBelowCondition; −1 = no target.</summary>
		public float TargetHealthFraction;

		public static DailyBonusQuery None => new() { TargetHealthFraction = -1f };
	}

	public static class DailyBonusExtensions
	{
		/// <summary>
		/// Aggregated value of a stat for this run: product of matching Multiply effects / sum of matching Add
		/// effects, active conditions only. Returns the neutral value (1 or 0) when there is no bonus.
		/// </summary>
		public static float GetDailyBonus(this EcsWorld world, DailyBonusStat stat, in DailyBonusQuery query)
		{
			// TODO(T-004): TryGetAsSingleton<DailyBonusComponent>; fold DailyBonusStatEffect where
			//  Stat == stat && Matches(query) && IsActive(component.Context with TargetHealthFraction from query).
			return Neutral(stat);
		}

		public static float GetDailyBonus(this EcsWorld world, DailyBonusStat stat) =>
			world.GetDailyBonus(stat, DailyBonusQuery.None);

		public static float Neutral(DailyBonusStat stat) => IsAdditive(stat) ? 0f : 1f;

		public static bool IsAdditive(DailyBonusStat stat) =>
			stat is DailyBonusStat.MagazineSize or DailyBonusStat.StartReserveMagazines or DailyBonusStat.StartGrenades;
	}
}
