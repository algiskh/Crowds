using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Content ▸ Build Tick Nest — the tick nest: an immobile breathing mound of flesh with egg sacs (the blood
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
		private const string PuddlePath = "Assets/_Prefabs/Props/BloodTrail.prefab";
		private const string BroodPath = "Assets/_Data/Mobs/BloodBlob.asset";
		internal const string Id = "tick_nest";
		internal const float MaxHealth = 5000f;
		internal const float Radius = 1.7f; // footprint half size: spawn points go outside it
		internal const string BossName = "Гнездо клещей";
		private const float TentacleRoot = 0.9f; // tentacle pivot above the floor, inside the mound
		private const string TelegraphDir = "Assets/_Materials/Fx";
		private const string TelegraphTexPath = TelegraphDir + "/TentacleTelegraph.png";
		private const string TelegraphMatPath = TelegraphDir + "/TentacleTelegraph.mat";

		[MenuItem("Tools/Crowds/Content/Build Tick Nest")]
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
				Debug.LogWarning($"{Log} Blood blob materials not found: run Tools ▸ Crowds ▸ Content ▸ Build Blood Blob first.");

			var puddle = AssetDatabase.LoadAssetAtPath<MoldTrail>(PuddlePath);
			var brood = AssetDatabase.LoadAssetAtPath<MoldBlobConfig>(BroodPath);
			if (puddle == null || brood == null)
				Debug.LogWarning($"{Log} Blood blob / its trail not found: run Tools ▸ Crowds ▸ Content ▸ Build Blood Blob first.");

			var mound = SuburbBuilder.SaveMesh(MoldBlobBuilder.LumpySphere(1f, 3, 41), $"{MeshDir}/TickNest_Mound.asset");
			var sacMesh = SuburbBuilder.SaveMesh(MoldBlobBuilder.LumpySphere(1f, 2, 7), $"{MeshDir}/TickNest_Sac.asset");
			var config = LoadOrCreate<BreakableConfig>(ConfigPath);
			var stripMesh = SuburbBuilder.SaveMesh(StripMesh(), $"{MeshDir}/TentacleTelegraph_Strip.asset");
			var telegraphMat = TelegraphMaterial();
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

				// Boss: name on the top bar + a tentacle that slams toward the player (BossSystem, Docs/BossFeature.md).
				var tentacleGo = new GameObject("Tentacle");
				tentacleGo.transform.SetParent(root.transform, false);
				tentacleGo.transform.localPosition = new Vector3(0f, TentacleRoot, 0f);
				var tentacleFilter = tentacleGo.AddComponent<MeshFilter>();
				var tentacleRenderer = tentacleGo.AddComponent<MeshRenderer>();
				tentacleRenderer.sharedMaterial = sac;
				tentacleRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				tentacleRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				var tentacle = tentacleGo.AddComponent<BossTentacle>();

				var telegraph = Child(root.transform, "TentacleTelegraph");
				var telegraphRenderer = Strip(telegraph.gameObject, stripMesh, telegraphMat);
				var fill = Child(telegraph, "Fill");
				fill.localPosition = new Vector3(0f, 0.005f, 0f);
				var fillRenderer = Strip(fill.gameObject, stripMesh, telegraphMat);
				telegraph.gameObject.SetActive(false);

				SetField(tentacle, "_meshFilter", tentacleFilter);
				SetField(tentacle, "_baseHeight", TentacleRoot);
				SetField(tentacle, "_puddle", puddle);
				SetField(tentacle, "_telegraph", telegraph);
				SetField(tentacle, "_telegraphRenderer", telegraphRenderer);
				SetField(tentacle, "_telegraphFill", fill);
				SetField(tentacle, "_telegraphFillRenderer", fillRenderer);

				var boss = root.AddComponent<Boss>();
				SetField(boss, "_displayName", BossName);
				SetField(boss, "_engageRadius", 17f);
				SetField(boss, "_brood", brood); // from half health
				SetField(boss, "_tentacles", new[] { tentacle });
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

		// Unit ground strip for the tentacle telegraph: x ±0.5, z 0..1 (root → tip), facing up.
		private static Mesh StripMesh()
		{
			var mesh = new Mesh { name = "TentacleTelegraph_Strip" };
			mesh.vertices = new[]
			{
				new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0f, 1f), new Vector3(0.5f, 0f, 1f),
			};
			mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
			mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
			mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
			mesh.RecalculateBounds();
			return mesh;
		}

		private static MeshRenderer Strip(GameObject go, Mesh mesh, Material material)
		{
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = material;
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.receiveShadows = false;
			r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
			return r;
		}

		// White strip texture (tinted by _BaseColor at runtime): bright edges, a faint body, chevrons toward the tip,
		// soft ends. Unlit transparent material like the tick's target ring.
		private static Material TelegraphMaterial()
		{
			EnsureFolder(TelegraphDir);
			const int w = 64, h = 256;
			var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
			var pixels = new Color32[w * h];
			for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
				float edge = Mathf.Abs(u - 0.5f) * 2f; // 0 centre → 1 edge
				float a = 0.28f;
				if (edge > 0.82f)
					a = Mathf.Lerp(1f, 0.6f, (edge - 0.82f) / 0.18f);
				float chevron = Mathf.Repeat(v * 6f - edge * 0.9f, 1f);
				if (edge <= 0.82f && chevron < 0.16f)
					a = 0.75f;
				a *= Mathf.Clamp01(v / 0.04f) * Mathf.Clamp01((1f - v) / 0.08f);
				pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
			}
			tex.SetPixels32(pixels);
			tex.Apply();
			System.IO.File.WriteAllBytes(TelegraphTexPath, tex.EncodeToPNG());
			Object.DestroyImmediate(tex);
			AssetDatabase.ImportAsset(TelegraphTexPath, ImportAssetOptions.ForceSynchronousImport);
			var importer = (TextureImporter)AssetImporter.GetAtPath(TelegraphTexPath);
			importer.textureType = TextureImporterType.Default;
			importer.alphaIsTransparency = true;
			importer.alphaSource = TextureImporterAlphaSource.FromInput;
			importer.wrapMode = TextureWrapMode.Clamp;
			importer.mipmapEnabled = true;
			importer.SaveAndReimport();
			var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TelegraphTexPath);

			var material = AssetDatabase.LoadAssetAtPath<Material>(TelegraphMatPath);
			if (material == null)
			{
				material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
				AssetDatabase.CreateAsset(material, TelegraphMatPath);
			}
			material.SetTexture("_BaseMap", texture);
			material.SetColor("_BaseColor", new Color(1f, 0.2f, 0.25f, 0.6f));
			material.SetFloat("_Surface", 1f);
			material.SetFloat("_Blend", 0f);
			material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
			material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
			material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
			material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
			material.SetFloat("_ZWrite", 0f);
			material.SetFloat("_Cull", 2f);
			material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
			material.SetOverrideTag("RenderType", "Transparent");
			material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 40;
			EditorUtility.SetDirty(material);
			return material;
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
