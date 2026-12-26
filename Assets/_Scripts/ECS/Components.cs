using System;
using Leopotam.EcsLite;
using System.Collections.Generic;
using Unity.Collections;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;

#region Singleton_entities
/// <summary>
/// Singleton component for holding main configuration data
/// </summary>
///
public struct CurrentLevelConfigComponent
{
public LevelConfig Value;
}

public struct MainHolderComponent
{
	public MainHolder Value;
}

public struct SoundHolderComponent
{
	public SoundHolder Value;
}

public struct EffectsHolderComponent
{
	public EffectsHolder Value;
}

public struct DecalsHolderComponent
{
	public DecalsConfigHolder Value;
}

/// <summary>
/// Singleton for collection of spawnpoints for mobs
/// </summary>
public struct SpawnPointsComponent
{
	public Transform[] Value;
}

/// <summary>
/// Singleton for holding a pool of mobs
/// </summary>
public struct MobPoolComponent
{
	public List<Mob> Value;
	public Dictionary<string, Stack<Mob>> Pools;
	public Transform Parent;
}

public struct BulletPoolComponent
{
	// Instances without a SourcePrefab (legacy MainHolder.BulletPrefab path).
	public Stack<Bullet> Value;
	// Per projectile prefab (AmmoConfig.ProjectilePrefab): a bullet returned by one caliber isn't reused by another.
	// Lives here (not in BulletSystem) so PoolPrewarmer can fill it at load.
	public Dictionary<Bullet, Stack<Bullet>> ByPrefab;
	public Transform Parent;
}

// Transitional bridge to the injected ECS.EffectPool service for systems not migrated to DI yet
// (Docs/tasks/T-001.md). Remove once nothing reads it via GetAsSingleton.
public struct EffectPoolComponent
{
	public ECS.EffectPool Value;
}
#endregion

// Wading in shallow water (ShallowWater pools): how deep the visual is sunk right now, metres (WadeSystem).
// Skinned visuals are lowered via their transform, VAT crowds via the draw matrix (CrowdRenderSystem).
public struct WadeComponent
{
	public float Depth;
}

public struct MobComponent
{
	public Mob Value;
	public MobConfig Config;
	public float Cooldown;
}

/// <summary>
/// Desired vs applied animation state for a mob. Gameplay systems set <see cref="Requested"/> only;
/// AnimationSystem reconciles it to the view and pushes to the Animator only on change.
/// </summary>
public struct AnimationStateComponent
{
	public Scene.Animation.AnimationType Requested;
	public Scene.Animation.AnimationType Current;
	public bool HasCurrent;
	// One-shot: replay Requested from the start even if it's already playing (e.g. recoil on every burst shot).
	// Consumed by AnimationSystem.
	public bool Restart;
	// Temporary visual override on top of Requested (e.g. MobSkidSystem: idle while skidding on ice). Gameplay
	// systems keep owning Requested; when the override ends the view goes back to it. Read via Effective.
	public bool OverrideActive;
	public Scene.Animation.AnimationType Override;
	public Scene.Animation.AnimationType Effective => OverrideActive ? Override : Requested;
}

/// <summary>
/// Marks a mob as rendered by <see cref="ECS.CrowdRenderSystem"/> via GPU-instanced Vertex Animation
/// Textures instead of a SkinnedMeshRenderer+Animator. Added at spawn when the mob's config has a
/// <see cref="Scene.Animation.CrowdAnimationLibrary"/>. The render system reconciles the requested
/// <see cref="AnimationStateComponent"/> into a baked clip and advances <see cref="ClipTime"/>.
/// </summary>
public struct CrowdInstanceComponent
{
	public Scene.Animation.CrowdAnimationLibrary Library;
	public Scene.Animation.AnimationType CurrentClip;
	public float ClipTime;      // seconds elapsed inside the current clip
	public bool Initialized;    // false until the first clip is applied
	// Per-config multiply tint fed to the CrowdVat _InstColor prop. Set from MobConfig.Tint at spawn.
	// Must default to white (1,1,1,1) — a zero vector would render the mob black.
	public Vector4 Tint;
	// Playback speed of the Skid clip (MobConfig.SkidAnimationSpeed); 0 is treated as 1.
	public float SkidSpeed;
}

public struct MoveComponent
{
	public Transform Transform;
	public Vector3 Direction;
	public float Speed;
	public IEnumerable<Modifier> SpeedModifiers;
}

public struct MovePath
{
	public List<Vector3> Waypoints;
	public int CurrentIndex;
}

public struct PathRecalculation
{
	public float LastTime;
	public float Interval;
	// Seconds the mob has had no complete path to a reachable target (MobPathfindingSystem relocates it).
	public float StrandedTime;
	// No-progress watchdog: where the mob was when it last moved noticeably, and how long it has stayed near there
	// while far from the target (pinned against a closed gate with a formally complete path, wedged in geometry).
	public Vector3 ProgressAnchor;
	public float NoProgressTime;
}

/// <summary>
/// Tag-signal: requests an out-of-turn path recalculation (bypassing Interval).
/// Set externally (obstacle changes, dynamic blockers, etc.),
/// cleared in MobPathfindingSystem after processing.
/// </summary>
public struct PathRecalculationRequest { }

public struct HealthComponent
{
	public float CurrentHealth;
	public float MaxHealth;
	public TargetType TargetType;
	// +1 per direct hit that dealt damage (DamageSystem); DoT ticks (RequestDamageComponent.IsPeriodic) don't count.
	// PlayerAnimationSystem plays the hit flinch on change.
	public int HitCounter;
}

public struct RequestDamageComponent
{
	public float Damage;
	// Packed: requests may outlive the frame (e.g. raised after DamageSystem), and the target may be
	// deleted/recycled meanwhile. Use world.PackEntity(target) when raising.
	public EcsPackedEntity Target;
	public IEnumerable<Modifier> DamageModifiers;
	// DoT tick (ModifiersSystem): bypasses the player's post-hit invulnerability and doesn't start it.
	public bool IsPeriodic;
	// Real gunfire (GunConfig.IgnoresInvulnerability): every bullet counts, and it starts no invulnerability either.
	public bool IgnoresInvulnerability;
	// Optional world point the hit came from (mob, shooter, explosion center). Only read for the player:
	// DamageFeedbackSystem shows a directional hit marker toward it. HasSource=false → no marker.
	public bool HasSource;
	public Vector3 SourcePosition;
	// Enemy fire hurting a mob (shrapnel of the elite grenadier): no player perks (DamageDealt) apply.
	public bool FriendlyFire;
	// Who or what hurts the player: a mob id, "bullet", "explosion", "poison", … Only for PlayerDamageStatsComponent.
	public string Cause;
}

/// <summary>Singleton (DamageSystem): what took the player's health this run, for the level_end analytics event.</summary>
public struct PlayerDamageStatsComponent
{
	public Dictionary<string, float> ByCause;
	public string LastCause; // the hit that killed
}

/// <summary>
/// Event (one entity per hit, raised by DamageSystem): the player actually took damage this frame
/// (after invulnerability and shield). Consumed and deleted by DamageFeedbackSystem (vignette, shake, hit marker).
/// </summary>
public struct PlayerDamagedEventComponent
{
	public float Damage;
	public float CurrentHealth;
	public float MaxHealth;
	public bool IsPeriodic;
	public bool HasSource;
	public Vector3 SourcePosition;
}

public struct ColliderComponent
{
	public Collider Value;
	public CollisionType CollisionType;
}

/// <summary>
/// Singleton component for managing spawn requests
/// </summary>
public struct SpawnRequestComponent
{
	// Presets
	public float MinCoolDown;
	public float MaxCoolDown;
	// Runtime values
	public float LastSpawnTime;
	public float CurrentCoolDown;
	public bool IsBlocked;
}

/// <summary>One-frame request: open a perk choice (a picked-up campaign perk card). Consumed by PerkSystem.</summary>
public struct RequestPerkOfferComponent
{
}

public struct SpawnPointComponent
{
	public float Timer;
	public SpawnPoint Value;
	// Reachability cache (SpawnPointSystem): a point with no complete navmesh path to the player (e.g. behind a gate
	// that closed) doesn't spawn. ReachCheckTime = Time.time of the last check, 0 = never checked.
	public float ReachCheckTime;
	public bool Reachable;
}

public struct SpawnTimer
{
	public float LastSpawnTime;
}

public struct MobSpawnRequestComponent
{
	public MobConfig Config;
	public Transform SpawnPoint;
}
#region Player

public struct PlayerComponent
{
	public Player Value;
	public PlayerState State;
}

public struct PlayerInputComponent
{
	public Vector3 Move;
	public Vector3 PreviousMove;
	public bool IsFiring;
	// The fire comes from auto-fire, not from the player's finger (InputSystem).
	public bool IsAutoFire;
	public bool IsMeleeing;
	public float MeleeCooldown;
	// Interact action (hold) completed this frame; read by CollisionSystem next frame (weapon pickup).
	public bool InteractPressed;
}

/// <summary>Singleton: the player behind a low cover (PlayerCrouchSystem, Docs/CrouchFeature.md).</summary>
public struct CrouchComponent
{
	public BulletBlocker Cover; // the one he stands at with a shooter behind it, null = none
	public bool Down;           // ducks or is down
	public float Low;           // 0 = on his feet, 1 = down
}

public struct WeaponComponent
{
	public Weapon Weapon;
	public GunConfig GunConfig;
	public float CoolDown;
	public bool IsFiring;
	public int CurrentMagazineCount;
	public float ReloadTime;
	// Seconds the trigger has been held (GunConfig.SpinUpTime gate); reset on release.
	public float SpinUp;
	// +1 per player shot (WeaponFireSystem); PlayerAnimationSystem fires the "Fire" trigger on change.
	public int ShotCounter;
}

// Player's ammo reserve per caliber. Weapons with the same caliber share one pool.
// The magazine (CurrentMagazineCount) lives in WeaponComponent; the reserve lives here.
public struct AmmoInventoryComponent
{
	/// <summary>A reserve this big counts as infinite: the HUD shows ∞ (the intro level).</summary>
	public const int Infinite = 9999;

	public Dictionary<Caliber, int> Ammo;

	public int Get(Caliber caliber)
		=> caliber != Caliber.None && Ammo.TryGetValue(caliber, out var value) ? value : 0;

	public void Add(Caliber caliber, int amount)
	{
		if (caliber == Caliber.None || amount == 0)
			return;
		Ammo.TryGetValue(caliber, out var value);
		Ammo[caliber] = Mathf.Max(0, value + amount);
	}

	// Spends up to amount rounds of the caliber. Returns how many were actually spent.
	public int Spend(Caliber caliber, int amount)
	{
		if (caliber == Caliber.None || amount <= 0)
			return 0;
		Ammo.TryGetValue(caliber, out var value);
		int spent = Mathf.Min(value, amount);
		Ammo[caliber] = value - spent;
		return spent;
	}
}

public struct ReloadingComponent
{
	public float ReloadTime;
	public float ShutteringTime;
}

public struct RequestFireComponent
{
	// Auto-fire: doesn't interrupt loading shell by shell (WeaponFireSystem.HoldAutoFire).
	public bool Auto;
}

/// <summary>
/// Who fired the bullet — determines what it can hit. Player bullets hit mobs/breakable
/// environment (as before), Enemy bullets (ranged mobs, RangedAttackerSystem) hit the player.
/// default = Player: the existing player firing path stays correct without explicit assignment.
/// </summary>
public enum BulletTeam : byte
{
	Player,
	Enemy
}

public struct BulletComponent
{
	public Bullet Bullet;
	public float Damage;
	public float LifeTime;
	public float Radius;
	public BulletCheckType CheckType;
	public BulletTeam Team;
	public Modifier[] Modifiers;
	// How many mobs this bullet may hit (GunConfig.PierceCount, else the prefab's MaxPierceCount).
	public int MaxPierce;
	public FixedList32Bytes<int> PiercedTargets;
	// Gun that fired the bullet (pierce blood trail settings, explicit pierce count).
	public GunConfig Gun;
	// Pitched-down shot at a low target: swept hit test + dies on the floor (BulletOverlapSystem).
	public bool HitsFloor;
	public float FloorY;
}

public struct BulletOverlapComponent
{
	/// <summary>
	/// Mob entity-ids caught by this frame's overlap.
	/// Filled in BulletOverlapSystem, read in CollisionSystem.
	/// No managed allocations: FixedList is an inline value-type.
	/// </summary>
	public Unity.Collections.FixedList128Bytes<int> MobHits;

	/// <summary>
	/// Breakable entity-ids hit this frame (destructible environment). Filled in BulletOverlapSystem,
	/// consumed in CollisionSystem (BulletVsBreakable). Inline value-type, no managed allocations.
	/// </summary>
	public Unity.Collections.FixedList128Bytes<int> BreakableHits;
	/// <summary>Where the bullet entered the first breakable of <see cref="BreakableHits"/> (hit VFX point).</summary>
	public Vector3 BreakableHitPoint;

	/// <summary>
	/// True if an Enemy bullet reached the player this frame (the only target — checked
	/// by distance, not via a collider map). Filled in BulletOverlapSystem, read in
	/// CollisionSystem (BulletVsPlayer).
	/// </summary>
	public bool PlayerHit;
}
#endregion


/// <summary>The last fighter of a liquidators' squad has just died here (LiquidatorSystem.Die → PerkCardSystem).</summary>
public struct SquadFallenComponent
{
	public Vector3 Position;
}

public struct RequestLootSpawn
{
	public int SourceEntity;
	public PossibleLoot[] PossibleLoots;
	public Vector3 Position;
	public RequestSpawnSource Source;
}

[Serializable]
public struct LootComponent
{
	public Loot Loot;
	public LootType LootType;
	public string Id;
	public float Radius;
	public int Count;
	// LootType.Ammo only: ammo caliber. None = "ammo for the current weapon".
	public Caliber AmmoCaliber;
	// LootType.Weapon only: the "hold Interact to pick up" hint was already logged for this loot.
	public bool PickupHintShown;
}

// For loot placed at map at the start of the level
public struct MapLootPoolComponent
{
	public List<MapLoot> Value;
}

public struct LootPoolComponent
{
	public Stack<Loot> Value;
	public Transform Parent;
}

public struct EffectComponent
{
	public SceneEffect Effect;
	public float LifeTime;
	// if effect is associated with modifier: owner entity (packed — the owner may die/recycle while
	// the effect lives) and the modifier itself (link for non-damage modifiers, DamageType == Unknown).
	public bool HasModifierLink;
	public EcsPackedEntity ModifierOwner;
	public Modifier LinkedModifier;
	public DamageType DamageType;
	public bool IsChild;
}

public struct RequestEffectComponent
{
	public string EffectId;
	public Vector3 Position;
	public float Rotation;
	// if effect is associated with modifier
	public Transform Parent;
	public DamageType DamageType;
	public bool HasModifierLink;
	public EcsPackedEntity ModifierOwner;
	public Modifier LinkedModifier;
	// Optional fuse (sec): while > 0 the effect is deferred (counted down in EffectsSystem)
	// before it spawns. 0 (default) = spawn immediately. Used for staggered destruction bursts.
	public float Delay;
}

public struct EndGameComponent
{
	public bool isWin;
}

#region Intro
/// <summary>Phases of the story intro (IntroSystem, Docs/WinterLevelFeature.md).</summary>
public enum IntroPhase : byte
{
	FlyIn,
	Approach,
	Talk,
	Lookout,
	Fight,
	Ending
}

/// <summary>Singleton, only on a level with an IntroLevel.</summary>
public struct IntroComponent
{
	public IntroPhase Phase;
	public float Timer;  // seconds in the phase
	public bool Unarmed; // see world.IsUnarmed()
	public bool JumpToFight; // benchmark: skip to the fight, JumpTimer seconds into it
	public float JumpTimer;
}
#endregion

/// <summary>Singleton while a scene is played inside the level (WheelStorySystem, LevelSceneSystem), world.IsStoryScene().</summary>
public struct StorySceneComponent
{
}

/// <summary>Singleton on levels with LevelScenes: the stages whose scene is over (SceneOverCondition).</summary>
public struct LevelScenesComponent
{
	public HashSet<DifficultyLevel> Done;
}

/// <summary>Singleton while the player has no gun yet (LevelConfig.StartUnarmed): UnarmedSystem, world.IsUnarmed().</summary>
public struct UnarmedComponent
{
}

/// <summary>Singleton on levels with a CarryLoad (the wheel of "Пит-стоп"): CarrySystem, world.IsCarrying().</summary>
public struct CarryComponent
{
	public bool Carrying;
	public bool Waiting;     // lies on the ground and must be brought: shown on the minimap
	public Vector3 Position; // of the waiting load
}

/// <summary>The player pressed fire / melee / grenade with the load in the hands (InputSystem): CarrySystem drops it.</summary>
public struct RequestDropLoadComponent
{
}

#region Dialogue
/// <summary>Singleton while a dialogue runs (DialogueSystem, world.StartDialogue).</summary>
public struct DialogueComponent
{
	public DialogueConfig Config;
	public int Line;
}

/// <summary>Singleton while a line is shown over the game without stopping it (DialogueSystem, world.StartBark).</summary>
public struct BarkComponent
{
	public DialogueConfig Config;
	public int Line;
	public float Timer; // left for this line; 0 = not shown yet
}
#endregion

#region Feast
public enum FeastState : byte
{
	Eating,
	Rising,  // on its feet, looks at the player
	Leaving, // attacks; still drawn with its skinned body until the cross-fade is over
}

/// <summary>The zombie of a FeastPoint over its body (FeastSystem); deleted when it is an ordinary mob again.</summary>
public struct FeastComponent
{
	public FeastState State;
	public float Timer;
	public CrowdInstanceComponent Crowd; // the instanced body it goes back to
}
#endregion

#region Waiting crowd
/// <summary>A mob of a WaitingCrowd that hasn't noticed the player yet (WaitingCrowdSystem); deleted when it attacks.</summary>
public struct WaitingMobComponent
{
	public bool Beats;       // at the door: hits it again and again
	public float Timer;      // until the next blow / the end of this one
	public float WakeDelay;  // not all of them turn in the same frame
	public bool Struck;      // the blow of this swing has landed
}
#endregion

#region Corpse eating
public enum CorpseEaterState : byte
{
	None,
	Eating,
	Waiting // can't get to the body through the crowd
}

/// <summary>A vehicle knocked away by a charging boss, still flying (ECS.VehicleWreckSystem).</summary>
public struct WreckedVehicleComponent
{
	public WreckableVehicle Value;   // hidden, switched off a moment later (its cargo breaks first)
	public Transform Root;           // parent of the pieces
	public VehicleDebrisPiece[] Pieces;
	public float FloorY;
	public float Time;
}

/// <summary>One flying piece of a smashed vehicle.</summary>
public struct VehicleDebrisPiece
{
	public Transform Transform;
	public Vector3 Velocity, Axis;
	public float Spin;   // deg/s
	public float Radius; // rests this high above the floor
	public float Life;   // s, then it shrinks away
}

/// <summary>Arm swing of a contact mob (ECS.MobSwingSystem). Visual only.</summary>
public struct MobSwingComponent
{
	public bool Active;          // a swing is playing (Attack / RunAttack requested by the system)
	public bool Standing;        // hardly moving: the standing clip
	public float Pause;          // until the next swing on the run
	public float Speed;          // smoothed actual speed, m/s
	public Vector3 LastPosition;
}

/// <summary>A zombie at a fallen player / allied soldier (CorpseEatingSystem).</summary>
public struct CorpseEaterComponent
{
	public CorpseEaterState State;
	public float Timer;    // until the next "is it stuck" check
	public Vector3 Anchor; // where it stood at the last check
}
#endregion

#region FailSequence
/// <summary>
/// Phases of the cinematic fail sequence on player death. Each lasts FailSequenceSystem.PhaseDuration (0.5s):
///  BlockControls — only player controls are locked (the world keeps running);
///  RedScreen — a red veil gradually fades in over the screen;
///  Menu — the game is paused and the defeat window is shown.
/// Done — the sequence is complete.
/// </summary>
public enum FailSequencePhase : byte
{
	Inactive,
	BlockControls,
	RedScreen,
	Menu,
	Done
}

/// <summary>Singleton: state of the cinematic fail sequence (see FailSequenceSystem).</summary>
public struct FailSequenceComponent
{
	public FailSequencePhase Phase;
	public float Timer;
	// Done with the fail window over a still-running world (friendly NPCs alive); full stop comes later.
	public bool WorldLive;
}

/// <summary>Singleton wrapper over the runtime red-veil overlay (created lazily).</summary>
public struct FailScreenOverlayComponent
{
	public FailScreenOverlay Value;
}

/// <summary>
/// Singleton: locks the player's user input separately from the global pause. While Locked=true,
/// InputSystem/GrenadeThrowSystem ignore input, while the rest of the world may keep running
/// (used in the BlockControls/RedScreen phases of the fail sequence).
/// </summary>
public struct InputLockComponent
{
	public bool Locked;
}
#endregion

public struct FollowTarget
{
	public Transform Target;
	public float Threshold;
	public bool IsAcceleratable;
	public float AccelerationMultiplier;
	public float MaxAccelerationMultiplier;

	public bool MatchTargetSpeedIfFar;
	public float MatchSpeedDistance;
}

public struct FollowerComponent
{
	public Transform Value;
}

public struct FollowerOffset
{
	public Vector3 Value;
}

/// <summary>
/// Singleton: the player camera's base framing (the scene camera's offset from the player and rotation at level
/// start) and the follower entity whose <see cref="FollowerOffset"/> gets the framing from the settings.
/// ECS.CameraViewSystem / CameraView, Docs/CameraSettingsFeature.md.
/// </summary>
public struct CameraViewComponent
{
	public Transform Camera;
	public Transform Target;
	public EcsPackedEntity Follower;
	public Vector3 BaseOffset;
	public Quaternion BaseRotation;
	/// <summary>Follow lag of the level's framing (FollowTarget.MatchSpeedDistance / Threshold at distance 100 %):
	/// scaled with the camera distance, so the player keeps the same share of the screen at any zoom.</summary>
	public float BaseLag;
	public float BaseThreshold;
	/// <summary>GameSettings.Version last applied (−1 = never).</summary>
	public int AppliedVersion;
}

public struct LookerAtCamera
{
	public Transform Transform;
	public bool FlatBillboard;
}

public struct LookAtCursor
{
	public Transform Transform;
	public bool Mode3D;
}

public struct CameraComponent
{
	public Camera Value;
}

/// <summary>
/// Singleton: additive camera shake. DamageFeedbackSystem (or anyone) calls <c>world.ShakeCamera(...)</c>.
/// CameraShakeSystem removes the last offset before FollowSystem (so following sees the clean position)
/// and applies a fresh one at the end of the frame (so rendering sees the shaken one).
/// </summary>
public struct CameraShakeComponent
{
	public Transform Camera;
	public Vector3 AppliedOffset;
	public float Timer;
	public float Duration;
	public float Amplitude;
}

public struct DisposableComponent
{
	public bool IsDisposed;
}

public struct LifeTimeComponent
{
	public float Value;
}

#region Decals
public struct DecalPoolComponent
{
	public List<Decal> Value;
	public Dictionary<string, Stack<Decal>> Pools;
	public Transform Parent;
}

public struct DecalComponent
{
	public Decal Value;
	public float Lifetime;
	public bool IsDisposed;
}

public struct RequestDecalComponent
{
	public string Id;
	public Vector3 Direction;
	public Vector3 Position;
	// Orient the decal strictly along Direction (e.g. along the bullet trajectory), without random rotation.
	public bool AlignToDirection;
	// Size multiplier on top of the config size + jitter. 0 is treated as 1.
	public float Scale;
}

/// <summary>
/// A blood stain being sucked into a pool (BloodPoolSystem drives it; DecalSystem skips its regular fade-out).
/// After Delay it slides from Offset (relative to the pool's centre) towards the centre over Duration seconds,
/// swirling by Swirl degrees, shrinking and fading; then its lifetime is cut to 0 and it counts as absorbed.
/// </summary>
public struct BloodAbsorbComponent
{
	public int Pool;
	public Vector3 Offset;
	public float Delay;
	public float Duration;
	public float Time;
	public float Swirl;
}

/// <summary>
/// A live blood decal (BloodPoolSettings.DecalIds). Registered = it sits in the BloodGrid under Cell
/// (BloodPoolSystem registers, DecalSystem unregisters on dispose, absorption into a pool unregisters too).
/// </summary>
public struct BloodDecalComponent
{
	public bool Registered;
	public long Cell;
}

/// <summary>Singleton: blood decal grid + live blood pools (BloodPoolSystem). See Docs/BloodPoolFeature.md.</summary>
public struct BloodPoolStateComponent
{
	public BloodGrid Grid;
	public List<BloodPool> Pools;
	public Transform Parent;
}
#endregion

#region Navigation
public struct NavMeshManagerComponent
{
	public NavMeshManager Value;
}

public struct CurrentSectorComponent
{
	public FloorSector Value;
}
#endregion

#region UI
public struct PlayerStatsComponent
{
	public PlayerStats Value;
}
public struct WeaponUIViewComponent
{
	public WeaponUIView Value;
}

public struct RequestOpenWindowComponent
{
	public WindowType WindowType;
}

public struct FailWindowComponent
{
	public FailWindow Value;
}

public struct WinWindowComponent
{
	public WinWindow Value;
}

public struct DifficultyTimerUIComponent
{
	public DifficultyTimerView Value;
}

public struct RequestShowDifficultyComponent
{
	public DifficultyLevel DifficultyLevel;
	public float Seconds;
}

public struct RequestHideDifficultyComponent
{
}

public struct UpdateAmmoViewRequestComponent
{
}

public struct UpdateWeaponViewRequestComponent
{
}

public struct UpdateHealthViewRequestComponent
{

}

public struct RequestUpdateFragCountComponent
{

}

public struct FragCountComponent
{
	public int Value;
}

/// <summary>Singleton: game time of the current run (CheckEndSystem; stops with the pause / fail sequence).
/// Saved with kills and weapon on a campaign win (LevelProgress.RecordWin).</summary>
public struct RunStatsComponent
{
	public float Time;
	public bool Recorded;
	// Survival: the run was saved (LevelProgress.RecordSurvival) and whether it beat the previous best.
	public bool SurvivalRecorded;
	public bool NewSurvivalRecord;
}

// Holds the on-screen pickup/notification log view (VerticalLayoutGroup of text slots).
public struct UILogViewComponent
{
	public UILogView Value;
}

// Generic "show this line in the UI log" request. Any system can raise it; UILogSystem dispatches it.
public struct RequestUILogComponent
{
	public string Message;
	// Text colour; alpha 0 (default) = the log slot's own colour.
	public Color Color;
	public float Lifetime; // seconds on the screen; 0 = UILogView's default
}
#endregion

public struct DifficultyComponent
{
	public float DifficultyTimer;
	public ISmartCondition[] Conditions;
	public DifficultyStage Stage;
	public bool Won; // the finish stage is reached: nothing hurts the player any more (DamageSystem, CheckEndSystem)
}

public struct InterSpawnCooldownComponent
{
	public float Value;
}

public struct PauseStateComponent
{
	public bool IsPaused;
	public SignalSource PreviousSource;
}

public struct RequestPauseComponent
{
	public SignalSource Source;
}

public struct RequestUnpauseComponent
{
	public SignalSource Source;
}

public struct InputActionsComponent
{
	public InputActionAsset Value;
	public InputActionMap ActionMap;
	public InputAction MoveAction;
	public InputAction FireAction;
	public InputAction MeleeAction;
	public InputAction ReloadAction;
	public InputAction ThrowAction;
	public InputAction InteractAction;
	// Esc / gamepad Start (PauseMenuSystem). Optional: null if the asset has no "Pause" action.
	public InputAction PauseAction;
}

// Singleton: the runtime pause menu view (PauseMenuSystem).
public struct PauseMenuComponent
{
	public PauseMenu Value;
}

public struct RequestReloadComponent
{

}

public struct RequestSpawnBulletComponent
{
	public Vector3 Position;
	public Vector3 Direction;
	public GunConfig GunConfig;
	// Who is firing: Player (WeaponFireSystem) or Enemy (RangedAttackerSystem). default = Player.
	public BulletTeam Team;
	// Shot pitched down at a low target (WeaponFireSystem): the bullet dies on the floor at FloorY with a spark.
	public bool HitsFloor;
	public float FloorY;
	// Shot of the player's own gun (WeaponFireSystem): the Spread perk narrows its scatter (not shrapnel / bullet fan).
	public bool PlayerGun;
	// > 0 replaces GunConfig.BulletDamage (the liquidator sniper: a share of the player's health).
	public float DamageOverride;
}

public struct SmartConditionComponent
{
	public ISmartCondition Value;
}

public struct AimVisualizerComponent
{
	public AimVisualizer Value;
}

public struct VirtualAimCursorComponent
{
	public Vector2 ScreenPosition;
	public Vector2 PrevPosition;
}

/// <summary>
/// Singleton: auto-aim state (AutoAimSystem, Docs/AutoAimFeature.md). While <see cref="Engaged"/> the system owns
/// VirtualAimCursorComponent.ScreenPosition (AimVisualizerSystem then skips mouse/stick input), so the player turn,
/// the crosshair and grenade aiming all follow the target with no changes of their own.
/// </summary>
public struct AutoAimComponent
{
	// Auto-aim wrote the virtual cursor this frame.
	public bool Engaged;
	// A target is locked.
	public bool HasTarget;
	// A mob, or a breakable (BreakableComponent). Packed: the entity dies and its id is recycled.
	public Leopotam.EcsLite.EcsPackedEntity Target;
	// The locked enemy can be hit right now: on the barrel line and within the gun's reach (auto-fire, InputSystem).
	public bool CanFire;
	// Current flat aim direction (turned toward the target at AutoAimSettings.TurnSpeed).
	public Vector3 Direction;
	public float RetargetTimer;
	// > 0: manual aim (mouse / aim stick) has priority for this many more seconds.
	public float ManualOverride;
}

public struct AimInputComponent
{
	public Vector2 Value;      // mouse position OR stick vector
	public InputActionReference AimAction; // input Action from new input system
	public bool IsGamepad;
}

public struct AdditionalLootSpawnHolderComponent
{
	// point -> packed loot entity. Packed (not raw int) because the loot entity is
	// deleted on pickup/despawn and its id recycled — a raw int would make pool.Has
	// throw "Cant touch destroyed entity".
	public Dictionary<Transform, Leopotam.EcsLite.EcsPackedEntity> ActivePoints;
	public IEnumerable<AdditionalLootConfig> LootConfigs;
	public List<Transform> LootPointsPool;
	public float CooldownMax;
}

public struct AdditionalLootObserverComponent
{
	public ISmartCondition Condition;
	public PossibleLoot[] PossibleLoot;
	public SpawnProcess Process;
	public Transform ProcessingPoint;
	public float Cooldown;
}

public struct LootSpawnedEventComponent
{
	public RequestSpawnSource Source;
	public int SourceEntity;  // entity that requested loot spawn
	public int LootEntity;    // lootComponent entity
}

// --- Level events (scene-scripted stage-start actions) ---

// Singleton: scene-placed LevelEventTriggers (found by EntryPoint via FindObjectsByType).
// LevelEventSystem.Init builds observer entities from them. See Docs/LevelEventsFeature.md.
public struct LevelEventHolderComponent
{
	public List<LevelEventTrigger> Triggers;
}

/// <summary>
/// Singleton: scene-placed mission objects of the level (gates, keys, zones, stage loot — found by EntryPoint) and
/// the mission state. Driven by MissionSystem; read by GateOpenedCondition / PlayerInZoneCondition.
/// See Docs/KeyLevelFeature.md.
/// </summary>
public struct MissionComponent
{
	public List<LevelGate> Gates;
	public List<LevelKeyPickup> Keys;
	public List<LevelZone> Zones;
	public List<StageLoot> StageLoots;
	// Scene hint arrows (tutorial): shown only during their stages (MissionSystem.OnStageStart).
	public List<TutorialArrow> Arrows;
	public TunnelLights Lights; // the tutorial tunnel's lamps (blackout on the last stage); null on other levels
	public FeastPoint Feast; // a zombie eating a body on the way (the same tunnel); null on other levels
	public WaitingCrowd Crowd; // zombies at the door of the diner; null on other levels
	public TapeRecorder Tape; // a voice on a tape on the highway; null on other levels
	public bool DialoguePending; // the stage's dialogue is about to start (the loading curtain, its delay)
	public TunnelCollapse Collapse; // the same tunnel's way in, caved in behind the player; null on other levels
	public HashSet<string> CollectedKeys;
	public HashSet<string> OpenedGates;
}

/// <summary>A pack of mobs about to burst out of the ground (GroundBurstSystem); deleted when they are out.</summary>
public struct MobBurstComponent
{
	public MobBurstAction Action;
	public GroundBurstPoint Point; // null until the delay is over
	public float Delay, Timer, RumbleTimer;
}

// Runtime state of one entry (LevelEventEntry): armed at the start of the required difficulty stage,
// then spawns breakables once the optional smart-conditions are met.
public struct LevelEventObserverComponent
{
	public LevelEventEntry Entry;
	public Transform Origin;              // trigger transform (fallback spawn point)
	public DifficultyLevel Level;         // stage whose start arms the entry
	public ISmartCondition[] Conditions;  // condition copies (armed); null = not armed / no gate
	public bool Armed;
	public bool Fired;
	// Stable id across reloads (trigger path + entry index): checkpoints re-fire the entries that had fired.
	public string Key;
}

// Inertial movement state (Inertia.Step): added lazily to the player / mobs the first time they step on slippery
// ground (TractionModifier). See Docs/HockeyLevelFeature.md.
public struct InertiaComponent
{
	public Vector3 Velocity;      // real planar velocity, m/s
	public Vector3 PrevPosition;  // position before last frame's step (to detect a blocked step)
	public Vector3 LastStep;      // displacement applied last frame
	public float LastDt;
	public bool Sliding;          // last frame was on slippery ground
	// Mob skid state (MobSkidSystem): real velocity disagrees with the intended direction.
	public bool Skidding;
	public float SkidTimer;       // time the enter (or, while skidding, the exit) condition has held
}

// Wave quota of the current stage (DifficultyStage.MobQuota): mobs left to spawn per mob id. Rebuilt by
// WaveQuota.Sync when the stage changes; SpawnPointSystem spends it, MobsClearedCondition / MissionSystem read it.
public struct WaveQuotaComponent
{
	public DifficultyStage Stage;
	public Dictionary<string, int> Remaining;
	public int RemainingTotal;
	// Part of RemainingTotal that counts toward clearing the wave (without MobConfig.CountsTowardClear == false ids).
	public int RemainingRequired;
	public int TotalRequired; // RemainingRequired at the start of the wave
	public HashSet<string> Extras;  // quota ids that don't count toward clearing (ticks)
}

/// <summary>Tag: a mob that is not needed to clear a wave (MobConfig.CountsTowardClear == false, e.g. ticks).</summary>
public struct ExtraMobComponent { }

public struct ModifierOwnerComponent
{
	public int Entity;
	public Transform Transform;
	public List<Modifier> Modifiers;
	public bool ReadyToRemove;
}

public struct TryApplyModifierComponent
{
	public EcsPackedEntity Target;
	public Modifier Modifier;
}

#region Daily bonus
// Singleton: the daily login bonus of this run (DailyBonusSystem.Init). Absent = no bonus today / excluded level.
// SKELETON — see Docs/DailyBonusFeature.md.
public struct DailyBonusComponent
{
	public DailyBonusConfig Config;
	// Player-state snapshot for the effect conditions, refreshed every frame by DailyBonusSystem.Run.
	public DailyBonusContext Context;
	public float LastKillTime;
	public float LastDamageTime;
}
#endregion

#region Campaign bonus
// Singleton: the campaign bonus of the day works in this run (CampaignBonusSystem.Init). Absent = no bonus.
public struct CampaignBonusComponent
{
	public float DamageTaken;
}
#endregion

#region Bonus
// Request to apply a bonus to the player (raised when Bonus loot is picked up).
public struct RequestApplyBonusComponent
{
	public string ConfigId;
}

// One active player bonus: its modifier + original duration (for bar/timer normalization).
public struct ActiveBonus
{
	public BonusType Type;
	public Modifier Modifier;
	public float TotalDuration;
	// Player-following VFX (parented to the player). BonusSystem owns its lifecycle:
	// reused on a same-type refresh (no duplicates) and returned to the pool on expiry.
	public SceneEffect Effect;
	// Level-override extras (BonusLevelOverride.ExtraModifiers, e.g. SkatesModifier) granted with the bonus,
	// same Lifetime; removed together with it. Null when the level has no override.
	public Modifier[] Extras;
}

// Singleton: list of the player's active bonuses. BonusSystem prunes expired ones and drives the UI.
public struct ActiveBonusesComponent
{
	public List<ActiveBonus> Value;
}
#endregion

public struct RequestMeleeComponent
{
	public int SourceEntity;
	public Vector3 Position;
	public float Delay;
	public MeleeConfig Config;
	public float Rotation;
	// Hit effect elsewhere than Position (a mob's fist, MeleeMobConfig.EffectOffset). Set explicitly on every Add.
	public bool HasEffectPosition;
	public Vector3 EffectPosition;
	// Strike from this transform's facing at the hit moment (Position/Rotation recomputed when Delay runs out):
	// the player turns during the windup, the hit lands where the swing actually goes. Null = Position as given.
	public Transform FollowSource;
}

#region Grenade
/// <summary>
/// Singleton: current grenade count of the player + throw charging state.
/// Charge accumulates while Throw is held; range is computed on release.
/// </summary>
public struct GrenadeStateComponent
{
	public int Count;
	public bool IsCharging;
	public float ChargeTime;
	// Config of the current grenade type (set on loot pickup; see GrenadeConfig).
	public GrenadeConfig CurrentConfig;
	// +1 per thrown grenade (GrenadeThrowSystem); PlayerAnimationSystem fires the "Throw" trigger on change.
	public int ThrowCounter;
}

/// <summary>
/// Singleton reference to the grenade counter UI view.
/// </summary>
public struct GrenadeCounterUIComponent
{
	public GrenadeCounter Value;
}

/// <summary>
/// Singleton reference to the throw landing-point visualizer.
/// </summary>
public struct GrenadeAimVisualizerComponent
{
	public GrenadeAimVisualizer Value;
}

/// <summary>
/// Singleton: pool of thrown grenade projectiles.
/// </summary>
public struct GrenadePoolComponent
{
	public Stack<Grenade> Value;
	public Transform Parent;
}

/// <summary>
/// Flying grenade. Moves along a parabolic arc from Start to Target;
/// on landing (Elapsed >= FlightTime) raises a RequestExplosionComponent
/// and returns to the pool. Carries its own explosion params — independent of the config.
/// </summary>
public struct GrenadeProjectileComponent
{
	public Grenade Value;
	public Vector3 Start;
	public Vector3 Target;
	public float Elapsed;
	public float FlightTime;
	public float ArcHeight;
	// explosion params passed on landing
	public float Radius;
	public float MaxDamage;
	public float MinDamage;
	public float FuseDelay;
	public string EffectId;
	// Share of damage to mobs / to the player (0..1). The explosion hits everyone in radius; scale scales the damage.
	public float MobDamageScale;
	public float PlayerDamageScale;
	// escorting trail effect (child of the grenade); returned to the effect pool on explosion.
	public SceneEffect TrailEffect;
	// Shrapnel scattered on explosion (GrenadeConfig + the player's Shrapnel perk), see RequestExplosionComponent.
	public GunConfig ShrapnelGun;
	public int ShrapnelCount;
	public BulletTeam ShrapnelTeam; // the thrower's team
	public string Cause;            // the thrower, see RequestExplosionComponent.Cause
}

/// <summary>
/// Tag-request: refresh the grenade counter display in UISystem.
/// </summary>
public struct UpdateGrenadeViewRequestComponent
{
}

/// <summary>
/// Request: trigger an on-demand explosion at a given point.
/// Delay — fuse (sec): while > 0 the explosion is deferred. Damage falls linearly
/// from MaxDamage (center) to MinDamage (radius edge).
/// </summary>
public struct RequestExplosionComponent
{
	public Vector3 Position;
	public float Radius;
	public float MaxDamage;
	public float MinDamage;
	public float Delay;
	public string EffectId;
	// Share of damage to mobs / to the player (0..1). The explosion hits everyone in radius; 0 = doesn't touch that target.
	public float MobDamageScale;
	public float PlayerDamageScale;
	// On detonation: ShrapnelCount bullets of ShrapnelGun fly out in random flat directions (team ShrapnelTeam).
	public GunConfig ShrapnelGun;
	public int ShrapnelCount;
	public BulletTeam ShrapnelTeam;
	public string Cause; // whose blast it is, see RequestDamageComponent.Cause; empty = "explosion"
}

/// <summary>
/// Grenadier mob state. Chase — approaches the player; Throw — stands and throws a grenade
/// (animation "throw"); Cooldown — stands reloading (animation "throw_cooldown");
/// Flee — retreats to a free spot when the player is closer than the minimum distance.
/// </summary>
public enum GrenadierState : byte
{
	Chase,
	Throw,
	Cooldown,
	Flee
}

/// <summary>
/// <summary>
/// Per-entity: a mold blob (MoldBlobConfig) on top of the regular MobComponent. MoldBlobSystem rolls Ball,
/// squashes Body and drops trail puddles. See Docs/MoldBlobFeature.md.
/// </summary>
public struct MoldBlobComponent
{
	public MoldBlobConfig Config;
	public Transform Body;     // squash-and-stretch (no rotation)
	public Transform Ball;     // rolls with the distance travelled
	public Vector3 LastPosition;
	public float Phase;        // bounce phase, radians
	public float TrailTimer;
	public float SoundTimer;   // next squelch while moving
	public float Age;          // seconds since spawn (grow-in)
	public Vector3 Eject;      // split piece flying out of the dead blob: flat velocity, m/s
	public float EjectTime;    // seconds of the fly-out left
}

public enum TickState
{
	Crawl,    // regular pathfinding toward the player
	Windup,   // telegraph: standing, ring on the floor at the landing point
	Leap,     // flying along the arc (no navmesh agent)
	Latched,  // riding the player (back / head slot)
	Stunned,  // on its back: missed leap, knocked off a wall, shaken off
	Perched,  // clinging to a wall (TickPerch), above the line of fire
	PerchWindup // telegraph on the wall before leaping down
}

public enum TickLanding
{
	Latch,   // attack leap: latches on the player in the ring, otherwise a miss (stun)
	Crawl,   // climb-down off a wall: just lands and crawls
	Knocked  // shot off a wall: lands on its back (stun)
}

/// <summary>
/// Per-entity: a tick jumper (TickMobConfig) on top of the regular MobComponent. TickSystem runs its state machine.
/// See Docs/TickMobFeature.md.
/// </summary>
public struct TickComponent
{
	public TickMobConfig Config;
	public TickState State;
	public float Timer;           // time left in the current state (windup / leap / stun / latch); perched: time on the wall
	public float Cooldown;        // until the next leap is allowed
	public float Age;             // perched: total time on the wall (Timer counts only while the player is near)
	public Vector3 From, To;      // leap arc
	public float FlightTime;      // duration of the current leap
	public TickLanding Landing;   // what the current leap ends in
	public float LastHealth;      // damage detection (knocked off the wall, shaken off by a blast)
	public int Slot;              // latched: 0, 1 = back, 2 = head
	public float DotTimer;        // latched: next poison tick
	public Vector3 WallNormal;    // perched: outward normal of the wall
	public SpeedModifier Slow;    // latched: the speed modifier kept on the player (refreshed every frame)
	public Animator Animator;     // move clip speed (MoveSpeed parameter)
	public GameObject Ring;       // telegraph ring (pooled by TickSystem), null when none
	public UnityEngine.AI.NavMeshAgent Agent;
	public AudioSource Loop;      // walk loop (TickSystem, created on the instance once)
	public AudioSource Voice;     // idle chatter / bite / stunned
	public float VoiceTimer;      // until the next chatter / bite
	public TickState SoundState;  // state the sounds were last set up for (detects transitions)
}

/// <summary>Event (MeleeSpawnSystem → TickSystem): the player's melee swing landed this frame (shakes a tick off).</summary>
public struct PlayerMeleeStrikeEventComponent { }

/// <summary>Request (DamageSystem → MoldBlobSystem): a mold blob died here — split / pop gas.</summary>
public struct MoldSplitRequestComponent
{
	public MoldBlobConfig Config;
	public Vector3 Position;
	public float Scale;
	public bool Extra; // the dead blob was an ExtraMobComponent: so are its pieces
}

/// <summary>Request (→ MoldBlobSystem): put a pooled slime puddle on the floor (boss tentacle strikes).</summary>
public struct RequestMoldTrailComponent
{
	public MoldTrail Prefab;
	public Vector3 Position;
	public float Radius;
	public float Lifetime;
}

/// <summary>
/// Per-entity: a grenade-throwing mob. Sits on top of the regular MobComponent.
/// Distances/cooldown/grenade type come from GrenadierMobConfig.
/// </summary>
public struct GrenadierComponent
{
	public GrenadierMobConfig Config;
	public GrenadierState State;
	// In Throw — windup countdown until the grenade leaves; in Cooldown — reload countdown.
	public float Timer;
	// In Cooldown — time left of the throw clip's follow-through before "throw_cooldown" starts.
	public float FollowThrough;
	// Right hand bone (skinned view) — the grenade leaves from here; null → mob position + ReleaseHeight.
	public Transform Hand;
	// Retreat point (on the NavMesh) picked in the Flee state.
	public Vector3 FleeTarget;
	public bool HasFleeTarget;
}
#endregion

#region MeleeAttacker
/// <summary>
/// Melee mob state. Chase — approaches the player (regular pathfinding);
/// Windup — stands and winds up (animation "attack", pre-strike phase); Cooldown — stands
/// in the recovery phase of the same animation until the cooldown expires, then Chase again.
/// </summary>
public enum MeleeAttackerState : byte
{
	Chase,
	Windup,
	Cooldown
}

/// <summary>
/// Per-entity: a mob striking with a telegraphed melee attack (like the player) instead of contact damage.
/// Sits on top of the regular MobComponent. Attack distance comes from MeleeMobConfig, while the
/// strike params (damage/radius/targets/windup/cooldown) come from the embedded MeleeConfig. All three
/// phases (windup → strike → recovery) play in a single "attack" animation. Contact damage is
/// disabled for such mobs in CollisionSystem.
/// </summary>
public struct MeleeAttackerComponent
{
	public MeleeMobConfig Config;
	public MeleeAttackerState State;
	// In Windup — windup countdown until the strike; in Cooldown — recovery countdown.
	public float Timer;
}
#endregion

#region RangedAttacker
public enum RangedAttackerState : byte
{
	Chase,
	Windup,
	Burst,    // between the shots of a burst (RangedMobConfig.BurstCount > 1)
	Cooldown
}

/// <summary>
/// Per-entity: a ranged mob. On top of the regular MobComponent — a telegraphed ranged attack (like the
/// player's: windup → shot → recovery, a single "attack" animation). Combat distance and shot
/// params come from RangedMobConfig (the embedded GunConfig — the same type as the player's weapon).
/// Added by MobSpawnSystem only when MobConfig is RangedMobConfig. Behavior — RangedAttackerSystem.
/// </summary>
public struct RangedAttackerComponent
{
	public RangedMobConfig Config;
	public RangedAttackerState State;
	// In Windup — windup countdown until the shot; in Burst — time to the next shot; in Cooldown — recovery countdown.
	public float Timer;
	// Shots still to fire in the current burst (Burst state).
	public int ShotsLeft;
}

/// <summary>
/// A dead mob's view that still plays its "die" animation. The gameplay entity is already deleted at the
/// moment of death (DamageSystem), so nothing targets/collides with the corpse; this separate entity only keeps
/// the GameObject alive for <see cref="MobConfig.DeathAnimationTime"/> seconds, then DyingMobSystem returns it
/// to the mob pool. Only skinned (non-VAT) mobs with DeathAnimationTime > 0.
/// </summary>
public struct DyingMobComponent
{
	public Mob Value;
	public float Timer;
	public bool Keep; // MobConfig.KeepBody: stays where it fell; holds the wave until Timer runs out (WaveQuota.AliveRequired)
}
#endregion

#region Formation
/// <summary>
/// Per-entity: a follower mob marching in formation behind the leader. Sits on top of the regular MobComponent.
/// The leader is a regular mob that pathfinds to the player; the follower computes the world
/// position of its "slot" from the leader's position/rotation each frame and steers toward it (FormationSystem,
/// no navmesh — direct movement via MoveComponent.Direction). The leader reference is an
/// EcsPackedEntity, not a Transform: when the leader dies the entity generation changes and Unpack
/// returns false, even if the leader's GameObject was already reused from the pool.
/// </summary>
public struct FormationFollowerComponent
{
	public Leopotam.EcsLite.EcsPackedEntity Leader;
	public Vector3 SlotOffset; // local offset from the leader (x — right, z — forward), computed at spawn
	public bool InFormation;   // hysteresis from §7c: easier to stay in formation than to enter it
}

/// <summary>
/// Group spawn point (squad of mobs in formation). On the point's cooldown GroupSpawnSystem spawns
/// the leader (slot 0) + followers (slots 1..N) at once per GroupSpawnConfig and links them into a
/// formation. Timer — countdown to spawn.
/// </summary>
public struct GroupSpawnPointComponent
{
	public float Timer;
	public GroupSpawnPoint Value;
}
#endregion

#region Breakable
/// <summary>
/// Per-entity: a breakable environment object. Sits on the entity together with HealthComponent (HP) and
/// ColliderComponent (CollisionType.Breakable, for hits). Only sources allowed in <see cref="BreakableConfig"/> deal damage;
/// at HP<=0 BreakableSystem plays effects, scatters loot and applies the outcome (Vanish/Debris), then deletes the entity.
/// ContactCooldown — throttling of mob contact damage (MobContact source).
/// </summary>
public struct BreakableComponent
{
	public Breakable Value;
	public BreakableConfig Config;
	public float ContactCooldown;
	// true — the object was created at runtime from the pool (RequestSpawnBreakable) and returns to the pool on Vanish;
	// false — placed in the scene (scene-placed), on Vanish simply deactivates.
	public bool Pooled;

	// Hit feedback (BreakableSystem): a health drop since last frame starts a short wobble of the intact visual
	// and a throttled hit VFX. LastHealth 0 = not seen yet (EcsLite zeroes new components).
	public float LastHealth;
	public float HitTimer;
	public float HitFxCooldown;
	// Set by the damage site when it knows the point/direction (bullets); otherwise the wobble is a plain pulse.
	public bool HasHitPoint;
	public Vector3 HitPoint;
	public Vector3 HitDirection;
}

// Singleton: pool of breakable objects by config id (like MobPool/EffectPool).
public struct BreakablePoolComponent
{
	public Dictionary<string, Stack<Breakable>> Pools;
	public Transform Parent;
}

/// <summary>
/// Request: spawn a breakable environment object at a given point. The config is given either directly
/// (Config) or by id (Id, resolved via MainHolder.BreakableConfigHolder). Rotation — Y rotation
/// (degrees). Handled by BreakableSpawnSystem.
/// </summary>
public struct RequestSpawnBreakableComponent
{
	public BreakableConfig Config;
	public string Id;
	public Vector3 Position;
	public float Rotation;
}
#endregion

#region Cheerleaders
public enum CheerleaderState : byte
{
	Dancing,     // on the stage, random dance; swaps the dance after being off screen
	Posing,      // victory: a static pose, each girl her own
	Escaping,    // player died: jumped down, running to the far corner (zombie target)
	Safe,        // reached the escape point (still a zombie target)
	Dead,
	Transformed  // forgotten during a breather: hidden, zombie cheerleaders spawned instead
}

/// <summary>One cheerleader NPC (ECS.CheerleaderSystem). Not a mob: no MobComponent/HealthComponent/collider.</summary>
public struct CheerleaderComponent
{
	public Cheerleader View;
	public CheerleaderStand Stand;
	public int Index;
	public CheerleaderState State;
	public float Health;
	public float HitCooldown;
	public bool WasInView;
}

/// <summary>
/// Marker: a living friendly NPC (cheerleaders now, any "good" NPC later). While at least one exists when the
/// player's death sequence reaches the menu, FailSequenceSystem opens the fail window WITHOUT pausing the world (the
/// NPCs keep fleeing, the horde keeps chasing); the usual full stop follows once none are left. Removed on death /
/// zombification.
/// </summary>
public struct FriendlyNpcComponent
{
}

/// <summary>
/// A non-player target for mobs: after the player's death MobPathfindingSystem sends every mob to the nearest one
/// (escaping cheerleaders). Removed when the target dies.
/// </summary>
public struct ZombieTargetComponent
{
	public Transform Value;
	// Also while the player is alive: mobs chase the nearest of the player and such targets (allied soldiers).
	public bool Always;
}

/// <summary>
/// Singleton: outcome of the hidden "don't forget the girls" quest (hockey level). Read-only for now — an
/// achievement can hook here later (Saved = victory with the cheerleaders never forgotten).
/// </summary>
public struct CheerleaderQuestComponent
{
	public bool Forgotten;
	public bool Saved;
}
#endregion

#region Allies
public enum AllyState : byte
{
	Waiting,   // idle on the spot until the squad joins the player
	Following, // in formation behind the player
	Dead       // the body stays, nothing else
}

/// <summary>One allied soldier (ECS.AllySystem). Not a mob; has HealthComponent + MoveComponent + ZombieTargetComponent while alive.</summary>
public struct AllyComponent
{
	public AllySoldier View;
	public AllySquad Squad;
	public AllyState State;
	public Quaternion HomeRotation; // where it looks while waiting
	public bool Moving;             // formation hysteresis
	public float AlertTimer;        // > 0 = combat (mobs around a moment ago)
	public float RaiseTimer;        // gun going up, no shots yet
	public bool HasTarget;
	public EcsPackedEntity Target;
	public float RetargetTimer;
	public int Magazine;
	public float FireCooldown;
	public float ReloadTimer;
	public float Invulnerability;
	public int LastHitCounter;
	public float HitReaction;
}

/// <summary>Liquidator behaviour state (ECS.LiquidatorSystem, Docs/LiquidatorFeature.md).</summary>
public enum LiquidatorState : byte
{
	Idle,  // at the post until the squad notices the player
	Move,  // running to a cover spot (Goal)
	Cover, // crouched behind cover, waiting / reloading
	Peek,  // side step out of cover to a spot with a line of fire, aim, burst
	Stand, // the player walks straight at him: no cover, no waiting for a turn, fires point-blank
	Throw, // standing up to toss a grenade
	Suppress, // gunner: stands in the open side of his cover, long bursts at the player or at the edge he may come out of
	Snipe,    // sniper: laser on the player, the aim locks, one precise shot
}

/// <summary>
/// A liquidator: a mob (MobComponent: bullets, auto-aim, health bar, kills, loot) driven by ECS.LiquidatorSystem
/// instead of the zombie pathfinding — covers, side-step peeks, bursts, grenades, flanking. T-013 probe.
/// </summary>
public struct LiquidatorComponent
{
	public Liquidator View;
	public LiquidatorConfig Config;
	public DifficultyLevel Squad;  // the stage he came with (LiquidatorPost.Stage)
	public LiquidatorState State;
	public float Timer;            // state timer
	public LiquidatorCover Cover;  // claimed cover spot, null = fights where it stands
	public Vector3 Goal;           // where the agent is going
	public bool Flanking;
	public bool Duck;              // on the way back to his own cover: crouched
	public bool HasToken;          // one of the squad's MaxShooters shooters
	public int Magazine;
	public float ReloadTimer;
	public float FireCooldown;
	public float LastShot;         // Time.time
	public float RushTime;         // seconds the player has been coming at him in sight
	public float AimTimer;
	public int BurstLeft;
	public float SightLost;        // seconds out of cover without a line of fire
	public float Exposed;          // seconds the claimed cover has been visible to the player
	public float Check;            // next cover visibility check
	public int Grenades;
	public bool ThrowDone;
	public float LastHealth;
	public float HitReaction;
	public bool Hurt;              // took damage this frame
	public Vector3 AimPoint;       // where he turns and shoots: the player, a cover edge (gunner), the locked point (sniper)
	public bool InPlace;           // Suppress / Snipe: reached the firing spot
	// Rifleman pairs
	public EcsPackedEntity Partner;
	public bool Regroup;           // the partner flanked: follow him
	public float RegroupTimer;     // also the sniper's "look for a farther spot" timer
	// Gunner
	public int EdgeBursts;         // bursts at the edges since the player was last seen (LiquidatorConfig.EdgeBursts)
	public BulletBlocker Shelter;  // what the player disappeared behind
	public bool OnEdge;            // this burst goes to an edge of the shelter
	public bool EdgeRight;
	public float BurstRest;
	// Sniper
	public bool LaserOn, Locked;
	public float LockTimer, LaserTime;
}

public enum EscortState : byte { Working, Entering, Talking, Waiting, Dead }

/// <summary>The companion to be covered (ECS.EscortSystem), one per level. Health, MoveComponent and ZombieTargetComponent only while Working.</summary>
public struct EscortComponent
{
	public EscortNpc View;
	public EscortState State;
	public Quaternion Facing;
	public float Invulnerability;
}

/// <summary>A mob standing at the companion and hitting her (ECS.EscortAttackSystem).</summary>
public struct EscortAttackerComponent
{
	public Scene.Animation.AnimationType Clip; // Run = left to MobSwingSystem
}
#endregion

#region Perks
/// <summary>
/// Run perks (Docs/PerkFeature.md), singleton created by PerkSystem.Init only where perks are on (survival /
/// Infinite Scroll): aggregated stat values, index = (int)PerkStat (1 = neutral for multiplicative stats, 0 for
/// additive), and stacks taken per perk id. Read through PerkExtensions.GetPerk, never directly.
/// </summary>
public struct PerkStateComponent
{
	public float[] Values;
	public Dictionary<string, int> Stacks;
	public int Picks;
	// Regeneration perk (PerkSystem.Regenerate): healing accumulated below 1 HP, pause after a hit, last seen HP.
	public float RegenPool;
	public float RegenDelay;
	public float RegenLastHealth;
	// Bullet Fan perk (PerkSystem.BulletFan): seconds until the next ring, player's HitCounter seen last frame.
	public float FanCooldown;
	public int FanLastHits;
	// Favourite Weapon perk: the gun in hands at the pick; other guns no longer drop (LootSystem), this one gets the
	// FavoriteWeapon bonus (PerkExtensions.MagazineCapacity / ReloadTimeFactor). Null = not taken.
	public GunConfig FavoriteGun;
}
#endregion

#region Boss
/// <summary>
/// Per-entity: this entity (with HealthComponent) is a boss — now the tick nest (a Breakable). Added by
/// BossSystem.Register from BreakableSpawnSystem.RegisterBreakable when the view carries a Boss component.
/// BossSystem shows the top boss bar while the player is on its platform and drives its attacks. Docs/BossFeature.md.
/// </summary>
public struct BossComponent
{
	public Boss View;
	public bool Engaged; // the player is on the boss's platform (zone / radius), set every frame by BossSystem
	public bool Enraged; // second phase (Boss.RageHealth): strikes more often, spawns Boss.Brood
	public float BroodTimer; // second phase: until the next blob
}

public enum BossTentaclePhase : byte
{
	Idle,
	Windup,   // rears up, the ground telegraph shows the strike line (tracks the player, then locks)
	Strike,   // whip slam; the hit is checked at its end
	Down,     // lies on the ground
	Retract
}

/// <summary>Per-entity: one tentacle attack of a boss (BossTentacle view). State machine in BossSystem.</summary>
public struct BossTentacleComponent
{
	public BossTentacle View;
	public EcsPackedEntity Boss;
	public BossTentaclePhase Phase;
	public float Timer;      // time left in the phase
	public float Cooldown;   // Idle: until the next strike is allowed
	public Vector3 Direction; // strike direction (flat)
}

/// <summary>Per-entity: a boss that throws out mobs as it loses health (BossSpill view). See BossSpillSystem.</summary>
public struct BossSpillComponent
{
	public BossSpill View;
	public float NextAt;   // share of health at which the next mobs come out
	public bool Finished;  // the finale is out
}

public enum BossChargePhase : byte
{
	Idle,    // chases and swings like a regular melee mob
	Windup,  // stands, the ground strip tracks the player, then locks
	Dash,    // runs along the strip
	Recover, // ran the whole strip
	Celebrate, // the same in the second phase: victory dance, blobs come out
	Stun     // ran into a car / a wall
}

/// <summary>Per-entity: the charge of a mob boss (BossCharge view). State machine in BossChargeSystem.</summary>
public struct BossChargeComponent
{
	public BossCharge View;
	public BossChargePhase Phase;
	public float Timer;       // time left in the phase
	public float Cooldown;    // Idle: until the next charge is allowed
	public Vector3 Direction; // run direction (flat)
	public float Length;      // this run: shorter or a little longer than BossCharge.Length when an obstacle ends it
	public bool HitPlayer;    // Dash: the player was already hit by this run
	public bool BroodReleased; // Celebrate: the blobs are out
}
#endregion
