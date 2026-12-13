using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Content ▸ Build Perks (Docs/PerkFeature.md): creates/refreshes Assets/_Data/PerkConfigHolder.asset with
	/// the starting catalogue (icons from the Modern GDR white atlas and the Navidtbt white weapon icons) and assigns it
	/// to MainHolder. Re-running replaces the perk list (offer settings on the holder are kept).
	/// </summary>
	public static class PerkConfigBuilder
	{
		private const string HolderPath = "Assets/_Data/PerkConfigHolder.asset";
		private const string MainHolderPath = "Assets/_Data/MainHolder.asset";
		private const string GdrAtlas = "Assets/Modern GDR - Free icons pack/00_Atlas/BrightIcons.png";
		private const string WeaponIcons = "Assets/Sprites/External/Navidtbt/Game Weapon Icon Pack/Single Icons/PNG";
		private const string ShrapnelGunPath = "Assets/_Data/Weapons/SMGConfig.asset";
		private const string FanGunPath = "Assets/_Data/Weapons/ARConfig.asset";

		[MenuItem("Tools/Crowds/Content/Build Perks")]
		public static void Build()
		{
			var holder = AssetDatabase.LoadAssetAtPath<PerkConfigHolder>(HolderPath);
			if (holder == null)
			{
				holder = ScriptableObject.CreateInstance<PerkConfigHolder>();
				AssetDatabase.CreateAsset(holder, HolderPath);
			}

			BurnEffectBuilder.Build(); // the flames of the Passive Aggression burn (FxHolder "burnDamage")
			holder.SetPerks(Catalogue());
			var smg = AssetDatabase.LoadAssetAtPath<GunConfig>(ShrapnelGunPath);
			if (smg == null)
				Debug.LogError($"[Perks] {ShrapnelGunPath} not found: the Shrapnel perk has no bullets.");
			holder.SetShrapnelGun(smg);
			var fanGun = AssetDatabase.LoadAssetAtPath<GunConfig>(FanGunPath);
			if (fanGun == null)
				Debug.LogError($"[Perks] {FanGunPath} not found: the Bullet Fan perk has no bullets.");
			holder.SetFanGun(fanGun);
			holder.SetShrapnelIcons(GraySheet(ShrapnelHudSprite),
				Weapon("Grenade", "Pineapple", "30°"));
			holder.SetCardLootIcon(LoadSprite(CardIconPath));
			EditorUtility.SetDirty(holder);
			DisablePerkCards(TutorialConfigs);

			var mainHolder = AssetDatabase.LoadAssetAtPath<MainHolder>(MainHolderPath);
			if (mainHolder != null)
			{
				var so = new SerializedObject(mainHolder);
				so.FindProperty("_perkConfigHolder").objectReferenceValue = holder;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(mainHolder);
			}
			else
				Debug.LogError($"[Perks] {MainHolderPath} not found: assign {HolderPath} to MainHolder by hand.");

			AssetDatabase.SaveAssets();
			int missing = holder.Perks.Count(p => p.Icon == null);
			Debug.Log($"[Perks] {holder.Perks.Count} perks → {HolderPath}" + (missing > 0 ? $", {missing} without icon" : ""));
		}

		// Campaign perk card (LootType.PerkCard): loot icon, levels without cards (tutorials teach the basics).
		private const string CardIconPath = "Assets/Sprites/Bonuses/PerkCard.png";
		private static readonly string[] TutorialConfigs =
		{
			"Assets/_Data/Levels/Configs/Level_Tunnel.asset", "Assets/_Data/Levels/Configs/Level_Tutorial.asset", "Assets/_Data/Levels/Configs/Level_Tutorial2.asset",
		};

		private const string FlameIconPath = "Assets/Sprites/Perks/Flame.png"; // ArtSource/make_perk_icons.py
		private const string FavoriteIconPath = "Assets/Sprites/Perks/FavoriteGun.png"; // ArtSource/make_perk_icons.py
		private const string ArmorIconPath = "Assets/Sprites/Perks/Armor1.png";         // plate carrier
		private const string ArmorFullIconPath = "Assets/Sprites/Perks/Armor2.png";     // full body armour (level 2+)
		private const string BlastIconPath = "Assets/Sprites/Perks/Blast1.png";         // explosion
		private const string BlastBigIconPath = "Assets/Sprites/Perks/Blast2.png";      // bigger explosion (level 2)

		private static Sprite Icon(string path) =>
			LoadSprite(path, $"[Perks] icon {path} not found (run ArtSource/make_perk_icons.py).");

		private static Sprite LoadSprite(string path) =>
			LoadSprite(path, $"[Perks] {path} not found: the perk card loot falls back to SpriteHolder 'PerkCard'.");

		private static Sprite LoadSprite(string path, string missing)
		{
			if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
			    (importer.textureType != TextureImporterType.Sprite || !importer.alphaIsTransparency))
			{
				importer.textureType = TextureImporterType.Sprite;
				importer.spriteImportMode = SpriteImportMode.Single;
				importer.alphaIsTransparency = true;
				importer.mipmapEnabled = false;
				importer.SaveAndReimport();
			}
			var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
			if (sprite == null)
				Debug.LogError(missing);
			return sprite;
		}

		private static void DisablePerkCards(string[] configPaths)
		{
			foreach (var path in configPaths)
			{
				var config = AssetDatabase.LoadAssetAtPath<LevelConfig>(path);
				if (config == null)
				{
					Debug.LogWarning($"[Perks] {path} not found — perk cards stay as they are there.");
					continue;
				}
				var so = new SerializedObject(config);
				so.FindProperty("_allowPerkCards").boolValue = false;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(config);
			}
		}

		/// <summary>Batch mode: -executeMethod Crowds.EditorTools.PerkConfigBuilder.BuildFromCommandLine</summary>
		public static void BuildFromCommandLine() => Build();

		private static List<PerkConfig> Catalogue() => new()
		{
			Line(Perk("long_mag", "Длинный магазин", "Больше патронов в магазине любого оружия",
				PerkRarity.Common, 3, PerkStat.MagazineSize, 1.25f, Weapon("Bullet", "50BMG", "Vert")), "{0} к магазину"),
			Line(Perk("fast_hands", "Быстрые руки", "Перезарядка быстрее",
				PerkRarity.Common, 3, PerkStat.ReloadTime, 0.85f, Gdr("Reload")), "{0} к времени перезарядки"),
			Line(Perk("heavy_bullet", "Тяжёлая пуля", "Больше урона по мобам",
				PerkRarity.Common, 3, PerkStat.DamageDealt, 1.12f, Gdr("Aim01")), "{0} урона"),
			Line(Perk("rapid_fire", "Скорострел", "Стреляешь чаще из любого оружия",
				PerkRarity.Common, 3, PerkStat.FireRate, 1.1f, Gdr("Thunder")), "{0} к скорострельности"),
			Line(Perk("piercing", "Бронебойные", "Пуля пробивает мобов насквозь",
				PerkRarity.Rare, 2, PerkStat.Pierce, 1f, Weapon("Bullet", "308 caliber", "Horiz")),
				"пробивает мобов: {0}", PerkValueStyle.Integer),
			Line(Perk("thick_skin", "Толстая кожа", "Больше максимум здоровья, прибавка сразу лечится",
				PerkRarity.Common, 3, PerkStat.MaxHealth, 1.2f, Gdr("Heart01")), "{0} к максимуму HP"),
			Line(Icons(Perk("armor", "Бронежилет", "Получаешь меньше урона",
				PerkRarity.Rare, 3, PerkStat.DamageTaken, 0.9f, Icon(ArmorIconPath)), Icon(ArmorIconPath), Icon(ArmorFullIconPath)),
				"{0} получаемого урона"),
			Line(Perk("field_medic", "Полевой медик", "Аптечки лечат больше",
				PerkRarity.Common, 2, PerkStat.HealthPickup, 1.4f, Gdr("Potion01")), "{0} к лечению аптечек"),
			Line(Perk("light_step", "Лёгкий шаг", "Бегаешь быстрее",
				PerkRarity.Common, 3, PerkStat.MoveSpeed, 1.08f, Gdr("Skip")), "{0} к скорости"),
			Line(Perk("magnet", "Магнит", "Лут подбирается издалека",
				PerkRarity.Common, 2, PerkStat.PickupRadius, 1.5f, Gdr("Coin")), "{0} к радиусу подбора"),
			Line(Perk("scavenger", "Сборщик гильз", "Больше патронов из коробок",
				PerkRarity.Common, 2, PerkStat.AmmoPickup, 1.3f, Weapon("Bullet", "Bird shot", "0°")), "{0} патронов из коробок"),
			Line(Perk("energy_drink", "Энергетик", "Подобранные бонусы действуют дольше",
				PerkRarity.Common, 2, PerkStat.BonusDuration, 1.5f, Gdr("Watch")), "{0} к длительности бонусов"),
			Line(Perk("heavy_fist", "Тяжёлый кулак", "Больше урона в ближнем бою",
				PerkRarity.Common, 2, PerkStat.MeleeDamage, 1.5f, Weapon("HandGun", "Knife", "0°")), "{0} урона кулаком"),
			Perk("grenadier", "Гренадёр", "+2 гранаты прямо сейчас",
				PerkRarity.Rare, 5, PerkStat.Grenades, 2f, Weapon("Grenade", "M-67", "0°")),
			Line(Levels(Perk("grenade_bag", "Подсумок для гранат", "Носишь больше гранат",
				PerkRarity.Common, 2, PerkStat.GrenadeCapacity, 0f, Weapon("Grenade", "MK-3 High Explosive", "30°")), 2f, 4f),
				"×{0} к запасу гранат", PerkValueStyle.Integer),
			Line(Icons(Levels(Perk("grenade_power", "Мощные гранаты", "Твои гранаты бьют сильнее и накрывают большую площадь",
				PerkRarity.Common, 2, PerkStat.GrenadePower, 0f, Icon(BlastIconPath)), 1.2f, 1.4f), Icon(BlastIconPath), Icon(BlastBigIconPath)),
				"{0} к урону и радиусу взрыва"),
			Line(Levels(Perk("shrapnel", "Осколочные гранаты", "Взрыв твоей гранаты выпускает пули SMG во все стороны",
				PerkRarity.Rare, 2, PerkStat.Shrapnel, 0f, Weapon("Grenade", "Pineapple", "0°")), 5f, 10f),
				"{0} пуль из каждой гранаты", PerkValueStyle.Integer),
			Line(Levels(Perk("dodge", "Уворот", "Шанс полностью отразить атаку (яд не считается)",
				PerkRarity.Rare, 3, PerkStat.Dodge, 0f, Gdr("Rewind")), 0.05f, 0.1f, 0.2f),
				"шанс {0}", PerkValueStyle.Percent),
			Line(Levels(Perk("regeneration", "Регенерация", "Восстанавливает здоровье, если 3 с не получать урон",
				PerkRarity.Rare, 3, PerkStat.Regeneration, 0f, Gdr("Heart02")), 0.5f, 1f, 2f),
				"{0} HP в секунду", PerkValueStyle.Number),
			Line(Levels(Perk("bullet_fan", "Веер пуль", "Когда тебя бьют, во все стороны вылетает веер пуль. Не чаще раза в 15 с",
				PerkRarity.Rare, 2, PerkStat.BulletFan, 0f, Weapon("Bullet", "45GAP", "X Shape")), 24f, 40f),
				"{0} пуль в веере", PerkValueStyle.Integer),
			Line(Levels(Perk("passive_aggression", "Пассивная агрессия",
				"Когда к оружию в руках кончился запас патронов, враги рядом с тобой горят. 2-й уровень: горят всегда",
				PerkRarity.Rare, 2, PerkStat.PassiveAggression, 0f, Icon(FlameIconPath)), 3f, 5f),
				"горят в радиусе {0} м", PerkValueStyle.Number),
			Line(Perk("favorite_gun", "Любимое оружие",
				"Оружие в руках становится любимым: другое оружие больше не выпадает до конца забега",
				PerkRarity.Rare, 1, PerkStat.FavoriteWeapon, 1.1f, Icon(FavoriteIconPath)),
				"{0} к магазину и скорости перезарядки"),
			Line(Levels(Perk("precision", "Точность", "Меньше разброс пуль у оружия в руках, у дробовика тоже",
				PerkRarity.Common, 2, PerkStat.Spread, 0f, Gdr("Aim02")), 0.85f, 0.67f), "{0} к разбросу"),
			Grant(Perk("supply_mg", "Поставка: пулемёт", "Сразу в руки пулемёт с полным магазином и ещё 3 магазина к нему",
				PerkRarity.Rare, 1, PerkStat.WeaponGrant, 0f, Weapon("Heavy Gun", "M240", "0°")), "MachineGunConfig", 3),
			Grant(Perk("supply_shotgun", "Поставка: дробовик", "Сразу в руки дробовик с полным магазином и ещё 3 магазина к нему",
				PerkRarity.Common, 1, PerkStat.WeaponGrant, 0f, Weapon("Heavy Gun", "Benalli M4", "0°")), "ShotgunConfig", 3),
		};

		// Card line with the actual value per level (PerkConfig.LevelFormat, {0} = value).
		private static PerkConfig Line(PerkConfig perk, string format, PerkValueStyle style = PerkValueStyle.PercentDelta)
		{
			perk.LevelFormat = format;
			perk.ValueStyle = style;
			return perk;
		}

		private const string WeaponsFolder = "Assets/_Data/Weapons";

		// WeaponGrant perk: gun asset from _Data/Weapons + spare magazines.
		private static PerkConfig Grant(PerkConfig perk, string gunAsset, int magazines)
		{
			perk.Gun = AssetDatabase.LoadAssetAtPath<GunConfig>($"{WeaponsFolder}/{gunAsset}.asset");
			if (perk.Gun == null)
				Debug.LogError($"[Perks] {perk.Id}: {WeaponsFolder}/{gunAsset}.asset not found.");
			perk.Magazines = magazines;
			return perk;
		}

		// Icon per level (level 1, 2, …); later levels keep the last one.
		private static PerkConfig Icons(PerkConfig perk, params Sprite[] icons)
		{
			perk.IconPerLevel = icons;
			return perk;
		}

		private static PerkConfig Levels(PerkConfig perk, params float[] values)
		{
			perk.ValuePerLevel = values;
			return perk;
		}

		private static PerkConfig Perk(string id, string title, string description, PerkRarity rarity, int maxStacks,
			PerkStat stat, float value, Sprite icon) => new()
		{
			Id = id, Title = title, Description = description, Rarity = rarity, MaxStacks = maxStacks,
			Stat = stat, Value = value, Icon = icon,
		};

		// Sub-sprite "<name>_Bright" of the white Modern GDR atlas.
		private static Sprite Gdr(string name)
		{
			string full = name + "_Bright";
			var sprite = AssetDatabase.LoadAllAssetsAtPath(GdrAtlas).OfType<Sprite>().FirstOrDefault(s => s.name == full);
			if (sprite == null)
				Debug.LogWarning($"[Perks] icon '{full}' not found in {GdrAtlas}");
			return sprite;
		}

		// HUD grenade counter icons come from the gray Navidtbt sheet (Gray_38 = M-67, Gray_40 = pineapple).
		private const string GraySheetPath = "Assets/Sprites/External/Navidtbt/Game Weapon Icon Pack/Optimized Atlases/Sprite sheet Gray.png";
		private const string ShrapnelHudSprite = "Sprite sheet Gray_40";

		private static Sprite GraySheet(string name)
		{
			var sprite = AssetDatabase.LoadAllAssetsAtPath(GraySheetPath).OfType<Sprite>().FirstOrDefault(s => s.name == name);
			if (sprite == null)
				Debug.LogWarning($"[Perks] icon '{name}' not found in {GraySheetPath}");
			return sprite;
		}

		// White 128 px single icon of the Navidtbt weapon pack, e.g. Bullet / "50BMG" / "Vert".
		private static Sprite Weapon(string category, string name, string rotation)
		{
			string path = $"{WeaponIcons}/{category}/White/128/Name={name}, Size=128, Rotation={rotation}.png";
			var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
			if (sprite == null)
				Debug.LogWarning($"[Perks] icon not found: {path}");
			return sprite;
		}
	}
}
