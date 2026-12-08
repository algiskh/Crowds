using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Tick jumper (Docs/TickMobFeature.md): a dog-sized mutant tick. Crawls slowly, stops at leap range, telegraphs
/// (ring on the floor where the player stood) and leaps along an arc. A hit latches it onto the player (poison +
/// slow, up to <see cref="MaxLatched"/> at once — two on the back, one on the head, effects stack) until a melee swing
/// shakes it off or it drops off by itself; a miss leaves it on its back, stunned and vulnerable. It also ambushes
/// from walls (<see cref="TickPerch"/>) above the line of fire: only aimed shots (they pitch up) or explosions knock
/// it down. Driven by TickSystem; animated by its own Animator (idle/run/jump/fallen/parasite).
/// </summary>
[CreateAssetMenu(fileName = "Tick", menuName = "Scriptable Objects/TickMobConfig", order = 3)]
public class TickMobConfig : MobConfig
{
	[Title("Tick: leap")]
	[SerializeField, Tooltip("Leap range from the ground, m (min..max distance to the player).")]
	private Vector2 _leapRange = new(3.5f, 7.5f);
	[SerializeField, Min(0.1f), Tooltip("Telegraph before a leap from the ground, s.")]
	private float _windup = 0.65f;
	[SerializeField, Min(0.1f), Tooltip("Flight time, s.")]
	private float _flightTime = 0.5f;
	[SerializeField, Min(0f), Tooltip("Arc height above the straight line, m.")]
	private float _arcHeight = 1.1f;
	[SerializeField, Min(0.1f), Tooltip("Landing hits the player within this radius of the ring centre, m.")]
	private float _landRadius = 1.0f;
	[SerializeField, Min(0f), Tooltip("Pause after landing (latched or not) before the next leap is allowed, s.")]
	private float _leapCooldown = 3.5f;
	[SerializeField, Min(0f), Tooltip("A tick on the ground (crawling or winding up, not on its back) latches on when " +
		"the player is this close (flat, centre to centre), m. 0 = off. Works from 1.5 s before the leap cooldown ends.")]
	private float _contactRadius = 1.2f;

	[Title("Tick: stun")]
	[SerializeField, Min(0f), Tooltip("On its back after a missed leap, s.")]
	private float _missStun = 1.5f;
	[SerializeField, Min(0f), Tooltip("On its back after being knocked off a wall, s.")]
	private float _knockStun = 2f;
	[SerializeField, Min(0f), Tooltip("On its back after being shaken off / dropping off the player, s.")]
	private float _dropStun = 1f;
	[SerializeField, Min(1f), Tooltip("Damage taken while on its back is multiplied by this.")]
	private float _stunDamageMultiplier = 2f;

	[Title("Tick: latched on the player")]
	[SerializeField, Range(1, 3), Tooltip("Ticks the player can carry at once: back, back, head (in that order).")]
	private int _maxLatched = 3;
	[SerializeField, Min(0f), Tooltip("Poison per tick of a latched tick, HP.")]
	private float _latchDamage = 2f;
	[SerializeField, Min(0.05f), Tooltip("Seconds between poison ticks.")]
	private float _latchInterval = 0.5f;
	[SerializeField, Range(0.1f, 1f), Tooltip("Speed multiplier per latched tick (several multiply).")]
	private float _latchSlow = 0.8f;
	[SerializeField, Min(0.5f), Tooltip("Drops off by itself after this many seconds, s.")]
	private float _latchDuration = 5f;
	[SerializeField, Range(0.2f, 1f), Tooltip("Visual scale while riding the player (the tick is ~1 m long).")]
	private float _latchedScale = 0.5f;

	[Title("Tick: wall ambush")]
	[SerializeField, Min(1f), Tooltip("Leaps off the wall when the player is closer than this, m.")]
	private float _perchTrigger = 8f;
	[SerializeField, Min(0.1f), Tooltip("Telegraph before a leap off the wall, s.")]
	private float _perchWindup = 0.8f;
	[SerializeField, Min(1f), Tooltip("Gives up the ambush and climbs down after waiting this long with the player within " +
		"PerchNearDistance, s. Hard limit regardless of the player: 4x this (a wave can't hang on an unvisited wall).")]
	private float _perchMaxTime = 30f;
	[SerializeField, Min(1f), Tooltip("The ambush wait (PerchMaxTime) counts only while the player is this close, m.")]
	private float _perchNearDistance = 20f;
	[SerializeField, Min(2f), Tooltip("A perch spawns its tick only when the player is at least this far, m.")]
	private float _perchSpawnDistance = 10f;

	[Title("Tick: view")]
	[SerializeField, Min(0.05f), Tooltip("Ground speed (m/s) at which the 'run' (move) clip plays at 1x.")]
	private float _moveClipSpeed = 0.45f;
	[SerializeField, Tooltip("Ring on the floor where the leap lands (pooled). Null = no telegraph ring.")]
	private GameObject _targetRing;
	[SerializeField, Tooltip("SoundHolder id played at the leap. Empty = silent.")]
	private string _leapSoundId;

	// Death scream: the death effect (MobConfig.DeathEffectId = "tick_dead", its SceneEffect._sounds), Tools ▸ Crowds ▸
	// Setup Tick Sounds. The rest plays on the tick's own two AudioSources (TickSystem): a loop and a voice.
	[Title("Tick: sound")]
	[SerializeField, Tooltip("Chatter while crawling / waiting on a wall. Null = silent.")]
	private AudioClip _idleSound;
	[SerializeField, Tooltip("Pause between chatters, s (random min..max).")]
	private Vector2 _idleGap = new(2.5f, 6f);
	[SerializeField, Tooltip("Looped while crawling (pitch follows the speed). Null = silent.")]
	private AudioClip _walkSound;
	[SerializeField, Range(0f, 1f)] private float _walkVolume = 0.5f;
	[SerializeField, Tooltip("On latching onto the player, then again and again while it rides (random variant).")]
	private AudioClip[] _biteSounds;
	[SerializeField, Tooltip("Pause between bites while latched, s (random min..max).")]
	private Vector2 _biteGap = new(0.4f, 1.2f);
	[SerializeField, Tooltip("On its back (stunned); faded out when it gets up. Null = silent.")]
	private AudioClip _stunnedSound;
	[SerializeField, Range(0f, 1f)] private float _voiceVolume = 0.8f;
	[SerializeField, Min(1f), Tooltip("3D linear rolloff: full volume within MinDistance, silent beyond this, m.")]
	private float _soundMaxDistance = 30f;
	[SerializeField, Min(0.1f)] private float _soundMinDistance = 4f;

	public Vector2 LeapRange => _leapRange;
	public float Windup => _windup;
	public float FlightTime => _flightTime;
	public float ArcHeight => _arcHeight;
	public float LandRadius => _landRadius;
	public float ContactRadius => _contactRadius;
	// Ticks are extras: a wave is cleared without them (Docs/TickMobFeature.md).
	public override bool CountsTowardClear => false;
	public float LeapCooldown => _leapCooldown;
	public float MissStun => _missStun;
	public float KnockStun => _knockStun;
	public float DropStun => _dropStun;
	public float StunDamageMultiplier => _stunDamageMultiplier;
	public int MaxLatched => Mathf.Clamp(_maxLatched, 1, 3);
	public float LatchDamage => _latchDamage;
	public float LatchInterval => _latchInterval;
	public float LatchSlow => _latchSlow;
	public float LatchDuration => _latchDuration;
	public float LatchedScale => _latchedScale;
	public float PerchTrigger => _perchTrigger;
	public float PerchWindup => _perchWindup;
	public float PerchMaxTime => _perchMaxTime;
	public float PerchNearDistance => _perchNearDistance;
	public float PerchSpawnDistance => _perchSpawnDistance;
	public float MoveClipSpeed => _moveClipSpeed;
	public GameObject TargetRing => _targetRing;
	public string LeapSoundId => _leapSoundId;
	public AudioClip IdleSound => _idleSound;
	public Vector2 IdleGap => _idleGap;
	public AudioClip WalkSound => _walkSound;
	public float WalkVolume => _walkVolume;
	public AudioClip[] BiteSounds => _biteSounds;
	public Vector2 BiteGap => _biteGap;
	public AudioClip StunnedSound => _stunnedSound;
	public float VoiceVolume => _voiceVolume;
	public float SoundMaxDistance => _soundMaxDistance;
	public float SoundMinDistance => _soundMinDistance;
}
