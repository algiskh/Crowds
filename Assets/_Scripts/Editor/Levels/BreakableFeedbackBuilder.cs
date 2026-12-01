using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Tools ▸ Crowds ▸ Build Breakable Hit Feedback. Builds the small per-hit VFX of breakables
	/// (_Prefabs/Effects/BoxHit.prefab, FxHolder id "box_hit": the Epic Toon FX wood giblets of "box_break", shrunk
	/// and thinned to a few splinters + a puff) and assigns it as <c>BreakableConfig._hitEffectId</c> to every
	/// breakable config that has none. The wobble on hit needs no assets (BreakableSystem + Breakable.ApplyHitPose).
	/// Safe to re-run. See Docs/BreakableFeature.md.
	/// </summary>
	public static class BreakableFeedbackBuilder
	{
		internal const string BoxHitId = "box_hit";
		private const string BoxHitPrefabPath = "Assets/_Prefabs/Effects/BoxHit.prefab";
		private const string GibletsSourcePath = "Assets/Epic Toon FX/Prefabs/Combat/Giblets/GibletExplodeWood.prefab";
		private const string BreakablesFolder = "Assets/_Data/Breakables";
		private const float Scale = 0.4f;          // ETFX hierarchy scaling: size, speed and spread together
		private const float BurstFraction = 0.25f; // a hit is a few splinters, not a whole crate bursting
		private const float HitHeight = 0.6f;      // = BreakableConfig._hitEffectHeight default

		[MenuItem("Tools/Crowds/Build Breakable Hit Feedback")]
		public static void Build()
		{
			BuildEffect();
			AssignToConfigs();
			AssetDatabase.SaveAssets();
			Debug.Log($"[BreakableFeedbackBuilder] '{BoxHitId}' built and assigned.");
		}

		private static void BuildEffect()
		{
			var source = AssetDatabase.LoadAssetAtPath<GameObject>(GibletsSourcePath);
			if (source == null)
			{
				Debug.LogWarning($"[BreakableFeedbackBuilder] {GibletsSourcePath} not found — hits wobble without splinters.");
				return;
			}
			EnsureFolder("Assets/_Prefabs/Effects");
			var prefab = SavePrefab(BoxHitPrefabPath, root =>
			{
				var effect = root.AddComponent<SceneEffect>();
				var giblets = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
				giblets.name = "Giblets";
				giblets.transform.localScale = Vector3.one * Scale;
				// Plays HitHeight above the floor; splinters bounce off one analytic plane, no physics queries.
				var floor = Child(root.transform, "FloorPlane");
				floor.localPosition = new Vector3(0, -HitHeight, 0);
				foreach (var ps in giblets.GetComponentsInChildren<ParticleSystem>(true))
				{
					var main = ps.main;
					main.loop = false;
					var emission = ps.emission;
					for (int i = 0; i < emission.burstCount; i++)
					{
						var burst = emission.GetBurst(i);
						var c = burst.count;
						c.constant = Mathf.Max(1f, Mathf.Round(c.constant * BurstFraction));
						c.constantMin = Mathf.Max(1f, Mathf.Round(c.constantMin * BurstFraction));
						c.constantMax = Mathf.Max(1f, Mathf.Round(c.constantMax * BurstFraction));
						burst.count = c;
						emission.SetBurst(i, burst);
					}
					var collision = ps.collision;
					if (!collision.enabled)
						continue;
					collision.type = ParticleSystemCollisionType.Planes;
					collision.SetPlane(0, floor);
				}
				var so = new SerializedObject(effect);
				so.FindProperty("_particles").objectReferenceValue = giblets.GetComponent<ParticleSystem>();
				so.ApplyModifiedPropertiesWithoutUndo();
			});
			if (prefab != null)
				RegisterEffect(BoxHitId, prefab, 1.2f);
		}

		// Every breakable config without its own hit VFX gets box_hit (all current breakables are wood/cardboard).
		private static void AssignToConfigs()
		{
			foreach (var guid in AssetDatabase.FindAssets("t:BreakableConfig", new[] { BreakablesFolder }))
			{
				var config = AssetDatabase.LoadAssetAtPath<BreakableConfig>(AssetDatabase.GUIDToAssetPath(guid));
				if (config == null || !string.IsNullOrEmpty(config.HitEffectId))
					continue;
				var so = new SerializedObject(config);
				so.FindProperty("_hitEffectId").stringValue = BoxHitId;
				so.ApplyModifiedPropertiesWithoutUndo();
				EditorUtility.SetDirty(config);
			}
		}
	}
}
