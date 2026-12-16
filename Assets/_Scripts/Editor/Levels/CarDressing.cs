using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Puts a state on a placed street vehicle: blinking hazard lights with a running engine (<see cref="IdlingCar"/>), a shattered
	/// windscreen. The places of the lamps and the glass come from the vehicle's own mesh: its triangles that show those items of the
	/// detail atlas, lifted a few mm. One mesh asset per vehicle and state in <see cref="MeshFolder"/>. Docs/VehiclesFeature.md.
	/// </summary>
	internal static class CarDressing
	{
		private const string MeshFolder = "Assets/_Prefabs/Vehicles/Meshes", Materials = "Assets/_Materials/Level";
		private const string CracksTexture = "Assets/Textures/Windshield_Cracks.png", GlowTexture = "Assets/Textures/Soft_Glow.png";
		private static readonly string[] FrontLamps = { "amber_rect", "marker_amber" };
		private static readonly string[] RearLamps = { "tail_e80", "tail_c10", "tail_llv", "tail_rect", "tail_f100", "marker_red" };

		/// <param name="engine">Looped engine sound; null = only the lights.</param>
		internal static void Hazards(GameObject car, float phase, AudioClip engine = null, float volume = 0.55f)
		{
			var body = Body(car);
			if (body == null)
				return;
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var lamps = new List<int>();
			var glow = new List<int>();
			foreach (var (items, forward) in new[] { (FrontLamps, 1f), (RearLamps, -1f) })
			{
				int from = v.Count;
				foreach (string item in items)
					Patch(body.sharedMesh, item, 0.006f, v, uv, lamps);
				if (v.Count == from)
					continue;
				// What they throw on the road, seen from above.
				float end = v[from].z;
				for (int i = from; i < v.Count; i++)
					end = forward > 0f ? Mathf.Max(end, v[i].z) : Mathf.Min(end, v[i].z);
				var centre = new Vector3(0f, 0.05f, end + forward * 0.55f);
				int a = v.Count;
				foreach (var (x, z) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) })
				{
					v.Add(centre + new Vector3(x * 1.5f, 0f, z * 0.95f));
					uv.Add(new Vector2(x, z) * 0.5f + Vector2.one * 0.5f);
				}
				glow.AddRange(new[] { a, a + 1, a + 2, a, a + 2, a + 3 });
			}
			if (lamps.Count == 0)
			{
				Debug.LogWarning($"[CarDressing] {car.name}: no lamps in its mesh.");
				return;
			}
			var mesh = new Mesh { name = $"{car.name}_Hazards" };
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.subMeshCount = 2;
			mesh.SetTriangles(lamps, 0);
			mesh.SetTriangles(glow, 1);
			mesh.RecalculateNormals();
			var renderer = Overlay(body, "Hazards", mesh, Amber(), Glow());

			var so = new SerializedObject(car.AddComponent<IdlingCar>());
			so.FindProperty("_lamps").objectReferenceValue = renderer;
			so.FindProperty("_phase").floatValue = phase;
			if (engine != null)
			{
				var source = car.AddComponent<AudioSource>();
				source.clip = engine;
				source.loop = true;
				source.playOnAwake = true;
				source.volume = volume;
				source.spatialBlend = 1f;
				source.dopplerLevel = 0f;
				source.spread = 60f;
				source.rolloffMode = AudioRolloffMode.Linear; // the listener is the camera, ~15 m up
				source.minDistance = 14f;
				source.maxDistance = 25f;
				source.priority = 160;
				so.FindProperty("_engine").objectReferenceValue = source;
			}
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		internal static void BrokenWindshield(GameObject car)
		{
			var body = Body(car);
			if (body == null)
				return;
			var v = new List<Vector3>();
			var uv = new List<Vector2>();
			var t = new List<int>();
			Patch(body.sharedMesh, "windshield", 0.004f, v, uv, t);
			if (t.Count == 0)
			{
				Debug.LogWarning($"[CarDressing] {car.name}: no windscreen in its mesh.");
				return;
			}
			var mesh = new Mesh { name = $"{car.name}_BrokenGlass" };
			mesh.SetVertices(v);
			mesh.SetUVs(0, uv);
			mesh.SetTriangles(t, 0);
			mesh.RecalculateNormals();
			Overlay(body, "BrokenGlass", mesh, Cracks());
		}

		private static MeshFilter Body(GameObject car)
		{
			MeshFilter best = null;
			foreach (var filter in car.GetComponentsInChildren<MeshFilter>())
				if (filter.sharedMesh != null && (best == null || filter.sharedMesh.vertexCount > best.sharedMesh.vertexCount))
					best = filter;
			return best;
		}

		// The triangles that show an item of the atlas, lifted off the body; their UVs fill 0..1 of the item.
		private static void Patch(Mesh mesh, string item, float lift, List<Vector3> v, List<Vector2> uv, List<int> t)
		{
			var found = VehicleMesh.DetailUV(item);
			if (found == null)
				return;
			var r = found.Value;
			const float e = 0.0005f;
			bool In(Vector2 p) => p.x >= r.xMin - e && p.x <= r.xMax + e && p.y >= r.yMin - e && p.y <= r.yMax + e;
			Vector3[] points = mesh.vertices;
			Vector2[] uvs = mesh.uv;
			int[] triangles = mesh.triangles;
			for (int i = 0; i < triangles.Length; i += 3)
			{
				int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
				if (!In(uvs[a]) || !In(uvs[b]) || !In(uvs[c]))
					continue;
				Vector3 n = Vector3.Cross(points[b] - points[a], points[c] - points[a]).normalized * lift;
				foreach (int k in new[] { a, b, c })
				{
					t.Add(v.Count);
					v.Add(points[k] + n);
					uv.Add(new Vector2((uvs[k].x - r.xMin) / r.width, (uvs[k].y - r.yMin) / r.height));
				}
			}
		}

		private static MeshRenderer Overlay(MeshFilter body, string name, Mesh mesh, params Material[] materials)
		{
			mesh.RecalculateBounds();
			EnsureFolder(MeshFolder);
			mesh = SuburbBuilder.SaveMesh(mesh, $"{MeshFolder}/{mesh.name}.asset");
			var go = Child(body.transform, name).gameObject;
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterials = materials;
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.lightProbeUsage = LightProbeUsage.Off;
			renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
			go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
			return renderer;
		}

		private static Material Amber()
		{
			var m = Asset("Car_HazardOn", "Universal Render Pipeline/Unlit");
			m.SetColor("_BaseColor", new Color(3f, 1.15f, 0.1f));
			return m;
		}

		private static Material Glow()
		{
			Clamp(GlowTexture);
			var m = Asset("Car_HazardGlow", "Universal Render Pipeline/Unlit");
			m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(GlowTexture));
			m.SetColor("_BaseColor", new Color(1f, 0.42f, 0.06f, 0.55f));
			m.SetFloat("_Surface", 1f);
			m.SetFloat("_Blend", 2f); // additive
			BaseShaderGUI.SetupMaterialBlendMode(m);
			return m;
		}

		private static Material Cracks()
		{
			Clamp(CracksTexture);
			var m = Asset("Car_BrokenGlass", "Universal Render Pipeline/Lit");
			m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(CracksTexture));
			m.SetColor("_BaseColor", Color.white);
			m.SetFloat("_Smoothness", 0.3f);
			m.SetFloat("_Surface", 1f);
			m.SetFloat("_Blend", 0f);
			BaseShaderGUI.SetupMaterialBlendMode(m);
			return m;
		}

		private static void Clamp(string texture)
		{
			if (AssetImporter.GetAtPath(texture) is not TextureImporter importer ||
			    (importer.alphaIsTransparency && importer.wrapMode == TextureWrapMode.Clamp))
				return;
			importer.alphaIsTransparency = true;
			importer.wrapMode = TextureWrapMode.Clamp;
			importer.SaveAndReimport();
		}

		private static Material Asset(string name, string shader)
		{
			string path = $"{Materials}/{name}.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
				AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)) { name = name }, path);
			EditorUtility.SetDirty(m);
			return m;
		}
	}
}
