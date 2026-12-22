using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Light of the ice arena: a bright rink under rows of ceiling lamps, half-dark stands, a spot on each stage. One
	/// directional light with a baked light map (its cookie), no point or spot lights; lamp banks on the far walls.
	/// Tools ▸ Crowds ▸ Level Tools ▸ Apply Hockey Light puts it on the built level without a rebuild.
	/// See Docs/HockeyLevelFeature.md ▸ Light.
	/// </summary>
	public static partial class HockeyLevelBuilder
	{
		private const string LightMapPath = "Assets/_Prefabs/Levels/Meshes/Level_03_Hockey_LightMap.asset";
		private const string LampMeshPath = "Assets/_Prefabs/Levels/Meshes/Level_03_Hockey_Lamps.asset";
		private const string LampsName = "LampBanks";
		private const int LightMapSize = 256;

		// Pitch, yaw: steep, away from the camera, along the rink (both long boards get the same light).
		private static readonly Vector2 LampAngles = new(66f, -100f);
		private const float StandsLight = 0.09f; // share of the lamp light on the stands and the walls
		private const float RinkLight = 0.6f;   // ... on the ice between the lamp pools (1 = under a lamp)
		private const float PoolRadius = 3.6f;
		private const float FadeStart = 0f, FadeLength = 4.5f; // metres outside the boards

		[MenuItem("Tools/Crowds/Level Tools/Apply Hockey Light")]
		public static void ApplyLight()
		{
			var root = PrefabUtility.LoadPrefabContents(LevelPrefabPath);
			try
			{
				SetupLight(root);
				PrefabUtility.SaveAsPrefabAsset(root, LevelPrefabPath);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			LevelRenderOptimizer.Optimize(LevelPrefabPath);
		}

		private static void SetupLight(GameObject root)
		{
			if (!root.TryGetComponent<NightLighting>(out var light))
				light = root.AddComponent<NightLighting>();
			var map = BakeLightMap(out float size);
			SetField(light, "_sunColor", new Color(0.95f, 0.98f, 1f));
			SetField(light, "_sunIntensity", 3.4f);
			SetField(light, "_sunCookie", map);
			SetField(light, "_sunCookieSize", size);
			SetField(light, "_sunCookieAngles", LampAngles);
			SetField(light, "_ambientSky", new Color(0.20f, 0.23f, 0.30f));
			SetField(light, "_ambientEquator", new Color(0.52f, 0.55f, 0.62f));
			SetField(light, "_ambientGround", new Color(0.16f, 0.18f, 0.21f));
			SetField(light, "_fogColor", new Color(0.03f, 0.035f, 0.05f));
			SetField(light, "_fogDensity", 0f);
			SetField(light, "_playerLightIntensity", 0f);
			EditorUtility.SetDirty(light);
			LampBanks(root.transform);
		}

		// ------------------------------------------------------------------ light map

		/// <summary>Share of the lamp light at a floor point.</summary>
		private static float LampLight(float x, float z, StageCorner cheer, StageCorner music)
		{
			var q = new Vector2(Mathf.Abs(x) - RinkLength * 0.5f + RinkCorner, Mathf.Abs(z) - RinkWidth * 0.5f + RinkCorner);
			float outside = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - RinkCorner;

			float pools = 0f;
			for (int i = -2; i <= 2; i++)
				foreach (float lampZ in new[] { -7.5f, 7.5f })
				{
					float dx = x - i * 12f, dz = z - lampZ;
					pools += Mathf.Exp(-(dx * dx + dz * dz) / (2f * PoolRadius * PoolRadius));
				}
			float light = Mathf.Lerp(RinkLight, 1f, Mathf.Clamp01(pools));
			light = Mathf.Lerp(light, StandsLight, Mathf.SmoothStep(0f, 1f, (outside - FadeStart) / FadeLength));

			foreach (var stage in new[] { cheer, music })
			{
				float d = new Vector2(x - stage.StageCentre.x, z - stage.StageCentre.z).magnitude;
				light = Mathf.Max(light, Mathf.Lerp(StandsLight, 0.95f, Mathf.SmoothStep(0f, 1f, (6f - d) / 3.5f)));
			}
			return light;
		}

		/// <summary>R8 cookie in the plane of the light, traced to the floor along its rays; clamps to the stands' level.</summary>
		private static Texture2D BakeLightMap(out float size)
		{
			var rotation = Quaternion.Euler(LampAngles.x, LampAngles.y, 0f);
			Vector3 right = rotation * Vector3.right, up = rotation * Vector3.up, ray = rotation * Vector3.forward;
			float half = 0f;
			foreach (float x in new[] { -ArenaX - 7f, ArenaX + 7f })
				foreach (float z in new[] { -ArenaZ - 7f, ArenaZ + 7f })
				{
					var corner = new Vector3(x, 0f, z);
					half = Mathf.Max(half, Mathf.Abs(Vector3.Dot(corner, right)), Mathf.Abs(Vector3.Dot(corner, up)));
				}
			size = half * 2f;

			var cheer = ComputeStageCorner(1f);
			var music = ComputeStageCorner(-1f);
			var data = new byte[LightMapSize * LightMapSize];
			for (int j = 0; j < LightMapSize; j++)
				for (int i = 0; i < LightMapSize; i++)
				{
					// The light stands at the level's origin (NightLighting); FloorY is the floor below it.
					var p = right * (((i + 0.5f) / LightMapSize - 0.5f) * size) + up * (((j + 0.5f) / LightMapSize - 0.5f) * size);
					p += ray * ((FloorY - p.y) / ray.y);
					data[j * LightMapSize + i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(LampLight(p.x, p.z, cheer, music)) * 255f);
				}

			var map = AssetDatabase.LoadAssetAtPath<Texture2D>(LightMapPath);
			bool created = map == null;
			if (created)
				map = new Texture2D(LightMapSize, LightMapSize, TextureFormat.R8, false, true) { name = Path.GetFileNameWithoutExtension(LightMapPath) };
			map.wrapMode = TextureWrapMode.Clamp;
			map.filterMode = FilterMode.Bilinear;
			map.SetPixelData(data, 0);
			map.Apply(false, false);
			if (created)
				AssetDatabase.CreateAsset(map, LightMapPath);
			else
				EditorUtility.SetDirty(map);
			return map;
		}

		// ------------------------------------------------------------------ lamp banks

		/// <summary>Floodlight banks on the two far walls (the only ones the camera sees): one mesh, two materials, decor only.</summary>
		private static void LampBanks(Transform root)
		{
			var old = root.Find(LampsName);
			if (old != null)
				Object.DestroyImmediate(old.gameObject);

			const float height = 5.4f, w = 2.6f, h = 1f;
			float depth = 0.4f + StandTiers * TierDepth;
			var housing = new System.Collections.Generic.List<CombineInstance>();
			var lamps = new System.Collections.Generic.List<CombineInstance>();
			var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

			void Bank(Vector3 position, Vector3 inward)
			{
				var frame = Matrix4x4.TRS(position + inward * 0.45f, Quaternion.LookRotation(inward) * Quaternion.Euler(28f, 0f, 0f), Vector3.one);
				void Box(System.Collections.Generic.List<CombineInstance> to, Vector3 p, Vector3 s) =>
					to.Add(new CombineInstance { mesh = cube, transform = frame * Matrix4x4.TRS(p, Quaternion.identity, s) });
				Box(housing, Vector3.zero, new Vector3(w, h, 0.16f));
				for (int i = 0; i < 4; i++)
					foreach (float y in new[] { -0.235f, 0.235f })
						Box(lamps, new Vector3((i - 1.5f) * 0.62f, y, 0.09f), new Vector3(0.52f, 0.37f, 0.04f));
			}

			foreach (float z in new[] { -20f, -14f, 14f, 20f })
				Bank(new Vector3(-ArenaX - depth, FloorY + height, z), Vector3.right);
			foreach (float x in new[] { -30f, -18f, -6f, 6f, 18f, 30f })
				Bank(new Vector3(x, FloorY + height, -ArenaZ - depth), Vector3.forward);

			Mesh housingMesh = new(), lampMesh = new();
			housingMesh.CombineMeshes(housing.ToArray(), true, true);
			lampMesh.CombineMeshes(lamps.ToArray(), true, true);
			var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(LampMeshPath);
			bool created = mesh == null;
			if (created)
				mesh = new Mesh { name = Path.GetFileNameWithoutExtension(LampMeshPath) };
			mesh.Clear();
			mesh.CombineMeshes(new[] { new CombineInstance { mesh = housingMesh }, new CombineInstance { mesh = lampMesh } }, false, false);
			mesh.RecalculateBounds();
			Object.DestroyImmediate(housingMesh);
			Object.DestroyImmediate(lampMesh);
			if (created)
				AssetDatabase.CreateAsset(mesh, LampMeshPath);
			else
				EditorUtility.SetDirty(mesh);

			var go = Child(root, LampsName).gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterials = new[]
			{
				Mat("Level_ScoreboardFrame", new Color(0.36f, 0.37f, 0.39f), 0.6f, 0.4f),
				Mat("Level_ArenaLamp", Color.white, 0f, 0.5f, new Color(2.2f, 2.3f, 2.5f)),
			};
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.lightProbeUsage = LightProbeUsage.Off;
			renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
		}
	}
}
