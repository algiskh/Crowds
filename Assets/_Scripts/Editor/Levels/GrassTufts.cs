using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static Crowds.EditorTools.KeyLevelBuilder;
using static Crowds.EditorTools.VenueKit;

namespace Crowds.EditorTools
{
	/// <summary>
	/// Low grass blades (visual only) for the level builders: triangles collected per mesh, lit like the ground, no shadows.
	/// Slow Swarms and the trailer park.
	/// </summary>
	internal static class GrassTufts
	{
		/// <summary>One tuft of 5–8 blades (two-sided triangles, 0.16–0.36 m tall) around <paramref name="p"/>.</summary>
		internal static void Add(List<Vector3> vertices, Vector2 p, System.Random random)
		{
			float R(float min, float max) => min + (float)random.NextDouble() * (max - min);
			int blades = random.Next(5, 9);
			for (int b = 0; b < blades; b++)
			{
				var foot = p + Dir(R(0f, 360f)) * R(0f, 0.22f);
				var side = Dir(R(0f, 360f)) * R(0.045f, 0.075f);
				var tip = foot + Dir(R(0f, 360f)) * R(0.04f, 0.16f);
				Vector3 a = To3(foot - side), c = To3(foot + side), t = To3(tip) + Vector3.up * R(0.16f, 0.36f);
				vertices.AddRange(new[] { a, t, c, a, c, t }); // both faces
			}
		}

		internal static void Build(Transform parent, string name, List<Vector3> vertices, Material material)
		{
			var tris = new int[vertices.Count];
			var normals = new Vector3[vertices.Count];
			for (int i = 0; i < tris.Length; i++)
			{
				tris[i] = i;
				normals[i] = Vector3.up; // lit like the ground on both faces
			}
			var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
			mesh.SetVertices(vertices);
			mesh.normals = normals;
			mesh.SetUVs(0, new Vector2[tris.Length]);
			mesh.SetTriangles(tris, 0);
			mesh.RecalculateBounds();

			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.AddComponent<MeshFilter>().sharedMesh = SuburbBuilder.SaveMesh(mesh, $"{MeshFolder}/{name}.asset");
			go.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = material;
			r.shadowCastingMode = ShadowCastingMode.Off;
			r.lightProbeUsage = LightProbeUsage.Off;
			r.reflectionProbeUsage = ReflectionProbeUsage.Off;
		}
	}
}
