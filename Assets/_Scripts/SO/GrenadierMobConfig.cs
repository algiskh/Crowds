using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Grenadier mob config. In all the "regular" parameters (health, speed, melee damage, loot,
/// modifiers) it is identical to MobConfig - it inherits from it. It only adds the grenade-throw
/// behaviour: X/Y distances, cooldown between throws and the grenade type.
/// </summary>
[CreateAssetMenu(fileName = "GrenadierMobConfig", menuName = "Scriptable Objects/GrenadierMobConfig", order = 2)]
public class GrenadierMobConfig : MobConfig
{
	[Title("Grenadier")]
	[Tooltip("X: maximum distance from which the mob throws a grenade. Farther than that - it moves closer.")]
	[SerializeField, MinValue(0f)] private float _throwMaxDistance = 10f;

	[Tooltip("Y: minimum distance. If the player is closer - the mob backs off to open space.")]
	[SerializeField, MinValue(0f)] private float _throwMinDistance = 5f;

	[Tooltip("Cooldown between throws (sec). During it the mob stops (throw_cooldown animation).")]
	[SerializeField, MinValue(0f)] private float _throwCooldown = 3f;

	[Tooltip("Time from the start of the \"throw\" clip to the moment the hand lets go (sec): the grenade appears " +
		"then, in the right hand. Measure it on the clip (GrenadierZombie@Throw: frame 22 of 30 fps = 0.70 s).")]
	[SerializeField, MinValue(0f)] private float _throwWindup = 0.7f;

	[Tooltip("After the release the \"throw\" clip keeps playing this long (the follow-through) before " +
		"\"throw_cooldown\" starts. Counted inside ThrowCooldown. 0 = switch right at the release.")]
	[SerializeField, MinValue(0f)] private float _throwFollowThrough = 1f;

	[Tooltip("Release height above the mob's feet when the view has no right hand bone (m).")]
	[SerializeField, MinValue(0f)] private float _releaseHeight = 1.8f;

	[Required, Tooltip("Grenade type the mob throws.")]
	[SerializeField] private GrenadeConfig _grenadeConfig;

	[Title("Death")]
	[Tooltip("On death the mob blows up like its grenade (radius, damage, effect, shrapnel) after DeathFuse seconds.")]
	[SerializeField] private bool _explodeOnDeath;
	[ShowIf(nameof(_explodeOnDeath)), Tooltip("Grenade whose blast it is. Empty = the grenade it throws.")]
	[SerializeField] private GrenadeConfig _deathGrenade;
	[ShowIf(nameof(_explodeOnDeath)), MinValue(0f), Tooltip("Seconds from the death to the blast (a moment to step back).")]
	[SerializeField] private float _deathFuse = 0.35f;

	public float ThrowMaxDistance => _throwMaxDistance;
	public float ThrowMinDistance => _throwMinDistance;
	public float ThrowCooldown => _throwCooldown;
	public float ThrowWindup => _throwWindup;
	public float ThrowFollowThrough => _throwFollowThrough;
	public float ReleaseHeight => _releaseHeight;
	public GrenadeConfig GrenadeConfig => _grenadeConfig;
	public bool ExplodeOnDeath => _explodeOnDeath;
	public GrenadeConfig DeathGrenade => _deathGrenade != null ? _deathGrenade : _grenadeConfig;
	public float DeathFuse => _deathFuse;
}
