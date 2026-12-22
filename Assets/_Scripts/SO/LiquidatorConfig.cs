using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>What a liquidator does in the squad (ECS.LiquidatorSystem).</summary>
public enum LiquidatorRole : byte
{
	Rifleman, // pairs, short bursts, reloads every magazine, grenades, flanks
	Gunner,   // slow and tough, long bursts, never reloads, fires at the edge of the player's cover
	Sniper,   // as far as possible, laser, one precise shot
}

/// <summary>
/// Liquidator: a human enemy that fights from cover (T-013 probe). A MobConfig, so bullets, auto-aim, health bar, kill
/// count and loot work as for any mob; the behaviour is ECS.LiquidatorSystem instead of the mob pathfinding/attack
/// systems. Built by Tools ▸ Crowds ▸ Content ▸ Build Liquidator. See Docs/LiquidatorFeature.md.
/// </summary>
[CreateAssetMenu(fileName = "Liquidator", menuName = "Scriptable Objects/Liquidator Config")]
public class LiquidatorConfig : MobConfig
{
	[Title("Liquidator")]
	[SerializeField] private LiquidatorRole _role;
	[BoxGroup("Weapons"), Required, Tooltip("Magazine, rate, spread, damage. Enemy team bullets, infinite reserve.")]
	[SerializeField] private GunConfig _gun;
	[BoxGroup("Weapons"), Tooltip("Thrown at a player who sits behind cover too long. Empty = no grenades.")]
	[SerializeField] private GrenadeConfig _grenade;
	[BoxGroup("Weapons"), MinValue(0)]
	[SerializeField] private int _grenades = 2;

	[BoxGroup("Senses"), MinValue(1), Tooltip("The squad wakes up when the player comes this close to any of them (or shoots one).")]
	[SerializeField] private float _alertRange = 22f;
	[BoxGroup("Senses"), MinValue(1)]
	[SerializeField] private float _fireRange = 18f;

	[BoxGroup("Cover"), MinValue(1), Tooltip("Covers about this far from the player are preferred.")]
	[SerializeField] private float _preferredRange = 11f;
	[BoxGroup("Cover"), MinValue(0), Tooltip("Closer covers are never taken; a player this close makes him move away.")]
	[SerializeField] private float _minRange = 5f;
	[BoxGroup("Cover"), MinValue(0), Tooltip("A player in sight who comes at him from this close is met standing, with fire at once (no cover, no waiting for a turn).")]
	[SerializeField] private float _rushRange = 16f;
	[BoxGroup("Cover"), MinValue(0), Tooltip("Aiming time of that first point-blank burst / shot.")]
	[SerializeField] private float _rushAimTime = 0.35f;
	[BoxGroup("Cover"), Tooltip("Seconds crouched behind cover between two bursts.")]
	[SerializeField, MinMaxSlider(0.2f, 6f, true)] private Vector2 _coverWait = new(1.2f, 2.6f);
	[BoxGroup("Cover"), MinValue(0.5f), Tooltip("Run speed between covers, m/s (the player runs 5.5).")]
	[SerializeField] private float _runSpeed = 4.2f;
	[BoxGroup("Cover"), MinValue(0.5f), Tooltip("Speed of the side step out of cover.")]
	[SerializeField] private float _peekSpeed = 2.6f;

	[BoxGroup("Fire"), Tooltip("Shots per burst from a peek.")]
	[SerializeField, MinMaxSlider(1, 20, true)] private Vector2Int _burst = new(3, 5);
	[BoxGroup("Fire"), MinValue(0), Tooltip("Gun up before the first shot of a peek: the player's window to react.")]
	[SerializeField] private float _aimTime = 0.45f;
	[BoxGroup("Fire"), MinValue(1), Tooltip("Shot interval = GunConfig fire rate × this.")]
	[SerializeField] private float _burstPause = 1.6f;
	[BoxGroup("Fire"), MinValue(0), Tooltip("Extra random yaw per shot, degrees, on top of the gun's spread.")]
	[SerializeField] private float _extraSpread = 2f;

	[BoxGroup("Fire"), MinValue(30), Tooltip("Turn speed, degrees per second. Low = the player can outrun the burst.")]
	[SerializeField] private float _turnSpeed = 540f;

	[BoxGroup("Pair"), MinValue(3), ShowIf(nameof(_role), LiquidatorRole.Rifleman), Tooltip("Partners farther apart than this regroup, m.")]
	[SerializeField] private float _pairRange = 9f;

	[BoxGroup("Gunner"), ShowIf(nameof(_role), LiquidatorRole.Gunner), Tooltip("Seconds between two bursts.")]
	[SerializeField, MinMaxSlider(0.2f, 4f, true)] private Vector2 _burstRest = new(0.8f, 1.4f);
	[BoxGroup("Gunner"), ShowIf(nameof(_role), LiquidatorRole.Gunner), MinValue(1), Tooltip("The player stays hidden this long → looks for another spot.")]
	[SerializeField] private float _suppressTime = 8f;
	[BoxGroup("Gunner"), ShowIf(nameof(_role), LiquidatorRole.Gunner), MinValue(1), Tooltip("Bursts at the edges of the shelter after losing sight of the player; then he only keeps the gun on the edge until he sees him or moves.")]
	[SerializeField] private int _edgeBursts = 2;
	[BoxGroup("Gunner"), ShowIf(nameof(_role), LiquidatorRole.Gunner), MinValue(0), Tooltip("A cover narrower than this (m, as he sees it) is fired at on both sides in turn.")]
	[SerializeField] private float _smallCover = 3.5f;

	[BoxGroup("Sniper"), ShowIf(nameof(_role), LiquidatorRole.Sniper), MinValue(0), Tooltip("The laser stops following the player this long before the shot: the moment to step aside.")]
	[SerializeField] private float _laserLock = 0.25f;
	[BoxGroup("Sniper"), ShowIf(nameof(_role), LiquidatorRole.Sniper), MinValue(0.1f), Tooltip("Minimum seconds between two shots.")]
	[SerializeField] private float _shotInterval = 2f;
	[BoxGroup("Sniper"), ShowIf(nameof(_role), LiquidatorRole.Sniper), Range(0f, 1f), Tooltip("Damage as a share of the player's normal health (PlayerConfig, without perks).")]
	[SerializeField] private float _damageShare = 0.8f;
	[BoxGroup("Sniper"), ShowIf(nameof(_role), LiquidatorRole.Sniper), Range(0f, 1f), Tooltip("The same on the easy difficulty (DifficultyRules.SoftSniper).")]
	[SerializeField] private float _damageShareEasy = 0.5f;

	[BoxGroup("Squad"), MinValue(1), Tooltip("At most this many of the squad's riflemen shoot at the same time.")]
	[SerializeField] private int _maxShooters = 2;
	[BoxGroup("Squad"), MinValue(1), Tooltip("The player stays within 4 m this long → one of them flanks, then grenades.")]
	[SerializeField] private float _campTime = 5f;
	[BoxGroup("Squad"), MinValue(1), Tooltip("Minimum seconds between two flanking moves of the squad.")]
	[SerializeField] private float _flankInterval = 9f;
	[BoxGroup("Squad"), MinValue(1), Tooltip("Minimum seconds between two grenades of the squad.")]
	[SerializeField] private float _grenadeInterval = 8f;
	[BoxGroup("Squad"), Tooltip("Grenade throw distance, m.")]
	[SerializeField, MinMaxSlider(2f, 30f, true)] private Vector2 _grenadeRange = new(6f, 16f);

	public LiquidatorRole Role => _role;
	public GunConfig Gun => _gun;
	public GrenadeConfig Grenade => _grenade;
	public int Grenades => _grenades;
	public float AlertRange => _alertRange;
	public float FireRange => _fireRange;
	public float PreferredRange => _preferredRange;
	public float MinRange => _minRange;
	public float RushRange => _rushRange;
	public float RushAimTime => _rushAimTime;
	public Vector2 CoverWait => _coverWait;
	public float RunSpeed => _runSpeed;
	public float PeekSpeed => _peekSpeed;
	public Vector2Int Burst => _burst;
	public float AimTime => _aimTime;
	public float BurstPause => _burstPause;
	public float ExtraSpread => _extraSpread;
	public float TurnSpeed => _turnSpeed;
	public float PairRange => _pairRange;
	public Vector2 BurstRest => _burstRest;
	public float SuppressTime => _suppressTime;
	public int EdgeBursts => _edgeBursts;
	public float SmallCover => _smallCover;
	public float LaserLock => _laserLock;
	public float ShotInterval => _shotInterval;
	public float DamageShare => _damageShare;
	public float DamageShareEasy => _damageShareEasy;
	public int MaxShooters => _maxShooters;
	public float CampTime => _campTime;
	public float FlankInterval => _flankInterval;
	public float GrenadeInterval => _grenadeInterval;
	public Vector2 GrenadeRange => _grenadeRange;
}
