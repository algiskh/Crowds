using UnityEngine;

/// <summary>
/// Slippery blood pool — a round ModifierZone created at runtime by BloodPoolSystem. Gives a TractionModifier
/// (TractionBlood) to the player and mobs, with a separate grip for mobs (BloodPoolSettings.PlayerGrip / MobGrip).
/// The radius follows the pool's growth; the component is enabled (registered) only once the pool is big enough.
/// See Docs/BloodPoolFeature.md.
/// </summary>
public sealed class BloodPoolZone : ModifierZone
{
	public float Radius { get; set; }

	public void Configure(BloodPoolSettings settings)
	{
		SetDefaults(settings.Linger, Traction(settings.PlayerGrip));
		SetMobModifiers(Traction(settings.MobGrip));
		SetMobs(true);
		SetEntryEffect(false);
	}

	private static TractionModifier Traction(float grip) => new()
	{
		Id = ModifierConstants.TractionBlood,
		Source = BuffSource.Environment,
		Value = grip,
	};

	public override FootstepSurface FootstepSurface => FootstepSurface.Blood;

	public override bool Contains(Vector3 worldPosition)
	{
		var centre = transform.position;
		float dx = worldPosition.x - centre.x, dz = worldPosition.z - centre.z;
		return dx * dx + dz * dz <= Radius * Radius;
	}

#if UNITY_EDITOR
	private void OnDrawGizmosSelected()
	{
		Gizmos.color = new Color(0.8f, 0.1f, 0.1f, 0.6f);
		var c = transform.position;
		const int seg = 32;
		for (int i = 0; i < seg; i++)
		{
			float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
			Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * Radius,
				c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * Radius);
		}
	}
#endif
}
