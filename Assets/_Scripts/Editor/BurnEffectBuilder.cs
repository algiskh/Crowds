using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
	/// <summary>
	/// The "burnDamage" effect (Docs/PerkFeature.md, Passive Aggression perk): Assets/_Prefabs/Effects/BurnDamage.prefab
	/// = an unpacked copy of the Epic Toon FX cartoon torch fire (no lights), raised to the mob's body, particles in
	/// world space (the flames trail a running mob) and scaled with the hierarchy; registered in Resources/FxHolder as a
	/// child effect (follows the mob) with no duration (lives while the Fire DoT does, see EffectsSystem). Called by
	/// Tools ▸ Crowds ▸ Content ▸ Build Perks; re-running rebuilds the prefab in place (same guid).
	/// </summary>
	public static class BurnEffectBuilder
	{
		public const string EffectId = "burnDamage";
		private const string SourcePath = "Assets/Epic Toon FX/Prefabs/Environment/Fire/Cartoon/Torch/ToonFireTorchRed.prefab";
		private const string PrefabPath = "Assets/_Prefabs/Effects/BurnDamage.prefab";
		private const string FxHolderPath = "Assets/Resources/FxHolder.asset";
		private static readonly Vector3 FireOffset = new(0f, 0.45f, 0f);
		private const float FireScale = 1.35f;

		public static void Build()
		{
			var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
			if (source == null)
			{
				Debug.LogError($"[BurnEffect] {SourcePath} not found: no flames on burning mobs.");
				return;
			}

			var root = new GameObject("BurnDamage");
			var fire = Object.Instantiate(source, root.transform);
			fire.name = "Fire";
			fire.transform.localPosition = FireOffset;
			fire.transform.localRotation = Quaternion.identity;
			fire.transform.localScale = Vector3.one * FireScale;
			foreach (var light in fire.GetComponentsInChildren<Light>(true))
				Object.DestroyImmediate(light); // the ETFX glow lights cost too much on mobile with a burning crowd
			foreach (var ps in fire.GetComponentsInChildren<ParticleSystem>(true))
			{
				var main = ps.main;
				main.scalingMode = ParticleSystemScalingMode.Hierarchy;
				main.simulationSpace = ParticleSystemSimulationSpace.World;
				main.playOnAwake = false; // SceneEffect.Show plays it
			}

			var effect = root.AddComponent<SceneEffect>();
			var so = new SerializedObject(effect);
			so.FindProperty("_particles").objectReferenceValue = fire.GetComponent<ParticleSystem>();
			so.ApplyModifiedPropertiesWithoutUndo();

			var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
			Object.DestroyImmediate(root);
			Register(prefab != null ? prefab.GetComponent<SceneEffect>() : null);
		}

		private static void Register(SceneEffect prefab)
		{
			var holder = AssetDatabase.LoadAssetAtPath<EffectsHolder>(FxHolderPath);
			if (holder == null || prefab == null)
			{
				Debug.LogError($"[BurnEffect] {FxHolderPath} or {PrefabPath} missing: '{EffectId}' not registered.");
				return;
			}
			var so = new SerializedObject(holder);
			var list = so.FindProperty("_fxWrappers");
			SerializedProperty entry = null;
			for (int i = 0; i < list.arraySize; i++)
				if (list.GetArrayElementAtIndex(i).FindPropertyRelative("Id").stringValue == EffectId)
					entry = list.GetArrayElementAtIndex(i);
			if (entry == null)
			{
				list.arraySize++;
				entry = list.GetArrayElementAtIndex(list.arraySize - 1);
			}
			entry.FindPropertyRelative("Id").stringValue = EffectId;
			entry.FindPropertyRelative("Prefab").objectReferenceValue = prefab;
			entry.FindPropertyRelative("HasDuration").boolValue = false;
			entry.FindPropertyRelative("Duration").floatValue = 0f;
			entry.FindPropertyRelative("IsChild").boolValue = true;
			so.ApplyModifiedPropertiesWithoutUndo();
			EditorUtility.SetDirty(holder);
			Debug.Log($"[BurnEffect] {PrefabPath} → FxHolder '{EffectId}' ({holder.GetAll().Count()} effects)");
		}
	}
}
