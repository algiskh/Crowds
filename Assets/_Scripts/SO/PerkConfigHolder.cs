using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

// Run perks (Docs/PerkFeature.md): survival / Infinite Scroll offer 3 cards on every stage change, the player picks one
// for the rest of the run. A perk = one stat change, stacked up to MaxStacks times. Catalogue: Tools ▸ Crowds ▸ Content ▸ Build Perks.

/// <summary>
/// A gameplay number a perk changes. Multiplicative stats start at 1 (each stack multiplies by Value),
/// additive ones at 0 (each stack adds Value). Each stat has one consumer, see Docs/PerkFeature.md.
/// </summary>
public enum PerkStat
{
	MagazineSize = 0,   // mul → PerkExtensions.MagazineCapacity (reload, weapon pickup)
	ReloadTime = 1,     // mul, 0.85 = 15 % faster → WeaponReloadSystem
	FireRate = 2,       // mul, 1.1 = +10 % → WeaponFireSystem (cooldown / value)
	DamageDealt = 3,    // mul → DamageSystem (any non-periodic hit on a mob)
	Pierce = 4,         // add, extra mobs per bullet → BulletSystem (player bullets)
	MaxHealth = 5,      // mul, applied once on pick (max HP up, healed by the gain) → PerkSystem
	DamageTaken = 6,    // mul, 0.9 = −10 % → DamageSystem (player)
	HealthPickup = 7,   // mul → CollisionSystem (Health loot)
	MoveSpeed = 8,      // mul → PlayerMovementSystem
	PickupRadius = 9,   // mul → CollisionSystem (MainHolder.LootRadius)
	AmmoPickup = 10,    // mul → CollisionSystem (Ammo loot)
	BonusDuration = 11, // mul → BonusSystem (picked bonus lifetime)
	MeleeDamage = 12,   // mul → MeleeSpawnSystem (player strikes)
	Grenades = 13,      // add, granted once on pick → PerkSystem
	Shrapnel = 14,      // per level (5, 10): bullets a player grenade scatters → GrenadeThrowSystem / ExplosionSystem
	Dodge = 15,         // per level (0.05, 0.1, 0.2): chance to ignore a hit on the player → DamageSystem
	Regeneration = 16,  // per level (HP per second), paused after a hit → PerkSystem.Regenerate
	WeaponGrant = 17,   // once on pick: PerkConfig.Gun in hands with a full magazine + Magazines spare → PerkSystem
	BulletFan = 18,     // per level (bullets): a hit on the player fires a ring of FanGun bullets, FanCooldown → PerkSystem
	GrenadeCapacity = 19, // per level (×2, ×4): multiplier of GrenadeConfigHolder.MaxCarried → CollisionSystem (Grenade loot)
	GrenadePower = 20,  // mul / per level (1.2, 1.4): damage and radius of the player's grenades → GrenadeThrowSystem
	PassiveAggression = 21, // per level (radius m: 3, 5): mobs that close burn (AuraBurn DoT); level 1 only while the
	                        // current gun's reserve is empty → PerkSystem.PassiveAggression
	FavoriteWeapon = 22, // mul (1.1), only for the gun in hands at the pick (PerkStateComponent.FavoriteGun): magazine ×,
	                     // reload ÷; other guns stop dropping for the rest of the run → PerkExtensions, LootSystem
	Spread = 23,        // mul / per level (0.85, 0.67): spread angle of the player's own gun shots, every shotgun
	                    // pellet too (not shrapnel / bullet fan) → BulletSystem
	// Keep the last member in PerkExtensions.StatCount.
}

/// <summary>How <see cref="PerkConfig.LevelFormat"/> prints a stat value on the card.</summary>
public enum PerkValueStyle
{
	PercentDelta = 0, // multiplier as a change: 1.25 → "+25 %", 0.85 → "−15 %"
	Percent = 1,      // fraction as a percentage: 0.05 → "5 %"
	Number = 2,       // 0.5 → "0.5"
	Integer = 3,      // 10 → "10"
}

public enum PerkRarity
{
	Common = 0,
	Rare = 1,
}

[Serializable]
public class PerkConfig
{
	[HorizontalGroup("Top", 64), PreviewField(60, ObjectFieldAlignment.Left), HideLabel]
	public Sprite Icon;

	[VerticalGroup("Top/Right")] public string Id;
	[VerticalGroup("Top/Right")] public string Title;
	[VerticalGroup("Top/Right"), TextArea(2, 3)] public string Description;
	[Tooltip("Optional: icon per level (1, 2, …) — the card shows the level the pick gives, the pause list the current " +
	         "one. Empty slots / past the end fall back to the last one set, then to Icon.")]
	public Sprite[] IconPerLevel;

	public PerkRarity Rarity;
	[MinValue(1)] public int MaxStacks = 1;
	public PerkStat Stat;
	[Tooltip("Per stack: multiplier for multiplicative stats (1.12 = +12 %), amount for additive ones (Pierce, Grenades).")]
	public float Value = 1f;
	[Tooltip("Optional: the stat's absolute value at stack 1, 2, … (e.g. dodge 0.05 / 0.1 / 0.2). When set it replaces " +
	         "the ×/+ Value rule; MaxStacks should match its length.")]
	public float[] ValuePerLevel;

	[Tooltip("Card line with the stat's actual value, {0} = the value this pick gives (with the current one before " +
	         "an arrow from the 2nd level on): \"{0} HP в секунду\" → \"0.5 → 1 HP в секунду\". Empty = no line.")]
	public string LevelFormat;
	[ShowIf(nameof(HasLevelFormat))] public PerkValueStyle ValueStyle;

	[ShowIf(nameof(Stat), PerkStat.WeaponGrant), Tooltip("WeaponGrant: the gun put in the player's hands.")]
	public GunConfig Gun;
	[ShowIf(nameof(Stat), PerkStat.WeaponGrant), MinValue(0),
	 Tooltip("WeaponGrant: spare magazines added to the reserve of the gun's caliber (the magazine in the gun is full).")]
	public int Magazines = 3;

	private bool HasLevelFormat => !string.IsNullOrEmpty(LevelFormat);

	/// <summary>Icon of level <paramref name="level"/> (1-based): <see cref="IconPerLevel"/>, else <see cref="Icon"/>.</summary>
	public Sprite IconAt(int level)
	{
		if (IconPerLevel != null)
			for (int i = Mathf.Min(level, IconPerLevel.Length) - 1; i >= 0; i--)
				if (IconPerLevel[i] != null)
					return IconPerLevel[i];
		return Icon;
	}

	/// <summary>The stat's value after <paramref name="stacks"/> picks of this perk (0 = not taken = neutral).</summary>
	public float ValueAt(int stacks)
	{
		bool additive = ECS.PerkExtensions.IsAdditive(Stat);
		if (stacks <= 0)
			return additive ? 0f : 1f;
		if (ValuePerLevel != null && ValuePerLevel.Length > 0)
			return ValuePerLevel[Mathf.Min(stacks, ValuePerLevel.Length) - 1];
		return additive ? Value * stacks : Mathf.Pow(Value, stacks);
	}

	/// <summary>
	/// Card line for the pick that gives stack <paramref name="taken"/> + 1: "+25 % патронов" for the first one,
	/// "+25 % → +56 % патронов" later (current → after the pick). Null when the perk has no LevelFormat.
	/// </summary>
	public string DescribeLevel(int taken)
	{
		if (!HasLevelFormat)
			return null;
		string next = FormatValue(ValueAt(taken + 1));
		string value = taken > 0 ? $"{FormatValue(ValueAt(taken))} → {next}" : next;
		return LevelFormat.Replace("{0}", value);
	}

	/// <summary>Card line with the value after <paramref name="stacks"/> picks ("+56 % к магазину"); null without a LevelFormat.</summary>
	public string DescribeCurrent(int stacks) =>
		HasLevelFormat && stacks > 0 ? LevelFormat.Replace("{0}", FormatValue(ValueAt(stacks))) : null;

	private string FormatValue(float v)
	{
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		switch (ValueStyle)
		{
			case PerkValueStyle.PercentDelta:
				int delta = Mathf.RoundToInt((v - 1f) * 100f);
				return (delta >= 0 ? "+" : "−") + Mathf.Abs(delta) + " %";
			case PerkValueStyle.Percent:
				return Mathf.RoundToInt(v * 100f) + " %";
			case PerkValueStyle.Integer:
				return Mathf.RoundToInt(v).ToString(inv);
			default:
				return v.ToString("0.##", inv);
		}
	}
}

[CreateAssetMenu(fileName = "PerkConfigHolder", menuName = "Scriptable Objects/PerkConfigHolder")]
public class PerkConfigHolder : ScriptableObject
{
	[SerializeField] private List<PerkConfig> _perks = new();

	[Title("Offer")]
	[SerializeField, MinValue(1)] private int _cardsPerOffer = 3;
	[SerializeField, MinValue(0), Tooltip("Roll weight per rarity: Common, Rare.")]
	private float _commonWeight = 10f;
	[SerializeField, MinValue(0)] private float _rareWeight = 4f;
	[SerializeField, MinValue(0), Tooltip("Seconds of live play after a stage change before the cards open.")]
	private float _offerDelay = 1.2f;
	[SerializeField, Tooltip("Rerolls per offer for a rewarded ad (0 = no reroll button).")]
	private int _rerollsPerOffer = 1;
	[SerializeField, MinValue(0), Tooltip("Regeneration perk: seconds without taking damage before healing resumes.")]
	private float _regenDelayAfterHit = 3f;

	[Title("Stat sources")]
	[SerializeField, Tooltip("Gun whose bullets the Shrapnel perk scatters from the player's grenades (SMG).")]
	private GunConfig _shrapnelGun;
	[SerializeField, Tooltip("Shrapnel perk: HUD grenade counter icon while the perk is taken (gray atlas pineapple).")]
	private Sprite _shrapnelHudIcon;
	[SerializeField, Tooltip("Shrapnel perk: grenade loot icon while the perk is taken (white pineapple).")]
	private Sprite _shrapnelLootIcon;
	[SerializeField, Tooltip("Gun whose bullets the Bullet Fan perk fires in a ring around the player (AR).")]
	private GunConfig _fanGun;
	[SerializeField, MinValue(0.5f), Tooltip("Bullet Fan perk: seconds between two rings.")]
	private float _fanCooldown = 15f;
	[SerializeField, Tooltip("Passive Aggression perk: the burn put on (and kept on) every mob within the radius. Value = " +
	                         "damage per tick (4.6 every 0.5 s: a 50 HP fast zombie dies in 5 s); Lifetime = how long it " +
	                         "burns on after leaving the radius; EffectId = the flames (FxHolder).")]
	private DamageModifier _auraBurn = new()
	{
		Id = "DamageAuraBurning", Source = BuffSource.Player, Value = 4.6f, Interval = 0.5f, Type = DamageType.Fire,
		Lifetime = 0.6f, HasEffect = true, EffectId = "burnDamage",
	};
	[SerializeField, MinValue(1), Tooltip("Passive Aggression perk: from this level on the aura burns always (below it " +
	                                      "only while the current gun has no reserve ammo).")]
	private int _auraAlwaysFromLevel = 2;
	[SerializeField, MinValue(0.05f), Tooltip("Passive Aggression perk: seconds between scans for mobs in the radius.")]
	private float _auraScanInterval = 0.2f;

	[Title("Campaign perk cards")]
	[SerializeField, Tooltip("Loot icon of the perk card (LootType.PerkCard) dropped once per wave on campaign levels.")]
	private Sprite _cardLootIcon;
	[SerializeField, MinMaxSlider(0f, 1f, true),
	 Tooltip("The card drops from the mob whose kill reaches this share of the wave's quota (random in the range). " +
	         "Waves without a quota: CardKillsNoQuota kills.")]
	private Vector2 _cardQuotaShare = new(0.3f, 0.75f);
	[SerializeField, MinMaxSlider(1, 60, true)]
	private Vector2 _cardKillsNoQuota = new(8f, 18f);
	[SerializeField, Range(0f, 1f), Tooltip("Chance that a destroyed crate / dumpster gives the wave's card first.")]
	private float _cardBreakableChance = 0.35f;

	public IReadOnlyList<PerkConfig> Perks => _perks;
	public int CardsPerOffer => _cardsPerOffer;
	public float OfferDelay => _offerDelay;
	public int RerollsPerOffer => _rerollsPerOffer;
	public float RegenDelayAfterHit => _regenDelayAfterHit;
	public GunConfig ShrapnelGun => _shrapnelGun;
	public GunConfig FanGun => _fanGun;
	public Sprite ShrapnelHudIcon => _shrapnelHudIcon;
	public Sprite ShrapnelLootIcon => _shrapnelLootIcon;
	public float FanCooldown => _fanCooldown;
	public DamageModifier AuraBurn => _auraBurn;
	public int AuraAlwaysFromLevel => _auraAlwaysFromLevel;
	public float AuraScanInterval => _auraScanInterval;
	public Sprite CardLootIcon => _cardLootIcon;
	public Vector2 CardQuotaShare => _cardQuotaShare;
	public Vector2 CardKillsNoQuota => _cardKillsNoQuota;
	public float CardBreakableChance => _cardBreakableChance;

	public float Weight(PerkRarity rarity) => rarity == PerkRarity.Rare ? _rareWeight : _commonWeight;

	public PerkConfig Get(string id)
	{
		foreach (var perk in _perks)
			if (perk != null && perk.Id == id)
				return perk;
		return null;
	}

#if UNITY_EDITOR
	/// <summary>Editor builder only (Tools ▸ Crowds ▸ Content ▸ Build Perks): replaces the catalogue.</summary>
	public void SetPerks(List<PerkConfig> perks) => _perks = perks;
	public void SetShrapnelGun(GunConfig gun) => _shrapnelGun = gun;
	public void SetFanGun(GunConfig gun) => _fanGun = gun;
	public void SetShrapnelIcons(Sprite hud, Sprite loot)
	{
		_shrapnelHudIcon = hud;
		_shrapnelLootIcon = loot;
	}
	public void SetCardLootIcon(Sprite icon) => _cardLootIcon = icon;
#endif
}
