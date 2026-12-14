using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>Graves that blow open at the start of a wave and let out a pack of zombies (GroundBurstSystem).</summary>
	public static partial class SwarmsLevelBuilder
	{
		private const string BurstEffectId = "grave_burst", RumbleEffectId = "grave_rumble";
		private const string EtfxFolder = "Assets/Epic Toon FX";
		private const string DirtGiblets = EtfxFolder + "/Prefabs/Combat/Giblets/GibletExplodeDirt.prefab";
		private const string DirtPoof = EtfxFolder + "/Prefabs/Environment/Dust/DustDirtyPoof.prefab";
		private const string BurstSound = EtfxFolder + "/Sound/etfx_explosion_grenade.wav";

		private static readonly List<(Vector3 pos, Quaternion rot)> BurstSpots = new();

		// One pack at the start of each wave from the second on, two in the last ones.
		private static readonly (DifficultyLevel stage, float delay, string[] mobs)[] BurstWaves =
		{
			(DifficultyLevel.level2, 0.5f, new[] { "Slow", "Slow", "Slow", "Slow" }),
			(DifficultyLevel.level3, 0.5f, new[] { "Slow", "Slow", "Slow", "SlowSoldier" }),
			(DifficultyLevel.level4, 0.5f, new[] { "Slow", "Slow", "Slow", "SlowSoldier", "SlowSoldier" }),
			(DifficultyLevel.level5, 0.5f, new[] { "Slow", "Slow", "NbcZombie", "NbcZombie", "SlowStrong" }),
			(DifficultyLevel.level6, 0.5f, new[] { "Slow", "Slow", "Slow", "SlowSoldier", "SlowStrong" }),
			(DifficultyLevel.level6, 2.5f, new[] { "Slow", "Slow", "ZombieSoldier", "ZombieSoldier" }),
			(DifficultyLevel.level7, 0.5f, new[] { "SlowSoldier", "SlowSoldier", "SlowSoldier", "SlowStrong", "SlowStrong" }),
			(DifficultyLevel.level7, 2.5f, new[] { "Slow", "Slow", "Slow", "ZombieSoldier", "ZombieSoldier" }),
		};

		private static void GraveBursts(VenueKit.Level l)
		{
			var parent = Child(l.Root.transform, "BurstGraves");
			Mesh intact = null, open = null;
			Material[] intactMats = null, openMats = null;
			var points = new List<GroundBurstPoint>();
			foreach (var (pos, rot) in BurstSpots)
			{
				var grave = Child(parent, $"BurstGrave_{points.Count + 1}");
				grave.SetPositionAndRotation(pos, rot);
				if (intact == null)
				{
					(intact, intactMats) = GraveLook(grave, "Intact", IntactGrave);
					(open, openMats) = GraveLook(grave, "Open", OpenGrave);
				}
				var point = grave.gameObject.AddComponent<GroundBurstPoint>();
				var a = LookObject(grave, "Intact", intact, intactMats);
				var b = LookObject(grave, "Open", open, openMats);
				b.SetActive(false);
				SetField(point, "_intact", a);
				SetField(point, "_open", b);
				points.Add(point);
			}

			var entries = new List<LevelEventEntry>();
			foreach (var (stage, delay, mobs) in BurstWaves)
				entries.Add(new LevelEventEntry
				{
					OnStageStart = stage,
					Conditions = new SmartConditionWrapper[0],
					Once = true,
					Spawns = new SpawnBreakableAction[0],
					Bursts = new[] { new MobBurstAction { Points = points.ToArray(), MobIds = mobs, Delay = delay, RumbleEffectId = RumbleEffectId, BurstEffectId = BurstEffectId } },
				});
			var trigger = Child(l.Mission, "GraveBurstEvents").gameObject.AddComponent<LevelEventTrigger>();
			SetField(trigger, "_entries", entries);
			Debug.Log($"{Log} {points.Count} graves can burst open.");
		}

		// Bakes one look (shared by all the graves) into a mesh asset.
		private static (Mesh, Material[]) GraveLook(Transform grave, string look, System.Action<Transform> build)
		{
			var temp = new GameObject("GraveTemp");
			build(temp.transform);
			var baked = Combine(temp, grave, $"{Name}_Grave{look}", castShadows: false);
			var result = (baked.GetComponent<MeshFilter>().sharedMesh, baked.GetComponent<MeshRenderer>().sharedMaterials);
			Object.DestroyImmediate(baked);
			return result;
		}

		private static GameObject LookObject(Transform grave, string name, Mesh mesh, Material[] mats)
		{
			var go = Child(grave, name).gameObject;
			go.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterials = mats;
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			return go;
		}

		// A fresh mound of bare earth with a crooked wooden cross lying at the head.
		private static void IntactGrave(Transform t)
		{
			MoundPart(t, Vector3.zero, new Vector3(1.1f, 1.15f, 1.15f));
			foreach (var (x, z, s) in new[] { (0.95f, 0.5f, 0.16f), (-0.7f, -0.6f, 0.13f), (0.2f, 0.62f, 0.12f), (-0.2f, -0.65f, 0.15f) })
				Primitive(PrimitiveType.Cube, "Clod", t, _soil, new Vector3(x, 0.04f, z), Quaternion.Euler(x * 90f, z * 200f, 20f), Vector3.one * s);
			CrossFlat(t, new Vector3(-1.5f, 0.07f, 0.1f), 18f);
		}

		// A pit (a dark slab: the floor has no holes) with a rim of thrown-out earth and broken coffin boards.
		private static void OpenGrave(Transform t)
		{
			const int n = 12;
			for (int i = 0; i < n; i++)
			{
				float a = i * Mathf.PI * 2f / n;
				var p = new Vector3(Mathf.Cos(a) * 1.25f, 0.03f, Mathf.Sin(a) * 0.78f) * R(0.94f, 1.08f);
				Primitive(PrimitiveType.Cube, "Rim", t, i % 3 == 0 ? _path : _soil, p, Quaternion.Euler(R(-20f, 20f), -a * Mathf.Rad2Deg + R(-12f, 12f), R(-18f, 18f)),
					new Vector3(R(0.28f, 0.4f), R(0.16f, 0.26f), R(0.45f, 0.65f)));
			}
			Primitive(PrimitiveType.Cylinder, "Pit", t, _dark, new Vector3(0f, 0.025f, 0f), Quaternion.identity, new Vector3(2.3f, 0.012f, 1.35f));
			for (int i = 0; i < 14; i++)
			{
				var d = Dir(R(0f, 360f)) * R(1.4f, 2.5f);
				Primitive(PrimitiveType.Cube, "Clod", t, _soil, new Vector3(d.x, 0.04f, d.y * 0.8f), Quaternion.Euler(R(0f, 90f), R(0f, 360f), R(0f, 90f)), Vector3.one * R(0.08f, 0.2f));
			}
			foreach (var (x, z, yaw, tilt) in new[] { (0.5f, 0.3f, 12f, 14f), (-0.35f, -0.25f, -24f, -9f), (1.35f, -0.7f, 63f, 4f) })
				Primitive(PrimitiveType.Cube, "Board", t, _bark, new Vector3(x, 0.1f, z), Quaternion.Euler(0f, yaw, tilt), new Vector3(1.15f, 0.05f, 0.2f));
			CrossFlat(t, new Vector3(-1.9f, 0.07f, 0.55f), -52f);
		}

		private static void MoundPart(Transform t, Vector3 pos, Vector3 scale)
		{
			var mesh = MoundMesh();
			mesh.hideFlags = HideFlags.DontSave; // only fed to Combine
			var go = Child(t, "Mound").gameObject;
			go.transform.localPosition = pos;
			go.transform.localScale = scale;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = _soil;
		}

		private static void CrossFlat(Transform t, Vector3 pos, float yaw)
		{
			var rot = Quaternion.Euler(0f, yaw, 3f);
			Primitive(PrimitiveType.Cube, "CrossV", t, _bark, pos, rot, new Vector3(0.95f, 0.08f, 0.11f));
			Primitive(PrimitiveType.Cube, "CrossH", t, _bark, pos + rot * new Vector3(-0.18f, 0.02f, 0f), rot, new Vector3(0.11f, 0.08f, 0.55f));
		}

		// ================================================================== effects (Epic Toon FX)

		private static void BuildGraveEffects()
		{
			BuildEffect("GraveBurst", BurstEffectId, 2.2f, BurstSound, 0.8f, (DirtGiblets, 3f), (DirtPoof, 2.6f));
			BuildEffect("GraveRumble", RumbleEffectId, 1.6f, null, 1f, (DirtPoof, 1.1f));
		}

		// The ETFX prefabs under one SceneEffect. Particle collisions with the world → one floor plane (as in BoxBreak).
		internal static void BuildEffect(string name, string id, float duration, string sound, float pitch, params (string path, float scale)[] parts)
		{
			var prefab = SavePrefab($"Assets/_Prefabs/Effects/{name}.prefab", root =>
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
				var floor = Child(root.transform, "FloorPlane");
				foreach (var (path, scale) in parts)
				{
					var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
					if (source == null)
					{
						Debug.LogWarning($"{Log} {path} not found.");
						continue;
					}
					var part = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
					part.transform.localPosition = Vector3.up * 0.1f;
					part.transform.localScale = Vector3.one * scale;
					foreach (var ps in part.GetComponentsInChildren<ParticleSystem>(true))
					{
						var partMain = ps.main;
						partMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
						var collision = ps.collision;
						if (!collision.enabled)
							continue;
						collision.type = ParticleSystemCollisionType.Planes;
						collision.SetPlane(0, floor);
					}
				}
				var so = new SerializedObject(effect);
				so.FindProperty("_particles").objectReferenceValue = driver;
				var clip = sound != null ? AssetDatabase.LoadAssetAtPath<AudioClip>(sound) : null;
				if (clip != null)
				{
					var audio = root.AddComponent<AudioSource>();
					audio.clip = clip;
					audio.playOnAwake = false;
					audio.spatialBlend = 1f;
					audio.minDistance = 8f;
					audio.maxDistance = 60f;
					audio.pitch = pitch;
					audio.volume = 0.85f;
					so.FindProperty("_audioSource").objectReferenceValue = audio;
				}
				so.ApplyModifiedPropertiesWithoutUndo();
			});
			if (prefab != null)
				RegisterEffect(id, prefab, duration);
		}
	}
}
