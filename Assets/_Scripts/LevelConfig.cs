using Sirenix.OdinInspector;
#if UNITY_EDITOR
using Sirenix.OdinInspector.Editor;
#endif
using Sirenix.Serialization;
using System;
using System.Collections.Generic;
using UnityEngine;

public enum SectorMode
{
	// Infinite scroll: 3 sectors are recycled (objects are moved forward/back).
	Recycling,
	// Finite level: pre-placed sectors are enabled/disabled based on player position.
	Sliding
}

[Serializable]
public class DifficultyStage
{
	public DifficultyLevel DifficultyLevel;
	public float DifficultyTimer;
	[MinValue(1f)]
	public float SpeedMultiplier = 1f;
	[MinValue(0.05f)]
	public float InterSpawnCooldown = 0.5f; // Obligatory cooldown between mob spawns
	[MinValue(0f), Tooltip("Breather: no mob spawns (regular and group) for the first N seconds of the stage, " +
	                       "time to pick up loot. Counts into DifficultyTimer.")]
	public float RestTime;
	public SmartConditionWrapper[] EndConditions; // Conditions to end stage, if null will end when timer is over
	public bool ShowTimer = true;

	[Tooltip("Wave mode: mobs spawn only while the stage timer runs; after it the stage waits for its EndConditions " +
	         "(e.g. MobsClearedCondition = 'kill the rest'). Off = spawning continues until the stage ends (classic).")]
	public bool SpawnOnlyWhileTimer;

	[Tooltip("The stage ends as soon as its EndConditions are met, even if the timer still runs (a chase: the timer only " +
	         "limits the spawning). Off = the timer must run out too.")]
	public bool EndOnConditions;

	[Tooltip("Objective line shown at the top of the screen for this stage (MissionSystem → ObjectiveBanner). Empty = hidden.")]
	[TextArea(1, 3)]
	public string Objective;

	[Tooltip("The same line for touch devices (sticks and buttons instead of keys). Empty = Objective is used.")]
	[TextArea(1, 3)]
	public string ObjectiveTouch;

	[Tooltip("Wave quota: exact number of mobs per mob id for this stage. Non-empty → spawn points spawn only ids " +
	         "with quota left and stop when it is spent (the timer then only counts the rest/minimum time). " +
	         "Pair with MobsClearedCondition, which also waits for the quota.")]
	public MobQuotaEntry[] MobQuota;

	[Tooltip("Dry stage: mobs drop nothing and the level's additional loot (ammo fallback) stops spawning. " +
	         "Map / stage / breakable loot still works. Survival uses it for the final horde that can't be outlasted.")]
	public bool NoLootDrops;

	[Tooltip("Lines spoken at the start of the stage (MissionSystem → DialogueSystem); not repeated after a checkpoint respawn. " +
	         "Running mobs and spawns wait, the rest of the world doesn't.")]
	public DialogueConfig Dialogue;

	[MinValue(0f), Tooltip("Seconds from the start of the stage to its dialogue.")]
	public float DialogueDelay = 0.5f;

	[Tooltip("Said after the player's first shot of the stage (not counting those before its Dialogue ends): the panel shows for a " +
	         "few seconds over the fight, nothing is locked. Not repeated after a checkpoint respawn.")]
	public DialogueConfig ShotDialogue;

	[Tooltip("Dialogue is shown as a bark: over the running game, nothing is locked.")]
	public bool DialogueAsBark;

	[Tooltip("A bark said once, when a live mob with this id comes within NearMobDistance of the player during the stage. " +
	         "Not repeated after a checkpoint respawn.")]
	public DialogueConfig NearMobDialogue;
	public string NearMobId;
	[MinValue(1f)] public float NearMobDistance = 12f;

	public bool HasMobQuota => MobQuota != null && MobQuota.Length > 0;

	public bool HasEndConditions => EndConditions != null && EndConditions.Length > 0;

	/// <summary>True during the stage's RestTime. <paramref name="timerLeft"/> = DifficultyComponent.DifficultyTimer (counts down).</summary>
	public bool IsResting(float timerLeft) => RestTime > 0f && DifficultyTimer - timerLeft < RestTime;

	/// <summary>Spawners may emit mobs now: not resting, and (in wave mode) the timer hasn't run out.</summary>
	public bool IsSpawning(float timerLeft) => !IsResting(timerLeft) && !(SpawnOnlyWhileTimer && timerLeft <= 0f);
}

[Serializable]
public class MobQuotaEntry
{
	public string MobId;
	[MinValue(0)] public int Count;
}

/// <summary>
/// Per-level look/behaviour of a bonus (BonusConfig.Id): a different loot icon (e.g. skates instead of the speed
/// boot on the ice arena) plus extra modifiers granted together with the bonus modifier for the same duration.
/// </summary>
[Serializable]
public class BonusLevelOverride
{
	[Tooltip("BonusConfig.Id this override applies to (e.g. 'speedup').")]
	public string BonusId;

	[PreviewField(50, ObjectFieldAlignment.Left), Tooltip("Loot icon on this level. Empty = BonusConfig.Preview.")]
	public Sprite Preview;

	[Tooltip("Extra modifiers granted with the bonus on this level (cloned; Lifetime is set to the bonus duration), " +
	         "e.g. SkatesModifier on the ice arena.")]
	[SerializeReference] public Modifier[] ExtraModifiers = Array.Empty<Modifier>();
}

[Serializable]
public class AdditionalLootConfig
{
	[OdinSerialize]
	public Dictionary<SmartConditionWrapper, PossibleLoot[]> AdditionalLoot = new();
}

[CreateAssetMenu(fileName = "LevelConfig", menuName = "Scriptable Objects/LevelConfig")]
public class LevelConfig : SerializedScriptableObject
{
	[SerializeField, BoxGroup("Music"), Tooltip("Ice Arena V4 only. Leave empty on other levels.")]
	private AudioClip _iceArenaMusic;
	public AudioClip IceArenaMusic => _iceArenaMusic;

	[SerializeField, BoxGroup("Music")]
	private AudioClip _trailerParkMusic;
	public AudioClip TrailerParkMusic => _trailerParkMusic;

	[SerializeField, BoxGroup("Music")]
	private AudioClip _dineryMusic;
	public AudioClip DineryMusic => _dineryMusic;

	[SerializeField, BoxGroup("Music")]
	private AudioClip _pitStopMusic;
	public AudioClip PitStopMusic => _pitStopMusic;

	[SerializeField,
	 ValidateInput("ValidateStages", "Difficulty stages must be in ascending order"),
	 OnCollectionChanged("OnStagesChanged")]
	private List<DifficultyStage> _difficultyStages = new();

	[OdinSerialize]
	private List<AdditionalLootConfig> _AdditionalLootConfigs = new();

	[SerializeField, BoxGroup("Sectors")]
	private SectorMode _sectorMode = SectorMode.Recycling;
	public SectorMode SectorMode => _sectorMode;

	[SerializeField, BoxGroup("Sectors"), MinValue(0),
	 Tooltip("Sliding mode: how many sectors to keep active on each side of the player (1 = a window of 3).")]
	private int _activeSectorRadius = 1;
	public int ActiveSectorRadius => _activeSectorRadius;

	[SerializeField, BoxGroup("Spawning"),
	 Tooltip("Player→spawn point distance window (min, max) in metres. (0,0) = derived from the sector size " +
	         "(DistanceBetweenSectors/4 … DistanceBetweenSectors) — fine for scrolling levels, too coarse for arenas.")]
	private Vector2 _spawnDistance = Vector2.zero;

	[SerializeField, BoxGroup("Spawning"),
	 Tooltip("Weapon ids mobs may drop on this level (GunConfig ids). Empty = no restriction. Other weapon drops " +
	         "are rolled as 'no loot'. Map / scripted loot is not affected.")]
	private string[] _allowedMobWeaponDrops = System.Array.Empty<string>();

	[SerializeField, BoxGroup("Spawning"),
	 Tooltip("Ammo calibers mobs never drop on this level (rolled as 'no loot').")]
	private Caliber[] _bannedMobAmmoCalibers = System.Array.Empty<Caliber>();

	[SerializeField, BoxGroup("Spawning"),
	 Tooltip("Bonus ids (LootType.Bonus) mobs never drop on this level, e.g. 'shield'.")]
	private string[] _bannedMobBonusIds = System.Array.Empty<string>();

	[SerializeField, BoxGroup("Decals"),
	 Tooltip("Crowds of blood decals merge into slippery blood pools here (DecalsConfigHolder.BloodPool). Off for " +
	         "tight tutorial corridors and the like.")]
	private bool _allowBloodPools = true;
	public bool AllowBloodPools => _allowBloodPools;

	[SerializeField, BoxGroup("Decals"),
	 Tooltip("Blood blobs rise from well-fed blood pools (BloodPoolSettings.Blob). Off = the pools stay plain blood.")]
	private bool _allowBloodBlobs = true;
	[SerializeField, BoxGroup("Decals"), Tooltip("No blob rises before this stage. Pools are not fed for one until then.")]
	private DifficultyLevel _bloodBlobsFrom = DifficultyLevel.tutorial;
	public bool BloodBlobsAt(DifficultyLevel stage) => _allowBloodBlobs && stage >= _bloodBlobsFrom;

	[SerializeField, BoxGroup("Perks"),
	 Tooltip("Campaign perk cards (LootType.PerkCard): one per wave from a mob or a crate, picking it opens the perk " +
	         "choice. Off on tutorials; never on survival / Infinite Scroll (they get perks on every stage change).")]
	private bool _allowPerkCards = true;
	public bool AllowPerkCards => _allowPerkCards;

	[SerializeField, BoxGroup("Perks"), Tooltip("Keep scripted weapon pickups available and in story order.")]
	private bool _scriptedWeapons;
	public bool ScriptedWeapons => _scriptedWeapons;

	[SerializeField, BoxGroup("Checkpoints"),
	 Tooltip("Campaign checkpoints: every stage start after the first saves the run (gun, ammo, grenades, perks, kills); " +
	         "after a death the player may respawn there for a rewarded ad (Docs/CheckpointFeature.md). Never on " +
	         "survival / Infinite Scroll.")]
	private bool _allowCheckpoints = true;
	public bool AllowCheckpoints => _allowCheckpoints;

	[SerializeField, BoxGroup("Bonuses"),
	 Tooltip("Per-level bonus overrides: loot icon and extra modifiers by BonusConfig.Id (map, crate and mob loot alike).")]
	private BonusLevelOverride[] _bonusOverrides = System.Array.Empty<BonusLevelOverride>();

	[SerializeField, BoxGroup("Player"),
	 Tooltip("Player skin on this level (Tools ▸ Crowds ▸ Content ▸ Build Player Skins). Empty = the scene's body.")]
	private PlayerAnimator _playerBody;
	public PlayerAnimator PlayerBody => _playerBody;

	[SerializeField, BoxGroup("Player"),
	 Tooltip("The player starts with empty hands and walks until they pick up a weapon (the pistol in hands at the start of every " +
	         "other level counts as not found yet). Put one on the level as stage loot.")]
	private bool _startUnarmed;
	public bool StartUnarmed => _startUnarmed;

	[SerializeField, BoxGroup("Player"), Tooltip("The gun in the player's hands at the start. Empty = the pistol.")]
	private GunConfig _startGun;
	public GunConfig StartGun => _startGun;
	[SerializeField, BoxGroup("Player"), MinValue(0), Tooltip("Spare rounds for Start Gun. 0 = the usual start ammo.")]
	private int _startGunAmmo;
	public int StartGunAmmo => _startGunAmmo;
	[SerializeField, BoxGroup("Player"), Tooltip("Said over the game once, when the player is hurt by a mob for the first time on the level (FirstBiteSystem). Empty = nothing.")]
	private DialogueConfig _firstBiteDialogue;
	public DialogueConfig FirstBiteDialogue => _firstBiteDialogue;

	/// <summary>Override for the bonus <paramref name="bonusId"/> on this level, or null.</summary>
	public BonusLevelOverride GetBonusOverride(string bonusId)
	{
		if (_bonusOverrides == null || string.IsNullOrEmpty(bonusId))
			return null;
		for (int i = 0; i < _bonusOverrides.Length; i++)
			if (_bonusOverrides[i] != null && _bonusOverrides[i].BonusId == bonusId)
				return _bonusOverrides[i];
		return null;
	}

	/// <summary>Spawn distance window; falls back to the sector-based one when not set.</summary>
	public void GetSpawnDistance(float sectorDistance, out float min, out float max)
	{
		if (_spawnDistance.y > 0f)
		{
			min = _spawnDistance.x;
			max = _spawnDistance.y;
		}
		else
		{
			min = sectorDistance / 4f;
			max = sectorDistance;
		}
	}

	/// <summary>True when a mob may drop the weapon <paramref name="id"/> on this level.</summary>
	public bool IsMobWeaponDropAllowed(string id)
	{
		if (_allowedMobWeaponDrops == null || _allowedMobWeaponDrops.Length == 0)
			return true;
		for (int i = 0; i < _allowedMobWeaponDrops.Length; i++)
			if (_allowedMobWeaponDrops[i] == id)
				return true;
		return false;
	}

	/// <summary>
	/// True when a mob may drop <paramref name="loot"/> here: weapon whitelist (AllowedMobWeaponDrops), banned ammo
	/// calibers and banned bonus ids.
	/// </summary>
	public bool IsMobLootAllowed(PossibleLoot loot)
	{
		if (loot == null)
			return true;
		switch (loot.LootType)
		{
			case LootType.Weapon:
				return IsMobWeaponDropAllowed(loot.Id);
			case LootType.Ammo:
				if (_bannedMobAmmoCalibers != null)
					for (int i = 0; i < _bannedMobAmmoCalibers.Length; i++)
						if (_bannedMobAmmoCalibers[i] == loot.AmmoCaliber && loot.AmmoCaliber != Caliber.None)
							return false;
				return true;
			case LootType.Bonus:
				if (_bannedMobBonusIds != null)
					for (int i = 0; i < _bannedMobBonusIds.Length; i++)
						if (_bannedMobBonusIds[i] == loot.Id)
							return false;
				return true;
			default:
				return true;
		}
	}

	public DifficultyStage GetFirstStage(bool showTutorial = false)
	{
		var first = _difficultyStages[0];
		if (first.DifficultyLevel is DifficultyLevel.tutorial && !showTutorial)
		{
			return GetNonTutorial(0);
		}
		return first;

		DifficultyStage GetNonTutorial(int index)
		{
			if (index >= _difficultyStages.Count)
				return null;

			if (_difficultyStages[index].DifficultyLevel is DifficultyLevel.tutorial)
				return GetNonTutorial(index + 1);
			else
				return _difficultyStages[index];
		}
	}

	public IReadOnlyList<DifficultyStage> Stages => _difficultyStages;

	/// <summary>The stage with <paramref name="level"/>, or null.</summary>
	public DifficultyStage GetStage(DifficultyLevel level)
	{
		for (int i = 0; i < _difficultyStages.Count; i++)
			if (_difficultyStages[i] != null && _difficultyStages[i].DifficultyLevel == level)
				return _difficultyStages[i];
		return null;
	}

	public DifficultyStage GetNextStage(DifficultyLevel currentLevel)
	{
		for (int i = 0; i < _difficultyStages.Count; i++)
		{
			if (_difficultyStages[i].DifficultyLevel == currentLevel)
			{
				if (i + 1 < _difficultyStages.Count)
					return _difficultyStages[i + 1];

				return null; // last stage
			}
		}
		return null; // not found
	}

	public IEnumerable<AdditionalLootConfig> GetAdditionalLootConfigs()
	{
		return _AdditionalLootConfigs;
	}

#if UNITY_EDITOR
	private bool ValidateStages(List<DifficultyStage> stages)
	{
		for (int i = 1; i < stages.Count; i++)
		{
			if (stages[i].DifficultyLevel <= stages[i - 1].DifficultyLevel)
				return false;
		}
		return true;
	}

	private void OnStagesChanged(CollectionChangeInfo info, object value)
	{
		if (info.ChangeType == CollectionChangeType.Add && value is DifficultyStage newStage)
		{
			if (_difficultyStages.Count > 1)
			{
				var prevStage = _difficultyStages[_difficultyStages.Count - 2];
				var nextLevel = prevStage.DifficultyLevel + 1;

				// Only assign if it stays within the enum range.
				if (Enum.IsDefined(typeof(DifficultyLevel), nextLevel))
					newStage.DifficultyLevel = nextLevel;
			}
		}
	}
#endif
}
