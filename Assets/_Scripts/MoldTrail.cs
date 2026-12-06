using UnityEngine;

/// <summary>
/// Sticky toxic puddle left by a mold blob, also its death gas cloud — a round ModifierZone with radius 1 in local
/// units: MoldBlobSystem sets the transform scale to the radius and shrinks it as the puddle dries, so the zone and
/// the visual (a flat child quad) shrink together. Pooled by MoldBlobSystem. Default modifiers: slow + light poison,
/// player only (blobs and other mobs walk through). See Docs/MoldBlobFeature.md.
/// </summary>
public sealed class MoldTrail : ModifierZone
{
	private void Reset()
	{
		SetDefaults(0.3f, DefaultSlow(), DefaultSpores());
		SetMobs(false);
		SetEntryEffect(true);
	}

	public static SpeedModifier DefaultSlow() => new()
	{
		Id = ModifierConstants.SpeedMoldSlime,
		Source = BuffSource.Environment,
		Value = 0.7f,
	};

	public static DamageModifier DefaultSpores() => new()
	{
		Id = ModifierConstants.DamageMoldSpores,
		Source = BuffSource.Environment,
		Type = DamageType.Poison,
		Value = 1f,
		Interval = 0.6f,
		HasEffect = true,
		EffectId = "toxicDamage",
	};

	protected override float LocalReach => 1f;

	public override FootstepSurface FootstepSurface => FootstepSurface.Mud;

	public override bool Contains(Vector3 worldPosition)
	{
		Vector3 local = ToLocal(worldPosition);
		return local.x * local.x + local.z * local.z <= 1f;
	}
}
