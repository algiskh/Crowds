using System;
using UnityEngine;

// Daily login bonus — conditions ("+25 % speed when health is low"). SKELETON, see Docs/DailyBonusFeature.md.

/// <summary>
/// Snapshot the conditions read. Player-state fields are filled once per frame by DailyBonusSystem;
/// the Target* fields only at hit time by the consumer (DamageSystem), −1 = "no target".
/// </summary>
public struct DailyBonusContext
{
	public float PlayerHealthFraction;   // 0..1
	public float RunTime;                // seconds since the level started (pause excluded)
	public float TimeSinceKill;          // seconds since the player's last kill (∞ before the first)
	public float TimeSinceDamageTaken;   // seconds since the player was last hurt (∞ before the first hit)
	public float MagazineFraction;       // current weapon: rounds / capacity
	public bool MagazineFull;            // the next shot is the first one from a full magazine
	public int MobsNearby;               // live mobs within DailyBonusConfigHolder.CrowdRadius
	public float TargetHealthFraction;   // hit time only, −1 otherwise

	public static DailyBonusContext Empty => new()
	{
		PlayerHealthFraction = 1f,
		TimeSinceKill = float.PositiveInfinity,
		TimeSinceDamageTaken = float.PositiveInfinity,
		MagazineFraction = 1f,
		TargetHealthFraction = -1f,
	};
}

/// <summary>Gate of a <see cref="DailyBonusEffect"/>. Polymorphic ([SerializeReference]); keep them pure (no world access).</summary>
[Serializable]
public abstract class DailyBonusCondition
{
	public abstract bool IsMet(in DailyBonusContext context);
}

[Serializable]
public class DailyBonusHealthBelowCondition : DailyBonusCondition
{
	[Range(0f, 1f)] public float Fraction = 0.3f;
	public override bool IsMet(in DailyBonusContext context) => throw new NotImplementedException(); // TODO(T-004)
}

[Serializable]
public class DailyBonusTargetHealthBelowCondition : DailyBonusCondition
{
	[Range(0f, 1f)] public float Fraction = 0.3f;
	public override bool IsMet(in DailyBonusContext context) => throw new NotImplementedException(); // TODO(T-004)
}

[Serializable]
public class DailyBonusRunTimeBelowCondition : DailyBonusCondition
{
	public float Seconds = 30f;
	public override bool IsMet(in DailyBonusContext context) => throw new NotImplementedException(); // TODO(T-004)
}

[Serializable]
public class DailyBonusRecentKillCondition : DailyBonusCondition
{
	[Tooltip("Active for this long after each kill (refreshes, doesn't stack).")]
	public float Window = 2f;
	public override bool IsMet(in DailyBonusContext context) => throw new NotImplementedException(); // TODO(T-004)
}

[Serializable]
public class DailyBonusNoDamageForCondition : DailyBonusCondition
{
	public float Seconds = 5f;
	public override bool IsMet(in DailyBonusContext context) => throw new NotImplementedException(); // TODO(T-004)
}

[Serializable]
public class DailyBonusMagazineCondition : DailyBonusCondition
{
	public enum Mode { FirstShotOfFullMagazine, BelowFraction }
	public Mode Check = Mode.BelowFraction;
	[Range(0f, 1f)] public float Fraction = 0.25f;
	public override bool IsMet(in DailyBonusContext context) => throw new NotImplementedException(); // TODO(T-004)
}

[Serializable]
public class DailyBonusCrowdCondition : DailyBonusCondition
{
	[Tooltip("At least this many live mobs within DailyBonusConfigHolder.CrowdRadius.")]
	public int MinMobs = 5;
	public override bool IsMet(in DailyBonusContext context) => throw new NotImplementedException(); // TODO(T-004)
}
