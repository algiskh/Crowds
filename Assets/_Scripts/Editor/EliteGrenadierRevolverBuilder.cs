using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Build Revolver / Build Elite Grenadier (Docs/PerkFeature.md, Docs/GrenadeFeature.md).
	/// Revolver: RevolverConfig (copy of the pistol: 6 rounds, slow heavy shots, 0.5 s slow on hit), its primitive
	/// model (WeaponModelBuilder "Revolver"), GunConfigHolder entry, drops on Slow/SlowStrong/Fatman.
	/// Elite grenadier: red-tinted glowing variant of Grenadier.prefab, ×1.15 scale, grenades that burst into 5 red
	/// enemy shrapnel bullets (ShrapnelRed, weak friendly fire), MobConfigHolder entry and spawns in the late stages of
	/// Dinery and Night Street. Both are idempotent: existing assets are updated, entries aren't duplicated.
	/// </summary>
	public static class EliteGrenadierRevolverBuilder
	{
		private const string Log = "[EliteGrenadier/Revolver]";
		private const string Weapons = "Assets/_Data/Weapons";
		private const string PistolPath = Weapons + "/PistolConfig.asset";
		private const string RevolverPath = Weapons + "/RevolverConfig.asset";
		private const string ZombieGunPath = Weapons + "/ZombieGun.asset";
		private const string ShrapnelPath = Weapons + "/ShrapnelRed.asset";
		private const string GunHolderPath = "Assets/_Data/GunConfigHolder.asset";
		private const string RevolverIcon =
			"Assets/Sprites/External/Navidtbt/Game Weapon Icon Pack/Single Icons/PNG/HandGun/Gray/256/Name=Colt Revolver, Size=256, Rotation=0.png";

		private const string MobGrenadePath = "Assets/_Data/Grenades/MobGrenadeConfig 1.asset";
		private const string ShrapnelGrenadePath = "Assets/_Data/Grenades/MobShrapnelGrenadeConfig.asset";
		private const string GrenadierConfigPath = "Assets/_Data/Mobs/GrenadierMobConfig.asset";
		private const string EliteConfigPath = "Assets/_Data/Mobs/GrenadierElite.asset";
		private const string MobHolderPath = "Assets/_Data/MobConfigHolder.asset";
		private const string GrenadierPrefabPath = "Assets/_Prefabs/Mobs/Grenadier.prefab";
		private const string ElitePrefabPath = "Assets/_Prefabs/Mobs/GrenadierElite.prefab";
		private const string GrenadierMaterialPath = "Assets/Model/Grenadier/GrenadierZombieMaterial.mat";
		private const string EliteMaterialPath = "Assets/Model/Grenadier/GrenadierZombieEliteMaterial.mat";
		private const string DineryPrefab = "Assets/_Prefabs/Levels/Level_S_Dinery.prefab";
		private const string NightPrefab = "Assets/_Prefabs/Levels/Level_S_NightScroll.prefab";

		internal const string EliteId = "GrenadierElite";
		private const int LootWeapon = 2;  // LootType.Weapon
		private const int LootGrenade = 3; // LootType.Grenade

		[MenuItem("Tools/Crowds/Build Revolver")]
		public static void BuildRevolver()
		{
			var config = CopyIfMissing<GunConfig>(PistolPath, RevolverPath);
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = "Revolver";
			so.FindProperty("_preview").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(RevolverIcon);
			so.FindProperty("_caliber").intValue = (int)Caliber.Acp45; // own .45 reserve (BuildAmmo45)
			so.FindProperty("_fireRate").floatValue = 0.9f;        // s between shots
			so.FindProperty("_magazineCapacity").intValue = 6;
			so.FindProperty("_fireSoundId").stringValue = "ar_shot";
			so.FindProperty("_bulletSpeed").floatValue = 42f;
			so.FindProperty("_bulletDamage").floatValue = 160f;    // pistol 50, rifle 145
			so.FindProperty("_reloadTime").floatValue = 2.8f;
			so.FindProperty("_accuracy").floatValue = 0.99f;
			so.FindProperty("_singleLoad").boolValue = false;
			var debuffs = so.FindProperty("_shotDebuffs");
			debuffs.arraySize = 1;
			debuffs.GetArrayElementAtIndex(0).managedReferenceValue = new SpeedModifier
			{
				Id = "SpeedShotDebuff", Source = BuffSource.Weapon, Value = 0.35f, Lifetime = 0.5f,
			};
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			AssetDatabase.SaveAssets();

			WeaponModelBuilder.BuildOne("Revolver");
			BuildAmmo45();
			AddToArray(GunHolderPath, "_configs", config);
			AddLoot("Assets/_Data/Mobs/Slow.asset", LootWeapon, "Revolver", 0.02f);
			AddLoot("Assets/_Data/Mobs/SlowStrong.asset", LootWeapon, "Revolver", 0.02f);
			AddLoot("Assets/_Data/Mobs/Fatman.asset", LootWeapon, "Revolver", 0.03f);
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Revolver → {RevolverPath}");
		}

		private const string Ammo45Path = "Assets/_Data/Ammo/45.asset";
		private const string AmmoHolderPath = "Assets/_Data/AmmoConfigHolder.asset";
		private const string Ammo45Icon =
			"Assets/Sprites/External/Navidtbt/Game Weapon Icon Pack/Single Icons/PNG/Bullet/Green/512/Name=44 rem mag, Size=512, Rotation=Horizental.png";

		/// <summary>
		/// .45 ammo for the revolver (Docs/AmmoSystem.md): AmmoConfig (green cartridge loot icon) in the
		/// AmmoConfigHolder, projectile Bullet45 from Build Projectile Models. Mob ammo loot without a caliber turns
		/// into .45 while the revolver is in hands, so no drop tables change.
		/// </summary>
		[MenuItem("Tools/Crowds/Build Revolver .45 Ammo")]
		public static void BuildAmmo45()
		{
			var ammo = AssetDatabase.LoadAssetAtPath<AmmoConfig>(Ammo45Path);
			if (ammo == null)
			{
				ammo = ScriptableObject.CreateInstance<AmmoConfig>();
				AssetDatabase.CreateAsset(ammo, Ammo45Path);
			}
			var so = new SerializedObject(ammo);
			so.FindProperty("_caliber").intValue = (int)Caliber.Acp45;
			so.FindProperty("_lootIcon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(Ammo45Icon);
			if (so.FindProperty("_lootIcon").objectReferenceValue == null)
				Debug.LogError($"{Log} .45 icon not found: {Ammo45Icon}");
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(ammo);
			AddToArray(AmmoHolderPath, "_configs", ammo);
			AssetDatabase.SaveAssets();
			ProjectileModelBuilder.BuildAll(); // creates Bullet45 and assigns it to the .45 AmmoConfig
			Debug.Log($"{Log} .45 ammo → {Ammo45Path}");
		}

		[MenuItem("Tools/Crowds/Build Elite Grenadier")]
		public static void BuildEliteGrenadier()
		{
			// --- Red shrapnel: enemy bullets, short range, a quarter of the damage to mobs ---
			var shrapnel = CopyIfMissing<GunConfig>(ZombieGunPath, ShrapnelPath);
			var gun = new SerializedObject(shrapnel);
			gun.FindProperty("_id").stringValue = "ShrapnelRed";
			gun.FindProperty("_fireSoundId").stringValue = "";
			gun.FindProperty("_projectilesNumber").intValue = 1;
			gun.FindProperty("_bulletSpeed").floatValue = 16f;
			gun.FindProperty("_bulletDamage").floatValue = 12f;
			gun.FindProperty("_bulletLifeTime").floatValue = 0.75f; // ~12 m
			gun.FindProperty("_accuracy").floatValue = 1f;
			gun.FindProperty("_bulletColor").colorValue = new Color(1f, 0.08f, 0.05f, 1f);
			gun.FindProperty("_friendlyFireScale").floatValue = 0.25f;
			gun.FindProperty("_shotDebuffs").arraySize = 0;
			gun.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(shrapnel);

			// --- Grenade: the regular mob grenade + 5 shrapnel bullets ---
			var grenade = CopyIfMissing<GrenadeConfig>(MobGrenadePath, ShrapnelGrenadePath);
			var g = new SerializedObject(grenade);
			g.FindProperty("_id").stringValue = "ShrapnelGrenade";
			g.FindProperty("_shrapnelGun").objectReferenceValue = shrapnel;
			g.FindProperty("_shrapnelCount").intValue = 5;
			g.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(grenade);

			// --- Look: red tint + red glow (like FatmanStrong), as a variant of the grenadier prefab ---
			var material = EliteMaterial();
			var prefab = ElitePrefab(material);

			// --- Mob config ---
			var config = CopyIfMissing<GrenadierMobConfig>(GrenadierConfigPath, EliteConfigPath);
			var m = new SerializedObject(config);
			m.FindProperty("_id").stringValue = EliteId;
			m.FindProperty("_health").floatValue = 260f;   // grenadier 75
			m.FindProperty("_damage").floatValue = 15f;
			m.FindProperty("_scale").floatValue = 0.92f; // 1.15 × 0.8: the 5k-tri Grenadier model reads too tall
			m.FindProperty("_prefab").objectReferenceValue = prefab.GetComponent<Mob>();
			m.FindProperty("_grenadeConfig").objectReferenceValue = grenade;
			m.FindProperty("_explodeOnDeath").boolValue = true; // blows up like its shrapnel grenade on death
			m.FindProperty("_deathGrenade").objectReferenceValue = null;
			m.FindProperty("_throwCooldown").floatValue = 1.8f;
			var loots = m.FindProperty("_possibleLoots");
			loots.arraySize = 0;
			m.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			AddLoot(EliteConfigPath, LootGrenade, "Grenade", 0.5f);
			AddLoot(EliteConfigPath, LootWeapon, "Revolver", 0.08f);

			AddToArray(MobHolderPath, "_mobConfigs", config);
			AssetDatabase.SaveAssets();

			// --- Spawns: Dinery rush stages (next to the grenadier), Night Street's endless level9 (street points) ---
			int dinery = AddSpawns(DineryPrefab, EliteId, "Grenadier", DifficultyLevel.level6, 0.3f,
				(DifficultyLevel.level6, 20f), (DifficultyLevel.level7, 10f));
			int night = AddSpawns(NightPrefab, EliteId, "GunnerMob", DifficultyLevel.level9, 0.5f, (DifficultyLevel.level9, 9f));
			Debug.Log($"{Log} {EliteId} → {EliteConfigPath}; spawns: Dinery {dinery}, Night Street {night} points.");
		}

		/// <summary>Batch mode: -executeMethod Crowds.EditorTools.EliteGrenadierRevolverBuilder.BuildFromCommandLine</summary>
		public static void BuildFromCommandLine()
		{
			BuildRevolver();
			BuildEliteGrenadier();
		}

		// ------------------------------------------------------------------ helpers

		private static T CopyIfMissing<T>(string source, string target) where T : Object
		{
			if (!File.Exists(target) && !AssetDatabase.CopyAsset(source, target))
				Debug.LogError($"{Log} can't copy {source} → {target}");
			return AssetDatabase.LoadAssetAtPath<T>(target);
		}

		private static Material EliteMaterial()
		{
			var material = CopyIfMissing<Material>(GrenadierMaterialPath, EliteMaterialPath);
			var tint = new Color(1f, 0.5f, 0.5f, 1f);
			if (material.HasProperty("_BaseColor"))
				material.SetColor("_BaseColor", tint);
			if (material.HasProperty("_Color"))
				material.SetColor("_Color", tint);
			if (material.HasProperty("_EmissionColor"))
			{
				material.SetColor("_EmissionColor", new Color(0.55f, 0.04f, 0.02f, 1f));
				material.EnableKeyword("_EMISSION");
				material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
			}
			EditorUtility.SetDirty(material);
			return material;
		}

		// Prefab variant of the grenadier with the elite material on every renderer that used the grenadier one.
		private static GameObject ElitePrefab(Material material)
		{
			var source = AssetDatabase.LoadAssetAtPath<GameObject>(GrenadierPrefabPath);
			var baseMaterial = AssetDatabase.LoadAssetAtPath<Material>(GrenadierMaterialPath);
			var existing = AssetDatabase.LoadAssetAtPath<GameObject>(ElitePrefabPath);
			var instance = existing != null
				? (GameObject)PrefabUtility.InstantiatePrefab(existing)
				: (GameObject)PrefabUtility.InstantiatePrefab(source);
			try
			{
				instance.name = "GrenadierElite";
				int swapped = 0;
				foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
				{
					var materials = renderer.sharedMaterials;
					bool changed = false;
					for (int i = 0; i < materials.Length; i++)
					{
						if (materials[i] != baseMaterial)
							continue;
						materials[i] = material;
						changed = true;
						swapped++;
					}
					if (changed)
						renderer.sharedMaterials = materials;
				}
				if (swapped == 0 && existing == null)
					Debug.LogWarning($"{Log} no renderer uses {GrenadierMaterialPath}: the elite isn't red.");
				return PrefabUtility.SaveAsPrefabAsset(instance, ElitePrefabPath);
			}
			finally
			{
				Object.DestroyImmediate(instance);
			}
		}

		internal static void AddToArray(string holderPath, string field, Object item)
		{
			var holder = AssetDatabase.LoadAssetAtPath<ScriptableObject>(holderPath);
			var so = new SerializedObject(holder);
			var array = so.FindProperty(field);
			for (int i = 0; i < array.arraySize; i++)
				if (array.GetArrayElementAtIndex(i).objectReferenceValue == item)
					return;
			array.arraySize++;
			array.GetArrayElementAtIndex(array.arraySize - 1).objectReferenceValue = item;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(holder);
		}

		internal static void AddLoot(string mobPath, int lootType, string id, float chance)
		{
			var mob = AssetDatabase.LoadAssetAtPath<MobConfig>(mobPath);
			if (mob == null)
			{
				Debug.LogWarning($"{Log} {mobPath} not found");
				return;
			}
			var so = new SerializedObject(mob);
			var loots = so.FindProperty("_possibleLoots");
			for (int i = 0; i < loots.arraySize; i++)
			{
				var e = loots.GetArrayElementAtIndex(i);
				if (e.FindPropertyRelative("LootType").intValue == lootType && e.FindPropertyRelative("Id").stringValue == id)
					return;
			}
			loots.arraySize++;
			var entry = loots.GetArrayElementAtIndex(loots.arraySize - 1);
			entry.FindPropertyRelative("LootType").intValue = lootType;
			entry.FindPropertyRelative("Id").stringValue = id;
			entry.FindPropertyRelative("Count").intValue = 1;
			entry.FindPropertyRelative("Chance").floatValue = chance;
			entry.FindPropertyRelative("AmmoCaliber").intValue = 0;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(mob);
		}

		/// <summary>
		/// Adds <paramref name="mobId"/> to every spawn point of the level prefab that already spawns
		/// <paramref name="neighbourId"/> at <paramref name="neighbourStage"/>. Returns the number of points changed
		/// (0 when already there). Also used by MoldBlobBuilder.
		/// </summary>
		internal static int AddSpawns(string prefabPath, string mobId, string neighbourId, DifficultyLevel neighbourStage, float weight,
			params (DifficultyLevel level, float cooldown)[] presets)
		{
			if (!File.Exists(prefabPath))
			{
				Debug.LogWarning($"{Log} {prefabPath} not found");
				return 0;
			}
			var root = PrefabUtility.LoadPrefabContents(prefabPath);
			int changed = 0;
			try
			{
				foreach (var point in root.GetComponentsInChildren<SpawnPoint>(true))
				{
					var so = new SerializedObject(point);
					var configs = so.FindProperty("_spawnConfigs");
					bool hasNeighbour = false, hasElite = false;
					for (int i = 0; i < configs.arraySize; i++)
					{
						var c = configs.GetArrayElementAtIndex(i);
						string id = c.FindPropertyRelative("_mobId").stringValue;
						hasElite |= id == mobId;
						if (id != neighbourId)
							continue;
						var ps = c.FindPropertyRelative("_spawnPresets");
						for (int j = 0; j < ps.arraySize; j++)
							hasNeighbour |= ps.GetArrayElementAtIndex(j).FindPropertyRelative("DifficultyLevel").intValue == (int)neighbourStage;
					}
					if (!hasNeighbour || hasElite)
						continue;

					configs.arraySize++;
					var entry = configs.GetArrayElementAtIndex(configs.arraySize - 1);
					entry.FindPropertyRelative("_mobId").stringValue = mobId;
					entry.FindPropertyRelative("_weight").floatValue = weight;
					var list = entry.FindPropertyRelative("_spawnPresets");
					list.arraySize = presets.Length;
					for (int j = 0; j < presets.Length; j++)
					{
						var p = list.GetArrayElementAtIndex(j);
						p.FindPropertyRelative("DifficultyLevel").intValue = (int)presets[j].level;
						p.FindPropertyRelative("Cooldown").floatValue = presets[j].cooldown;
					}
					so.ApplyModifiedPropertiesWithoutUndo();
					changed++;
				}
				if (changed > 0)
					PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			return changed;
		}
	}
}
