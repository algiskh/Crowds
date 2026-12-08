using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Build Tick Nest — the tick nest: an immobile breathing mound of flesh with egg sacs (the blood
	/// blob's materials, MoldBlobBuilder.LumpySphere), a <see cref="Breakable"/> with a lot of HP (bullets, explosions,
	/// melee). Levels put tick spawn points around it for the stage that ends when it dies (BreakablesCleared with
	/// <see cref="Id"/>) and a key that appears where it stood. Registered in BreakableConfigHolder. Idempotent.
	/// See Docs/TickNestFeature.md.
	/// </summary>
	public static class TickNestBuilder
	{
		private const string Log = "[TickNest]";
		internal const string PrefabPath = "Assets/_Prefabs/Breakables/TickNest.prefab";
		internal const string ConfigPath = "Assets/_Data/Breakables/TickNest.asset";
		private const string HolderPath = "Assets/_Data/BreakableConfigHolder.asset";
		private const string MeshDir = "Assets/_Prefabs/Props/Meshes";
		private const string FleshMatPath = "Assets/Model/BloodBlob/BloodBlob.mat";
		private const string SacMatPath = "Assets/Model/BloodBlob/BloodBlob_Meat.mat";
		internal const string Id = "tick_nest";
		internal const float MaxHealth = 3000f;
		internal const float Radius = 1.7f; // footprint half size: spawn points go outside it

		[MenuItem("Tools/Crowds/Build Tick Nest")]
		public static void BuildMenu()
		{
			Build();
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} Built {PrefabPath} + {ConfigPath} ({MaxHealth} HP).");
		}

		internal static GameObject Build()
		{
			EnsureFolder(MeshDir);
			EnsureFolder("Assets/_Prefabs/Breakables");
			var flesh = AssetDatabase.LoadAssetAtPath<Material>(FleshMatPath);
			var sac = AssetDatabase.LoadAssetAtPath<Material>(SacMatPath);
			if (flesh == null || sac == null)
				Debug.LogWarning($"{Log} Blood blob materials not found: run Tools ▸ Crowds ▸ Build Blood Blob first.");

			var mound = SuburbBuilder.SaveMesh(MoldBlobBuilder.LumpySphere(1f, 3, 41), $"{MeshDir}/TickNest_Mound.asset");
			var sacMesh = SuburbBuilder.SaveMesh(MoldBlobBuilder.LumpySphere(1f, 2, 7), $"{MeshDir}/TickNest_Sac.asset");
			var config = LoadOrCreate<BreakableConfig>(ConfigPath);
			var prefab = SavePrefab(PrefabPath, root =>
			{
				var intact = Child(root.transform, "Intact").gameObject;
				var body = Part(intact.transform, "Mound", mound, flesh, new Vector3(0f, 0.25f, 0f), new Vector3(1.6f, 1.15f, 1.5f), true);
				// Egg sacs half sunk around the base and two up the flank.
				var rng = new System.Random(5);
				for (int i = 0; i < 9; i++)
				{
					float a = i * Mathf.PI * 2f / 9f + (float)rng.NextDouble() * 0.4f;
					float r = 1.25f + (float)rng.NextDouble() * 0.35f;
					float s = 0.28f + (float)rng.NextDouble() * 0.2f;
					float y = i % 4 == 0 ? 0.75f : 0.12f;
					if (i % 4 == 0) r *= 0.75f;
					Part(intact.transform, $"Sac_{i}", sacMesh, sac, new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r),
						new Vector3(s, s * 0.85f, s), false);
				}
				var pulse = intact.AddComponent<TickNestPulse>();
				SetField(pulse, "_target", body.transform);

				var debris = Child(root.transform, "Debris").gameObject;
				Part(debris.transform, "Remains", mound, flesh, new Vector3(0f, -0.05f, 0f), new Vector3(1.7f, 0.25f, 1.6f), false);
				debris.SetActive(false);

				var burst = Child(root.transform, "Burst");
				burst.localPosition = new Vector3(0f, 1.0f, 0f);
				var left = Child(root.transform, "BurstL");
				left.localPosition = new Vector3(-0.9f, 0.6f, 0.4f);
				var right = Child(root.transform, "BurstR");
				right.localPosition = new Vector3(0.8f, 0.5f, -0.5f);

				var size = new Vector3(Radius * 2f, 1.6f, Radius * 2f);
				var collider = root.AddComponent<BoxCollider>();
				collider.center = new Vector3(0f, size.y * 0.5f, 0f);
				collider.size = size;
				root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
				var obstacle = root.AddComponent<NavMeshObstacle>();
				obstacle.shape = NavMeshObstacleShape.Box;
				obstacle.center = collider.center;
				obstacle.size = size;
				obstacle.carving = true;
				obstacle.carveOnlyStationary = true;

				var breakable = root.AddComponent<Breakable>();
				SetField(breakable, "_config", config);
				SetField(breakable, "_collider", collider);
				SetField(breakable, "_obstacle", obstacle);
				SetField(breakable, "_intactVisual", intact);
				SetField(breakable, "_debrisVisual", debris);
				SetField(breakable, "_effectPoints", new[] { burst, left, right });
			});

			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = Id;
			so.FindProperty("_prefab").objectReferenceValue = prefab != null ? prefab.GetComponent<Breakable>() : null;
			so.FindProperty("_maxHealth").floatValue = MaxHealth;
			so.FindProperty("_damageableBy").intValue =
				(int)(BreakableDamageSources.Bullet | BreakableDamageSources.Explosion | BreakableDamageSources.Melee);
			so.FindProperty("_hitEffectId").stringValue = "blood";
			so.FindProperty("_hitEffectHeight").floatValue = 0.9f;
			var effects = so.FindProperty("_destructionEffects");
			effects.arraySize = 3;
			Effect(effects.GetArrayElementAtIndex(0), "zombie_dead_fatman", 0f, 0);
			Effect(effects.GetArrayElementAtIndex(1), "zombie_dead_poison", 0.15f, 1);
			Effect(effects.GetArrayElementAtIndex(2), "zombie_dead_fatman", 0.3f, 2);
			so.FindProperty("_damageOnDestruction").boolValue = false;
			so.FindProperty("_lootCount").intValue = 0; // the reward is the key (+ the level's stage loot)
			so.FindProperty("_afterDestruction").enumValueIndex = (int)AfterDestruction.Debris;
			so.FindProperty("_debrisKeepsObstacle").boolValue = false;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);

			var holder = AssetDatabase.LoadAssetAtPath<BreakableConfigHolder>(HolderPath);
			if (holder != null)
			{
				var hso = new SerializedObject(holder);
				var list = hso.FindProperty("_configs");
				bool found = false;
				for (int i = 0; i < list.arraySize; i++)
					found |= list.GetArrayElementAtIndex(i).objectReferenceValue == config;
				if (!found)
				{
					list.arraySize++;
					list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = config;
					hso.ApplyModifiedPropertiesWithoutUndo();
					EditorUtility.SetDirty(holder);
				}
			}
			return prefab;
		}

		private static void Effect(SerializedProperty fx, string id, float delay, int point)
		{
			fx.FindPropertyRelative("EffectId").stringValue = id;
			fx.FindPropertyRelative("Delay").floatValue = delay;
			fx.FindPropertyRelative("PointIndex").intValue = point;
		}

		private static GameObject Part(Transform parent, string name, Mesh mesh, Material material, Vector3 position, Vector3 scale,
			bool shadows)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.transform.localPosition = position;
			go.transform.localScale = scale;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = material;
			r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
			r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
			return go;
		}
	}
}
