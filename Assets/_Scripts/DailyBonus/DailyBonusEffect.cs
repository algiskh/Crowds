using System;
using Sirenix.OdinInspector;
using UnityEngine;

// Daily login bonus — effect model. SKELETON: data + contracts only, consumers are not wired yet.
// See Docs/DailyBonusFeature.md (stat → consumer system table) and Docs/tasks/T-004.md (implementation plan).

/// <summary>
/// A gameplay number a daily bonus can change. Each stat has exactly one consumer system that reads
/// the aggregated value via <see cref="ECS.DailyBonusExtensions.GetDailyBonus"/> (see the table in the doc).
/// Multiplicative stats start at 1, additive ones at 0.
/// </summary>
public enum DailyBonusStat
{
	// Weapon (filter: WeaponIds / Calibers)
	MagazineSize = 0,          // add, rounds              → WeaponComponent capacity on equip
	ReloadTime = 1,            // mul, 0.8 = 20 % faster   → WeaponReloadSystem
	FireRate = 2,              // mul, 1.15 = +15 %        → WeaponFireSystem
	Spread = 3,                // mul, 0.85 = −15 %        → WeaponFireSystem
	BulletRange = 4,           // mul                      → BulletSystem (lifetime/distance)
	ShotSpeedPenalty = 5,      // mul of GunConfig.ShotDebuffs/ReloadDebuffs strength (0.5 = half the slowdown)

	// Damage dealt (filters: WeaponIds / Calibers / MobIds; target conditions allowed)
	DamageDealt = 10,          // mul                      → DamageSystem (player → mob)
	MeleeDamage = 11,          // mul                      → MeleeSpawnSystem (player)
	MeleeRecovery = 12,        // mul, 0.85 = 15 % shorter → PlayerSystem melee cooldown
	GrenadeRadius = 13,        // mul                      → ExplosionSystem (player grenades)

	// Defence (filter: DamageTypes / MeleeOnly)
	MaxHealth = 20,            // mul                      → player init (EntryPoint / PlayerSystem)
	DamageTaken = 21,          // mul, 0.85 = −15 %        → DamageSystem (mob → player)
	HealthPickup = 22,         // mul                      → CollisionSystem (Health loot)

	// Mobility
	MoveSpeed = 30,            // mul                      → PlayerMovementSystem
	Traction = 31,             // mul of TractionModifier grip (ice / oil / blood) → PlayerMovementSystem
	ZoneSlowdown = 32,         // mul of slow-zone strength (water, hedges), 0.5 = half → PlayerMovementSystem

	// Economy / loot
	PickupRadius = 40,         // mul                      → CollisionSystem (loot radius)
	StartReserveMagazines = 41,// add, magazines per caliber → AmmoInventory init
	StartGrenades = 42,        // add                      → grenade inventory init
	PickupBonusDuration = 43,  // mul of BonusConfig modifier Lifetime → BonusSystem
}

public enum DailyBonusOperation
{
	/// <summary>value += Value (additive stats: MagazineSize, StartGrenades…)</summary>
	Add,
	/// <summary>value *= Value (multiplicative stats: 1.1 = +10 %, 0.9 = −10 %)</summary>
	Multiply,
}

/// <summary>
/// One piece of a daily bonus. Polymorphic like <see cref="Modifier"/>: configs keep them in a
/// [SerializeReference] list, Odin shows a type picker. Pure data — systems read it, it never runs itself.
/// </summary>
[Serializable]
public abstract class DailyBonusEffect
{
	[Tooltip("Optional gate. Empty = always on. Player-state conditions are evaluated once per frame by " +
		"DailyBonusSystem, hit-time ones (target health) by the consumer at the moment of the hit.")]
	[SerializeReference] public DailyBonusCondition Condition;

	public bool IsActive(in DailyBonusContext context) => Condition == null || Condition.IsMet(context);
}

/// <summary>The generic case (≈ 32 of 36 bonuses): change one <see cref="DailyBonusStat"/>, optionally filtered.</summary>
[Serializable]
public class DailyBonusStatEffect : DailyBonusEffect
{
	public DailyBonusStat Stat;
	public DailyBonusOperation Operation = DailyBonusOperation.Multiply;
	public float Value = 1f;

	[Title("Filters (empty = any)")]
	[Tooltip("GunConfig.Id values (AR, SMG, Pistol, Shotgun, SawedOff, MachineGun, Rifle).")]
	public string[] WeaponIds = Array.Empty<string>();
	[Tooltip("Weapon calibers — an alternative to WeaponIds (\"all 9mm guns\").")]
	public Caliber[] Calibers = Array.Empty<Caliber>();
	[Tooltip("MobConfig.Id values of the target (DamageDealt only), e.g. the toxic family.")]
	public string[] MobIds = Array.Empty<string>();
	[Tooltip("Incoming damage types (DamageTaken only), e.g. Poison.")]
	public DamageType[] DamageTypes = Array.Empty<DamageType>();
	[Tooltip("DamageTaken only: count just melee hits (bites, punches), not bullets/explosions/DoT.")]
	public bool MeleeOnly;

	/// <summary>Does this effect apply to the given weapon / target / damage? Null or None arguments = "not relevant".</summary>
	public bool Matches(string weaponId, Caliber caliber, string mobId, DamageType damageType, bool isMelee)
	{
		// TODO(T-004): implement the filter matching (any empty filter passes; non-empty must contain the argument).
		throw new NotImplementedException();
	}
}

/// <summary>Player hits put a modifier on the mob (e.g. "−15 % speed for 1 s"). Read by DamageSystem on player → mob hits.</summary>
[Serializable]
public class DailyBonusOnHitModifierEffect : DailyBonusEffect
{
	[Tooltip("Cloned per hit and sent as TryApplyModifierComponent to the mob (refresh, don't stack).")]
	[SerializeReference] public Modifier Modifier;
	[Range(0f, 1f)] public float Chance = 1f;
}

/// <summary>Out-of-combat regeneration. Usually gated by <see cref="DailyBonusNoDamageForCondition"/>.</summary>
[Serializable]
public class DailyBonusRegenerationEffect : DailyBonusEffect
{
	[MinValue(0)] public float HealthPerSecond = 1f;
	[Range(0f, 1f), Tooltip("Stops healing at this fraction of max health.")]
	public float CapHealthFraction = 0.5f;
}
