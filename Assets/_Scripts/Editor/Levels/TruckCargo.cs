using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Loot crates in the pickups' beds — Tools ▸ Crowds ▸ Level Tools ▸ Load Pickup Cargo. Builds the breakable
	/// <see cref="PrefabPath"/> (config id "truck_cargo": two wooden crates and a small one, one mesh, the regular Crate
	/// material) and puts it as a "TruckCargo" child into the standing Pickup_* / PickupOld_* of <see cref="Levels"/>. The truck
	/// itself stays solid; the crates break from shots, blasts and strikes and drop their loot beside it (Breakable._onVehicle).
	/// Safe to re-run; the level builders call <see cref="Apply"/> last. See Docs/VehiclesFeature.md ▸ Cargo.
	/// </summary>
	public static class TruckCargo
	{
		private const string Log = "[TruckCargo]";
		internal const string PrefabPath = "Assets/_Prefabs/Breakables/TruckCargo.prefab";
		private const string ConfigPath = "Assets/_Data/Breakables/TruckCargo.asset";
		private const string HolderPath = "Assets/_Data/BreakableConfigHolder.asset";
		private const string MeshPath = "Assets/_Prefabs/Props/Meshes/TruckCargo.asset";
		private const string CrateMaterialPath = "Assets/_Materials/Crate.mat";
		private const string ChildName = "TruckCargo";
		private const string Folder = "Assets/_Prefabs/Levels/";
		private const int LootCount = 2;

		// Level → every N-th pickup is loaded (Every), only plain supplies (Basic: the tutorial).
		private static readonly (string Level, int Every, bool Basic)[] Levels =
		{
			("Level_00_Tunnel", 2, true), ("Level_01", 1, false), ("Level_S_NightScroll", 1, false), ("Level_01b_TrailerPark", 1, false),
			("Level_04_CulDeSac", 1, false), ("Level_05_Backyards", 1, false), ("Level_08_ColdStorage", 2, false),
			("Level_09_MainStreet", 1, false), ("Level_10_Curfew", 1, false), ("Level_S_Dinery", 3, false), (DineryLevelBuilder.StoryName, 2, true),
		};

		// Pickup prefab → the bed's tail end on its floor, in the truck's frame (VehicleBuilder.BedInside, PickupFrontZ shift).
		private static readonly Dictionary<string, Vector3> Beds = new()
		{
			["Pickup_Teal"] = new(0f, 0.5f, -2.93f), ["Pickup_Red"] = new(0f, 0.5f, -2.93f),
			["PickupOld_Teal"] = new(0f, 0.74f, -2.86f), ["PickupOld_Rust"] = new(0f, 0.74f, -2.86f),
		};

		[MenuItem("Tools/Crowds/Level Tools/Load Pickup Cargo")]
		public static void ApplyAll()
		{
			BuildPrefab();
			foreach (var level in Levels)
				Load($"{Folder}{level.Level}.prefab", level.Every, level.Basic);
			AssetDatabase.SaveAssets();
		}

		/// <summary>For the level builders: loads the pickups of one rebuilt level prefab (no-op for other levels).</summary>
		internal static void Apply(string prefabPath)
		{
			foreach (var level in Levels)
				if ($"{Folder}{level.Level}.prefab" == prefabPath)
					Load(prefabPath, level.Every, level.Basic);
		}

		private static void Load(string path, int every, bool basic)
		{
			var cargo = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
			if (cargo == null)
				cargo = BuildPrefab();
			if (cargo == null || AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
			{
				Debug.LogWarning($"{Log} {path} or the cargo prefab not found — skipped.");
				return;
			}
			var root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				int trucks = 0, loaded = 0;
				foreach (var blocker in root.GetComponentsInChildren<BulletBlocker>(true))
				{
					var truck = blocker.transform;
					var source = PrefabUtility.GetCorrespondingObjectFromSource(truck.gameObject);
					if (source == null || !Beds.TryGetValue(source.transform.root.name, out var bed))
						continue;
					var old = truck.Find(ChildName);
					if (old != null)
						Object.DestroyImmediate(old.gameObject);
					if (truck.up.y < 0.97f) // overturned
						continue;
					if (trucks++ % every != 0)
						continue;
					var go = (GameObject)PrefabUtility.InstantiatePrefab(cargo, truck);
					go.name = ChildName;
					go.transform.SetLocalPositionAndRotation(bed, Quaternion.identity);
					if (basic)
					{
						var so = new SerializedObject(go.GetComponent<Breakable>());
						so.FindProperty("_overrideLoot").boolValue = true;
						so.FindProperty("_lootCount").intValue = LootCount;
						SetLoot(so.FindProperty("_lootTable"), Roll(Ammo(Caliber.Mm9, 30), 0.7f), Roll(Health(20), 0.3f));
						so.ApplyModifiedPropertiesWithoutUndo();
					}
					loaded++;
				}
				PrefabUtility.SaveAsPrefabAsset(root, path);
				Debug.Log($"{Log} {root.name}: {loaded} of {trucks} standing pickup(s) loaded.");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		// ================================================================== prefab

		private static GameObject BuildPrefab()
		{
			EnsureFolder("Assets/_Prefabs/Props/Meshes");
			var config = LoadOrCreate<BreakableConfig>(ConfigPath);
			var mesh = SuburbBuilder.SaveMesh(BuildMesh(), MeshPath);
			var material = AssetDatabase.LoadAssetAtPath<Material>(CrateMaterialPath);
			var prefab = SavePrefab(PrefabPath, root =>
			{
				var intact = new GameObject("Intact");
				intact.transform.SetParent(root.transform, false);
				intact.AddComponent<MeshFilter>().sharedMesh = mesh;
				var r = intact.AddComponent<MeshRenderer>();
				r.sharedMaterial = material;
				r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				var burst = Child(root.transform, "Burst");
				burst.localPosition = new Vector3(0f, 0.5f, 0.8f);

				// Sticks out of the truck's bullet blocker (±1.03, tail 0.15 m behind the bed) on both sides and behind, so a
				// shot at the bed meets the cargo first; from the cab's side the truck still covers it.
				var collider = root.AddComponent<BoxCollider>();
				collider.center = new Vector3(0f, 0.2f, 0.6f);
				collider.size = new Vector3(2.4f, 1.9f, 1.9f);
				root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var breakable = root.AddComponent<Breakable>();
				SetField(breakable, "_config", config);
				SetField(breakable, "_collider", collider);
				SetField(breakable, "_onVehicle", true);
				SetField(breakable, "_intactVisual", intact);
				SetField(breakable, "_effectPoints", new[] { burst });
			});

			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = "truck_cargo";
			so.FindProperty("_prefab").objectReferenceValue = prefab != null ? prefab.GetComponent<Breakable>() : null;
			so.FindProperty("_maxHealth").floatValue = 100f;
			so.FindProperty("_damageableBy").intValue =
				(int)(BreakableDamageSources.Bullet | BreakableDamageSources.Explosion | BreakableDamageSources.Melee);
			so.FindProperty("_hitEffectId").stringValue = "box_hit";
			so.FindProperty("_hitEffectHeight").floatValue = 0.6f;
			var effects = so.FindProperty("_destructionEffects");
			effects.arraySize = 1;
			var fx = effects.GetArrayElementAtIndex(0);
			fx.FindPropertyRelative("EffectId").stringValue = "box_break";
			fx.FindPropertyRelative("Delay").floatValue = 0f;
			fx.FindPropertyRelative("PointIndex").intValue = 0;
			// No guns: which ones a level gives is up to the level.
			SetLoot(so.FindProperty("_lootTable"), Roll(Ammo(Caliber.None, 40), 0.45f), Roll(Health(25), 0.25f), Roll(Grenade(), 0.15f),
				Roll(Bonus("shield"), 0.08f), Roll(Bonus("speedup"), 0.07f));
			so.FindProperty("_lootCount").intValue = LootCount;
			so.FindProperty("_lootSpread").floatValue = 1f;
			so.FindProperty("_afterDestruction").enumValueIndex = (int)AfterDestruction.Vanish;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);

			var holder = AssetDatabase.LoadAssetAtPath<BreakableConfigHolder>(HolderPath);
			var list = new SerializedObject(holder);
			var configs = list.FindProperty("_configs");
			bool known = false;
			for (int i = 0; i < configs.arraySize; i++)
				known |= configs.GetArrayElementAtIndex(i).objectReferenceValue == config;
			if (!known)
			{
				configs.arraySize++;
				configs.GetArrayElementAtIndex(configs.arraySize - 1).objectReferenceValue = config;
				list.ApplyModifiedPropertiesWithoutUndo();
			}
			return prefab;
		}

		private static PossibleLoot Roll(PossibleLoot loot, float chance)
		{
			loot.Chance = chance;
			return loot;
		}

		private static void SetLoot(SerializedProperty table, params PossibleLoot[] loot)
		{
			table.arraySize = loot.Length;
			for (int i = 0; i < loot.Length; i++)
			{
				var e = table.GetArrayElementAtIndex(i);
				e.FindPropertyRelative("LootType").intValue = (int)loot[i].LootType;
				e.FindPropertyRelative("Id").stringValue = loot[i].Id ?? string.Empty;
				e.FindPropertyRelative("Count").intValue = loot[i].Count;
				e.FindPropertyRelative("Chance").floatValue = loot[i].Chance;
				e.FindPropertyRelative("AmmoCaliber").intValue = (int)loot[i].AmmoCaliber;
			}
		}

		// Origin = the tail end of the bed's floor, the load lies along +Z.
		private static Mesh BuildMesh()
		{
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			void Crate(float x, float y, float z, float size, float yaw)
			{
				var m = Matrix4x4.TRS(new Vector3(x, y + size * 0.5f, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one * size);
				foreach (var n in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, Vector3.up })
				{
					var up = n == Vector3.up ? Vector3.forward : Vector3.up;
					var right = Vector3.Cross(up, n);
					int s = v.Count;
					foreach (var (a, b) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) })
					{
						v.Add(m.MultiplyPoint3x4((n - right * a + up * b) * 0.5f));
						uv.Add(new Vector2(a * 0.5f + 0.5f, b * 0.5f + 0.5f));
					}
					// Clockwise seen from outside.
					t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
				}
			}
			Crate(-0.4f, 0f, 0.62f, 0.76f, 4f);
			Crate(0.4f, 0f, 0.95f, 0.72f, -7f);
			Crate(-0.1f, 0.76f, 0.75f, 0.5f, 24f);
			var mesh = new Mesh { name = "TruckCargo" };
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateNormals();
			mesh.RecalculateTangents();
			mesh.RecalculateBounds();
			return mesh;
		}
	}
}
