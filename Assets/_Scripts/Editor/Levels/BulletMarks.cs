using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
	/// <summary>
	/// What a shoot-out leaves behind — Tools ▸ Crowds ▸ Content ▸ Build Bullet Marks → Assets/_Prefabs/Props/BulletMarks: low-poly spent
	/// casings (one of each kind and handfuls scattered over about a metre, each handful one mesh) and bullet holes for walls (a quad on the
	/// 2 × 2 atlas Textures/Bullet_Holes.png, made by ArtSource/make_bullet_holes.py). Safe to re-run. Docs/CutsceneFeature.md.
	/// </summary>
	internal static class BulletMarks
	{
		private const string Folder = "Assets/_Prefabs/Props/BulletMarks", Holes = "Assets/Textures/Bullet_Holes.png";
		internal const string Rifle = Folder + "/Casings_Rifle.prefab", Shotgun = Folder + "/Casings_Shotgun.prefab";
		private const float Larger = 1.3f; // than the real ones: seen from a few metres

		private static string HolePath(int n) => $"{Folder}/BulletHole_{n + 1}.prefab";

		[MenuItem("Tools/Crowds/Content/Build Bullet Marks")]
		public static void Build()
		{
			if (!AssetDatabase.IsValidFolder(Folder))
				AssetDatabase.CreateFolder("Assets/_Prefabs/Props", "BulletMarks");
			Material brass = Lit("Casing_Brass", new Color(0.78f, 0.55f, 0.22f), 0.62f, 0.35f), red = Lit("Casing_Red", new Color(0.62f, 0.05f, 0.04f), 0.45f, 0f),
				dark = Lit("Casing_Inside", new Color(0.05f, 0.04f, 0.035f), 0.1f, 0f);
			foreach (bool rifle in new[] { true, false })
			{
				var materials = rifle ? new[] { brass, dark } : new[] { brass, dark, red };
				Save(rifle ? Folder + "/Casing_Rifle.prefab" : Folder + "/Casing_Shotgun.prefab", Casings(rifle, 1, 0f), materials, ShadowCastingMode.On);
				Save(rifle ? Rifle : Shotgun, Casings(rifle, rifle ? 15 : 6, rifle ? 0.75f : 0.6f), materials, ShadowCastingMode.On);
			}

			var picture = (TextureImporter)AssetImporter.GetAtPath(Holes);
			if (!picture.alphaIsTransparency || picture.wrapMode != TextureWrapMode.Clamp)
			{
				picture.alphaIsTransparency = true;
				picture.wrapMode = TextureWrapMode.Clamp;
				picture.maxTextureSize = 256;
				picture.SaveAndReimport();
			}
			var hole = DinerProps.Transparent(Lit("Bullet_Hole", Color.white, 0.2f, 0f), false);
			hole.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Holes));
			for (int n = 0; n < 4; n++)
			{
				var uv = new Vector2(n % 2, n / 2) * 0.5f;
				var mesh = new Mesh
				{
					// 1 × 1 m in the XY plane, seen from −Z: forward goes into the wall.
					vertices = new Vector3[] { new(-.5f, -.5f), new(-.5f, .5f), new(.5f, .5f), new(.5f, -.5f) },
					uv = new[] { uv, uv + Vector2.up * 0.5f, uv + Vector2.one * 0.5f, uv + Vector2.right * 0.5f },
					normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back }, triangles = new[] { 0, 1, 2, 0, 2, 3 },
				};
				Save(HolePath(n), mesh, new[] { hole }, ShadowCastingMode.Off);
			}
			AssetDatabase.SaveAssets();
			Debug.Log($"[BulletMarks] Casings and bullet holes built in {Folder}.");
		}

		/// <summary>The prefabs exist (builds them on the first call).</summary>
		internal static void Ensure()
		{
			if (AssetDatabase.LoadAssetAtPath<GameObject>(HolePath(3)) == null)
				Build();
		}

		/// <summary>A handful of casings (<see cref="Rifle"/>, <see cref="Shotgun"/>) lying round a point of the ground (local).</summary>
		internal static void Scatter(Transform parent, string prefab, Vector3 at, float yaw) => DinerProps.Put(parent, prefab, at, new Vector3(0f, yaw, 0f));

		/// <summary>A bullet hole on a wall: <paramref name="at"/> = a point of the wall (local), <paramref name="outward"/> = off the wall. The kind and the size follow from <paramref name="n"/>.</summary>
		internal static void Hole(Transform parent, Vector3 at, Vector3 outward, int n)
		{
			// Turned only a little: the lip is lit from above.
			var turn = Quaternion.LookRotation(-outward, Vector3.up) * Quaternion.Euler(0f, 0f, n * 47 % 50 - 25);
			var go = DinerProps.Put(parent, HolePath(n % 4), at + outward * 0.004f, turn.eulerAngles, "BulletHole");
			go.transform.localScale = Vector3.one * (0.15f + 0.02f * (n * 7 % 4));
		}

		// ================================================================== meshes

		// Along +Z, lying on y = 0: submesh 0 = brass, 1 = the dark inside of the mouth, 2 = the plastic of a shotgun shell.
		private static Mesh Casings(bool rifle, int count, float radius)
		{
			const int sides = 7;
			var v = new List<Vector3>();
			var n = new List<Vector3>();
			var tris = new List<int>[] { new(), new(), new() };
			// Along the axis: distance, radius, submesh of the band that begins here.
			(float z, float r, int part)[] outline = rifle
				? new[] { (0f, 4.8f, 0), (2f, 4.8f, 0), (3f, 4.2f, 0), (4.5f, 4.8f, 0), (36f, 4.5f, 0), (39f, 3.2f, 0), (45f, 3.2f, 0) }
				: new[] { (0f, 11.2f, 0), (2f, 11.2f, 0), (2.1f, 10.2f, 0), (17f, 10.2f, 0), (17.1f, 9.9f, 2), (66f, 9.9f, 2) };
			const float mm = 0.001f * Larger;
			for (int k = 0; k < count; k++)
			{
				var rnd = new System.Random(count * 100 + k);
				float Next() => (float)rnd.NextDouble();
				float angle = Next() * 6.283f, far = radius * Mathf.Sqrt(Next());
				var turn = Quaternion.Euler(0f, Next() * 360f, Next() * 360f);
				if (count == 1)
					turn = Quaternion.identity;
				var at = new Vector3(Mathf.Cos(angle) * far, outline[0].r * mm, Mathf.Sin(angle) * far);
				Vector3 Ring(int i, float r, float z) => at + turn * new Vector3(Mathf.Cos(i * 2f * Mathf.PI / sides) * r, Mathf.Sin(i * 2f * Mathf.PI / sides) * r, z) * mm;
				void Cap(float z, float r, int part, Vector3 normal)
				{
					int first = v.Count;
					for (int i = 0; i < sides; i++)
					{
						v.Add(Ring(i, r, z));
						n.Add(turn * normal);
					}
					for (int i = 1; i + 1 < sides; i++)
						tris[part].AddRange(normal.z < 0f ? new[] { first, first + i + 1, first + i } : new[] { first, first + i, first + i + 1 });
				}
				for (int s = 0; s + 1 < outline.Length; s++)
				{
					var (z0, r0, part) = outline[s];
					var (z1, r1, _) = outline[s + 1];
					int first = v.Count;
					for (int i = 0; i <= sides; i++)
					{
						float a = i * 2f * Mathf.PI / sides;
						var normal = turn * new Vector3(Mathf.Cos(a), Mathf.Sin(a), (r0 - r1) / Mathf.Max(0.5f, z1 - z0)).normalized;
						v.Add(Ring(i, r0, z0));
						v.Add(Ring(i, r1, z1));
						n.Add(normal);
						n.Add(normal);
					}
					for (int i = 0; i < sides; i++)
					{
						int a = first + i * 2;
						tris[part].AddRange(new[] { a, a + 2, a + 1, a + 2, a + 3, a + 1 });
					}
				}
				var end = outline[^1];
				Cap(0f, outline[0].r, 0, Vector3.back);
				Cap(end.z, end.r, rifle ? 0 : 2, Vector3.forward); // the rim of the mouth, the dark inside on it
				Cap(end.z + 0.3f, end.r * 0.8f, 1, Vector3.forward);
			}
			// Unity's front faces are clockwise: turn round whatever looks against its normal.
			foreach (var list in tris)
				for (int i = 0; i < list.Count; i += 3)
					if (Vector3.Dot(Vector3.Cross(v[list[i + 1]] - v[list[i]], v[list[i + 2]] - v[list[i]]), n[list[i]]) < 0f)
						(list[i + 1], list[i + 2]) = (list[i + 2], list[i + 1]);
			var mesh = new Mesh();
			mesh.SetVertices(v);
			mesh.SetNormals(n);
			mesh.subMeshCount = rifle ? 2 : 3;
			for (int i = 0; i < mesh.subMeshCount; i++)
				mesh.SetTriangles(tris[i], i);
			return mesh;
		}

		private static void Save(string path, Mesh mesh, Material[] materials, ShadowCastingMode shadows)
		{
			string name = System.IO.Path.GetFileNameWithoutExtension(path);
			mesh.name = name;
			mesh.RecalculateBounds();
			mesh.RecalculateTangents();
			var go = new GameObject(name);
			go.AddComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(mesh, $"Assets/_Prefabs/Props/Meshes/{name}.asset");
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterials = materials;
			r.shadowCastingMode = shadows;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
			PrefabUtility.SaveAsPrefabAsset(go, path);
			Object.DestroyImmediate(go);
		}

		private static Material Lit(string name, Color color, float smoothness, float metallic)
		{
			string path = $"Assets/_Materials/Diner/{name}.mat";
			var m = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (m == null)
			{
				m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
				AssetDatabase.CreateAsset(m, path);
			}
			m.SetColor("_BaseColor", color);
			m.SetFloat("_Smoothness", smoothness);
			m.SetFloat("_Metallic", metallic);
			m.SetFloat("_EnvironmentReflections", 0f);
			m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
			EditorUtility.SetDirty(m);
			return m;
		}
	}
}
