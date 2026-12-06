using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Melee mob config. In all the "regular" parameters (health, speed, loot, modifiers) it is
/// identical to MobConfig - it inherits from it. It only adds the attack-start distance and a
/// reference to a MeleeConfig - the same melee "category" the player uses (damage, radius,
/// target, wind-up Delay and Cooldown are defined there).
/// Behaviour - see MeleeAttackerSystem.
/// </summary>
[CreateAssetMenu(fileName = "MeleeMobConfig", menuName = "Scriptable Objects/MeleeMobConfig", order = 3)]
public class MeleeMobConfig : MobConfig
{
	[Title("Melee Attacker")]
	[Tooltip("Distance at which the mob stops and starts attacking. Must be >= Range in MeleeConfig.")]
	[SerializeField, MinValue(0f)] private float _attackRange = 2f;

	[Required, Tooltip("Melee attack category: damage, radius, target, modifiers, wind-up (Delay) and cooldown (Cooldown). Same model as the player's attack.")]
	[SerializeField] private MeleeConfig _meleeConfig;

	[Title("Strike timing (synced to the \"attack\" clip)")]
	[Tooltip("Seconds from the start of the \"attack\" clip to the frame the blow lands: damage, hit effect and sound " +
		"all happen then. 0 = MeleeConfig.Delay. Fatman: the right-hand haymaker is furthest forward at frame 33 of 30 " +
		"fps = 1.07 s (measured on the hand bones in Blender).")]
	[SerializeField, MinValue(0f)] private float _impactTime;
	[Tooltip("The mob stops turning toward the player this many seconds before the impact (commits to the swing), so " +
		"a step to the side dodges it. 0 = tracks the player until the hit.")]
	[SerializeField, MinValue(0f)] private float _commitTime = 0.3f;
	[Tooltip("Where the hit effect plays, in the mob's local space (× MobConfig.Scale): the fist at the impact frame. " +
		"Zero = at the damage point (MeleeConfig.Range ahead, on the ground).")]
	[SerializeField] private Vector3 _effectOffset;

	public float AttackRange => _attackRange;
	public MeleeConfig MeleeConfig => _meleeConfig;
	/// <summary>Windup length: the clip's impact frame, or MeleeConfig.Delay when not set.</summary>
	public float ImpactTime => _impactTime > 0f ? _impactTime : (_meleeConfig != null ? _meleeConfig.Delay : 0f);
	public float CommitTime => _commitTime;
	public Vector3 EffectOffset => _effectOffset;
}
