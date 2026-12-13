using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Clips of <c>ArtSource/make_combat_sounds.py</c> (<c>_Sounds/Boss</c>, <c>_Sounds/Deaths</c>): import settings, random death
	/// screams on the zombie / fatman death effects, the big explosion of a smashed car. The boss's own clips (steps, charge,
	/// metal hit) are wired by TrailerParkLevelBuilder. Safe to re-run. See Docs/SfxClusteringFeature.md ▸ Sources.
	/// </summary>
	public sealed class CombatSoundSetup : AssetPostprocessor
	{
		private const string BossFolder = "Assets/_Sounds/Boss", DeathFolder = "Assets/_Sounds/Deaths";
		private const string Effects = "Assets/_Prefabs/Effects/";
		private const string BigExplosion = "Assets/Epic Toon FX/Prefabs/Combat/Explosions/NukeConeExplosion/NukeConeExplosionFire.prefab";
		private const string MetalSparks = "Assets/Epic Toon FX/Prefabs/Combat/Explosions (Misc)/MetalExplosionBig.prefab";
		public const string ExplosionEffectId = "vehicle_explosion"; // VehicleWreckSystem
		private const string SlowDeathEffectId = "zombie_dead_slow";

		private void OnPreprocessAudio()
		{
			bool boss = assetPath.StartsWith(BossFolder + "/", StringComparison.Ordinal);
			if (!boss && !assetPath.StartsWith(DeathFolder + "/", StringComparison.Ordinal))
				return;
			var importer = (AudioImporter)assetImporter;
			importer.forceToMono = true;
			importer.loadInBackground = false;
			var settings = importer.defaultSampleSettings;
			bool step = assetPath.Contains("/boss_step_");
			settings.loadType = step ? AudioClipLoadType.DecompressOnLoad : AudioClipLoadType.CompressedInMemory;
			settings.compressionFormat = step ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.Vorbis;
			settings.quality = 0.6f;
			settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
			importer.defaultSampleSettings = settings;
		}

		/// <summary>Clips of _Sounds/Boss whose names start with <paramref name="prefix"/>, in order.</summary>
		public static AudioClip[] BossClips(string prefix) => Clips(BossFolder, prefix);

		private static AudioClip[] Clips(string folder, string prefix) =>
			AssetDatabase.FindAssets("t:AudioClip", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
				.Where(p => System.IO.Path.GetFileName(p).StartsWith(prefix, StringComparison.Ordinal)).OrderBy(p => p)
				.Select(AssetDatabase.LoadAssetAtPath<AudioClip>).ToArray();

		[MenuItem("Tools/Crowds/Content/Setup Combat Sounds")]
		public static void Setup()
		{
			var fatman = Clips(DeathFolder, "zombie_dead_fatman_");
			var zombie = Clips(DeathFolder, "zombie_dead_").Except(fatman).ToArray();
			// Slow zombies don't share a scream with the fast ones (and the rest): they get the two lower, longer clips.
			var slow = zombie.Where(c => c.name is "zombie_dead_2" or "zombie_dead_3").ToArray();
			var first = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/zombie_dead.mp3");
			Variants("ZombieDeadEffect", zombie.Except(slow).Prepend(first).ToArray());
			SlowDeaths(slow);
			Variants("ZombieDeadEffectFatman",
				fatman.Prepend(AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Sounds/zombie_dead_fatman.mp3")).ToArray());
			BuildExplosion();
			AssetDatabase.SaveAssets();
			Debug.Log($"[CombatSounds] zombie deaths {zombie.Length - slow.Length + 1}, slow deaths {slow.Length}, fatman deaths {fatman.Length + 1}, boss steps " +
			          $"{BossClips("boss_step_").Length}, charge {BossClips("boss_attack_").Length}, metal {BossClips("metal_hit").Length}");
		}

		// Effect "zombie_dead_slow" = a prefab variant of the zombie death splash with its own screams, on every Slow* config.
		private static void SlowDeaths(AudioClip[] clips)
		{
			const string path = Effects + "ZombieDeadEffectSlow.prefab";
			if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
			{
				var go = (GameObject)PrefabUtility.InstantiatePrefab(
					AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "ZombieDeadEffect.prefab"));
				PrefabUtility.SaveAsPrefabAsset(go, path);
				UnityEngine.Object.DestroyImmediate(go);
			}
			Variants("ZombieDeadEffectSlow", clips);
			KeyLevelBuilder.RegisterEffect(SlowDeathEffectId, AssetDatabase.LoadAssetAtPath<GameObject>(path), 1f);
			foreach (string name in new[] { "Slow", "SlowStrong", "SlowSoldier", "SlowRotten" })
			{
				var config = AssetDatabase.LoadAssetAtPath<MobConfig>($"Assets/_Data/Mobs/{name}.asset");
				if (config == null)
				{
					Debug.LogWarning($"[CombatSounds] {name}.asset not found");
					continue;
				}
				var so = new SerializedObject(config);
				so.FindProperty("_deathEffectId").stringValue = SlowDeathEffectId;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(config);
			}
		}

		private static void Variants(string effectName, AudioClip[] clips)
		{
			string path = Effects + effectName + ".prefab";
			var root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				var so = new SerializedObject(root.GetComponent<SceneEffect>());
				var sounds = so.FindProperty("_sounds");
				sounds.arraySize = clips.Length;
				for (int i = 0; i < clips.Length; i++)
					sounds.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
				var audio = (AudioSource)so.FindProperty("_audioSource").objectReferenceValue;
				so.ApplyModifiedPropertiesWithoutUndo();
				audio.clip = null; // the variants are played (SfxPlayer); no second sound on activation
				audio.playOnAwake = false;
				PrefabUtility.SaveAsPrefabAsset(root, path);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		private static void BuildExplosion()
		{
			var root = new GameObject("VehicleExplosion");
			try
			{
				var effect = root.AddComponent<SceneEffect>();
				// SceneEffect plays one system with its children: an empty parent that drives the parts.
				var driver = root.AddComponent<ParticleSystem>();
				var emission = driver.emission;
				emission.enabled = false;
				var main = driver.main;
				main.loop = false;
				main.playOnAwake = false;
				root.GetComponent<ParticleSystemRenderer>().enabled = false;
				int systems = 0, lights = 0;
				foreach (var (path, scale) in new[] { (BigExplosion, 1.25f), (MetalSparks, 2.2f) })
				{
					var part = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), root.transform);
					part.transform.localPosition = Vector3.zero;
					part.transform.localScale = Vector3.one * scale;
					foreach (var source in part.GetComponentsInChildren<AudioSource>(true))
						UnityEngine.Object.DestroyImmediate(source); // our own sound instead
					foreach (var ps in part.GetComponentsInChildren<ParticleSystem>(true))
					{
						systems++;
						var partMain = ps.main;
						partMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
						var collision = ps.collision;
						collision.enabled = false; // no physics queries for sparks
						if (ps.lights.enabled)
							lights++;
					}
				}
				var audio = root.AddComponent<AudioSource>();
				audio.playOnAwake = false;
				audio.spatialBlend = 0f; // like the grenade
				audio.clip = BossClips("vehicle_explosion").FirstOrDefault();
				var so = new SerializedObject(effect);
				so.FindProperty("_particles").objectReferenceValue = driver;
				so.FindProperty("_audioSource").objectReferenceValue = audio;
				so.ApplyModifiedPropertiesWithoutUndo();
				var prefab = PrefabUtility.SaveAsPrefabAsset(root, Effects + "VehicleExplosion.prefab");
				KeyLevelBuilder.RegisterEffect(ExplosionEffectId, prefab, 2.2f);
				Debug.Log($"[CombatSounds] VehicleExplosion: {systems} particle systems, {lights} with lights");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(root);
			}
		}
	}
}
