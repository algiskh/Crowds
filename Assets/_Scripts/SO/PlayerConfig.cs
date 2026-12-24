using UnityEngine;

//[CreateAssetMenu(fileName = "PlayerConfig", menuName = "Scriptable Objects/PlayerConfig", order = 1)]
public class PlayerConfig : ScriptableObject
{
	[Header("Player Basic Settings")]
	[SerializeField] private float _basicSpeed = 5f;
    [SerializeField] private float _basicMaxHealth = 100f;

	[Tooltip("After taking a hit the player ignores further hits for this long (sec), so a crowd " +
	         "can't stack contact damage into an instant death. DoT ticks (poison) ignore it. 0 = off.")]
	[SerializeField, Min(0f)] private float _hitInvulnerabilityTime = 0.4f;

	[Tooltip("Off (default): walking over a weapon swaps the gun — losing a good gun by accident is part of the fun. " +
	         "On: a different weapon is picked up only by holding Interact (reserved for a future perk).")]
	[SerializeField] private bool _weaponPickupRequiresInteract = false;

	public float Speed => _basicSpeed;
	public bool WeaponPickupRequiresInteract => _weaponPickupRequiresInteract;
	public float MaxHealth => _basicMaxHealth;
	public float HitInvulnerabilityTime => _hitInvulnerabilityTime;

	[Header("Ice")]
	[Tooltip("Player inertia on slippery ground (TractionModifier) relative to the zone's grip: 1.2 = 20% more " +
	         "inertia (grip / 1.2) — speeds up, turns and stops more slowly than the mobs on the same ice.")]
	[SerializeField, Min(0.1f)] private float _iceInertia = 1.2f;

	public float IceInertia => _iceInertia;

	// Per-grenade stats (speed, damage, radius, effects) live in GrenadeConfig.
	// Here only player-level throw mechanics: starting count, distance range, charge time.
	[Header("Grenade - inventory")]
	[SerializeField] private int _startGrenades = 0;
	[Tooltip("Grenade-config id for the starting grenades (from GrenadeConfigHolder). Empty = first in the holder.")]
	[SerializeField] private string _startGrenadeId = "";

	[Header("Grenade - throw")]
	[Tooltip("Minimum throw distance (on instant release).")]
	[SerializeField] private float _minThrowDistance = 3f;
	[Tooltip("Maximum throw distance (at full charge).")]
	[SerializeField] private float _maxThrowDistance = 10f;
	[Tooltip("How long Throw is held (sec) to reach full distance.")]
	[SerializeField] private float _maxThrowChargeTime = 1.2f;

	public int StartGrenades => _startGrenades;
	public string StartGrenadeId => _startGrenadeId;
	public float MinThrowDistance => _minThrowDistance;
	public float MaxThrowDistance => _maxThrowDistance;
	public float MaxThrowChargeTime => _maxThrowChargeTime;

	[Header("Damage feedback (vignette / shake / hit marker)")]
	[SerializeField] private DamageFeedbackSettings _damageFeedback = new();

	public DamageFeedbackSettings DamageFeedback => _damageFeedback;

	[Header("See-through (round hole in occluders between the camera and the player)")]
	[SerializeField] private SeeThroughSettings _seeThrough = new();

	public SeeThroughSettings SeeThrough => _seeThrough;


	[Header("Auto-aim (Settings ▸ Gameplay; mobile port)")]
	[SerializeField] private AutoAimSettings _autoAim = new();

	public AutoAimSettings AutoAim => _autoAim;

	[Header("Crouching behind low covers (automatic, every device)")]
	[SerializeField] private CrouchSettings _crouch = new();

	public CrouchSettings Crouch => _crouch;

	[Header("Campaign bonus of the day (after the first death)")]
	[SerializeField] private CampaignBonusSettings _campaignBonus = new();

	public CampaignBonusSettings CampaignBonus => _campaignBonus;

	[Header("Mobile controls (on-screen sticks)")]
	[SerializeField] private MobileControlsSettings _mobileControls = new();

	public MobileControlsSettings MobileControls => _mobileControls;
}

/// <summary>The player ducks behind a low cover while somebody shoots from its other side (ECS.PlayerCrouchSystem, Docs/CrouchFeature.md).</summary>
[System.Serializable]
public class CrouchSettings
{
	public bool Enabled = true;

	[Tooltip("How near to the side of the cover he has to stand (m).")]
	[Min(0.3f)] public float Reach = 1.1f;

	[Tooltip("Covers of this height (m): lower ones hide nobody, over higher ones he can't shoot.")]
	[Min(0f)] public float MinHeight = 0.8f;
	[Min(0f)] public float MaxHeight = 1.5f;

	[Tooltip("Only with a shooter (liquidator, gunner) at most this far away on the other side of the cover (m).")]
	[Min(1f)] public float EnemyRange = 30f;

	[Tooltip("Never with a zombie nearer than this (m).")]
	[Min(0f)] public float MeleeRange = 4f;

	[Tooltip("Seconds without moving before he ducks.")]
	[Min(0f)] public float StillTime = 0.12f;

	[Tooltip("Seconds after the last shot before he ducks again.")]
	[Min(0f)] public float AfterShot = 0.35f;

	[Tooltip("Auto-fire only: stays down this long after a hit (s). Holding the fire button gets him up at once.")]
	[Min(0f)] public float DuckAfterHit = 1.2f;

	[Tooltip("Seconds to get up or down. The shot waits for it.")]
	[Min(0.01f)] public float RiseTime = 0.2f;
}

/// <summary>
/// On-screen twin sticks for touch devices (MobileControls overlay + MobileControlsSystem, Docs/MobileSticksFeature.md).
/// Shown on mobile platforms (and the Device Simulator), or on desktop with EntryPoint ▸ Debug ▸ Force Mobile Controls.
/// Sizes are reference pixels of a 1920×1080 canvas.
/// </summary>
[System.Serializable]
public class MobileControlsSettings
{
	[Tooltip("Master switch: off = never show the sticks, even on phones.")]
	public bool Enabled = true;

	[Tooltip("Holding the right (aim) stick fires. With auto-aim on, a hold without dragging shoots the auto target.")]
	public bool FireOnAimHold = true;

	[Tooltip("Stick base diameter.")]
	[Min(60f)] public float BaseSize = 260f;

	[Tooltip("Knob diameter.")]
	[Min(30f)] public float KnobSize = 116f;

	[Tooltip("Knob travel from the centre (full deflection).")]
	[Min(20f)] public float Radius = 110f;

	[Tooltip("Deflection share ignored around the centre.")]
	[Range(0f, 0.9f)] public float DeadZone = 0.15f;

	[Tooltip("Opacity multiplier of an untouched stick.")]
	[Range(0f, 1f)] public float IdleAlpha = 0.45f;

	[Tooltip("Touch zone of each stick: share of the screen width (left / right half by default).")]
	[Range(0.2f, 0.5f)] public float ZoneWidth = 0.5f;

	[Tooltip("Touch zone height from the bottom, share of the screen (the top stays free for the HUD).")]
	[Range(0.3f, 1f)] public float ZoneHeight = 0.75f;

	[Tooltip("Idle spot of the move stick inside its zone, normalized; the aim stick mirrors it.")]
	public Vector2 RestPoint = new(0.3f, 0.35f);

	[Tooltip("Aim point distance in front of the player while aiming with the stick (crosshair placement).")]
	[Min(0.5f)] public float AimDistance = 5f;

	[Header("Action buttons (around the aim stick)")]
	[Tooltip("Reload / grenade button diameter.")]
	[Min(40f)] public float ButtonSize = 132f;

	[Tooltip("Melee button diameter (the most used one, a bit bigger).")]
	[Min(40f)] public float MeleeButtonSize = 150f;

	[Tooltip("Opacity multiplier of an idle button (pressed = full).")]
	[Range(0f, 1f)] public float ButtonIdleAlpha = 0.6f;

	[Tooltip("Button centres, offset from the bottom-right screen corner (negative x = left).")]
	public Vector2 MeleeButtonOffset = new(-610f, 260f);
	public Vector2 GrenadeButtonOffset = new(-530f, 490f);
	public Vector2 ReloadButtonOffset = new(-300f, 590f);

	[Tooltip("Button icons (white sprites, tinted with the button colour). Empty = a text caption instead.")]
	public Sprite MeleeIcon;
	public Sprite GrenadeIcon;
	public Sprite ReloadIcon;

	[Tooltip("Icon size as a share of the button diameter.")]
	[Range(0.2f, 0.9f)] public float IconScale = 0.52f;
}

/// <summary>
/// Auto-aim tuning (ECS.AutoAimSystem). Whether it runs is the player's choice (Game.Settings.GameSettings.AutoAim,
/// Settings ▸ Gameplay); these values say how it picks and tracks a target. Docs/AutoAimFeature.md.
/// </summary>
[System.Serializable]
public class AutoAimSettings
{
	[Tooltip("Master switch for the feature regardless of the player's option (off = the option does nothing).")]
	public bool Enabled = true;

	[Tooltip("Enemies farther than this (XZ, world units) are never picked.")]
	[Min(1f)] public float Range = 14f;

	[Tooltip("A locked target is kept up to Range × this, so it doesn't flicker at the edge.")]
	[Min(1f)] public float KeepRangeFactor = 1.15f;

	[Tooltip("Only enemies inside the viewport shrunk by this share on each side are picked.")]
	[Range(0f, 0.3f)] public float ScreenMargin = 0.03f;

	[Tooltip("Skip enemies behind walls / closed gates (BulletBlocker), as a bullet would be stopped there.")]
	public bool RequireLineOfSight = true;

	[Tooltip("Height above the feet of the line-of-sight test (gun height).")]
	public float SightHeight = 1f;

	[Tooltip("Score = distance × (1 + this × turn angle / 180°): >0 prefers enemies the gun already points at.")]
	[Min(0f)] public float AngleWeight = 1f;

	[Tooltip("The locked target's score is multiplied by this (<1 = sticky: a new one must be clearly better).")]
	[Range(0.2f, 1f)] public float StickyFactor = 0.7f;

	[Tooltip("Seconds between target re-evaluations (the locked target is validated every frame).")]
	[Min(0f)] public float RetargetInterval = 0.1f;

	[Tooltip("Crates and other breakables are picked only this close to the player (m, to the nearest side).")]
	[Min(0f)] public float BreakableRange = 4f;

	[Tooltip("No breakable is picked while a visible enemy is closer than this (m).")]
	[Min(0f)] public float ThreatRange = 9f;

	[Tooltip("The same for a boss that is a breakable (the tick nest), which is picked from the full Range.")]
	[Min(0f)] public float BossThreatRange = 5f;

	[Tooltip("Score multiplier of an enemy behind a crate or a dumpster (it would take the bullets): others go first.")]
	[Min(1f)] public float CoveredFactor = 2.5f;

	[Tooltip("How fast the aim turns toward the target (degrees per second).")]
	[Min(30f)] public float TurnSpeed = 900f;

	[Tooltip("No target: the aim follows the movement direction (else it holds the last direction).")]
	public bool FollowMoveWithoutTarget = true;

	[Tooltip("Aim point distance from the player when there's no target (crosshair placement).")]
	[Min(0.5f)] public float IdleAimDistance = 5f;

	[Tooltip("Closest the aim point gets to the player (a mob at the feet would put the crosshair on the player).")]
	[Min(0.2f)] public float MinAimDistance = 1.5f;

	[Tooltip("On-screen controls: auto-aim can't be overridden, the right stick only fires.")]
	public bool LockOnTouch = true;

	[Tooltip("Auto-fire (on-screen controls): fires by itself when the locked enemy is within this angle of the barrel.")]
	[Range(1f, 45f)] public float AutoFireAngle = 10f;

	[Tooltip("Auto-fire with a shotgun (several pellets): only within this share of its reach, so shells aren't wasted.")]
	[Range(0.2f, 1f)] public float AutoFirePelletReach = 0.6f;

	[Tooltip("Auto-fire with a gun loaded shell by shell: waits until this share of the magazine is loaded.")]
	[Range(0f, 1f)] public float AutoFireShellShare = 0.5f;

	[Tooltip("...but fires what is loaded when the locked enemy is closer than this (m).")]
	[Min(0f)] public float AutoFireShellBreakRange = 2f;

	[Tooltip("Manual aim (mouse moved / gamepad or on-screen aim stick pushed) takes over for this long (sec).")]
	[Min(0f)] public float ManualOverrideTime = 1f;

	[Tooltip("Mouse movement below this many pixels per frame doesn't count as manual aim.")]
	[Min(0f)] public float MouseDeadZone = 2f;

	[Tooltip("Aim stick deflection (0..1) below this doesn't count as manual aim.")]
	[Range(0f, 1f)] public float StickDeadZone = 0.2f;
}

/// <summary>
/// Soft round "window" in the world geometry that covers the player (Crowds/Lit See-Through shader, driven by
/// ECS.SeeThroughSystem): only what is closer to the camera than the player AND above the player's feet is cut,
/// so the floor stays intact. Materials on the Lit See-Through shader only (environment, not characters).
/// </summary>
[System.Serializable]
public class SeeThroughSettings
{
	[Tooltip("Turn the effect off entirely (the shader then behaves as plain Lit).")]
	public bool Enabled = true;

	[Tooltip("Hole radius as a share of the screen height.")]
	[Range(0.02f, 0.5f)] public float Radius = 0.11f;

	[Tooltip("Soft dithered rim as a share of the radius (0 = hard edge, 1 = fades from the centre).")]
	[Range(0.01f, 1f)] public float EdgeSoftness = 0.45f;

	[Tooltip("Point the hole is centred on, above the player's pivot (chest height).")]
	public float FocusHeight = 1.0f;

	[Tooltip("Geometry must be at least this much closer to the camera than the player to be cut (world units).")]
	[Min(0f)] public float DepthMargin = 0.4f;

	[Tooltip("Depth range over which the cut fades in after the margin (world units).")]
	[Min(0.01f)] public float DepthFade = 0.8f;

	[Tooltip("Cut only above the player's feet + this offset, so the floor in front of the player survives.")]
	public float HeightOffset = 0.2f;

	[Tooltip("Height range over which the cut fades in above the offset (world units).")]
	[Min(0.01f)] public float HeightFade = 0.35f;

	[Tooltip("Player height in world units (feet to top of the head).")]
	[Min(0.1f)] public float PlayerHeight = 1.8f;

	[Tooltip("An occluder is cut only if its top (renderer bounds) reaches this share of the player height above the " +
	         "feet: lower objects leave the upper body visible anyway.")]
	[Range(0f, 1f)] public float MinOccluderHeightShare = 0.667f;

	[Tooltip("Height range above that threshold over which the cut fades in (world units), so near-threshold " +
	         "objects don't pop.")]
	[Min(0.01f)] public float OccluderHeightFade = 0.15f;

	[Tooltip("Ghost zone radius around the hole (share of the screen height): big occluders (buildings) in front of " +
	         "the player are partly cut there, so the area around the player stays readable. 0 = off.")]
	[Range(0f, 0.6f)] public float GhostRadius = 0.3f;

	[Tooltip("Share of a big occluder's pixels removed in the ghost zone (dithered; with TAA it reads as translucency).")]
	[Range(0f, 1f)] public float GhostCut = 0.65f;

	[Tooltip("An occluder gets the ghost zone only if its top reaches this height above the player's feet (world " +
	         "units): buildings and walls, not cars.")]
	[Min(0f)] public float GhostMinOccluderHeight = 2.6f;

	[Tooltip("How fast the hole opens/closes when it is toggled (strength per second).")]
	[Min(0.1f)] public float FadeSpeed = 4f;
}

/// <summary>
/// How the player's injuries are shown on screen (DamageFeedbackSystem + DamageFeedbackOverlay):
/// a red edge vignette that flashes in proportion to the hit, a steady pulse at low health, a short camera
/// shake and an edge arc pointing toward where the hit came from.
/// </summary>
[System.Serializable]
public class DamageFeedbackSettings
{
	[Tooltip("Vignette colour (alpha is ignored — the intensity drives it).")]
	public Color VignetteColor = new(0.75f, 0f, 0f, 1f);

	[Tooltip("Vignette alpha of a 'full' hit. Smaller hits flash proportionally weaker.")]
	[Range(0f, 1f)] public float MaxFlashAlpha = 0.65f;

	[Tooltip("Damage as a share of max health that gives the full flash (0.25 = a hit of 25% HP).")]
	[Min(0.01f)] public float FullFlashDamageShare = 0.25f;

	[Tooltip("Minimum flash of any direct hit, so tiny hits are still noticed.")]
	[Range(0f, 1f)] public float MinFlashAlpha = 0.2f;

	[Tooltip("Flash strength multiplier for DoT ticks (poison). 0 = ticks don't flash.")]
	[Range(0f, 1f)] public float PeriodicFlashScale = 0.35f;

	[Tooltip("Seconds for a flash to fade out.")]
	[Min(0.01f)] public float FlashFadeTime = 0.45f;

	[Tooltip("Health share below which the vignette pulses permanently. 0 = off.")]
	[Range(0f, 1f)] public float LowHealthThreshold = 0.25f;

	[Tooltip("Pulse alpha at (near) zero health; scales down toward the threshold.")]
	[Range(0f, 1f)] public float LowHealthPulseAlpha = 0.4f;

	[Tooltip("Pulses per second at low health.")]
	[Min(0.01f)] public float LowHealthPulseRate = 1.4f;

	[Tooltip("Camera shake length on a direct hit (sec). 0 = no shake.")]
	[Min(0f)] public float ShakeDuration = 0.12f;

	[Tooltip("Camera shake amplitude (world units) of a full hit; smaller hits shake proportionally.")]
	[Min(0f)] public float ShakeAmplitude = 0.18f;

	[Tooltip("Show an arc at the screen edge pointing toward the hit source.")]
	public bool ShowHitDirection = true;

	[Tooltip("Seconds the direction arc stays visible (fades out).")]
	[Min(0.05f)] public float HitDirectionTime = 0.8f;
}
