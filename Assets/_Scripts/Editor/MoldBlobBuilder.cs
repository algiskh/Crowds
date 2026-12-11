using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Bone-less blob mobs (Docs/MoldBlobFeature.md), two variants on the same code:
	/// - Tools ▸ Crowds ▸ Content ▸ Build Mold Blob: green mold ball with a jar lid and a hose stuck in it, toxic trail (slow +
	///   light poison), MoldBlob splits into 2 MoldBlobSmall that pop into gas; spawns on Dinery (from level2) and Night
	///   Street (sewer hatches, level9);
	/// - Tools ▸ Crowds ▸ Content ▸ Build Blood Blob: red clotted ball with a meat chunk and a bone, red trail (slow only),
	///   BloodBlob → 2 BloodBlobSmall; no level spawns — it rises from blood pools (BloodPoolSettings.Blob on the
	///   DecalsConfigHolder).
	/// Each generates the lumpy ball mesh (noise-displaced icosphere + spots + junk, merged by PartsMerger), a mottled
	/// texture, the trail puddle texture/material/prefab, the mob prefab (from Mob.prefab: Body ▸ Ball instead of the
	/// skinned model, sphere collider), configs, MobConfigHolder entries; both import the squelch sound
	/// (ArtSource/Sounds/blob_sound.mp3 → SoundHolder "blob_squelch"). Idempotent.
	/// </summary>
	public static class MoldBlobBuilder
	{
		private const string Log = "[MoldBlob]";
		internal const string BigId = "MoldBlob";
		internal const string SmallId = "MoldBlobSmall";
		internal const string BloodBigId = "BloodBlob";
		internal const string BloodSmallId = "BloodBlobSmall";

		private const string MobTemplatePath = "Assets/_Prefabs/Mobs/Mob.prefab";
		private const string MobHolderPath = "Assets/_Data/MobConfigHolder.asset";
		private const string SoundHolderPath = "Assets/_Data/SoundHolder.asset";
		private const string DineryPrefab = "Assets/_Prefabs/Levels/Level_S_Dinery.prefab";
		private const string NightPrefab = "Assets/_Prefabs/Levels/Level_S_NightScroll.prefab";
		private const string SoundSource = "ArtSource/Sounds/blob_sound.mp3";
		private const string SoundPath = "Assets/_Sounds/blob_squelch.mp3";
		internal const string SoundId = "blob_squelch";

		private const float Radius = 0.55f; // ball radius at scale 1 (MoldBlobConfig.BodyRadius)
		private const int LootAmmo = 0, LootHealth = 1, LootGrenade = 3;

		private enum Junk { Mold, Meat }

		private sealed class Variant
		{
			public string Name;               // asset prefix: MoldBlob / BloodBlob
			public string TrailName;          // MoldTrail / BloodTrail
			public string BigId, SmallId;
			public int Seed;
			public Color Base, Rot, Fuzz, Emission;
			public float Smoothness;
			public Color Spot, SpotEmission;
			public float SpotSmoothness;
			public Color TrailCentre, TrailRim, TrailSpeck;
			public Junk Junk;
			public bool Toxic;
			public string DeathEffect;
			public (float health, float speed, float damage) Big, Small;
			public float SmallGasRadius;

			public string Folder => $"Assets/Model/{Name}";
			public string Prefab => $"Assets/_Prefabs/Mobs/{Name}.prefab";
			public string TrailPrefab => $"Assets/_Prefabs/Props/{TrailName}.prefab";
			public string BigConfig => $"Assets/_Data/Mobs/{BigId}.asset";
			public string SmallConfig => $"Assets/_Data/Mobs/{SmallId}.asset";
		}

		private static readonly Variant Mold = new()
		{
			Name = "MoldBlob", TrailName = "MoldTrail", BigId = BigId, SmallId = SmallId, Seed = 7,
			Base = new Color(0.22f, 0.27f, 0.11f), Rot = new Color(0.17f, 0.12f, 0.06f), Fuzz = new Color(0.58f, 0.62f, 0.34f),
			Emission = new Color(0.03f, 0.06f, 0.01f), Smoothness = 0.5f,
			Spot = new Color(0.78f, 0.86f, 0.42f), SpotEmission = new Color(0.12f, 0.16f, 0.02f), SpotSmoothness = 0.3f,
			TrailCentre = new Color(0.5f, 0.75f, 0.14f), TrailRim = new Color(0.26f, 0.38f, 0.07f),
			TrailSpeck = new Color(0.78f, 0.92f, 0.35f),
			Junk = Junk.Mold, Toxic = true, DeathEffect = "zombie_dead_poison",
			Big = (240f, 2.2f, 12f), Small = (70f, 3.4f, 6f), SmallGasRadius = 1.6f,
		};

		private static readonly Variant Blood = new()
		{
			Name = "BloodBlob", TrailName = "BloodTrail", BigId = BloodBigId, SmallId = BloodSmallId, Seed = 23,
			Base = new Color(0.36f, 0.04f, 0.04f), Rot = new Color(0.16f, 0.01f, 0.02f), Fuzz = new Color(0.62f, 0.16f, 0.13f),
			Emission = new Color(0.06f, 0.0f, 0.0f), Smoothness = 0.72f,
			Spot = new Color(0.22f, 0.02f, 0.03f), SpotEmission = Color.black, SpotSmoothness = 0.85f, // dark clots
			TrailCentre = new Color(0.55f, 0.03f, 0.03f), TrailRim = new Color(0.28f, 0.0f, 0.01f),
			TrailSpeck = new Color(0.7f, 0.1f, 0.08f),
			Junk = Junk.Meat, Toxic = false, DeathEffect = "zombie_dead",
			Big = (200f, 2.4f, 10f), Small = (60f, 3.6f, 5f), SmallGasRadius = 1.2f,
		};

		[MenuItem("Tools/Crowds/Content/Build Mold Blob")]
		public static void Build()
		{
			var (big, _) = BuildVariant(Mold);

			// Spawns: Dinery from stage 2 (next to SlowStrong), Night Street from the sewer hatches of the endless stage.
			int dinery = EliteGrenadierRevolverBuilder.AddSpawns(DineryPrefab, BigId, "SlowStrong", DifficultyLevel.level2,
				0.5f, (DifficultyLevel.level2, 18f), (DifficultyLevel.level3, 14f), (DifficultyLevel.level4, 12f),
				(DifficultyLevel.level5, 10f), (DifficultyLevel.level6, 9f), (DifficultyLevel.level7, 7f));
			int night = EliteGrenadierRevolverBuilder.AddSpawns(NightPrefab, BigId, "ToxicHelmet", DifficultyLevel.level9,
				0.6f, (DifficultyLevel.level9, 10f));
			Debug.Log($"{Log} {big.Id} + {SmallId} built; spawns: Dinery {dinery}, Night Street {night} points.");
		}

		[MenuItem("Tools/Crowds/Content/Build Blood Blob")]
		public static void BuildBlood()
		{
			var (big, _) = BuildVariant(Blood);

			// Rises from blood pools: every DecalsConfigHolder's BloodPoolSettings.Blob.
			int holders = 0;
			foreach (var guid in AssetDatabase.FindAssets("t:DecalsConfigHolder"))
			{
				var holder = AssetDatabase.LoadAssetAtPath<DecalsConfigHolder>(AssetDatabase.GUIDToAssetPath(guid));
				var so = new SerializedObject(holder);
				so.FindProperty("_bloodPool").FindPropertyRelative("Blob").objectReferenceValue = big;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(holder);
				holders++;
			}
			AssetDatabase.SaveAssets();
			Debug.Log($"{Log} {BloodBigId} + {BloodSmallId} built; assigned to {holders} blood pool setting(s).");
		}

		/// <summary>Batch mode: -executeMethod Crowds.EditorTools.MoldBlobBuilder.BuildFromCommandLine</summary>
		public static void BuildFromCommandLine()
		{
			Build();
			BuildBlood();
		}

		private static (MoldBlobConfig big, MoldBlobConfig small) BuildVariant(Variant v)
		{
			if (!AssetDatabase.IsValidFolder(v.Folder))
				AssetDatabase.CreateFolder("Assets/Model", v.Name);
			ImportSound();

			var bodyTex = SaveTexture($"{v.Folder}/{v.Name}_Albedo.png", BodyTexture(v, 256), TextureWrapMode.Repeat, alpha: false);
			var trailTex = SaveTexture($"{v.Folder}/{v.TrailName}.png", TrailTexture(v, 128), TextureWrapMode.Clamp, alpha: true);

			var body = LitMaterial($"{v.Folder}/{v.Name}.mat", Color.white, bodyTex, v.Smoothness, 0f, v.Emission);
			var spots = LitMaterial($"{v.Folder}/{v.Name}_Spots.mat", v.Spot, null, v.SpotSmoothness, 0f, v.SpotEmission);
			var junkA = v.Junk == Junk.Mold
				? LitMaterial($"{v.Folder}/{v.Name}_Lid.mat", new Color(0.62f, 0.6f, 0.55f), null, 0.55f, 0.85f, Color.black)
				: LitMaterial($"{v.Folder}/{v.Name}_Meat.mat", new Color(0.86f, 0.42f, 0.42f), null, 0.6f, 0f, Color.black);
			var junkB = v.Junk == Junk.Mold
				? LitMaterial($"{v.Folder}/{v.Name}_Hose.mat", new Color(0.85f, 0.32f, 0.12f), null, 0.4f, 0f, Color.black)
				: LitMaterial($"{v.Folder}/{v.Name}_Bone.mat", new Color(0.88f, 0.84f, 0.72f), null, 0.35f, 0f, Color.black);
			var trailMat = TrailMaterial($"{v.Folder}/{v.TrailName}.mat", trailTex);

			var trail = TrailPrefab(v, trailMat);
			var prefab = BlobPrefab(v, body, spots, junkA, junkB);

			var small = Config(v, v.SmallConfig, v.SmallId, prefab, trail, v.Small, scale: 0.65f, hitRadius: 0.55f,
				wobble: 0.18f, stride: 0.8f, splitInto: null, popGas: true);
			var big = Config(v, v.BigConfig, v.BigId, prefab, trail, v.Big, scale: 1.3f, hitRadius: 0.9f,
				wobble: 0.14f, stride: 1.2f, splitInto: small, popGas: false);
			EliteGrenadierRevolverBuilder.AddLoot(v.BigConfig, LootAmmo, "", 0.35f);
			EliteGrenadierRevolverBuilder.AddLoot(v.BigConfig, LootHealth, "", 0.08f);
			EliteGrenadierRevolverBuilder.AddLoot(v.BigConfig, LootGrenade, "Grenade", 0.05f);
			EliteGrenadierRevolverBuilder.AddLoot(v.SmallConfig, LootAmmo, "", 0.15f);
			SetLootCount(v.BigConfig, LootAmmo, 10);
			SetLootCount(v.BigConfig, LootHealth, 15);
			SetLootCount(v.SmallConfig, LootAmmo, 5);

			EliteGrenadierRevolverBuilder.AddToArray(MobHolderPath, "_mobConfigs", big);
			EliteGrenadierRevolverBuilder.AddToArray(MobHolderPath, "_mobConfigs", small);
			AssetDatabase.SaveAssets();
			return (big, small);
		}

		// ------------------------------------------------------------------ sound

		// ArtSource/Sounds/blob_sound.mp3 → Assets/_Sounds/blob_squelch.mp3 + SoundHolder entry "blob_squelch".
		private static void ImportSound()
		{
			if (!File.Exists(SoundPath))
			{
				if (!File.Exists(SoundSource))
				{
					Debug.LogWarning($"{Log} {SoundSource} not found: blobs are silent.");
					return;
				}
				File.Copy(SoundSource, SoundPath);
				AssetDatabase.ImportAsset(SoundPath);
			}
			var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPath);
			var holder = AssetDatabase.LoadAssetAtPath<SoundHolder>(SoundHolderPath);
			if (clip == null || holder == null)
				return;
			var so = new SerializedObject(holder);
			var list = so.FindProperty("_audioWrappers");
			SerializedProperty entry = null;
			for (int i = 0; i < list.arraySize && entry == null; i++)
				if (list.GetArrayElementAtIndex(i).FindPropertyRelative("Id").stringValue == SoundId)
					entry = list.GetArrayElementAtIndex(i);
			if (entry == null)
			{
				list.arraySize++;
				entry = list.GetArrayElementAtIndex(list.arraySize - 1);
				entry.FindPropertyRelative("Id").stringValue = SoundId;
			}
			entry.FindPropertyRelative("Clip").objectReferenceValue = clip;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(holder);
		}

		// ------------------------------------------------------------------ configs

		private static MoldBlobConfig Config(Variant v, string path, string id, GameObject prefab, MoldTrail trail,
			(float health, float speed, float damage) stats, float scale, float hitRadius, float wobble, float stride,
			MoldBlobConfig splitInto, bool popGas)
		{
			var config = AssetDatabase.LoadAssetAtPath<MoldBlobConfig>(path);
			if (config == null)
			{
				config = ScriptableObject.CreateInstance<MoldBlobConfig>();
				AssetDatabase.CreateAsset(config, path);
			}
			var so = new SerializedObject(config);
			so.FindProperty("_id").stringValue = id;
			so.FindProperty("_health").floatValue = stats.health;
			so.FindProperty("_speed").floatValue = stats.speed;
			so.FindProperty("_damage").floatValue = stats.damage;
			so.FindProperty("_collisionRadius").floatValue = hitRadius;
			so.FindProperty("_hitCooldown").floatValue = 0.6f;
			so.FindProperty("_prefab").objectReferenceValue = prefab.GetComponent<Mob>();
			so.FindProperty("_targetType").intValue = 1; // like the other mobs (player)
			so.FindProperty("_deathEffectId").stringValue = v.DeathEffect;
			so.FindProperty("_crowdLibrary").objectReferenceValue = null;
			so.FindProperty("_headwear").objectReferenceValue = null;
			so.FindProperty("_deathAnimationTime").floatValue = 0f;
			so.FindProperty("_scale").floatValue = scale;
			so.FindProperty("_tint").colorValue = Color.white;
			so.FindProperty("_bodyRadius").floatValue = Radius;
			so.FindProperty("_wobble").floatValue = wobble;
			so.FindProperty("_stride").floatValue = stride;
			so.FindProperty("_trail").objectReferenceValue = trail;
			so.FindProperty("_trailInterval").floatValue = 0.55f;
			so.FindProperty("_trailLifetime").floatValue = 3.5f;
			so.FindProperty("_trailRadius").floatValue = 0.55f;
			so.FindProperty("_soundId").stringValue = SoundId;
			so.FindProperty("_splitInto").objectReferenceValue = splitInto;
			so.FindProperty("_splitCount").intValue = splitInto != null ? 2 : 0;
			so.FindProperty("_splitSpread").floatValue = 1.2f; // fly-out distance
			so.FindProperty("_popGas").boolValue = popGas;
			so.FindProperty("_gasRadius").floatValue = v.SmallGasRadius;
			so.FindProperty("_gasLifetime").floatValue = 3f;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(config);
			return config;
		}

		private static void SetLootCount(string path, int lootType, int count)
		{
			var so = new SerializedObject(AssetDatabase.LoadAssetAtPath<MobConfig>(path));
			var loots = so.FindProperty("_possibleLoots");
			for (int i = 0; i < loots.arraySize; i++)
			{
				var e = loots.GetArrayElementAtIndex(i);
				if (e.FindPropertyRelative("LootType").intValue == lootType)
					e.FindPropertyRelative("Count").intValue = count;
			}
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		// ------------------------------------------------------------------ prefabs

		private static MoldTrail TrailPrefab(Variant v, Material material)
		{
			var root = new GameObject(v.TrailName);
			try
			{
				var zone = root.AddComponent<MoldTrail>();
				// Mold: slow + light poison (with the toxic VFX). Blood: a sticky slow only.
				var modifiers = v.Toxic
					? new Modifier[] { MoldTrail.DefaultSlow(), MoldTrail.DefaultSpores() }
					: new Modifier[]
					{
						new SpeedModifier { Id = ModifierConstants.SpeedBloodSlime, Source = BuffSource.Environment, Value = 0.75f },
					};
				KeyLevelBuilder.SetField(zone, "_modifiers", modifiers);
				KeyLevelBuilder.SetField(zone, "_linger", 0.3f);
				KeyLevelBuilder.SetField(zone, "_affectsMobs", false);
				KeyLevelBuilder.SetField(zone, "_entryEffect", v.Toxic);

				var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
				quad.name = "Visual";
				Object.DestroyImmediate(quad.GetComponent<Collider>());
				quad.transform.SetParent(root.transform, false);
				quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
				quad.transform.localScale = new Vector3(2.3f, 2.3f, 1f); // texture blob is ~87 % of the quad
				var renderer = quad.GetComponent<MeshRenderer>();
				renderer.sharedMaterial = material;
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				return PrefabUtility.SaveAsPrefabAsset(root, v.TrailPrefab).GetComponent<MoldTrail>();
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		private static GameObject BlobPrefab(Variant v, Material body, Material spots, Material junkA, Material junkB)
		{
			var template = AssetDatabase.LoadAssetAtPath<GameObject>(MobTemplatePath);
			var root = (GameObject)PrefabUtility.InstantiatePrefab(template);
			try
			{
				PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
				root.name = v.Name;

				// Drop the humanoid: the skinned model (SimpleAnimator) and the capsule placeholder.
				foreach (var animator in root.GetComponentsInChildren<SimpleAnimator>(true))
					Object.DestroyImmediate(animator.gameObject);
				var capsule = root.transform.Find("Capsule");
				if (capsule != null)
					Object.DestroyImmediate(capsule.gameObject);

				var colliderGo = new GameObject("Collider");
				colliderGo.transform.SetParent(root.transform, false);
				colliderGo.transform.localPosition = new Vector3(0f, Radius, 0f);
				colliderGo.layer = root.layer; // mob layer (bullets / cursor pick use the mob mask)
				var collider = colliderGo.AddComponent<SphereCollider>();
				collider.radius = Radius;

				var bodyT = new GameObject("Body").transform;
				bodyT.SetParent(root.transform, false);
				bodyT.localPosition = new Vector3(0f, Radius, 0f);
				var ball = new GameObject("Ball").transform;
				ball.SetParent(bodyT, false);
				BuildBallParts(v, ball, body, spots, junkA, junkB);
				PartsMerger.Merge(ball, $"{v.Folder}/{v.Name}_Mesh.asset", null, ownChild: false);
				var renderer = ball.GetComponent<MeshRenderer>();
				if (renderer != null)
				{
					renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // BlobShadowSystem
					renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
				}

				var bar = root.GetComponentInChildren<Scene.UI.MeshHealthBar>(true);
				if (bar != null)
					bar.transform.localPosition = new Vector3(0f, Radius * 2f + 0.45f, 0f);

				var agent = root.GetComponent<NavMeshAgent>();
				if (agent != null)
				{
					agent.radius = 0.45f;
					agent.height = Radius * 2f;
				}

				var mob = root.GetComponent<Mob>();
				var so = new SerializedObject(mob);
				so.FindProperty("_collider").objectReferenceValue = collider;
				so.FindProperty("_animator").objectReferenceValue = null;
				so.FindProperty("_weapon").objectReferenceValue = null;
				so.ApplyModifiedPropertiesWithoutUndo();

				return PrefabUtility.SaveAsPrefabAsset(root, v.Prefab);
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
		}

		private static void BuildBallParts(Variant v, Transform ball, Material body, Material spots, Material junkA,
			Material junkB)
		{
			var core = new GameObject("Core");
			core.transform.SetParent(ball, false);
			core.AddComponent<MeshFilter>().sharedMesh = LumpySphere(Radius, 3, v.Seed);
			core.AddComponent<MeshRenderer>().sharedMaterial = body;

			// Spots half sunk into the surface: pale mold / dark blood clots.
			var rng = new System.Random(v.Seed + 4);
			for (int i = 0; i < 12; i++)
			{
				var dir = RandomDirection(rng);
				float size = Mathf.Lerp(0.12f, 0.26f, (float)rng.NextDouble()) * (v.Junk == Junk.Meat ? 0.7f : 1f);
				var spot = Part(ball, PrimitiveType.Sphere, spots, OnSurface(v.Seed, dir, 0.02f),
					Quaternion.FromToRotation(Vector3.up, dir), new Vector3(size, size * 0.35f, size));
				spot.name = $"Spot{i}";
			}

			if (v.Junk == Junk.Mold)
			{
				// A jar lid and a piece of garden hose stuck in the mold.
				var lidDir = new Vector3(0.55f, 0.6f, 0.58f).normalized;
				Part(ball, PrimitiveType.Cylinder, junkA, OnSurface(v.Seed, lidDir, 0.03f),
					Quaternion.FromToRotation(Vector3.up, lidDir) * Quaternion.Euler(18f, 0f, 0f), new Vector3(0.32f, 0.03f, 0.32f));
				var hoseDir = new Vector3(-0.7f, 0.35f, -0.5f).normalized;
				Part(ball, PrimitiveType.Capsule, junkB, OnSurface(v.Seed, hoseDir, 0.02f),
					Quaternion.FromToRotation(Vector3.up, Vector3.Cross(hoseDir, Vector3.up).normalized) * Quaternion.Euler(0f, 0f, 25f),
					new Vector3(0.09f, 0.32f, 0.09f));
				var hoseDir2 = new Vector3(0.2f, -0.3f, 0.9f).normalized;
				Part(ball, PrimitiveType.Cylinder, junkB, OnSurface(v.Seed, hoseDir2, -0.1f),
					Quaternion.FromToRotation(Vector3.up, hoseDir2), new Vector3(0.09f, 0.12f, 0.09f));
				return;
			}

			// A lump of raw meat bulging out, and a bone (shaft + knuckle) sticking out the other side.
			var meatDir = new Vector3(0.5f, 0.65f, 0.55f).normalized;
			Part(ball, PrimitiveType.Sphere, junkA, OnSurface(v.Seed, meatDir, 0.06f),
				Quaternion.FromToRotation(Vector3.up, meatDir) * Quaternion.Euler(0f, 35f, 12f), new Vector3(0.44f, 0.26f, 0.34f));
			Part(ball, PrimitiveType.Sphere, junkA, OnSurface(v.Seed, (meatDir + new Vector3(0.25f, -0.1f, -0.3f)).normalized, 0.03f),
				Quaternion.FromToRotation(Vector3.up, meatDir), new Vector3(0.2f, 0.13f, 0.17f));
			var boneDir = new Vector3(-0.75f, 0.4f, -0.4f).normalized;
			var boneAxis = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(boneDir, Vector3.up, 0.25f).normalized);
			Part(ball, PrimitiveType.Cylinder, junkB, OnSurface(v.Seed, boneDir, 0.0f), boneAxis, new Vector3(0.075f, 0.16f, 0.075f));
			var knuckle = OnSurface(v.Seed, boneDir, 0.0f) + boneAxis * Vector3.up * 0.15f;
			Part(ball, PrimitiveType.Sphere, junkB, knuckle + boneAxis * Vector3.right * 0.04f, Quaternion.identity, Vector3.one * 0.1f);
			Part(ball, PrimitiveType.Sphere, junkB, knuckle - boneAxis * Vector3.right * 0.04f, Quaternion.identity, Vector3.one * 0.1f);
		}

		private static GameObject Part(Transform parent, PrimitiveType type, Material material, Vector3 position,
			Quaternion rotation, Vector3 scale)
		{
			var go = GameObject.CreatePrimitive(type);
			Object.DestroyImmediate(go.GetComponent<Collider>());
			go.transform.SetParent(parent, false);
			go.transform.SetLocalPositionAndRotation(position, rotation);
			go.transform.localScale = scale;
			go.GetComponent<MeshRenderer>().sharedMaterial = material;
			return go;
		}

		private static Vector3 RandomDirection(System.Random rng)
		{
			while (true)
			{
				var v = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f,
					(float)rng.NextDouble() * 2f - 1f);
				float m = v.sqrMagnitude;
				if (m > 0.05f && m <= 1f)
					return v / Mathf.Sqrt(m);
			}
		}

		// ------------------------------------------------------------------ mesh

		/// <summary>Icosphere (<paramref name="subdivisions"/>) displaced by smooth seeded noise: a lumpy ball.</summary>
		internal static Mesh LumpySphere(float radius, int subdivisions, int seed)
		{
			var vertices = new List<Vector3>();
			var cache = new Dictionary<long, int>();
			float t = (1f + Mathf.Sqrt(5f)) / 2f;
			foreach (var v in new[]
			         {
				         new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
				         new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
				         new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
			         })
				vertices.Add(v.normalized);
			var faces = new List<int>
			{
				0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
				3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
			};
			for (int s = 0; s < subdivisions; s++)
			{
				var next = new List<int>(faces.Count * 4);
				for (int i = 0; i < faces.Count; i += 3)
				{
					int a = faces[i], b = faces[i + 1], c = faces[i + 2];
					int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
					next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
				}
				faces = next;
			}

			int Mid(int a, int b)
			{
				long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
				if (cache.TryGetValue(key, out int index))
					return index;
				vertices.Add(((vertices[a] + vertices[b]) * 0.5f).normalized);
				cache[key] = vertices.Count - 1;
				return vertices.Count - 1;
			}

			var uvs = new Vector2[vertices.Count];
			for (int i = 0; i < vertices.Count; i++)
			{
				var n = vertices[i];
				vertices[i] = n * radius * Surface(n, seed);
				uvs[i] = new Vector2(Mathf.Atan2(n.z, n.x) / (2f * Mathf.PI) + 0.5f, Mathf.Asin(Mathf.Clamp(n.y, -1f, 1f)) / Mathf.PI + 0.5f);
			}

			var mesh = new Mesh { name = "BlobCore" };
			mesh.SetVertices(vertices);
			mesh.SetUVs(0, uvs);
			mesh.SetTriangles(faces, 0);
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			return mesh;
		}

		/// <summary>
		/// Surface radius factor in direction <paramref name="n"/>: smooth lumps from a few seeded low-frequency waves +
		/// finer ripples, the bottom slightly flattened (sags). Shared by the mesh and the parts stuck on it.
		/// </summary>
		private static float Surface(Vector3 n, int seed)
		{
			var rng = new System.Random(seed);
			float r = 1f;
			for (int i = 0; i < 7; i++)
			{
				var dir = RandomDirection(rng);
				float freq = i < 4 ? 2.2f + i * 0.6f : 6f + i;
				float phase = (float)rng.NextDouble() * 6.28f;
				r += (i < 4 ? 0.07f : 0.022f) * Mathf.Sin(Vector3.Dot(n, dir) * freq + phase);
			}
			if (n.y < -0.55f)
				r *= Mathf.Lerp(1f, 0.9f, (-0.55f - n.y) / 0.45f);
			return r;
		}

		private static Vector3 OnSurface(int seed, Vector3 dir, float depth) => dir * Radius * (Surface(dir, seed) - depth);

		// ------------------------------------------------------------------ textures / materials

		// Mottled body: base, darker patches, lighter blotches. Tiles horizontally.
		private static Texture2D BodyTexture(Variant v, int size)
		{
			var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
			for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
			{
				float u = (float)x / size, w = (float)y / size;
				float n1 = Tile(u, w, 4f, 0.3f + v.Seed);
				float n2 = Tile(u, w, 11f, 5.1f + v.Seed);
				float n3 = Tile(u, w, 27f, 9.7f + v.Seed);
				var c = Color.Lerp(v.Base, v.Rot, Step(0.4f, 0.62f, n1));
				c = Color.Lerp(c, v.Fuzz, Step(0.62f, 0.8f, n2 * 0.7f + n3 * 0.3f));
				c *= 0.85f + 0.3f * n3;
				tex.SetPixel(x, y, c);
			}
			tex.Apply();
			return tex;
		}

		// GLSL-style smoothstep (Mathf.SmoothStep interpolates between its first two arguments instead).
		private static float Step(float edge0, float edge1, float x) =>
			Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge0, edge1, x));

		// Perlin noise tiling in u (wraps around the sphere seam).
		private static float Tile(float u, float v, float freq, float offset)
		{
			float a = u * Mathf.PI * 2f;
			float r = freq / (Mathf.PI * 2f);
			return Mathf.PerlinNoise(Mathf.Cos(a) * r + offset + 50f, Mathf.Sin(a) * r + v * freq + offset) * 0.5f
			       + Mathf.PerlinNoise(Mathf.Cos(a) * r * 2f + offset, Mathf.Sin(a) * r * 2f + v * freq * 2f + 30f) * 0.5f;
		}

		// Irregular slimy puddle: translucent, a darker rim, soft edge, lighter specks.
		private static Texture2D TrailTexture(Variant v, int size)
		{
			var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
			for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
			{
				float px = (x + 0.5f) / size * 2f - 1f, py = (y + 0.5f) / size * 2f - 1f;
				float angle = Mathf.Atan2(py, px);
				float edge = 0.8f + 0.07f * Mathf.Sin(angle * 3f + 1.3f) + 0.05f * Mathf.Sin(angle * 5f + 0.4f)
				             + 0.03f * Mathf.Sin(angle * 9f);
				float d = Mathf.Sqrt(px * px + py * py) / edge;
				float alpha = 1f - Step(0.85f, 1f, d);
				float speck = Mathf.PerlinNoise(px * 6f + 3f, py * 6f + 7f);
				var c = Color.Lerp(v.TrailCentre, v.TrailRim, Step(0.55f, 0.95f, d));
				c = Color.Lerp(c, v.TrailSpeck, Step(0.6f, 0.8f, speck) * 0.6f);
				c.a = alpha * (0.82f + 0.15f * speck);
				tex.SetPixel(x, y, c);
			}
			tex.Apply();
			return tex;
		}

		private static Texture2D SaveTexture(string path, Texture2D texture, TextureWrapMode wrap, bool alpha)
		{
			File.WriteAllBytes(path, texture.EncodeToPNG());
			Object.DestroyImmediate(texture);
			AssetDatabase.ImportAsset(path);
			var importer = (TextureImporter)AssetImporter.GetAtPath(path);
			importer.wrapMode = wrap;
			importer.alphaIsTransparency = alpha;
			importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
			importer.mipmapEnabled = true;
			importer.SaveAndReimport();
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}

		private static Material LitMaterial(string path, Color color, Texture texture, float smoothness, float metallic,
			Color emission)
		{
			var material = LoadOrCreate(path, "Universal Render Pipeline/Lit");
			material.SetColor("_BaseColor", color);
			material.SetTexture("_BaseMap", texture);
			material.SetFloat("_Smoothness", smoothness);
			material.SetFloat("_Metallic", metallic);
			if (emission.maxColorComponent > 0f)
			{
				// Faint self-glow so the blob still reads on the night levels.
				material.SetColor("_EmissionColor", emission);
				material.EnableKeyword("_EMISSION");
				material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
			}
			else
				material.DisableKeyword("_EMISSION");
			material.enableInstancing = true;
			EditorUtility.SetDirty(material);
			return material;
		}

		private static Material TrailMaterial(string path, Texture texture)
		{
			// Plain Unlit (not Particles/Unlit: that multiplies by vertex colour, and the quad has none → invisible).
			var material = LoadOrCreate(path, "Universal Render Pipeline/Unlit");
			material.SetTexture("_BaseMap", texture);
			material.SetColor("_BaseColor", Color.white);
			// Alpha-blended, no depth write, drawn over the floor.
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
			material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 50;
			material.enableInstancing = true;
			EditorUtility.SetDirty(material);
			return material;
		}

		private static Material LoadOrCreate(string path, string shaderName)
		{
			var material = AssetDatabase.LoadAssetAtPath<Material>(path);
			var shader = Shader.Find(shaderName);
			if (material == null)
			{
				material = new Material(shader);
				AssetDatabase.CreateAsset(material, path);
			}
			else if (material.shader != shader)
				material.shader = shader;
			return material;
		}
	}
}
